"""Original music + trailer SFX for each reel, synthesised from scratch (no samples, no third-party audio).

usage: music.py r1|r2|r3 OUTDIR   -> OUTDIR/<reel>_music.wav (music + sound design stem)
"""
import sys, os, importlib, time
SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)
from synth import *          # noqa: F401,F403

_cache = {}


def C(key, fn):
    if key not in _cache:
        _cache[key] = fn()
    return _cache[key]


def with_reverb(dry, send, outdir, tag, room=0.86, damp=0.4, wet=0.9):
    p_in = os.path.join(outdir, f'_send_{tag}.wav')
    p_out = os.path.join(outdir, f'_wet_{tag}.wav')
    send.save(p_in)
    reverb_gst(p_in, p_out, room=room, damp=damp, level=1.0)
    dry.mix_in(Track.load(p_out), wet)
    os.remove(p_in); os.remove(p_out)


def transitions(spec):
    out = []
    t = 0.0
    for d in spec['shots']:
        out.append((t, d.get('tin', ('cut', 0))[0]))
        t += d['dur']
    return out


def place_sfx(dry, send, spec):
    for t, typ in transitions(spec):
        if t == 0:
            continue
        if typ in ('whip', 'whipv'):
            w = C('whoosh', lambda: whoosh(0.75, 0.55))
            dry.add(t - 0.42, w, 0.55, pan=-0.3)
            send.add(t - 0.42, w, 0.3)
        elif typ == 'glitch':
            g = C('glitch', lambda: drive(svf(noise(int(0.12 * SR)), 3000, 3, 'bp'), 4))
            dry.add(t, g, 0.25)
        elif typ == 'xfade':
            w = C('soft', lambda: scale(whoosh(1.0, 0.6), 0.6))
            dry.add(t - 0.6, w, 0.25)


