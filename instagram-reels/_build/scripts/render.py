"""Render a reel from a timeline spec.

Every gameplay picture is the COMPLETE game frame (controls, gauges, minimap kept - nothing cropped), shown as a
1080-wide band (or a stack of bands) over a branded background (gradient + the game's own rangoli/Paithani art).

usage: render.py SPEC_MODULE OUTDIR [--preview t1,t2,... TAG] [--audio-only] [--video-only]
"""
import sys, os, math, time, wave, array, importlib

SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)
import gi
gi.require_version('Gst', '1.0')
from gi.repository import Gst
from PIL import Image, ImageChops, ImageFilter, ImageDraw
from source import Clip, SW, SH
import fx

Gst.init(None)
OW, OH = 1080, 1920
BW = 1080
BH = round(SH * BW / SW)          # 498
GAME_WAV = os.path.join(os.path.dirname(SCRIPTS), 'insp', 'game_audio.wav')
SR = 48000

# UI patches that are not controls: Unity "Development Build" watermark, the menu's company-name chip
WATERMARK = (2205, 1046, 2340, 1080)


# ----------------------------------------------------------------- speed maps
def speed_fn(spec):
    """spec: number or [(t_local, speed), ...] piecewise-linear from t=0. Returns (offset(tl), speed(tl))."""
    if isinstance(spec, (int, float)):
        s = float(spec)
        return (lambda tl: s * tl), (lambda tl: s)
    kf = sorted(spec)

    def sp(tl):
        if tl <= kf[0][0]:
            return kf[0][1]
        for (a, sa), (b, sb) in zip(kf, kf[1:]):
            if tl <= b:
                return sa + (sb - sa) * (tl - a) / (b - a)
        return kf[-1][1]

    def integ(tl):
        acc = 0.0
        for (a, sa), (b, sb) in zip(kf, kf[1:]):
            if tl <= a:
                break
            e = min(tl, b)
            se = sa + (sb - sa) * (e - a) / (b - a)
            acc += (sa + se) / 2 * (e - a)
            if tl <= b:
                return acc
        if tl > kf[-1][0]:
            acc += kf[-1][1] * (tl - kf[-1][0])
        return acc

    def off(tl):
        if tl <= kf[0][0]:
            return kf[0][1] * (tl - kf[0][0])
        return integ(tl)
    return off, sp


# ----------------------------------------------------------------- shots
class View:
    def __init__(self, d, shot):
        self.src = d['src']
        self.y = d.get('y', None)
        self.scale = d.get('scale', 1.0)
        self.off, self.sp = speed_fn(d.get('speed', shot.speed_spec))
        self.hide = d.get('hide', [])
        self.clip = None
        self.blend = d.get('blend', None)

    def src_t(self, tl):
        return self.src + self.off(tl)


class Shot:
    def __init__(self, d, start):
        self.d = d
        self.start = start
        self.dur = d['dur']
        self.end = start + self.dur
        self.speed_spec = d.get('speed', 1.0)
        self.tin = d.get('tin', ('cut', 0.0))
        self.views = [View(v, self) for v in d.get('views', [{'src': d['src']}])]
        self.layout = d.get('layout', 'band')
        self.band_y = d.get('band_y')
        self.bscale = d.get('bscale')          # [(t, scale)] band scale keyframes, always <= 1 (frame stays whole)
        self.grade_k = d.get('grade')
        self.pre = 0.0
        self.post = 0.0

    def overlap_in(self):
        typ, dur = self.tin
        return dur / 2 if typ in ('xfade', 'whip', 'dip', 'whipv') else 0.0

    def open(self):
        for v in self.views:
            if v.clip is None:
                a = min(v.src_t(-self.pre - 0.1), v.src_t(0)) - 0.05
                b = max(v.src_t(self.dur + self.post + 0.1), v.src_t(0)) + 0.3
                v.clip = Clip(max(0.0, a), b)

    def close(self):
        for v in self.views:
            if v.clip is not None:
                v.clip.close()
                v.clip = None


def interp_kf(kf, t, default=1.0):
    if not kf:
        return default
    if t <= kf[0][0]:
        return kf[0][1]
    for (a, va), (b, vb) in zip(kf, kf[1:]):
        if t <= b:
            x = fx.ease_io((t - a) / max(1e-6, b - a))
            return va + (vb - va) * x
    return kf[-1][1]


