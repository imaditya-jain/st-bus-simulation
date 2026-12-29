"""Mix game-audio stem + music/SFX stem, keep music under the game sound, normalise, limit, mux with video.

usage: mix.py REEL OUTDIR FINAL_MP4 STEMDIR
"""
import sys, os, math, wave, array, subprocess, json

SR = 48000
# per reel: target game RMS (dBFS where the game is audible), music level when no game sound, margin under game
CFG = {
    'r1': dict(game_rms=-21.0, music_free=-17.0, margin=4.0),
    'r2': dict(game_rms=-20.0, music_free=-22.0, margin=9.0),
    'r3': dict(game_rms=-21.0, music_free=-16.0, margin=3.0),
}
HOP = 480            # 10 ms


def load(path):
    with wave.open(path, 'rb') as w:
        n = w.getnframes(); ch = w.getnchannels()
        a = array.array('h', w.readframes(n))
    L = array.array('f', bytes(4 * n)); R = array.array('f', bytes(4 * n))
    for i in range(n):
        L[i] = a[ch * i] / 32768.0; R[i] = a[ch * i + ch - 1] / 32768.0
    return L, R


def save(path, L, R):
    n = len(L)
    out = array.array('h', bytes(4 * n))
    for i in range(n):
        l = L[i]; r = R[i]
        l = 1.0 if l > 1 else (-1.0 if l < -1 else l)
        r = 1.0 if r > 1 else (-1.0 if r < -1 else r)
        out[2 * i] = int(l * 32767); out[2 * i + 1] = int(r * 32767)
    with wave.open(path, 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(out.tobytes())


def env_db(L, R, win_hops=5):
    n = len(L) // HOP
    ms = []
    for h in range(n):
        s = 0.0
        for i in range(h * HOP, h * HOP + HOP):
            s += L[i] * L[i] + R[i] * R[i]
        ms.append(s / (2 * HOP))
    out = []
    acc = 0.0
    for h in range(n):
        acc += ms[h]
        if h >= win_hops:
            acc -= ms[h - win_hops]
        out.append(10 * math.log10(acc / min(h + 1, win_hops) + 1e-12))
    return out


def biquad(x, b, a):
    b0, b1, b2 = b; a1, a2 = a[1], a[2]
    y = array.array('f', bytes(4 * len(x)))
    x1 = x2 = y1 = y2 = 0.0
    for i in range(len(x)):
        v = x[i]
        o = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2 = x1; x1 = v; y2 = y1; y1 = o
        y[i] = o
    return y


def lufs(L, R):
    """ITU-R BS.1770 integrated loudness (K-weighting, 400 ms blocks, absolute + relative gating)."""
    sb = (1.53512485958697, -2.69169618940638, 1.19839281085285); sa = (1.0, -1.69065929318241, 0.73248077421585)
    hb = (1.0, -2.0, 1.0); ha = (1.0, -1.99004745483398, 0.99007225036621)
    kl = biquad(biquad(L, sb, sa), hb, ha); kr = biquad(biquad(R, sb, sa), hb, ha)
    blk = int(0.4 * SR); step = blk // 4
    cl = array.array('d', [0.0]); cr = array.array('d', [0.0])
    sl = sr = 0.0
    for i in range(len(kl)):
        sl += kl[i] * kl[i]; sr += kr[i] * kr[i]
        cl.append(sl); cr.append(sr)
    pw = [(cl[s + blk] - cl[s]) / blk + (cr[s + blk] - cr[s]) / blk for s in range(0, len(kl) - blk, step)]
    lk = [(-0.691 + 10 * math.log10(z + 1e-15), z) for z in pw]
    g1 = [z for l, z in lk if l > -70]
    if not g1:
        return -70.0
    rel = -0.691 + 10 * math.log10(sum(g1) / len(g1)) - 10
    g2 = [z for l, z in lk if l > -70 and l > rel]
    return -0.691 + 10 * math.log10(sum(g2) / len(g2))


def limit(L, R, ceiling_db=-1.5, look_ms=5, rel_ms=80):
    c = 10 ** (ceiling_db / 20)
    blk = 48
    nb = (len(L) + blk - 1) // blk
    g = []
    for k in range(nb):
        p = 1e-9
        for i in range(k * blk, min(len(L), k * blk + blk)):
            a = abs(L[i]); b = abs(R[i])
            if a > p: p = a
            if b > p: p = b
        g.append(min(1.0, c / p))
    la = max(1, look_ms * SR // 1000 // blk)
    g2 = [min(g[k:k + la + 1]) for k in range(nb)]
    rel = math.exp(-blk / (rel_ms / 1000 * SR))
    sm = []
    cur = 1.0
    for v in g2:
        cur = v if v < cur else v + (cur - v) * rel
        sm.append(cur)
    for k in range(nb):
        g0 = sm[k]; g1 = sm[k + 1] if k + 1 < nb else g0
        for j, i in enumerate(range(k * blk, min(len(L), k * blk + blk))):
            gg = g0 + (g1 - g0) * j / blk
            L[i] *= gg; R[i] *= gg
    for i in range(len(L)):
        if L[i] > c: L[i] = c
        elif L[i] < -c: L[i] = -c
        if R[i] > c: R[i] = c
        elif R[i] < -c: R[i] = -c


def main():
    reel, outdir, final_mp4, stemdir = sys.argv[1:5]
    cfg = CFG[reel]
    gL, gR = load(os.path.join(outdir, f'{reel}_game.wav'))
    mL, mR = load(os.path.join(outdir, f'{reel}_music.wav'))
    n = min(len(gL), len(mL))
    gL, gR, mL, mR = gL[:n], gR[:n], mL[:n], mR[:n]

    # 1) game level over the audible parts -> target RMS
    ge = env_db(gL, gR, 40)
    act = [d for d in ge if d > -50]
    gdb = 10 * math.log10(sum(10 ** (d / 10) for d in act) / max(1, len(act))) if act else -90
    gg = 10 ** ((cfg['game_rms'] - gdb) / 20) if act else 1.0
    for i in range(n):
        gL[i] *= gg; gR[i] *= gg
    ge = env_db(gL, gR, 30)
    me = env_db(mL, mR, 30)

    # 2) music gain per 10 ms: its free level, but always `margin` dB under the game wherever the game is audible
    m_act = [d for d in me if d > -60]
    mdb = 10 * math.log10(sum(10 ** (d / 10) for d in m_act) / max(1, len(m_act)))
    base = cfg['music_free'] - mdb
    gains = []
    for h in range(len(me)):
        want = base
        if ge[h] > -48:
            want = min(want, ge[h] - cfg['margin'] - me[h])
        gains.append(want)
    look = 6
    gains = [min(gains[h:h + look + 1]) for h in range(len(gains))]
    a_dn = math.exp(-1 / 3.0); a_up = math.exp(-1 / 35.0)
    sm = []; cur = gains[0]
    for v in gains:
        cur = v + (cur - v) * (a_dn if v < cur else a_up)
        sm.append(cur)
    for h in range(len(sm)):
        g0 = 10 ** (sm[h] / 20); g1 = 10 ** (sm[h + 1] / 20) if h + 1 < len(sm) else g0
        for j, i in enumerate(range(h * HOP, min(n, h * HOP + HOP))):
            g = g0 + (g1 - g0) * j / HOP
            mL[i] *= g; mR[i] *= g
    for i in range(len(sm) * HOP, n):
        mL[i] = mR[i] = 0.0

    # rule check: music never louder than the game where the game is audible
    ge2 = env_db(gL, gR, 30); me2 = env_db(mL, mR, 30)
    worst = max((me2[h] - ge2[h] for h in range(len(ge2)) if ge2[h] > -48), default=-99)

    # 3) sum, normalise to -14 LUFS, limit
    L = array.array('f', bytes(4 * n)); R = array.array('f', bytes(4 * n))
    for i in range(n):
        L[i] = gL[i] + mL[i]; R[i] = gR[i] + mR[i]
    lu = lufs(L, R)
    k = 10 ** ((-14.0 - lu) / 20)
    for i in range(n):
        L[i] *= k; R[i] *= k; gL[i] *= k; gR[i] *= k; mL[i] *= k; mR[i] *= k
    limit(L, R, -1.5)
    lu2 = lufs(L, R)
    os.makedirs(stemdir, exist_ok=True)
    mix_wav = os.path.join(outdir, f'{reel}_mix.wav')
    save(mix_wav, L, R)
    save(os.path.join(stemdir, f'{reel}_game_audio_stem.wav'), gL, gR)
    save(os.path.join(stemdir, f'{reel}_music_sfx_stem.wav'), mL, mR)
    # 4) mux: H.264 video (stream copy) + AAC-LC 48 kHz stereo 192 kb/s, moov atom first
    video = os.path.join(outdir, f'{reel}_video.mp4')
    cmd = ['gst-launch-1.0', '-q', '-e',
           'filesrc', f'location={video}', '!', 'qtdemux', 'name=d', 'd.video_0', '!', 'queue', '!', 'h264parse', '!',
           'mux.video_0',
           'filesrc', f'location={mix_wav}', '!', 'wavparse', '!', 'audioconvert', '!', 'audio/x-raw,format=S16LE',
           '!', 'fdkaacenc', 'bitrate=192000', '!', 'queue', '!', 'mux.audio_0',
           'mp4mux', 'name=mux', 'faststart=true', '!', 'filesink', f'location={final_mp4}']
    subprocess.run(cmd, check=True)
    info = dict(reel=reel, game_gain_db=round(20 * math.log10(gg), 2), loudness_before=round(lu, 2),
                loudness_final_lufs=round(lu2, 2), music_minus_game_worst_db=round(worst, 2))
    print(json.dumps(info))
    with open(os.path.join(outdir, f'{reel}_mixinfo.json'), 'w') as f:
        json.dump(info, f)


if __name__ == '__main__':
    main()
