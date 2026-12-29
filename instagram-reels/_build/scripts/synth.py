"""Small pure-Python synthesis toolkit (no numpy available) for original, copyright-safe trailer music.

Everything is float arrays at 48 kHz. Instruments return mono arrays; Track mixes them with pan/gain.
"""
import math, random, array, wave, subprocess

SR = 48000
TAU = 2.0 * math.pi
_exp, _sin, _tanh, _tan, _pi = math.exp, math.sin, math.tanh, math.tan, math.pi
rnd = random.Random(7)


def zeros(n):
    return array.array('f', bytes(4 * n))


def note_hz(n):
    return 440.0 * 2.0 ** ((n - 69) / 12.0)


class Track:
    def __init__(self, dur):
        self.n = int(dur * SR) + SR
        self.L = zeros(self.n)
        self.R = zeros(self.n)

    def add(self, t, sig, gain=1.0, pan=0.0):
        i0 = int(round(t * SR))
        a = (pan + 1.0) * _pi / 4.0
        gl, gr = gain * math.cos(a) * 1.4142, gain * math.sin(a) * 1.4142
        L, R = self.L, self.R
        k0 = max(0, -i0)
        k1 = min(len(sig), self.n - i0)
        for k in range(k0, k1):
            s = sig[k]
            L[i0 + k] += s * gl
            R[i0 + k] += s * gr

    def mix_in(self, other, gain=1.0):
        L, R, oL, oR = self.L, self.R, other.L, other.R
        for i in range(min(self.n, other.n)):
            L[i] += oL[i] * gain
            R[i] += oR[i] * gain

    def peak(self):
        return max(max(self.L), -min(self.L), max(self.R), -min(self.R))

    def save(self, path, norm=None):
        L, R = self.L, self.R
        sc = 1.0
        if norm is not None:
            p = self.peak() or 1.0
            sc = 10 ** (norm / 20.0) / p
        out = array.array('h', bytes(4 * self.n))
        for i in range(self.n):
            l = L[i] * sc; r = R[i] * sc
            l = 32767 if l > 1 else (-32767 if l < -1 else int(l * 32767))
            r = 32767 if r > 1 else (-32767 if r < -1 else int(r * 32767))
            out[2 * i] = l; out[2 * i + 1] = r
        with wave.open(path, 'wb') as w:
            w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
            w.writeframes(out.tobytes())

    @staticmethod
    def load(path):
        with wave.open(path, 'rb') as w:
            n = w.getnframes(); data = array.array('h', w.readframes(n))
        t = Track(0)
        t.n = n
        t.L = zeros(n); t.R = zeros(n)
        L, R = t.L, t.R
        for i in range(n):
            L[i] = data[2 * i] / 32768.0; R[i] = data[2 * i + 1] / 32768.0
        return t


# ---------------------------------------------------------------- filters
def svf(sig, fc, q=0.707, mode='lp', fc_end=None, curve=1.0):
    """Cytomic TPT state-variable filter; optional cutoff sweep fc -> fc_end (exponential)."""
    n = len(sig)
    out = zeros(n)
    k = 1.0 / q
    ic1 = ic2 = 0.0
    step = 32
    for b in range(0, n, step):
        if fc_end is None:
            f = fc
        else:
            x = (b / max(1, n - 1)) ** curve
            f = fc * (fc_end / fc) ** x
        f = min(f, SR * 0.45)
        g = _tan(_pi * f / SR)
        a1 = 1.0 / (1.0 + g * (g + k)); a2 = g * a1; a3 = g * a2
        for i in range(b, min(n, b + step)):
            v0 = sig[i]
            v3 = v0 - ic2
            v1 = a1 * ic1 + a2 * v3
            v2 = ic2 + a2 * ic1 + a3 * v3
            ic1 = 2.0 * v1 - ic1
            ic2 = 2.0 * v2 - ic2
            if mode == 'lp':
                out[i] = v2
            elif mode == 'bp':
                out[i] = v1
            else:
                out[i] = v0 - k * v1 - v2
    return out


# ---------------------------------------------------------------- oscillators
def _blep(t, dt):
    if t < dt:
        t /= dt
        return t + t - t * t - 1.0
    if t > 1.0 - dt:
        t = (t - 1.0) / dt
        return t * t + t + t + 1.0
    return 0.0


def saw(n, freq, detune_cents=0.0, phase=None):
    out = zeros(n)
    f0 = freq * 2 ** (detune_cents / 1200.0)
    ph = rnd.random() if phase is None else phase
    dt = f0 / SR
    for i in range(n):
        ph += dt
        if ph >= 1.0:
            ph -= 1.0
        out[i] = 2.0 * ph - 1.0 - _blep(ph, dt)
    return out