# ----------------------------------------------------------------- renderer
class Renderer:
    def __init__(self, spec):
        self.spec = spec
        self.fps = spec.get('fps', 30)
        st = spec['style']
        self.style = st
        self.luts = {st['grade']: fx.make_lut(st['grade'])}
        self.vig = fx.vignette_mask(OW, OH, st.get('vignette', 0.4)) if st.get('vignette') else None
        self.grain = fx.grain_frames(OW, OH, 6, st.get('grain', 0)) if st.get('grain') else None
        self.band_y = st.get('band_y', 700)
        self.shots = []
        t = 0.0
        for d in spec['shots']:
            s = Shot(d, t)
            self.shots.append(s)
            t += d['dur']
        self.duration = t
        for i, s in enumerate(self.shots):
            s.pre = s.overlap_in()
            if i + 1 < len(self.shots):
                s.post = self.shots[i + 1].overlap_in()
        self.texts = [self._prep_text(x) for x in spec.get('texts', [])]
        self.events = spec.get('events', [])
        sh = Image.new('L', (OW + 80, BH + 80), 0)
        ImageDraw.Draw(sh).rectangle([40, 40, 40 + OW, 40 + BH], fill=190)
        self.shadow = sh.filter(ImageFilter.GaussianBlur(22))
        self.edge = fx.gradient_bar(OW, 4)
        self.backdrop = fx.Backdrop(st.get('bg', 'cine'), self.band_y, BH)
        self.T = 0.0

    # ---------------------------------------------------------- text elements
    def _prep_text(self, x):
        k = x['kind']
        el = None
        if k == 'tag':
            el = fx.location_tag(x['title'], x.get('sub'), x.get('kicker'), scale=x.get('scale', 1.05))
        elif k == 'title':
            el = fx.text_img(x['text'], fx.RAJ_B, x.get('size', 150), fill=x.get('fill', (255, 255, 255)),
                             tracking=x.get('tracking', 0), shadow=(10, 3, 0.8))
            if x.get('sub'):
                deva = x.get('deva', True)
                sub = fx.text_img(x['sub'], fx.DEVA_B if deva else fx.RAJ_B, x.get('sub_size', 50),
                                  fill=x.get('sub_fill', fx.CREAM), shadow=(6, 2, 0.8),
                                  lang='mr' if deva else None)
                w = max(el.width, sub.width)
                im = Image.new('RGBA', (w, el.height + sub.height + 6), (0, 0, 0, 0))
                im.alpha_composite(el, ((w - el.width) // 2, 0))
                im.alpha_composite(sub, ((w - sub.width) // 2, el.height + 6))
                el = im
        elif k == 'chip':
            t = fx.text_img(x['text'], fx.RAJ_B, x.get('size', 40), fill=(255, 255, 255))
            pad = 22
            im = Image.new('RGBA', (t.width + 2 * pad + 30, t.height + 22), (0, 0, 0, 0))
            bar = fx.gradient_bar(im.width, im.height)
            m = Image.new('L', im.size, 0)
            ImageDraw.Draw(m).rounded_rectangle([0, 0, im.width - 1, im.height - 1], radius=im.height // 2, fill=235)
            bar.putalpha(m)
            im.alpha_composite(bar)
            dot = Image.new('RGBA', (14, 14), (0, 0, 0, 0))
            ImageDraw.Draw(dot).ellipse([0, 0, 13, 13], fill=(255, 255, 255, 255))
            im.alpha_composite(dot, (pad, (im.height - 14) // 2))
            im.alpha_composite(t, (pad + 26, (im.height - t.height) // 2))
            el = im
        elif k == 'logo':
            lg = Image.open(fx.LOGO).convert('RGBA')
            w = x.get('width', 980)
            el = lg.resize((w, round(lg.height * w / lg.width)), Image.LANCZOS)
        elif k == 'text':
            el = fx.text_img(x['text'], x.get('font', fx.RAJ_B), x.get('size', 60), fill=x.get('fill', (255, 255, 255)),
                             tracking=x.get('tracking', 0), shadow=(6, 2, 0.8), lang=x.get('lang'))
        x = dict(x)
        x['el'] = el
        return x

    def draw_texts(self, canvas, T):
        for x in self.texts:
            t0, t1 = x['t0'], x['t1']
            if not (t0 - 0.01 <= T <= t1 + 0.01):
                continue
            el = x['el']
            fin, fout = x.get('fin', 0.3), x.get('fout', 0.25)
            a = (T - t0) / max(1e-6, fin)
            b = (t1 - T) / max(1e-6, fout)
            op = min(1.0, fx.ease_out(a), fx.ease_out(b))
            anim = x.get('anim', 'fade')
            if x.get('center', True) and 'x' not in x:
                px = (OW - el.width) / 2
            else:
                px = x.get('x', 60)
            py = x.get('y', 300)
            sc = 1.0
            wipe = None
            if anim == 'pop':
                sc = 1.0 + 0.18 * (1 - fx.ease_out(a))
            elif anim == 'slam':
                sc = 1.0 + 0.6 * (1 - fx.ease_out(a * 1.3))
                op = min(1.0, a * 3, fx.ease_out(b))
            elif anim == 'rise':
                py += 40 * (1 - fx.ease_out(a))
            elif anim == 'wipe':
                wipe = fx.ease_out(a * 0.9)
                px += -30 * (1 - fx.ease_out(a))
                op = min(1.0, fx.ease_out(b))
            elif anim == 'track':
                sc = 0.94 + 0.06 * fx.ease_out((T - t0) / max(1e-6, t1 - t0))
            fx.place(canvas, el, px, py, op, sc, wipe)

    # ---------------------------------------------------------- frames
    def grade(self, img, key=None):
        k = key or self.style['grade']
        if k not in self.luts:
            self.luts[k] = fx.make_lut(k)
        return img.filter(self.luts[k])

    def view_frame(self, shot, v, tl):
        s = v.src_t(tl)
        blend = v.blend if v.blend is not None else (v.sp(tl) < 0.75)
        img = v.clip.at(s, blend=blend)
        v.clip.trim(s - 0.4)
        return img

    def band(self, src, hide=()):
        b = src.resize((BW, BH), Image.BICUBIC)       # the whole frame, scaled - never cropped
        for box in (WATERMARK,) + tuple(hide):
            fx.hide_rect(b, [c * BW / SW for c in box])
        return b

    def render_shot(self, shot, tl):
        frames = [self.view_frame(shot, v, tl) for v in shot.views]
        canvas = self.backdrop.frame(self.T)
        bsc = interp_kf(shot.bscale, tl, 1.0)
        n = len(shot.views)
        if shot.layout == 'band':
            ys = [shot.band_y if shot.band_y is not None else self.band_y]
        else:
            gap = shot.d.get('gap', 18)
            total = n * BH + (n - 1) * gap
            top = shot.d.get('stack_top', (OH - total) / 2 - 20)
            ys = [v.y if v.y is not None else top + i * (BH + gap) for i, v in enumerate(shot.views)]
        for v, f, y in zip(shot.views, frames, ys):
            b = self.grade(self.band(f, v.hide), shot.grade_k)
            s = min(1.0, bsc * v.scale)
            if s < 0.999:
                b = b.resize((round(BW * s), round(BH * s)), Image.BICUBIC)
            bx = (OW - b.width) / 2
            by = y + (BH - b.height) / 2
            shadow = self.shadow if s >= 0.999 else self.shadow.resize((b.width + 80, b.height + 80))
            blk = Image.new('RGBA', shadow.size, (0, 0, 0, 255)); blk.putalpha(shadow)
            canvas.alpha_composite(blk, (int(bx - 40), int(by - 40 + 10)))
            canvas.paste(b, (int(round(bx)), int(round(by))))
            if self.backdrop.paithani is not None and s >= 0.999 and shot.layout == 'band':
                pt = self.backdrop.paithani
                canvas.alpha_composite(pt, (0, int(round(by)) - pt.height - 6))
                canvas.alpha_composite(pt, (0, int(round(by + b.height)) + 6))
            if self.style.get('edges'):
                e = self.edge if b.width == OW else self.edge.resize((b.width, 4))
                canvas.alpha_composite(e, (int(round(bx)), int(round(by)) - 4))
                canvas.alpha_composite(e, (int(round(bx)), int(round(by + b.height))))
        return canvas.convert('RGB')

    def frame(self, T):
        self.T = T
        act = [s for s in self.shots if s.start - s.pre <= T < s.end + s.post]
        if not act:
            act = [self.shots[-1]]
        for s in act:
            s.open()
        if len(act) == 1:
            s = act[0]
            img = self.render_shot(s, T - s.start)
        else:
            a, b = act[0], act[1]
            typ, d = b.tin
            x = min(1.0, max(0.0, (T - (b.start - d / 2)) / d))
            ia = self.render_shot(a, T - a.start)
            ib = self.render_shot(b, T - b.start)
            if typ == 'xfade':
                img = Image.blend(ia, ib, fx.ease_io(x))
            elif typ == 'dip':
                img = fx.darken(ia, x * 2) if x < 0.5 else fx.darken(ib, (1 - x) * 2)
            elif typ in ('whip', 'whipv'):
                e = fx.ease_io(x)
                blur = 1 + 60 * math.sin(math.pi * x)
                img = Image.new('RGB', (OW, OH))
                if typ == 'whip':
                    off = int(e * OW)
                    img.paste(fx.motion_blur_h(ia, blur), (-off, 0))
                    img.paste(fx.motion_blur_h(ib, blur), (OW - off, 0))
                else:
                    off = int(e * OH)
                    img.paste(fx.motion_blur_v(ia, blur), (0, -off))
                    img.paste(fx.motion_blur_v(ib, blur), (0, OH - off))
            else:
                img = ib
        for s in act:
            typ, d = s.tin
            tl = T - s.start
            if 0 <= tl < max(d, 1e-6):
                x = tl / max(d, 1e-6)
                if typ == 'flash':
                    img = fx.flash(img, (1 - x) ** 2 * s.d.get('flash_amt', 0.85))
                elif typ == 'glitch':
                    img = fx.rgb_split(img, 26 * (1 - x))
                elif typ == 'fadein':
                    img = fx.darken(img, 1 - fx.ease_out(x))
        for ev in self.events:
            t0, kind = ev['t'], ev['kind']
            dur = ev.get('dur', 0.3)
            if t0 <= T < t0 + dur:
                x = (T - t0) / dur
                if kind == 'flash':
                    img = fx.flash(img, (1 - x) ** 2 * ev.get('amt', 0.8), ev.get('col', (255, 255, 255)))
                elif kind == 'shake':
                    img = fx.shake(img, T, ev.get('amp', 14) * (1 - x), ev.get('seed', 1))
                elif kind == 'rgb':
                    img = fx.rgb_split(img, ev.get('amt', 20) * (1 - x))
        if self.vig is not None:
            img = ImageChops.multiply(img, self.vig)
        if self.grain is not None:
            img = ImageChops.overlay(img, self.grain[int(T * self.fps) % len(self.grain)])
        canvas = img.convert('RGBA')
        self.draw_texts(canvas, T)
        out = canvas.convert('RGB')
        fo = self.spec.get('fade_out', 0.0)
        if fo and T > self.duration - fo:
            out = fx.darken(out, (T - (self.duration - fo)) / fo)
        for s in self.shots:
            if s.end + s.post < T - 0.05:
                s.close()
        return out

    # ---------------------------------------------------------- video
    def render_video(self, out_path):
        n = int(round(self.duration * self.fps))
        p = Gst.parse_launch(
            f'appsrc name=src format=time block=true max-bytes=40000000 '
            f'caps=video/x-raw,format=RGB,width={OW},height={OH},framerate={self.fps}/1 ! '
            f'videoconvert ! video/x-raw,format=I420,colorimetry=bt709 ! '
            f'x264enc speed-preset=slow pass=qual quantizer=17 key-int-max={self.fps * 2} bframes=3 threads=3 ! '
            f'video/x-h264,profile=high ! h264parse ! mp4mux faststart=true ! filesink location="{out_path}"')
        src = p.get_by_name('src')
        p.set_state(Gst.State.PLAYING)
        t0 = time.time()
        frame_ns = Gst.SECOND // self.fps
        for i in range(n):
            img = self.frame(i / self.fps)
            buf = Gst.Buffer.new_wrapped(img.tobytes())
            buf.pts = i * Gst.SECOND // self.fps
            buf.duration = frame_ns
            src.emit('push-buffer', buf)
            if i % 60 == 0:
                el = time.time() - t0
                print(f"  frame {i}/{n}  {el:.0f}s  ({(i + 1) / max(el, 1e-3):.1f} fps)", flush=True)
        src.emit('end-of-stream')
        msg = p.get_bus().timed_pop_filtered(600 * Gst.SECOND, Gst.MessageType.EOS | Gst.MessageType.ERROR)
        if msg and msg.type == Gst.MessageType.ERROR:
            raise RuntimeError(msg.parse_error())
        p.set_state(Gst.State.NULL)
        for s in self.shots:
            s.close()
        print(f"video done in {time.time() - t0:.0f}s -> {out_path}", flush=True)

    # ---------------------------------------------------------- game audio stem
    def render_game_audio(self, out_path):
        n = int(round(self.duration * SR))
        L = array.array('f', bytes(4 * n))
        R = array.array('f', bytes(4 * n))
        w = wave.open(GAME_WAV, 'rb')
        nsrc = w.getnframes()
        for s in self.shots:
            if s.d.get('mute'):
                continue
            v = s.views[0]
            g = 10 ** (s.d.get('gain_db', 0.0) / 20)
            i0 = max(0, int(round((s.start - s.pre) * SR)))
            i1 = min(n, int(round((s.end + s.post) * SR)))
            a = v.src_t(i0 / SR - s.start); b = v.src_t(i1 / SR - s.start)
            sa = max(0, int(min(a, b) * SR) - 4); sb = min(nsrc, int(max(a, b) * SR) + 4)
            w.setpos(sa)
            raw = array.array('h', w.readframes(sb - sa))
            m = len(raw) // 2
            fin = s.pre * 2 if s.pre > 0 else 0.012
            fout = s.post * 2 if s.post > 0 else 0.012
            for i in range(i0, i1):
                tl = i / SR - s.start
                pos = v.src_t(tl) * SR - sa
                k = int(pos)
                if k < 0 or k + 1 >= m:
                    continue
                f = pos - k
                l = raw[2 * k] * (1 - f) + raw[2 * k + 2] * f
                r = raw[2 * k + 1] * (1 - f) + raw[2 * k + 3] * f
                e = 1.0
                ta = i / SR - (s.start - s.pre)
                tb = (s.end + s.post) - i / SR
                if ta < fin:
                    e = ta / fin
                if tb < fout:
                    e = min(e, tb / fout)
                e *= g
                L[i] += l * e / 32768.0
                R[i] += r * e / 32768.0
        w.close()
        out = array.array('h', bytes(4 * n))
        for i in range(n):
            l = max(-1.0, min(1.0, L[i])); r = max(-1.0, min(1.0, R[i]))
            out[2 * i] = int(l * 32767); out[2 * i + 1] = int(r * 32767)
        with wave.open(out_path, 'wb') as o:
            o.setnchannels(2); o.setsampwidth(2); o.setframerate(SR)
            o.writeframes(out.tobytes())
        print("game audio ->", out_path, flush=True)

    def preview(self, times, path):
        ims = []
        for T in times:
            for s in self.shots:
                s.close()
            ims.append((T, self.frame(T)))
        for s in self.shots:
            s.close()
        cols = min(6, len(ims))
        rows = (len(ims) + cols - 1) // cols
        tw, th = 270, 480
        sheet = Image.new('RGB', (cols * (tw + 6), rows * (th + 30)), (30, 30, 30))
        d = ImageDraw.Draw(sheet)
        for k, (T, im) in enumerate(ims):
            x = (k % cols) * (tw + 6); y = (k // cols) * (th + 30)
            sheet.paste(im.resize((tw, th), Image.LANCZOS), (x, y + 28))
            d.text((x + 4, y + 4), f"{T:.2f}s", fill=(255, 220, 0), font=fx.font(fx.RAJ_B, 24))
        sheet.save(path, quality=88)
        return path


def check_overlaps(specs):
    """No source moment may be reused across reels."""
    used = []
    for name, sp in specs:
        r = Renderer(sp)
        for s in r.shots:
            for v in s.views:
                a = v.src_t(-s.pre); b = v.src_t(s.dur + s.post)
                used.append((min(a, b), max(a, b), name))
    bad = []
    for i in range(len(used)):
        for j in range(i + 1, len(used)):
            a0, a1, na = used[i]; b0, b1, nb = used[j]
            if na != nb and a0 < b1 - 0.05 and b0 < a1 - 0.05:
                bad.append((used[i], used[j]))
    return bad


if __name__ == '__main__':
    mod = importlib.import_module(sys.argv[1])
    outdir = sys.argv[2]
    os.makedirs(outdir, exist_ok=True)
    r = Renderer(mod.SPEC)
    print(f"{sys.argv[1]}: {len(r.shots)} shots, {r.duration:.2f}s", flush=True)
    args = sys.argv[3:]
    if args and args[0] == '--preview':
        ts = [float(x) for x in args[1].split(',')]
        tag = args[2] if len(args) > 2 else 'a'
        print(r.preview(ts, os.path.join(outdir, f"preview_{sys.argv[1]}_{tag}.jpg")))
    else:
        if '--video-only' not in args:
            r.render_game_audio(os.path.join(outdir, f"{sys.argv[1]}_game.wav"))
        if '--audio-only' not in args:
            r.render_video(os.path.join(outdir, f"{sys.argv[1]}_video.mp4"))