# =====================================================================================  R1
def music_r1(spec, outdir):
    b = 60 / 100
    total = 96 * b
    dry = Track(total + 4); send = Track(total + 4)
    chords = {'Dm': [50, 53, 57, 62], 'Bb': [46, 50, 53, 58], 'F': [45, 48, 53, 57], 'C': [43, 48, 52, 55]}
    roots = {'Dm': 38, 'Bb': 34, 'F': 41, 'C': 36}
    prog = ['Dm', 'Bb', 'F', 'C']
    imp = C('imp', lambda: impact(4.5, 48))
    brD = C('braamD', lambda: braam(26, 4.2))
    dry.add(0.0, imp, 0.9); send.add(0.0, imp, 0.5)
    dry.add(0.0, brD, 0.55); send.add(0.0, brD, 0.35)
    dr = env_adsr(supersaw(int(7.4 * SR), note_hz(38), 3, 9, 300, 500), 2.5, 0.5, 0.9, 1.5)
    dry.add(0.0, dr, 0.35)
    pad0 = pad_chord(chords['Dm'], 7.4, 2.2, 2.0, 700, 1400)
    dry.add(0.2, pad0, 0.22); send.add(0.2, pad0, 0.25)
    tk = C('tick', lambda: ticker())
    for i in range(8, 24):
        dry.add(i * b / 2, tk, 0.10 if i % 2 else 0.16, pan=0.35 if i % 2 else -0.35)

    tm = C('tom', lambda: tom(78, 1.0, 0.4))
    tmh = C('tomh', lambda: tom(130, 0.6, 0.22))
    for bar in range(3, 19):
        t0 = bar * 4 * b
        ch = prog[(bar - 3) % 4]
        drop = 10 <= bar <= 16
        p = C(('pad', ch, drop), lambda ch=ch, drop=drop: pad_chord(chords[ch], 4 * b + 0.6, 0.25 if drop else 0.6,
                                                                     0.8, 1500 if drop else 900, 2200 if drop else 1200))
        dry.add(t0, p, 0.20 if drop else 0.16); send.add(t0, p, 0.22)
        step = b / 4 if (drop or bar >= 7) else b / 2
        r = roots[ch]
        pat = [0, 0, 12, 0, 0, 7, 0, 12] if not drop else [0, 0, 12, 0, 7, 0, 12, 0, 0, 0, 12, 0, 7, 0, 15, 12]
        for k in range(int(round(4 * b / step))):
            nt = r + pat[k % len(pat)]
            sb = C(('stac', nt), lambda nt=nt: staccato_bass(note_hz(nt), 0.14, 700))
            dry.add(t0 + k * step, sb, 0.20 * (1.0 if k % 4 == 0 else 0.7))
        if not drop:
            dry.add(t0, tm, 0.55); send.add(t0, tm, 0.3)
            dry.add(t0 + 2.5 * b, tm, 0.35)
            if bar >= 6:
                dry.add(t0 + 2 * b, tm, 0.45)
                for k in range(4):
                    dry.add(t0 + 3 * b + k * b / 4, tmh, 0.18 + 0.06 * k, pan=-0.3 + 0.2 * k)
        else:
            kk = C('kick', lambda: kick(0.6, 150, 44, 26, 0.34, 0.5))
            sn = C('snare', lambda: snare(0.4))
            cl = C('clap', lambda: clap())
            for q in (0, 2, 2.75):
                dry.add(t0 + q * b, kk, 0.85)
            for q in (1, 3):
                dry.add(t0 + q * b, sn, 0.42); dry.add(t0 + q * b, cl, 0.3)
                send.add(t0 + q * b, sn, 0.35)
            dry.add(t0, tm, 0.45); send.add(t0, tm, 0.25)
            dg = C('dagga', lambda: dhol_dagga(70, 0.6))
            tl = C('tilli', lambda: dhol_tilli())
            for q in range(4):
                dry.add(t0 + q * b, dg, 0.28, pan=-0.15)
                dry.add(t0 + q * b + 0.5 * b, tl, 0.20, pan=0.25)
                if q == 3:
                    dry.add(t0 + q * b + 0.75 * b, tl, 0.14, pan=0.25)
            if bar % 2 == 1:
                for k in range(8):
                    dry.add(t0 + 3 * b + k * b / 8, tmh, 0.12 + 0.03 * k, pan=-0.4 + 0.1 * k)
        if bar >= 5:
            h = C('hat', lambda: hat(0.05, 8500))
            st = b / 2 if not drop else b / 4
            for k in range(8 if not drop else 16):
                dry.add(t0 + k * st, h, (0.07 if k % 2 else 0.11), pan=0.4)
        if bar in (10, 12, 14, 16):
            br = C(('braam', roots[ch]), lambda r=roots[ch]: braam(r - 12, 3.0))
            dry.add(t0, br, 0.38); send.add(t0, br, 0.3)

    rs = riser(8 * b, 200, 9000, 110, 880)
    dry.add(32 * b, rs, 0.32); send.add(32 * b, rs, 0.2)
    dry.add(40 * b, imp, 0.85); send.add(40 * b, imp, 0.5)
    dry.add(64 * b, impact(2.5, 60), 0.5)

    def phrase(tb, notes, g=0.20):
        for (st, nt, du, *gl) in notes:
            f = C(('fl', nt, du, tuple(gl)), lambda nt=nt, du=du, gl=gl: flute(note_hz(nt), du * b,
                                                                              glide_from=note_hz(gl[0]) if gl else None))
            dry.add(tb + st * b, f, g, pan=0.1); send.add(tb + st * b, f, g * 1.4)
    phrase(20 * b, [(0, 69, 1.5), (1.5, 67, 0.5), (2, 65, 1), (3, 67, 1), (4, 69, 3, 72)], 0.16)
    phrase(28 * b, [(0, 72, 1), (1, 70, 1), (2, 69, 1), (3, 67, 1), (4, 65, 2), (6, 64, 1), (7, 62, 1, 64)], 0.16)
    phrase(48 * b, [(0, 74, 1.5), (1.5, 72, 0.5), (2, 70, 1), (3, 72, 1), (4, 74, 3, 77)], 0.18)
    phrase(56 * b, [(0, 77, 1), (1, 76, 1), (2, 74, 1), (3, 72, 1), (4, 70, 2), (6, 69, 1), (7, 74, 1, 72)], 0.18)

    p = pad_chord(chords['Dm'], 8 * b + 1, 0.4, 1.0, 600, 1800)
    dry.add(76 * b, p, 0.2); send.add(76 * b, p, 0.3)
    for k in range(16):
        dry.add(76 * b + k * b / 2, tk, 0.12)
    rs2 = riser(7.6 * b, 300, 11000, 150, 1200)
    dry.add(76 * b, rs2, 0.38); send.add(76 * b, rs2, 0.2)

    dry.add(84 * b, imp, 1.0); send.add(84 * b, imp, 0.6)
    dry.add(84 * b, brD, 0.6); send.add(84 * b, brD, 0.4)
    fin = pad_chord([38, 50, 57, 62, 65, 69], 12 * b + 3, 0.05, 3.0, 2200, 500)
    dry.add(84 * b, fin, 0.24); send.add(84 * b, fin, 0.35)
    phrase(86 * b, [(0, 62, 1), (1, 65, 1), (2, 69, 4, 67)], 0.18)
    for q in (92, 94):
        dry.add(q * b, tm, 0.35)
    place_sfx(dry, send, spec)
    with_reverb(dry, send, outdir, 'r1', room=0.9, damp=0.35, wet=0.85)
    return dry, total


