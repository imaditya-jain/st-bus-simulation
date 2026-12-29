"""Image effects for the reels (Pillow only): grading, branded backgrounds, text elements, transitions.

Gameplay is always shown as the complete game frame - nothing here crops the picture or blurs it into a fill.
"""
import math, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops

OW, OH = 1080, 1920
PROJECT = "/home/aditya/Documents/Projects/st-simulation"
FONT_DIR = f"{PROJECT}/Assets/_Game/Resources/Fonts"
UI_DIR = f"{PROJECT}/Assets/_Game/Resources/UI"
RAJ_B = f"{FONT_DIR}/Rajdhani-Bold.ttf"
RAJ_SB = f"{FONT_DIR}/Rajdhani-SemiBold.ttf"
DEVA_B = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf"
LOGO = f"{UI_DIR}/logo.png"

# brand colours taken from the game's own logo gradient
ORANGE = (255, 154, 0)
PINK = (236, 30, 92)
PURPLE = (150, 50, 220)
CREAM = (255, 246, 232)

_font_cache = {}


def font(path, size):
    k = (path, size)
    if k not in _font_cache:
        _font_cache[k] = ImageFont.truetype(path, size, layout_engine=ImageFont.Layout.RAQM)
    return _font_cache[k]


def ease_out(x):
    x = min(1.0, max(0.0, x))
    return 1 - (1 - x) ** 3


def ease_io(x):
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


def lerp(a, b, x):
    return a + (b - a) * x


# ------------------------------------------------------------------ grading
def _clamp(v):
    return 0.0 if v < 0 else (1.0 if v > 1 else v)


def make_lut(style):
    def cine(r, g, b):
        l = 0.2126 * r + 0.7152 * g + 0.0722 * b
        s = 1.10
        r, g, b = l + (r - l) * s, l + (g - l) * s, l + (b - l) * s

        def curve(x):
            x = _clamp(x)
            y = x * x * (3 - 2 * x)
            return 0.035 + 0.94 * (0.55 * y + 0.45 * x)
        r, g, b = curve(r), curve(g), curve(b)
        l2 = 0.2126 * r + 0.7152 * g + 0.0722 * b
        sh = (1 - l2) ** 2; hi = l2 ** 2
        r += -0.020 * sh + 0.045 * hi
        g += 0.006 * sh + 0.012 * hi
        b += 0.040 * sh - 0.040 * hi
        return _clamp(r), _clamp(g), _clamp(b)

    def punchy(r, g, b):
        l = 0.2126 * r + 0.7152 * g + 0.0722 * b
        s = 1.28
        r, g, b = l + (r - l) * s, l + (g - l) * s, l + (b - l) * s

        def curve(x):
            x = _clamp(x)
            y = x * x * (3 - 2 * x)
            return 0.01 + 0.99 * (0.7 * y + 0.3 * x)
        r, g, b = curve(r), curve(g), curve(b)
        l2 = 0.2126 * r + 0.7152 * g + 0.0722 * b
        sh = (1 - l2) ** 2; hi = l2 ** 2
        r += -0.015 * sh + 0.035 * hi
        b += 0.035 * sh - 0.03 * hi
        return _clamp(r), _clamp(g), _clamp(b)

    def natural(r, g, b):
        l = 0.2126 * r + 0.7152 * g + 0.0722 * b
        sat = max(r, g, b) - min(r, g, b)
        k = 1.0 + 0.18 * (1 - sat)
        r, g, b = l + (r - l) * k, l + (g - l) * k, l + (b - l) * k

        def curve(x):
            x = _clamp(x)
            y = x * x * (3 - 2 * x)
            return 0.012 + 0.985 * (0.25 * y + 0.75 * x)
        return curve(r), curve(g), curve(b)

    fn = {'cine': cine, 'punchy': punchy, 'natural': natural}[style]
    return ImageFilter.Color3DLUT.generate(17, fn)


