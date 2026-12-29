#!/usr/bin/env python3
"""
Step 3 of the sound pipeline (tools/fetch_sounds.py -> Unity SoundDecode -> this). Pure Python (standard library, Pillow
for the pictures); reads the decoded WAVs in Staging/Sounds/wav.

    python3 tools/make_sounds.py analyse [key ...] [--from S --to S]
        draws Logs/sounds/<key>.png: the whole band (log frequency) over the engine band (0-300 Hz, linear, with the
        firing frequency of a six-cylinder marked at 600 / 1200 / 1800 rpm) and the level, one row a minute; and prints
        the estimated engine speed every second (strongest harmonic series between 20 and 120 Hz, times 20)
    python3 tools/make_sounds.py build
        cuts every clip in RECIPES into Assets/_Game/Resources/Audio/<name>.wav (loops are seamless: the loop length is
        a whole number of engine cycles found by autocorrelation and the tail is cross-faded into the head), and writes
        Assets/_Game/Resources/Audio/engine_bank.json (each engine loop's own rpm and load, for BusAudio)
"""
import array
import json
import math
import os
import sys
import wave

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WAV = os.path.join(ROOT, "Staging", "Sounds", "wav")
ANA = os.path.join(ROOT, "Staging", "Sounds", "ana")
PICS = os.path.join(ROOT, "Logs", "sounds")
OUT = os.path.join(ROOT, "Assets", "_Game", "Resources", "Audio")


# ---------------------------------------------------------------------------------------------------- io

def read_wav(key):
    with wave.open(os.path.join(WAV, key + ".wav"), "rb") as w:
        rate, n, ch, sw = w.getframerate(), w.getnframes(), w.getnchannels(), w.getsampwidth()
        raw = w.readframes(n)
    if sw != 2 or ch != 1:
        raise ValueError(f"{key}: expected 16-bit mono")
    a = array.array("h")
    a.frombytes(raw)
    if sys.byteorder == "big":
        a.byteswap()
    return [v / 32768.0 for v in a], rate


def write_wav(path, x, rate):
    a = array.array("h", (max(-32767, min(32767, int(round(v * 32767.0)))) for v in x))
    if sys.byteorder == "big":
        a.byteswap()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(a.tobytes())


def read_f32(path):
    a = array.array("f")
    with open(path, "rb") as f:
        a.frombytes(f.read())
    if sys.byteorder == "big":
        a.byteswap()
    return a


# ---------------------------------------------------------------------------------------------------- analysis