# =====================================================================================  R2
def music_r2(spec, outdir):
    b = 60 / 96
    total = 64 * b
    dry = Track(total + 4); send = Track(total + 4)
    chords = {'Em': [52, 55, 59, 64], 'C': [48, 52, 55, 60], 'G': [43, 50, 55, 59], 'D': [50, 54, 57, 62]}
    roots = {'Em': 40, 'C': 36, 'G': 43, 'D': 38}
    prog = ['Em', 'C', 'G', 'D']
    kk = C('k2', lambda: kick(0.45, 120, 48, 30, 0.22, 0.25, 1.3))
    sn = C('rim', lambda: snare(0.25, 320, 0.5, 0.07))
    sh = C('shk', lambda: shaker())
    for bar in range(16):
        t0 = bar * 4 * b
        ch = prog[bar % 4] if bar < 13 else 'Em'
        notes = chords[ch] + [chords[ch][1] + 12, chords[ch][2] + 12, chords[ch][3] + 12, chords[ch][2] + 12]
        for k in range(8):
            nt = notes[k % len(notes)] + 12
            pl = C(('pl', nt), lambda nt=nt: pluck(note_hz(nt), 1.4, 0.75, 0.997))
            dry.add(t0 + k * b / 2, pl, 0.16 if k % 2 == 0 else 0.11, pan=-0.3 + 0.6 * (k % 2))
            send.add(t0 + k * b / 2, pl, 0.10)
        p = C(('pad2', ch), lambda ch=ch: pad_chord(chords[ch], 4 * b + 0.5, 0.5, 0.7, 800, 700))
        dry.add(t0, p, 0.10); send.add(t0, p, 0.1)
        if 1 <= bar < 13:
            for q in (0, 2, 2.5):
                dry.add(t0 + q * b, kk, 0.6)
            for q in (1, 3):
                dry.add(t0 + q * b, sn, 0.22); send.add(t0 + q * b, sn, 0.15)
            for k in range(16):
                dry.add(t0 + k * b / 4, sh, 0.10 if k % 4 == 2 else 0.05, pan=0.35)
            r = roots[ch]
            for q, nt in ((0, r), (1.5, r), (2, r + 12), (3, r + 7)):
                bs = C(('bs', nt), lambda nt=nt: env_adsr(svf(mix(sine(int(0.55 * SR), note_hz(nt)),
                                                                    scale(saw(int(0.55 * SR), note_hz(nt)), 0.35)),
                                                                900, 0.7, 'lp'), 0.008, 0.2, 0.6, 0.2))
                dry.add(t0 + q * b, bs, 0.34)
            if bar % 4 == 3:
                tl = C('tilli2', lambda: dhol_tilli(0.15, 500))
                for k in range(4):
                    dry.add(t0 + 3 * b + k * b / 4, tl, 0.1 + 0.03 * k, pan=0.2)
    # the garage / end card starts at bar 13 (32.5 s): wide chord + soft hit
    endp = pad_chord([40, 52, 55, 59, 64, 71], 12 * b + 3, 0.3, 3, 1500, 600)
    dry.add(52 * b, endp, 0.16); send.add(52 * b, endp, 0.25)
    dry.add(52 * b, impact(2.5, 55), 0.25)
    place_sfx(dry, send, spec)
    with_reverb(dry, send, outdir, 'r2', room=0.75, damp=0.5, wet=0.6)
    return dry, total


