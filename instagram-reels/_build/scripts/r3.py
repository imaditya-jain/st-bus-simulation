"""Reel 3 - Viral Teaser. 150 BPM (beat 0.4 s), 16 bars = 25.6 s. Fast beat-locked cuts."""
B = 0.4
MENU_CHIP = (415, 25, 895, 105)
PUNCH = [(0, 0.86), (0.16, 1.0)]       # frame pops in from smaller (never larger: controls stay whole)


def S(beats, src, **kw):
    d = dict(dur=beats * B, src=src)
    d.update(kw)
    return d


shots = [
    S(4, 286.4, tin=('flash', 0.2), bscale=[(0, 0.7), (0.3, 1.0)], flash_amt=0.6),    # HOOK: truck overtakes
    S(2, 288.4, tin=('cut', 0), bscale=PUNCH),                                          # tanker, overpass
    S(2, 300.0, speed=3.0, tin=('glitch', 0.15)),                                       # chase cam blast
    S(4, 10.0, tin=('flash', 0.25), bscale=PUNCH),                                      # NAGPUR sunset, viaduct
    S(2, 47.0, tin=('cut', 0), bscale=PUNCH),                                           # sunset hoarding
    S(2, 81.0, tin=('cut', 0), bscale=PUNCH),                                           # shop fronts
    S(4, 67.0, speed=2.0, tin=('whip', 0.25)),                                          # METRO viaduct, day
    S(2, 12.0, tin=('cut', 0), bscale=PUNCH),                                           # viaduct, sunset
    S(2, 101.0, speed=2.0, tin=('glitch', 0.15)),                                       # water highway
    S(4, 151.0, speed=3.0, tin=('flash', 0.3), flash_amt=1.0),                          # SAMRUDDHI gantry sign
    S(4, 404.9, layout='stack', gap=12, stack_top=181, tin=('flash', 0.3), flash_amt=1.0,
      views=[{'src': 404.9}, {'src': 389.6}, {'src': 180.0}]),                         # DROP: traffic triple
    S(2, 168.5, speed=2.0, tin=('cut', 0), bscale=PUNCH),                               # underpass
    S(2, 342.6, tin=('cut', 0), bscale=PUNCH),                                          # tractor-trolley
    S(4, 326.6, speed=3.0, tin=('whip', 0.25)),                                         # chase cam, expressway
    S(4, 496.0, tin=('flash', 0.25), bscale=PUNCH),                                     # BUS STAND coaches
    S(2, 500.6, tin=('cut', 0), bscale=PUNCH),                                          # platform board
    S(4, 516.0, tin=('glitch', 0.15)),                                                  # PASSENGERS
    S(2, 538.0, tin=('cut', 0), bscale=PUNCH),                                          # crowd
    S(12, 600.0, tin=('flash', 0.4), flash_amt=1.0, views=[{'src': 600.0, 'hide': [MENU_CHIP]}]),   # title
]


def at(beat):
    return beat * B


TOP = 300
BOT = 1222


def word(text, sub, b0, b1, size=200, track=14):
    d = dict(kind='title', text=text, size=size, tracking=track, t0=at(b0), t1=at(b1), y=TOP + 20, anim='slam',
             fin=0.22, fout=0.12)
    if sub:
        d.update(sub=sub, sub_size=60)
    return d


texts = [
    dict(kind='text', text='POV:', size=96, fill=(255, 205, 140), t0=0.0, t1=at(7.8), y=TOP - 10, anim='slam',
         fin=0.12, fout=0.12),
    dict(kind='text', text='YOU DRIVE THE ST BUS', size=104, tracking=2, t0=0.05, t1=at(7.8), y=TOP + 95,
         anim='slam', fin=0.15, fout=0.12),
    dict(kind='text', text='ON REAL MAHARASHTRA ROADS', size=52, tracking=3, fill=(255, 205, 140), t0=at(2),
         t1=at(7.8), y=BOT + 20, anim='rise', fin=0.25, fout=0.12),
    word('NAGPUR', 'नागपूर', 8, 15.9),
    word('METRO', 'नागपूर मेट्रो', 16, 21.9),
    word('SAMRUDDHI', 'समृद्धी महामार्ग', 24, 27.9, size=176, track=8),
    word('EXPRESSWAY', None, 32, 39.9, size=150, track=6),
    word('BUS STAND', 'वर्धा बस स्थानक', 40, 45.9, size=170, track=8),
    word('PASSENGERS', 'प्रवासी', 46, 51.9, size=150, track=6),
    dict(kind='logo', width=1000, t0=at(52), t1=at(64), y=TOP - 10, anim='slam', fin=0.35, fout=0.25),
    dict(kind='text', text='NAGPUR  ·  SAMRUDDHI  ·  WARDHA', size=54, tracking=3, fill=(255, 205, 140),
         t0=at(53.5), t1=at(64), y=BOT + 20, anim='rise', fin=0.35),
    dict(kind='chip', text='FOLLOW FOR THE FULL ROUTE', size=42, t0=at(55), t1=at(64), y=BOT + 110, anim='pop',
         fin=0.3),
]

events = [
    dict(t=0.0, kind='shake', amp=16, dur=0.45),
    dict(t=at(24), kind='shake', amp=12, dur=0.35),
    dict(t=at(28), kind='shake', amp=20, dur=0.5),
    dict(t=at(28), kind='rgb', amt=24, dur=0.25),
    dict(t=at(52), kind='shake', amp=18, dur=0.5),
]

SPEC = dict(
    name='r3', fps=30, bpm=150,
    style=dict(bg='glow', grade='punchy', vignette=0.32, grain=0, band_y=700, edges=True),
    shots=shots, texts=texts, events=events, fade_out=0.25,
)