def engine_track(lo, meta):
    """Per low-band frame: the f0 in 20..120 Hz whose first five harmonics stand out most (rpm = f0 * 20 for a
    six-cylinder four-stroke, whose firing frequency is rpm / 20)."""
    bins, hz = meta["lo"]["bins"], meta["lo"]["hz_per_bin"]
    frames = meta["lo"]["frames"]
    out = []
    cands = [20.0 + 0.5 * i for i in range(201)]
    for f in range(frames):
        row = lo[f * bins:(f + 1) * bins]
        floor = sorted(row)[bins // 2]
        best, bf = -1e9, 0.0
        for f0 in cands:
            s = 0.0
            for k, wk in ((1, 1.0), (2, 0.9), (3, 0.8), (4, 0.6), (5, 0.5)):
                b = k * f0 / hz
                i = int(b)
                if i + 1 >= bins:
                    break
                t = b - i
                v = row[i] * (1 - t) + row[i + 1] * t
                s += wk * max(0.0, v - floor)
            if s > best:
                best, bf = s, f0
        out.append((bf, best))
    return out


def analyse(keys, t0=None, t1=None):
    from PIL import Image, ImageDraw
    os.makedirs(PICS, exist_ok=True)
    if not keys:
        keys = sorted(k[:-5] for k in os.listdir(ANA) if k.endswith(".json"))
    for key in keys:
        meta = json.load(open(os.path.join(ANA, key + ".json")))
        lo = read_f32(os.path.join(ANA, key + ".lo.f32"))
        hi = read_f32(os.path.join(ANA, key + ".hi.f32"))
        secs = meta["seconds"]
        a, b = (t0 or 0.0), min(secs, t1 or secs)
        pps = 12 if b - a > 40 else 40                         # pixels per second
        row_s = 60.0 if pps == 12 else 20.0
        rows = max(1, math.ceil((b - a) / row_s))
        W = int(row_s * pps) + 60
        HH, LH, RH, TH = 110, 150, 26, 14
        RHt = HH + LH + RH + TH + 8
        img = Image.new("RGB", (W, rows * RHt + 20), (18, 18, 22))
        d = ImageDraw.Draw(img)
        d.text((4, 2), f"{key}  {secs:.1f} s  rate {meta['rate']}", fill=(230, 230, 230))
        hib, hihz, hihop = meta["hi"]["bins"], meta["hi"]["hz_per_bin"], meta["hi"]["hop"]
        lob, lohz, lohop = meta["lo"]["bins"], meta["lo"]["hz_per_bin"], meta["lo"]["hop"]
        top_hi = sorted(hi)[int(len(hi) * 0.995)] if len(hi) else 0
        top_lo = sorted(lo)[int(len(lo) * 0.995)] if len(lo) else 0
        track = engine_track(lo, meta)
        rms = meta["rms"]

        def heat(v):
            v = max(0.0, min(1.0, v))
            return (int(255 * min(1, v * 1.6)), int(255 * max(0, min(1, v * 1.6 - 0.45))), int(255 * max(0, v * 2.2 - 1.3) + 40 * (1 - v)))

        for r in range(rows):
            y0 = 20 + r * RHt
            ra = a + r * row_s
            for px in range(int(row_s * pps)):
                t = ra + px / pps
                if t >= b:
                    break
                x = 50 + px
                fh = int(t / hihop)
                if 0 <= fh < meta["hi"]["frames"]:
                    for py in range(HH):
                        fr = 40.0 * (11000.0 / 40.0) ** (1 - py / (HH - 1))
                        bi = min(hib - 1, int(fr / hihz))
                        img.putpixel((x, y0 + py), heat((hi[fh * hib + bi] - top_hi + 70) / 70))
                fl = int(t / lohop)
                if 0 <= fl < meta["lo"]["frames"]:
                    for py in range(LH):
                        fr = 300.0 * (1 - py / (LH - 1))
                        bi = min(lob - 1, int(fr / lohz))
                        img.putpixel((x, y0 + HH + 2 + py), heat((lo[fl * lob + bi] - top_lo + 55) / 55))
                    f0 = track[fl][0]
                    yy = y0 + HH + 2 + int((1 - f0 / 300.0) * (LH - 1))
                    img.putpixel((x, yy), (80, 255, 120))
                ri = int(t / 0.1)
                if 0 <= ri < len(rms):
                    hgt = int(max(0, min(1, (rms[ri] + 60) / 60)) * RH)
                    d.line([(x, y0 + HH + LH + 4 + RH), (x, y0 + HH + LH + 4 + RH - hgt)], fill=(120, 170, 255))
            # rpm guides (firing frequency of a six-cylinder) and time labels
            for rpm in (600, 1200, 1800):
                yy = y0 + HH + 2 + int((1 - rpm / 20 / 300.0) * (LH - 1))
                d.line([(46, yy), (49, yy)], fill=(255, 255, 255))
                d.text((2, yy - 6), str(rpm), fill=(200, 200, 200))
            for hz_mark, lab in ((100, "100"), (1000, "1k"), (5000, "5k")):
                yy = y0 + int((1 - math.log(hz_mark / 40.0) / math.log(11000 / 40.0)) * (HH - 1))
                d.text((14, yy - 6), lab, fill=(200, 200, 200))
            for s in range(int(row_s) + 1):
                t = ra + s
                if t > b:
                    break
                x = 50 + int(s * pps)
                big = (int(round(t)) % 5 == 0)
                d.line([(x, y0 + RHt - TH - 8), (x, y0 + RHt - TH - (2 if big else 5))], fill=(220, 220, 220))
                if big:
                    d.text((x - 6, y0 + RHt - TH - 4), f"{t:.0f}", fill=(230, 230, 230))
        suffix = "" if t0 is None else f"_{int(a)}_{int(b)}"
        img.save(os.path.join(PICS, key + suffix + ".png"))
        # engine speed every second (median of the frames)
        line = []
        per = int(round(1.0 / lohop))
        for s in range(int(a), int(b)):
            seg = sorted(track[min(len(track) - 1, s * per + i)][0] for i in range(per) if s * per + i < len(track))
            if seg:
                line.append(f"{s}:{seg[len(seg) // 2] * 20:.0f}")
        print(key, " ".join(line))


def firing_track(key, fmin=25.0, fmax=110.0, avg_frames=5):
    """Firing frequency per low-band frame (six-cylinder: rpm = 20 x f): harmonic summation over the first six
    harmonics with a sub-harmonic check (the half-way points must be weaker, otherwise f/2 would be the true one), on a
    short running average of frames. Returns [(t, f, strength)]."""
    meta = json.load(open(os.path.join(ANA, key + ".json")))
    lo = read_f32(os.path.join(ANA, key + ".lo.f32"))
    bins, hz, hop, frames = meta["lo"]["bins"], meta["lo"]["hz_per_bin"], meta["lo"]["hop"], meta["lo"]["frames"]
    out = []
    cands = [fmin + 0.25 * i for i in range(int((fmax - fmin) / 0.25) + 1)]
    for f in range(frames):
        a, b = max(0, f - avg_frames // 2), min(frames, f + avg_frames // 2 + 1)
        row = [0.0] * bins
        for g in range(a, b):
            base = g * bins
            for i in range(bins):
                row[i] += lo[base + i]
        row = [v / (b - a) for v in row]
        srt = sorted(row)
        floor = srt[int(bins * 0.4)]
        lin = [max(0.0, v - floor) for v in row]

        def S(fr):
            x = fr / hz
            i = int(x)
            if i + 1 >= bins:
                return 0.0
            t = x - i
            return max(lin[i], lin[i + 1]) if t > 0.25 and t < 0.75 else (lin[i] if t <= 0.25 else lin[i + 1])

        best, bf = -1e9, 0.0
        for c in cands:
            s = 0.0
            for k in range(1, 7):
                if k * c > 480:
                    break
                s += S(k * c) * (1.0 if k <= 4 else 0.7)
                s -= 0.55 * S((k - 0.5) * c)
            if s > best:
                best, bf = s, c
        out.append((f * hop + meta["lo"]["window"] / 2, bf, best))
    return out


def steady(key, min_len=2.0, tol=0.03):
    """Stretches at least min_len seconds long where the engine speed stays within +-tol of its median."""
    tr = firing_track(key)
    hop = tr[1][0] - tr[0][0]
    res = []
    i = 0
    n = len(tr)
    while i < n:
        j = i
        vals = []
        while j < n:
            vals.append(tr[j][1])
            med = sorted(vals)[len(vals) // 2]
            if max(vals) > med * (1 + tol) or min(vals) < med * (1 - tol):
                vals.pop()
                break
            j += 1
        if (j - i) * hop >= min_len:
            med = sorted(vals)[len(vals) // 2]
            strength = sum(tr[k][2] for k in range(i, j)) / (j - i)
            res.append((tr[i][0], tr[j - 1][0], med * 20, strength))
            i = j
        else:
            i += 1
    for a, b, rpm, s in res:
        print(f"   {a:6.1f}-{b:6.1f} s  {b - a:4.1f} s  {rpm:5.0f} rpm  strength {s:.0f}")
    return res


def follow(key, t0, t1, f_start, window=3.5):
    """Follows one harmonic line from (t0, f_start) frame by frame (the local maximum within +-window Hz of where it
    was) and prints its frequency every half second: shows how a known line (the idle firing frequency) moves."""
    meta = json.load(open(os.path.join(ANA, key + ".json")))
    lo = read_f32(os.path.join(ANA, key + ".lo.f32"))
    bins, hz, hop = meta["lo"]["bins"], meta["lo"]["hz_per_bin"], meta["lo"]["hop"]
    f = f_start
    out = []
    for fr in range(int(t0 / hop), min(meta["lo"]["frames"], int(t1 / hop))):
        row = lo[fr * bins:(fr + 1) * bins]
        a, b = max(1, int((f - window) / hz)), min(bins - 2, int((f + window) / hz) + 1)
        k = max(range(a, b + 1), key=lambda i: row[i])
        y0, y1, y2 = row[k - 1], row[k], row[k + 1]
        den = y0 - 2 * y1 + y2
        f = (k + (0.5 * (y0 - y2) / den if den != 0 else 0.0)) * hz
        out.append((fr * hop, f))
    step = int(round(0.5 / hop))
    print(f"{key} line from {f_start} Hz: " + " ".join(f"{t:.1f}:{v:.1f}" for t, v in out[::step]))


def peaks(key, t0, t1):
    """Averages the engine band over [t0, t1], lists its spectral peaks and the comb spacing that explains them best
    (the lowest engine order present; for a six-cylinder the firing order is rpm / 20 Hz)."""
    meta = json.load(open(os.path.join(ANA, key + ".json")))
    lo = read_f32(os.path.join(ANA, key + ".lo.f32"))
    bins, hz, hop = meta["lo"]["bins"], meta["lo"]["hz_per_bin"], meta["lo"]["hop"]
    f0, f1 = int(t0 / hop), max(int(t0 / hop) + 1, int(t1 / hop))
    avg = [0.0] * bins
    for f in range(f0, min(f1, meta["lo"]["frames"])):
        for b in range(bins):
            avg[b] += lo[f * bins + b]
    cnt = max(1, min(f1, meta["lo"]["frames"]) - f0)
    avg = [v / cnt for v in avg]
    med = sorted(avg)[bins // 2]
    pk = []
    for b in range(2, bins - 2):
        if avg[b] > avg[b - 1] and avg[b] >= avg[b + 1] and avg[b] > avg[b - 2] and avg[b] >= avg[b + 2] and avg[b] > med + 6:
            # parabolic interpolation of the peak position
            a, c, d = avg[b - 1], avg[b], avg[b + 1]
            off = 0.5 * (a - d) / (a - 2 * c + d) if (a - 2 * c + d) != 0 else 0.0
            pk.append(((b + off) * hz, c - med))
    pk.sort(key=lambda p: -p[1])
    top = sorted(pk[:14])
    print(f"{key} {t0:.1f}-{t1:.1f} s peaks: " + ", ".join(f"{f:.1f}({s:.0f})" for f, s in top))
    best = None
    for i in range(400):
        sp = 6.0 + i * 0.25
        score = 0.0
        for f, s in top:
            k = round(f / sp)
            if k < 1:
                continue
            err = abs(f - k * sp)
            score += s * max(0.0, 1 - err / (0.18 * sp + 0.8))
        score -= 0.02 * (60 - sp) if sp < 60 else 0       # mild preference for the largest spacing that explains them
        if best is None or score > best[1] + 1e-6:
            best = (sp, score)
    sp = best[0]
    print(f"   comb spacing {sp:.2f} Hz -> rpm if it is the firing order of a six-cylinder: {sp * 20:.0f}, if the half order: {sp * 120:.0f}")


# ---------------------------------------------------------------------------------------------------- main

def main():
    args = sys.argv[1:]
    if not args:
        print(__doc__)
        return
    cmd, rest = args[0], args[1:]
    t0 = t1 = None
    if "--from" in rest:
        i = rest.index("--from"); t0 = float(rest[i + 1]); del rest[i:i + 2]
    if "--to" in rest:
        i = rest.index("--to"); t1 = float(rest[i + 1]); del rest[i:i + 2]
    if cmd == "analyse":
        analyse(rest, t0, t1)
    elif cmd == "build":
        build(rest)
    elif cmd == "peaks":
        peaks(rest[0], t0 or 0.0, t1 or 1.0)
    elif cmd == "follow":
        follow(rest[0], t0 or 0.0, t1 or 10.0, float(rest[1]))
    elif cmd == "steady":
        for k in rest:
            print(k)
            steady(k)
    else:
        print(__doc__)


# ---------------------------------------------------------------------------------------------------- dsp

def biquad(x, rate, kind, f, q=0.707, gain_db=0.0):
    """RBJ cookbook biquad: lowpass, highpass, notch, peak. Runs twice over a short pre-roll so it starts settled."""
    w0 = 2 * math.pi * f / rate
    cw, sw = math.cos(w0), math.sin(w0)
    alpha = sw / (2 * q)
    A = 10 ** (gain_db / 40)
    if kind == "lowpass":
        b0, b1, b2 = (1 - cw) / 2, 1 - cw, (1 - cw) / 2; a0, a1, a2 = 1 + alpha, -2 * cw, 1 - alpha
    elif kind == "highpass":
        b0, b1, b2 = (1 + cw) / 2, -(1 + cw), (1 + cw) / 2; a0, a1, a2 = 1 + alpha, -2 * cw, 1 - alpha
    elif kind == "notch":
        b0, b1, b2 = 1, -2 * cw, 1; a0, a1, a2 = 1 + alpha, -2 * cw, 1 - alpha
    elif kind == "peak":
        b0, b1, b2 = 1 + alpha * A, -2 * cw, 1 - alpha * A; a0, a1, a2 = 1 + alpha / A, -2 * cw, 1 - alpha / A
    else:
        raise ValueError(kind)
    b0, b1, b2, a1, a2 = b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0
    y = [0.0] * len(x)
    x1 = x2 = y1 = y2 = 0.0
    pre = min(len(x), int(rate * 0.2))
    for i in range(pre):                                  # settle on the first 0.2 s, then run for real
        v = x[pre - 1 - i]
        o = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, v, y1, o
    for i, v in enumerate(x):
        o = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, v, y1, o
        y[i] = o
    return y


def rms(x):
    return math.sqrt(sum(v * v for v in x) / max(1, len(x)))


def normalise(x, rms_db=None, peak_db=-1.0):
    """Scales to rms_db (dBFS) if given, never above peak_db; returns the scaled copy."""
    peak = max(1e-9, max(abs(v) for v in x))
    g = 10 ** (peak_db / 20) / peak
    if rms_db is not None:
        g = min(g, 10 ** (rms_db / 20) / max(1e-9, rms(x)))
    return [v * g for v in x]


def fades(x, rate, fin, fout):
    n = len(x)
    a, b = int(fin * rate), int(fout * rate)
    y = list(x)
    for i in range(min(a, n)):
        y[i] *= 0.5 - 0.5 * math.cos(math.pi * i / a)
    for i in range(min(b, n)):
        y[n - 1 - i] *= 0.5 - 0.5 * math.cos(math.pi * i / b)
    return y


def xcorr(x, a, b, w, step=1):
    """Normalised correlation of x[a:a+w] with x[b:b+w]."""
    sab = saa = sbb = 0.0
    for i in range(0, w, step):
        p, q = x[a + i], x[b + i]
        sab += p * q; saa += p * p; sbb += q * q
    return sab / math.sqrt(saa * sbb + 1e-12)


def make_loop(x, rate, start, length, fade, period=None):
    """A seamless loop from x[start:]: the loop length is moved (within one engine cycle, or 40 ms) to where the
    waveform after the loop best matches the start, then the first `fade` seconds are cross-faded with what follows the
    loop end (equal gain: the two are correlated at that point)."""
    n0 = int(length * rate)
    span = int((period or 0.04) * rate)
    w = int(0.08 * rate)
    s = int(start * rate)
    # coarse search on every 8th sample, then refine around the best
    best, bl = -2.0, n0
    for L in range(n0 - span, n0 + span + 1, 8):
        if s + L + w + int(fade * rate) >= len(x) or L < rate * 0.3:
            continue
        c = xcorr(x, s, s + L, w, 4)
        if c > best:
            best, bl = c, L
    for L in range(bl - 8, bl + 9):
        if s + L + w + int(fade * rate) >= len(x):
            continue
        c = xcorr(x, s, s + L, w, 1)
        if c > best:
            best, bl = c, L
    F = int(fade * rate)
    seg = x[s:s + bl]
    tail = x[s + bl:s + bl + F]
    out = list(seg)
    power = best < 0.5                                     # noise-like (rattle): equal power, or the middle dips 3 dB
    for i in range(F):
        u = i / F
        if power:
            fi, fo = math.sin(0.5 * math.pi * u), math.cos(0.5 * math.pi * u)
        else:
            fi = 0.5 - 0.5 * math.cos(math.pi * u); fo = 1 - fi
        out[i] = seg[i] * fi + tail[i] * fo
    return out, best, bl / rate


def refine_rpm(key, t0, t1, approx):
    """The six-cylinder firing frequency near approx/20 that best explains orders 3, 6, 9 and 12 over [t0, t1]."""
    meta = json.load(open(os.path.join(ANA, key + ".json")))
    lo = read_f32(os.path.join(ANA, key + ".lo.f32"))
    bins, hz, hop = meta["lo"]["bins"], meta["lo"]["hz_per_bin"], meta["lo"]["hop"]
    f0, f1 = int(t0 / hop), max(int(t0 / hop) + 1, int(t1 / hop))
    avg = [0.0] * bins
    for f in range(f0, f1):
        for b in range(bins):
            avg[b] += lo[f * bins + b]
    avg = [v / (f1 - f0) for v in avg]
    floor = sorted(avg)[int(bins * 0.4)]
    lin = [max(0.0, v - floor) for v in avg]

    def S(fr):
        x = fr / hz
        i = int(x)
        return 0.0 if i + 1 >= bins else max(lin[i], lin[i + 1])

    best, bf = -1.0, approx / 20
    c = approx / 20 * 0.92
    while c <= approx / 20 * 1.08:
        s = sum(S(k * c) for k in range(1, 5))
        if s > best:
            best, bf = s, c
        c += 0.05
    return bf * 20


# ---------------------------------------------------------------------------------------------------- recipes
#   loop:     a seamless loop (engine / ambience). 'rpm' (approximate, refined from the spectrum) marks an engine layer
#             for engine_bank.json; 'period' = None: search the loop point within 40 ms
#   shot:     a one-shot cut with fades
#   filters:  list of (kind, freq[, q[, gain]]) applied before cutting
# Engine layers all come from ONE recording (the Mercedes-Benz Citaro G of Kanagawa Chuo Kotsu, public domain) so they
# blend as one engine: idle 560 rpm, cruise ~906, cruise ~1130, pulling ~1415 (rpm measured from the firing order).

MERC = "citaro_g_kanachu"
MERC_FILTERS = [("highpass", 24), ("notch", 603, 6), ("notch", 624, 6), ("notch", 689, 6)]

RECIPES = [
    # ---- the player's bus: modern Mercedes six-cylinder diesel
    {"out": "eng_merc_idle", "src": MERC, "type": "loop", "t": 88.6, "len": 4.0, "fade": 0.4, "rpm": 560, "filters": MERC_FILTERS, "rms": -20},
    {"out": "eng_merc_low", "src": MERC, "type": "loop", "t": 45.0, "len": 4.0, "fade": 0.4, "rpm": 906, "filters": MERC_FILTERS, "rms": -20},
    {"out": "eng_merc_mid", "src": MERC, "type": "loop", "t": 113.8, "len": 2.0, "fade": 0.25, "rpm": 1130, "filters": MERC_FILTERS, "rms": -20},
    {"out": "eng_merc_high", "src": MERC, "type": "loop", "t": 10.6, "len": 2.0, "fade": 0.25, "rpm": 1415, "filters": MERC_FILTERS, "rms": -19},
    {"out": "eng_merc_start", "src": "bus_start_inside", "type": "shot", "t": 0.1, "len": 4.6, "fin": 0.02, "fout": 1.2, "filters": [("highpass", 25)], "peak": -2},
    {"out": "eng_merc_stop", "src": "bus_stop_inside", "type": "shot", "t": 0.0, "len": 2.55, "fin": 0.05, "fout": 0.6, "filters": [("highpass", 25)], "peak": -3},
    # ---- air system, doors, horn, bell
    {"out": "air_release", "src": "airbrake_loud", "type": "shot", "t": 0.0, "len": 3.2, "fin": 0.005, "fout": 1.2, "filters": [("highpass", 180)], "peak": -2},
    {"out": "air_apply", "src": "airbrake_mixer", "type": "shot", "t": 1.65, "len": 1.1, "fin": 0.01, "fout": 0.45, "filters": [("highpass", 400)], "peak": -4},
    {"out": "air_purge", "src": "coach_ext_pullup", "type": "shot", "t": 4.55, "len": 1.4, "fin": 0.01, "fout": 0.6, "filters": [("highpass", 300)], "peak": -4},
    {"out": "spring_on", "src": "airbrake_loud", "type": "shot", "t": 0.0, "len": 1.4, "fin": 0.003, "fout": 0.7, "filters": [("highpass", 250)], "peak": -4},
    {"out": "spring_off", "src": "airbrake_mixer", "type": "shot", "t": 1.75, "len": 0.8, "fin": 0.01, "fout": 0.4, "filters": [("highpass", 500)], "peak": -6},
    {"out": "door_open", "src": "door_close_am7", "type": "shot", "t": 1.75, "len": 1.25, "fin": 0.02, "fout": 0.35, "filters": [("highpass", 120)], "peak": -3},
    {"out": "door_close", "src": "door_close_am7", "type": "shot", "t": 4.7, "len": 1.7, "fin": 0.02, "fout": 0.4, "filters": [("highpass", 90)], "peak": -2},
    # the horn: a real Indian bus leaving its terminal (Kozhikode, Kerala); the steady middle of the blast loops while held
    {"out": "horn_loop", "src": "horn_bus_india", "type": "loop", "t": 1.3, "len": 1.4, "fade": 0.08, "period": 0.01, "filters": [("highpass", 150)], "rms": -14},
    {"out": "bell", "src": "bell_routemaster", "type": "shot", "t": 0.25, "len": 2.2, "fin": 0.005, "fout": 0.5, "filters": [("highpass", 200)], "peak": -3},
    {"out": "tick", "src": "indicator_truck", "type": "shot", "t": 2.118, "len": 0.13, "fin": 0.002, "fout": 0.07, "filters": [("highpass", 700), ("highpass", 700)], "peak": -3},
    {"out": "tock", "src": "indicator_truck", "type": "shot", "t": 2.402, "len": 0.13, "fin": 0.002, "fout": 0.07, "filters": [("highpass", 700), ("highpass", 700)], "peak": -5},
    {"out": "tyre_loop", "src": "coach_de_highway", "type": "loop", "t": 82.0, "len": 5.0, "fade": 0.6, "filters": [("highpass", 350), ("highpass", 350)], "rms": -22},
    {"out": "cabin_rattle", "src": "india_bus_int", "type": "loop", "t": 25.0, "len": 6.0, "fade": 0.6, "filters": [("highpass", 450), ("highpass", 450)], "rms": -24},
    # ---- traffic engines (3D, pitched by speed)
    {"out": "traffic_auto", "src": "auto_kriaa", "type": "loop", "t": 86.5, "len": 2.2, "fade": 0.2, "filters": [("highpass", 40)], "rms": -18},
    {"out": "traffic_bike", "src": "moto_idle", "type": "loop", "t": 20.0, "len": 2.0, "fade": 0.2, "filters": [("highpass", 40)], "rms": -18},
    {"out": "traffic_truck", "src": "truck_semi_idle", "type": "loop", "t": 14.0, "len": 2.5, "fade": 0.25, "filters": [("highpass", 25)], "rms": -18},
    {"out": "traffic_car", "src": "car_toyota_idle", "type": "loop", "t": 1.0, "len": 2.2, "fade": 0.25, "filters": [("highpass", 30)], "rms": -18},
    {"out": "traffic_tractor", "src": "tractor_idle", "type": "loop", "t": 9.6, "len": 2.6, "fade": 0.25, "filters": [("highpass", 25)], "rms": -18},
    {"out": "traffic_bus", "src": "coach_ext_pullup", "type": "loop", "t": 14.0, "len": 2.6, "fade": 0.3, "filters": [("highpass", 25)], "rms": -18},
    {"out": "horn_truck", "src": "horn_trucks", "type": "shot", "t": 1.05, "len": 1.1, "fin": 0.01, "fout": 0.15, "filters": [("highpass", 150)], "peak": -2},
    {"out": "horn_car", "src": "horn_civic", "type": "shot", "t": "onset", "len": 0.7, "fin": 0.004, "fout": 0.08, "filters": [("highpass", 200)], "peak": -2},
    {"out": "horn_auto", "src": "horn_beepbeep", "type": "shot", "t": "onset", "len": 0.9, "fin": 0.004, "fout": 0.08, "filters": [("highpass", 250)], "peak": -2},
]


def onset(x, rate, above_db=24.0):
    """Time of the first 5 ms block louder than the quiet start by above_db (minus 20 ms)."""
    blk = int(0.005 * rate)
    lv = [max(abs(v) for v in x[i:i + blk]) for i in range(0, len(x) - blk, blk)]
    floor = max(1e-5, sorted(lv)[len(lv) // 10])
    for i, v in enumerate(lv):
        if v > floor * 10 ** (above_db / 20):
            return max(0.0, i * 0.005 - 0.02)
    return 0.0


def build(only):
    os.makedirs(OUT, exist_ok=True)
    cache = {}
    bank = []
    for r in RECIPES:
        if only and r["out"] not in only:
            continue
        src = r["src"]
        if not os.path.exists(os.path.join(WAV, src + ".wav")):
            print(f"{r['out']:18s} skipped: {src} not decoded yet (run SoundDecode)")
            continue
        if src not in cache:
            cache[src] = read_wav(src)
        x, rate = cache[src]
        if r["t"] == "onset":
            r = dict(r, t=onset(x, rate))
        # work on the needed stretch (plus room for the loop search and the filter pre-roll) only
        lead = 0.3
        a = max(0, int((r["t"] - lead) * rate))
        b = min(len(x), int((r["t"] + r["len"] + 1.5) * rate))
        seg = x[a:b]
        for flt in r.get("filters", []):
            seg = biquad(seg, rate, flt[0], flt[1], *(flt[2:] if len(flt) > 2 else ()))
        t_local = r["t"] - a / rate
        if r["type"] == "loop":
            period = r.get("period")
            if "rpm" in r and period is None:
                period = 120.0 / r["rpm"]                  # one four-stroke cycle
            out, corr, length = make_loop(seg, rate, t_local, r["len"], r["fade"], period)
            out = normalise(out, r.get("rms", -18), -1.0)
            info = f"loop {length:.3f} s, match {corr:.3f}"
        else:
            s0 = int(t_local * rate)
            out = seg[s0:s0 + int(r["len"] * rate)]
            out = fades(out, rate, r.get("fin", 0.01), r.get("fout", 0.1))
            out = normalise(out, None, r.get("peak", -1.0))
            info = f"shot {len(out) / rate:.2f} s"
        write_wav(os.path.join(OUT, r["out"] + ".wav"), out, rate)
        if "rpm" in r:
            rpm = refine_rpm(src, r["t"], r["t"] + r["len"], r["rpm"])
            bank.append({"clip": r["out"], "rpm": round(rpm, 1)})
            info += f", {rpm:.0f} rpm"
        print(f"{r['out']:18s} <- {src:20s} {info}")
    if bank:
        bank.sort(key=lambda e: e["rpm"])
        with open(os.path.join(OUT, "engine_bank.json"), "w") as f:
            json.dump({"engine": "Mercedes-Benz six-cylinder (Citaro G)", "idle_rpm": bank[0]["rpm"], "layers": bank}, f, indent=1)
        print("engine_bank.json:", ", ".join(f"{e['clip']} {e['rpm']}" for e in bank))


if __name__ == "__main__":
    main()