# =====================================================================================  R3
def music_r3(spec, outdir):
    b = 60 / 150
    total = 64 * b
    dry = Track(total + 4); send = Track(total + 4)
    chords = {'Em': [52, 55, 59, 64], 'C': [48, 52, 55, 60], 'Am': [45, 52, 57, 60], 'B': [47, 51, 54, 59]}
    roots = {'Em': 28, 'C': 24, 'Am': 33, 'B': 35}
    prog = ['Em', 'C', 'Am', 'B']
    kk = C('k3', lambda: kick(0.5, 180, 48, 30, 0.26, 0.7, 1.9))
    cl = C('cl3', lambda: clap())
    sn = C('sn3', lambda: snare(0.35, 200, 1.0, 0.11))
    h = C('h3', lambda: hat(0.04, 9500))
    dg = C('dg3', lambda: dhol_dagga(74, 0.55))
    tl = C('tl3', lambda: dhol_tilli(0.16, 450))
    imp = C('imp3', lambda: impact(3.0, 50))

    def s808(nt, du):
        return C(('808', nt, round(du, 2)), lambda: sub808(du, note_hz(nt), None, du * 0.6, 2.2))

    def stab(ch):
        return C(('stab', ch), lambda: env_adsr(pad_chord([n + 12 for n in chords[ch]], 0.32, 0.005, 0.08, 4200, 1800),
                                                 0.003, 0.1, 0.7, 0.08))
    dry.add(0, imp, 0.9); send.add(0, imp, 0.4)
    for bar in range(16):
        t0 = bar * 4 * b
        ch = prog[bar % 4]
        r = roots[ch]
        beat0 = bar * 4
        if beat0 < 8:
            for q in (0, 1.5):
                dry.add(t0 + q * b, kk, 0.9)
            dry.add(t0, s808(r, 1.6), 0.75)
            dry.add(t0 + 2 * b, cl, 0.45); send.add(t0 + 2 * b, cl, 0.25)
            for k in range(8):
                dry.add(t0 + k * b / 2, h, 0.10, pan=0.3)
            for k in range(4):
                dry.add(t0 + 3 * b + k * b / 8 + b / 2, h, 0.07, pan=0.3)
            dry.add(t0, stab(ch), 0.22); send.add(t0, stab(ch), 0.2)
        elif beat0 < 24:
            for q in range(4):
                dry.add(t0 + q * b, kk, 0.75)
                dry.add(t0 + q * b, dg, 0.25, pan=-0.2)
                dry.add(t0 + q * b + b / 2, tl, 0.2, pan=0.25)
                dry.add(t0 + q * b + b / 2, h, 0.09, pan=0.35)
            for q in (1, 3):
                dry.add(t0 + q * b, cl, 0.38); send.add(t0 + q * b, cl, 0.2)
            dry.add(t0, s808(r, 1.0), 0.6)
            dry.add(t0 + 2.5 * b, s808(r, 0.6), 0.45)
            for q in (0.5, 1.5, 2.5, 3.5):
                dry.add(t0 + q * b, stab(ch), 0.12)
        elif beat0 < 28:
            for k in range(16):
                dry.add(t0 + k * b / 4, sn, 0.08 + 0.02 * k)
            dry.add(t0, s808(r, 1.2), 0.4)
        elif beat0 < 48:
            for q in range(4):
                dry.add(t0 + q * b, kk, 0.9)
                dry.add(t0 + q * b + b / 2, tl, 0.18, pan=0.25)
                dry.add(t0 + q * b + 0.75 * b, dg, 0.15, pan=-0.2)
            for q in (1, 3):
                dry.add(t0 + q * b, cl, 0.45); dry.add(t0 + q * b, sn, 0.25)
                send.add(t0 + q * b, cl, 0.25)
            for k in range(16):
                dry.add(t0 + k * b / 4, h, 0.10 if k % 2 == 0 else 0.06, pan=0.35)
            dry.add(t0, s808(r, 1.5), 0.8)
            for q in (0.5, 1.0, 1.75, 2.5, 3.0, 3.5):
                dry.add(t0 + q * b, stab(ch), 0.17); send.add(t0 + q * b, stab(ch), 0.08)
        elif beat0 < 52:
            for q in range(4):
                dry.add(t0 + q * b, dg, 0.3)
                dry.add(t0 + q * b + b / 2, tl, 0.22)
                dry.add(t0 + q * b + 0.75 * b, tl, 0.15)
        else:
            if beat0 == 52:
                dry.add(t0, imp, 1.0); send.add(t0, imp, 0.5)
                be = braam(28, 4.5)
                dry.add(t0, be, 0.5); send.add(t0, be, 0.35)
                dry.add(t0, s808(28, 3.0), 0.7)
                fin = pad_chord([40, 52, 59, 64, 67, 71], 12 * b + 2, 0.05, 2.5, 2600, 500)
                dry.add(t0, fin, 0.22); send.add(t0, fin, 0.3)
            if beat0 == 56:
                for q in (0, 1.5, 2):
                    dry.add(t0 + q * b, kk, 0.6)
                dry.add(t0 + 2 * b, cl, 0.3)
            if beat0 == 60:
                dry.add(t0, kk, 0.6); dry.add(t0, impact(2.0, 60), 0.4)
    dry.add(24 * b, riser(4 * b, 300, 10000, 200, 1600), 0.4)
    dry.add(48 * b, riser(4 * b, 300, 12000, 220, 1800), 0.42)
    dry.add(28 * b, imp, 0.85); send.add(28 * b, imp, 0.4)
    place_sfx(dry, send, spec)
    with_reverb(dry, send, outdir, 'r3', room=0.7, damp=0.4, wet=0.55)
    return dry, total


if __name__ == '__main__':
    name, outdir = sys.argv[1], sys.argv[2]
    spec = importlib.import_module(name).SPEC
    fn = {'r1': music_r1, 'r2': music_r2, 'r3': music_r3}[name]
    t = time.time()
    tr, total = fn(spec, outdir)
    n = int(total * SR)
    tr.n = n
    tr.L = tr.L[:n]; tr.R = tr.R[:n]
    fade = int(0.5 * SR)
    for i in range(fade):
        g = (fade - i) / fade
        tr.L[n - fade + i] *= g; tr.R[n - fade + i] *= g
    tr.save(os.path.join(outdir, f'{name}_music.wav'), norm=-1.0)
    print(name, 'music done', round(time.time() - t, 1), 's')