def sine(n, freq, phase=0.0):
    out = zeros(n)
    ph = phase
    d = TAU * freq / SR
    for i in range(n):
        ph += d
        out[i] = _sin(ph)
    return out


def noise(n):
    r = rnd.random
    out = zeros(n)
    for i in range(n):
        out[i] = r() * 2.0 - 1.0
    return out


def env_adsr(sig, a, d, s, r, hold=None):
    n = len(sig)
    na, nd, nr = int(a * SR), int(d * SR), int(r * SR)
    nh = int((hold if hold is not None else n / SR - r) * SR)
    for i in range(n):
        if i < na:
            e = i / max(1, na)
        elif i < na + nd:
            e = 1.0 - (1.0 - s) * (i - na) / max(1, nd)
        elif i < nh:
            e = s
        else:
            e = s * max(0.0, 1.0 - (i - nh) / max(1, nr))
        sig[i] *= e
    return sig


def scale(sig, g):
    for i in range(len(sig)):
        sig[i] *= g
    return sig


def mix(*sigs):
    n = max(len(s) for s in sigs)
    out = zeros(n)
    for s in sigs:
        for i in range(len(s)):
            out[i] += s[i]
    return out


def drive(sig, amt):
    for i in range(len(sig)):
        sig[i] = _tanh(sig[i] * amt)
    return sig


# ---------------------------------------------------------------- instruments
def kick(dur=0.55, f0=170.0, f1=46.0, sweep=28.0, decay=0.30, click=0.6, punch=1.6):
    n = int(dur * SR)
    out = zeros(n)
    ph = 0.0
    r = rnd.random
    for i in range(n):
        t = i / SR
        f = f1 + (f0 - f1) * _exp(-t * sweep)
        ph += TAU * f / SR
        s = _sin(ph) * _exp(-t / decay)
        if i < 360:
            s += click * (r() * 2 - 1) * (1 - i / 360.0)
        out[i] = _tanh(s * punch)
    return out


def sub808(dur, freq, glide_from=None, decay=0.9, drive_amt=1.8):
    n = int(dur * SR)
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        f = freq
        if glide_from:
            f = freq * (glide_from / freq) ** _exp(-t * 18)
        f = f * (1 + 1.6 * _exp(-t * 40))
        ph += TAU * f / SR
        a = min(1.0, t * 400) * _exp(-t / decay)
        out[i] = _tanh(_sin(ph) * drive_amt) * a
    return out


