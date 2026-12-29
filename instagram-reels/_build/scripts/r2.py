"""Reel 2 - Real Gameplay. 96 BPM (bar 2.5 s), 16 bars = 40 s.
Long, uninterrupted real-time takes of actual gameplay with the original game sound up front; light overlays."""
BAR = 2.5
MENU_CHIP = (415, 25, 895, 105)

shots = [
    dict(dur=4 * BAR, src=70.6, tin=('fadein', 0.25)),            # TAKE 1: Nagpur city, under the metro viaduct (10 s)
    dict(dur=2 * BAR, src=320.8, tin=('xfade', 0.2)),             # TAKE 2: chase camera on the road to Wardha (5 s)
    dict(dur=4 * BAR, src=264.8, tin=('xfade', 0.2)),             # TAKE 3: Samruddhi Mahamarg traffic (10 s)
    dict(dur=3 * BAR, src=507.5, tin=('xfade', 0.2)),             # TAKE 4: Wardha bus stand, passengers (7.5 s)
    dict(dur=3 * BAR, src=555.0, tin=('dip', 0.4), views=[{'src': 555.0, 'hide': [MENU_CHIP]}]),   # garage + end
]

TOP = 330
CHIP_Y = 578
BOT = 1262


def chip(text, t0, t1, y=CHIP_Y):
    return dict(kind='chip', text=text, size=38, t0=t0, t1=t1, y=y, anim='pop', fin=0.25, fout=0.2)


def tag(kicker, title, sub, t0, t1, scale=1.05):
    return dict(kind='tag', kicker=kicker, title=title, sub=sub, t0=t0, t1=t1, scale=scale, center=False, x=40, y=BOT,
                anim='wipe', fin=0.45)


def head(text, t0, t1, size=104, sub=None):
    d = dict(kind='title', text=text, size=size, tracking=4, t0=t0, t1=t1, y=TOP, anim='rise', fin=0.35, fout=0.3)
    if sub:
        d.update(sub=sub, deva=False, sub_size=44, sub_fill=(255, 205, 140))
    return d


texts = [
    head('REAL GAMEPLAY', 0.15, 9.8, 120, sub='ORIGINAL GAME SOUND  ·  NO CUTSCENES'),
    chip('COCKPIT VIEW', 0.4, 9.85),
    tag('NAGPUR', 'CITY TRAFFIC', 'नागपूर, शहरातील वाहतूक', 1.0, 6.0),

    head('CHASE CAMERA', 10.15, 14.8),
    chip('THIRD-PERSON VIEW', 10.4, 14.85),
    tag('ROAD TO WARDHA', 'AFTER THE EXPRESSWAY', 'वर्धा रस्ता', 10.8, 14.8, scale=0.82),

    head('EXPRESSWAY', 15.15, 24.8),
    chip('COCKPIT VIEW', 15.4, 24.85),
    tag('SAMRUDDHI', 'MAHAMARG', 'समृद्धी महामार्ग', 15.8, 21.0),

    head('BUS STAND', 25.15, 32.3),
    chip('PASSENGERS ON & OFF', 25.4, 32.35),
    tag('WARDHA', 'BUS STAND', 'वर्धा बस स्थानक', 25.8, 31.0),

    dict(kind='logo', width=900, t0=32.6, t1=40.0, y=TOP - 20, anim='pop', fin=0.4, fout=0.3),
    dict(kind='text', text='LALPARI  ·  HIRKANI  ·  SHIVSHAHI', size=50, tracking=2, t0=33.2, t1=40.0, y=BOT + 8,
         anim='rise', fin=0.4),
    dict(kind='text', text='SHIVAI  ·  SHAYANYAAN  ·  SHIVNERI', size=50, tracking=2, t0=33.4, t1=40.0, y=BOT + 72,
         anim='rise', fin=0.4),
    dict(kind='chip', text='FOLLOW FOR MORE GAMEPLAY', size=40, t0=34.0, t1=40.0, y=BOT + 160, anim='pop', fin=0.3),
]

SPEC = dict(
    name='r2', fps=30, bpm=96,
    style=dict(bg='paithani', grade='natural', vignette=0.22, grain=0, band_y=700, edges=True),
    shots=shots, texts=texts, events=[], fade_out=0.3,
)