def vignette_mask(w, h, strength=0.45, power=2.2):
    small = Image.new('L', (w // 8, h // 8))
    px = small.load()
    sw, shh = small.size
    for y in range(shh):
        for x in range(sw):
            dx = (x / (sw - 1) - 0.5) * 2
            dy = (y / (shh - 1) - 0.5) * 2
            d = min(1.0, math.sqrt(dx * dx * 0.9 + dy * dy * 0.55) / 1.25)
            px[x, y] = int(255 * (1 - strength * d ** power))
    return small.resize((w, h), Image.BICUBIC).convert('RGB')


def grain_frames(w, h, n=6, amount=10, seed=3):
    rnd = random.Random(seed)
    out = []
    for _ in range(n):
        sm = Image.new('L', (w // 2, h // 2))
        sm.putdata([128 + int(rnd.gauss(0, amount)) for _ in range((w // 2) * (h // 2))])
        out.append(sm.resize((w, h), Image.NEAREST).convert('RGB'))
    return out


def hide_rect(img, box):
    """Cover a small non-control UI patch (dev-build watermark, company-name chip) with a smeared copy of itself."""
    x0, y0, x1, y1 = [int(v) for v in box]
    pad = 24
    region = img.crop((max(0, x0 - pad), max(0, y0 - pad), min(img.width, x1 + pad), min(img.height, y1 + pad)))
    bl = region.resize((max(1, region.width // 6), max(1, region.height // 6)), Image.BILINEAR).filter(
        ImageFilter.GaussianBlur(2)).resize(region.size, Image.BICUBIC)
    ox, oy = x0 - max(0, x0 - pad), y0 - max(0, y0 - pad)
    img.paste(bl.crop((ox, oy, ox + (x1 - x0), oy + (y1 - y0))), (x0, y0))
    return img


# ------------------------------------------------------------------ text / elements
def text_img(txt, path, size, fill=(255, 255, 255), tracking=0, stroke=0, stroke_fill=(0, 0, 0), shadow=None,
             lang=None):
    f = font(path, size)
    kw = {'language': lang} if lang else {}
    if tracking:
        widths = [f.getlength(ch, **kw) for ch in txt]
        tw = int(sum(widths) + tracking * (len(txt) - 1)) + 2 * stroke + 4
        asc, desc = f.getmetrics()
        th = asc + desc + 2 * stroke + 4
        im = Image.new('RGBA', (tw, th), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        x = stroke + 2
        for ch, w in zip(txt, widths):
            d.text((x, stroke + 2), ch, font=f, fill=fill, stroke_width=stroke, stroke_fill=stroke_fill, **kw)
            x += w + tracking
    else:
        bb = f.getbbox(txt, stroke_width=stroke, **kw)
        asc, desc = f.getmetrics()
        tw = bb[2] - min(0, bb[0]) + 6
        th = max(asc + desc, bb[3]) + 2 * stroke + 6
        im = Image.new('RGBA', (tw, th), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        d.text((3 - min(0, bb[0]), 3), txt, font=f, fill=fill, stroke_width=stroke, stroke_fill=stroke_fill, **kw)
    im = im.crop(im.getbbox() or (0, 0, 1, 1))
    if shadow:
        r, off, op = shadow
        pad = r * 3 + abs(off)
        sh = Image.new('RGBA', (im.width + 2 * pad, im.height + 2 * pad), (0, 0, 0, 0))
        a = im.split()[3].point(lambda v: int(v * op))
        blk = Image.new('RGBA', im.size, (0, 0, 0, 255)); blk.putalpha(a)
        sh.paste(blk, (pad + off, pad + off), blk)
        sh = sh.filter(ImageFilter.GaussianBlur(r))
        sh.alpha_composite(im, (pad, pad))
        im = sh
    return im


def gradient_bar(w, h, cols=(ORANGE, PINK, PURPLE)):
    im = Image.new('RGBA', (w, h))
    d = ImageDraw.Draw(im)
    n = len(cols) - 1
    for x in range(w):
        t = x / max(1, w - 1) * n
        i = min(n - 1, int(t)); f = t - i
        c = tuple(int(lerp(cols[i][k], cols[i + 1][k], f)) for k in range(3))
        d.line([(x, 0), (x, h)], fill=c + (255,))
    return im


def pin_icon(size, col=ORANGE):
    s = size * 4
    im = Image.new('RGBA', (s, int(s * 1.35)), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    r = s / 2
    d.ellipse([0, 0, s, s], fill=col + (255,))
    d.polygon([(s * 0.12, r * 1.35), (s * 0.88, r * 1.35), (r, s * 1.33)], fill=col + (255,))
    d.ellipse([r - s * 0.18, r - s * 0.18, r + s * 0.18, r + s * 0.18], fill=(255, 255, 255, 255))
    return im.resize((size, int(size * 1.35)), Image.LANCZOS)


def location_tag(title, sub=None, kicker=None, scale=1.0):
    """Lower-third location card: [pin] KICKER / TITLE / Marathi sub, gradient accent bar."""
    t_im = text_img(title, RAJ_B, int(74 * scale), fill=(255, 255, 255), shadow=(6, 2, 0.75))
    k_im = text_img(kicker, RAJ_SB, int(34 * scale), fill=ORANGE, tracking=int(5 * scale), shadow=(4, 1, 0.7)) \
        if kicker else None
    s_im = text_img(sub, DEVA_B, int(40 * scale), fill=CREAM, shadow=(5, 2, 0.75), lang='mr') if sub else None
    pin = pin_icon(int(40 * scale))
    gap = int(10 * scale)
    w = max(t_im.width, (k_im.width + pin.width + gap) if k_im else 0, s_im.width if s_im else 0) + 40
    h = (k_im.height + gap if k_im else 0) + t_im.height + (s_im.height + gap if s_im else 0) + int(26 * scale)
    im = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    y = 0
    x0 = int(26 * scale)
    if k_im:
        im.alpha_composite(pin, (x0, y + max(0, (k_im.height - pin.height) // 2)))
        im.alpha_composite(k_im, (x0 + pin.width + gap, y))
        y += k_im.height + gap
    im.alpha_composite(t_im, (x0 - 6, max(0, y - 4)))
    y += t_im.height
    if s_im:
        y += gap // 2
        im.alpha_composite(s_im, (x0 - 4, max(0, y - 6)))
        y += s_im.height
    bar = gradient_bar(int(10 * scale), max(10, y))
    im.alpha_composite(bar, (0, 0))
    return im


def with_opacity(el, op):
    if op >= 0.999:
        return el
    r, g, b, a = el.split()
    a = a.point(lambda v, o=op: int(v * o))
    return Image.merge('RGBA', (r, g, b, a))


def place(canvas, el, x, y, op=1.0, scale=1.0, wipe=None):
    if op <= 0.003:
        return
    e = el
    if abs(scale - 1.0) > 0.002:
        nw, nh = max(1, int(el.width * scale)), max(1, int(el.height * scale))
        e = el.resize((nw, nh), Image.BICUBIC)
        x += (el.width - nw) / 2
        y += (el.height - nh) / 2
    if wipe is not None and wipe < 1.0:
        cw = int(e.width * max(0.0, wipe))
        if cw <= 0:
            return
        e = e.crop((0, 0, cw, e.height))
    e = with_opacity(e, op)
    x, y = int(round(x)), int(round(y))
    if x >= canvas.width or y >= canvas.height or x + e.width <= 0 or y + e.height <= 0:
        return
    cx0, cy0 = max(0, -x), max(0, -y)
    cx1, cy1 = min(e.width, canvas.width - x), min(e.height, canvas.height - y)
    e = e.crop((cx0, cy0, cx1, cy1))
    canvas.alpha_composite(e, (x + cx0, y + cy0))


# ------------------------------------------------------------------ transitions & frame fx
def motion_blur_h(img, amount):
    if amount < 2:
        return img
    w, h = img.size
    f = max(4, int(w / amount))
    return img.resize((f, h), Image.BILINEAR).resize((w, h), Image.BILINEAR)


def motion_blur_v(img, amount):
    if amount < 2:
        return img
    w, h = img.size
    f = max(4, int(h / amount))
    return img.resize((w, f), Image.BILINEAR).resize((w, h), Image.BILINEAR)


def rgb_split(img, px):
    if px < 1:
        return img
    r, g, b = img.split()
    r = ImageChops.offset(r, int(px), 0)
    b = ImageChops.offset(b, -int(px), 0)
    return Image.merge('RGB', (r, g, b))


def flash(img, amount, col=(255, 255, 255)):
    if amount <= 0.003:
        return img
    return Image.blend(img, Image.new('RGB', img.size, col), min(1.0, amount))


def darken(img, amount):
    if amount <= 0.003:
        return img
    return Image.blend(img, Image.new('RGB', img.size, (0, 0, 0)), min(1.0, amount))


def shake(img, t, amp, seed=0):
    """Whole-canvas camera shake (the game frame inside stays complete; only the canvas moves a few px)."""
    if amp < 0.5:
        return img
    # vertical only: the full-width game frame must never lose its left/right edge (controls live there)
    dy = amp * (math.sin(t * 73.1 + seed * 2) * 0.8 + math.sin(t * 131.0 + seed) * 0.4)
    out = img.copy()
    out.paste(img, (0, int(round(dy))))
    return out


# ------------------------------------------------------------------ designed backgrounds (no footage blur)
def vgrad(w, h, top, bottom):
    im = Image.new('RGB', (1, h))
    for y in range(h):
        t = y / (h - 1)
        im.putpixel((0, y), tuple(int(lerp(top[k], bottom[k], t)) for k in range(3)))
    return im.resize((w, h), Image.BILINEAR)


def glow(w, h, cx, cy, r, col, strength=1.0):
    sm = Image.new('RGB', (w // 8, h // 8), (0, 0, 0))
    d = ImageDraw.Draw(sm)
    rr = r / 8
    d.ellipse([cx / 8 - rr, cy / 8 - rr, cx / 8 + rr, cy / 8 + rr], fill=tuple(int(c * strength) for c in col))
    sm = sm.filter(ImageFilter.GaussianBlur(rr * 0.8))
    return sm.resize((w, h), Image.BICUBIC)


class Backdrop:
    """Branded background: gradient + glows + the game's rangoli / Paithani art. Cheap per frame."""

    def __init__(self, kind, band_y, bh, ow=OW, oh=OH):
        self.kind = kind
        self.ow, self.oh = ow, oh
        if kind == 'cine':
            base = vgrad(ow, oh, (8, 8, 12), (20, 10, 14))
            base = ImageChops.screen(base, glow(ow, oh, ow / 2, band_y + bh / 2, 700, (60, 26, 10)))
            self.rangoli_op, self.rangoli_size, self.spin = 0.07, 1500, 2.0
        elif kind == 'paithani':
            base = vgrad(ow, oh, (17, 18, 24), (24, 18, 22))
            base = ImageChops.screen(base, glow(ow, oh, ow / 2, band_y + bh / 2, 650, (40, 22, 30)))
            self.rangoli_op, self.rangoli_size, self.spin = 0.05, 1400, 1.2
        else:   # 'glow' - teaser
            base = vgrad(ow, oh, (28, 9, 44), (44, 7, 18))
            base = ImageChops.screen(base, glow(ow, oh, ow * 0.2, oh * 0.18, 520, (120, 40, 10)))
            base = ImageChops.screen(base, glow(ow, oh, ow * 0.85, oh * 0.82, 560, (110, 10, 70)))
            self.rangoli_op, self.rangoli_size, self.spin = 0.10, 1500, 6.0
        self.base = base.convert('RGBA')
        rg = Image.open(f"{UI_DIR}/rangoli.png").convert('RGBA')
        s = self.rangoli_size // 2
        self.rg = rg.resize((s, s), Image.LANCZOS)
        a = self.rg.split()[3].point(lambda v, o=self.rangoli_op: int(v * o))
        self.rg.putalpha(a)
        self.cy = band_y + bh / 2
        self.paithani = None
        if kind == 'paithani':
            tile = Image.open(f"{UI_DIR}/tile_paithani.png").convert('RGBA')
            th = 34
            tile = tile.resize((round(tile.width * th / tile.height), th), Image.LANCZOS)
            strip = Image.new('RGBA', (ow, th))
            for x in range(0, ow, tile.width):
                strip.alpha_composite(tile, (x, 0))
            self.paithani = strip

    def frame(self, T):
        im = self.base.copy()
        r = self.rg.rotate(T * self.spin, Image.BICUBIC)
        r = r.resize((self.rangoli_size, self.rangoli_size), Image.BILINEAR)
        im.alpha_composite(r, (int((self.ow - self.rangoli_size) / 2), int(self.cy - self.rangoli_size / 2)))
        return im