def snare(dur=0.35, tone=185.0, snap=0.9, decay=0.13):
    n = int(dur * SR)
    nz = svf(noise(n), 4200, 0.6, 'bp')
    nz2 = svf(noise(n), 7000, 0.5, 'hp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        ph += TAU * tone * (1 + 0.5 * _exp(-t * 60)) / SR
        out[i] = (_sin(ph) * 0.55 * _exp(-t / 0.06) + (nz[i] * 1.6 + nz2[i] * 0.6) * snap * _exp(-t / decay))
    return drive(out, 1.4)


def clap(dur=0.4):
    n = int(dur * SR)
    nz = svf(noise(n), 1500, 1.2, 'bp')
    out = zeros(n)
    bursts = [0.0, 0.011, 0.022, 0.034]
    for i in range(n):
        t = i / SR
        e = 0.0
        for b in bursts[:-1]:
            if b <= t < b + 0.010:
                e = max(e, 1 - (t - b) / 0.010)
        lb = bursts[-1]
        if t >= lb:
            e = max(e, _exp(-(t - lb) / 0.11))
        out[i] = nz[i] * e * 3.0
    return out


def hat(dur=0.06, bright=9000.0):
    n = int((dur + 0.02) * SR)
    nz = svf(noise(n), bright, 0.8, 'hp')
    for i in range(n):
        nz[i] *= _exp(-(i / SR) / (dur * 0.35)) * 1.3
    return nz


def shaker(dur=0.09):
    n = int(dur * SR)
    nz = svf(noise(n), 6500, 1.0, 'bp')
    for i in range(n):
        t = i / SR
        nz[i] *= min(1.0, t / 0.012) * _exp(-t / 0.03) * 1.6
    return nz


def tom(freq=90.0, dur=0.9, decay=0.35, skin=0.5):
    n = int(dur * SR)
    nz = svf(noise(n), freq * 6, 0.9, 'bp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        f = freq * (1 + 0.45 * _exp(-t * 22))
        ph += TAU * f / SR
        out[i] = (_sin(ph) + 0.25 * _sin(2.01 * ph)) * _exp(-t / decay) + nz[i] * skin * _exp(-t / 0.05)
    return drive(out, 1.3)


def dhol_dagga(freq=72.0, dur=0.7, bend=1.35):
    n = int(dur * SR)
    nz = svf(noise(n), 300, 0.8, 'lp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        f = freq * (1 + (bend - 1) * (1 - _exp(-t * 9)))
        ph += TAU * f / SR
        out[i] = _sin(ph) * _exp(-t / 0.28) * min(1.0, t * 600) + nz[i] * 1.5 * _exp(-t / 0.03)
    return drive(out, 1.5)


def dhol_tilli(dur=0.18, tone=420.0):
    n = int(dur * SR)
    nz = svf(noise(n), 2600, 1.4, 'bp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        ph += TAU * tone / SR
        out[i] = nz[i] * 2.2 * _exp(-t / 0.022) + _sin(ph) * 0.45 * _exp(-t / 0.05)
    return out


def pluck(freq, dur=1.2, bright=0.5, decay=0.996):
    """Karplus-Strong pluck (santoor-ish when bright)."""
    n = int(dur * SR)
    p = max(2, int(SR / freq))
    buf = [rnd.random() * 2 - 1 for _ in range(p)]
    for _ in range(int((1 - bright) * 4)):
        buf = [(buf[i] + buf[i - 1]) * 0.5 for i in range(p)]
    out = zeros(n)
    idx = 0
    prev = 0.0
    for i in range(n):
        v = buf[idx]
        buf[idx] = decay * 0.5 * (v + prev)
        prev = v
        out[i] = v
        idx += 1
        if idx >= p:
            idx = 0
    return out


def supersaw(n, freq, voices=5, spread=18.0, fc=1800.0, fc_end=None, q=0.8):
    acc = zeros(n)
    for v in range(voices):
        det = (v - (voices - 1) / 2) / max(1, (voices - 1) / 2) * spread
        s = saw(n, freq, det)
        for i in range(n):
            acc[i] += s[i]
    g = 1.0 / voices ** 0.5
    for i in range(n):
        acc[i] *= g
    return svf(acc, fc, q, 'lp', fc_end)


def pad_chord(notes, dur, att=1.2, rel=1.5, fc=1400.0, fc_end=None, voices=4, spread=14.0):
    n = int(dur * SR)
    out = zeros(n)
    for nt in notes:
        s = supersaw(n, note_hz(nt), voices, spread, fc, fc_end, 0.7)
        for i in range(n):
            out[i] += s[i]
    env_adsr(out, att, 0.2, 0.9, rel)
    return scale(out, 1.0 / max(1, len(notes)) ** 0.6)


def braam(root, dur=3.2, fc0=180.0, fc_peak=2600.0):
    """Big low brass hit: detuned saws through a swelling filter, saturated, plus sub."""
    n = int(dur * SR)
    acc = zeros(n)
    for nt in (root, root + 12, root + 19, root + 24):
        for det in (-11, 0, 13):
            s = saw(n, note_hz(nt), det)
            w = 1.0 if nt < root + 20 else 0.6
            for i in range(n):
                acc[i] += s[i] * w
    out = zeros(n)
    k = 1.0 / 0.9
    ic1 = ic2 = 0.0
    for b in range(0, n, 32):
        t = b / SR
        f = fc0 + (fc_peak - fc0) * (min(1.0, t / 0.12) * _exp(-max(0.0, t - 0.12) / 0.9))
        g = _tan(_pi * f / SR)
        a1 = 1.0 / (1.0 + g * (g + k)); a2 = g * a1; a3 = g * a2
        for i in range(b, min(n, b + 32)):
            v3 = acc[i] - ic2
            v1 = a1 * ic1 + a2 * v3
            v2 = ic2 + a2 * ic1 + a3 * v3
            ic1 = 2 * v1 - ic1; ic2 = 2 * v2 - ic2
            out[i] = v2
    env_adsr(out, 0.015, 0.4, 0.55, 1.6)
    drive(scale(out, 0.35), 2.2)
    sub = sine(n, note_hz(root))
    for i in range(n):
        t = i / SR
        out[i] = out[i] * 0.8 + sub[i] * 0.55 * min(1.0, t * 200) * _exp(-t / 1.4)
    return out


def impact(dur=4.0, low=52.0):
    n = int(dur * SR)
    nz = svf(noise(n), 2200, 0.5, 'lp')
    nzh = svf(noise(n), 5000, 0.6, 'hp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        f = low * (1 + 1.8 * _exp(-t * 14))
        ph += TAU * f / SR
        out[i] = (_sin(ph) * _exp(-t / 1.1) * 1.1 + nz[i] * 1.5 * _exp(-t / 0.18)
                  + nzh[i] * 0.6 * _exp(-t / 0.05))
    return drive(out, 1.4)


def riser(dur=3.0, f0=250.0, f1=7000.0, tone_from=None, tone_to=None):
    n = int(dur * SR)
    nz = svf(noise(n), f0, 2.2, 'bp', f1, 1.6)
    out = zeros(n)
    tph = 0.0
    for i in range(n):
        x = i / n
        a = x ** 2.2
        v = nz[i] * 2.4 * a
        if tone_from:
            f = tone_from * (tone_to / tone_from) ** (x ** 1.5)
            tph += TAU * f / SR
            v += (_sin(tph) + 0.3 * _sin(2 * tph)) * 0.25 * a
        out[i] = v
    return out


def whoosh(dur=0.7, peak=0.45):
    n = int(dur * SR)
    out = zeros(n)
    nz = noise(n)
    k = 1.0 / 1.4
    ic1 = ic2 = 0.0
    for b in range(0, n, 32):
        x = b / n
        f = 400 * (12.0 ** (x / peak)) if x < peak else 4800 * (0.12 ** ((x - peak) / (1 - peak)))
        g = _tan(_pi * min(f, 20000) / SR)
        a1 = 1.0 / (1.0 + g * (g + k)); a2 = g * a1; a3 = g * a2
        for i in range(b, min(n, b + 32)):
            v3 = nz[i] - ic2
            v1 = a1 * ic1 + a2 * v3
            v2 = ic2 + a2 * ic1 + a3 * v3
            ic1 = 2 * v1 - ic1; ic2 = 2 * v2 - ic2
            xi = i / n
            e = (xi / peak) ** 2 if xi < peak else ((1 - xi) / (1 - peak)) ** 1.5
            out[i] = v1 * 2.5 * e
    return out


def flute(freq, dur, att=0.06, vib_delay=0.25, glide_from=None):
    """Bansuri-like lead: sine + soft harmonics + breath noise, delayed vibrato, optional meend (glide)."""
    n = int(dur * SR)
    br = svf(noise(n), freq * 2, 2.0, 'bp')
    out = zeros(n)
    ph = 0.0
    for i in range(n):
        t = i / SR
        f = freq
        if glide_from:
            f = freq * (glide_from / freq) ** _exp(-t * 14)
        if t > vib_delay:
            f *= 2 ** (18 * min(1.0, (t - vib_delay) * 2.5) * _sin(TAU * 5.2 * t) / 1200.0)
        ph += TAU * f / SR
        a = min(1.0, t / att) * (1.0 if t < dur - 0.12 else max(0.0, (dur - t) / 0.12))
        out[i] = (_sin(ph) + 0.18 * _sin(2 * ph) + 0.06 * _sin(3 * ph) + br[i] * 0.35) * a
    return out


def staccato_bass(freq, dur=0.16, fc=900.0):
    n = int(dur * SR)
    s = mix(saw(n, freq, -6), saw(n, freq, 6), scale(saw(n, freq / 2, 0), 0.6))
    s = svf(s, fc * 2.5, 1.1, 'lp', fc * 0.4)
    env_adsr(s, 0.004, 0.08, 0.5, 0.05)
    return drive(s, 1.6)


def ticker(dur=0.05, freq=2400.0):
    n = int(dur * SR)
    out = sine(n, freq)
    nz = svf(noise(n), 6000, 1, 'hp')
    for i in range(n):
        t = i / SR
        out[i] = (out[i] * 0.6 + nz[i] * 0.6) * _exp(-t / 0.008)
    return out


def reverb_gst(in_wav, out_wav, room=0.85, damp=0.35, width=1.0, level=1.0):
    """100% wet (level=1) freeverb via GStreamer."""
    cmd = ['gst-launch-1.0', '-q', 'filesrc', f'location={in_wav}', '!', 'wavparse', '!', 'audioconvert', '!',
           'audio/x-raw,format=F32LE,channels=2', '!',
           'freeverb', f'room-size={room}', f'damping={damp}', f'width={width}', f'level={level}', '!',
           'audioconvert', '!', 'audio/x-raw,format=S16LE', '!', 'wavenc', '!', 'filesink', f'location={out_wav}']
    subprocess.run(cmd, check=True)
