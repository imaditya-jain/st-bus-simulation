"""Reel 1 - Cinematic Trailer. 100 BPM, 24 bars = 57.6 s. Source times are seconds into the recording."""
B = 0.6  # one beat

MENU_CHIP = (415, 25, 895, 105)
DEVA = '/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf'


def S(beats, src, **kw):
    d = dict(dur=beats * B, src=src)
    d.update(kw)
    return d


shots = [
    # --- cold open: Nagpur under the metro viaduct at sunset
    S(7, 3.0, tin=('fadein', 0.6), bscale=[(0, 0.88), (4.2, 1.0)]),
    S(5, 17.45, tin=('xfade', 0.5)),                                   # chase camera under the viaduct
    S(4, 89.6, speed=1.5, tin=('flash', 0.25)),                         # metro crossing + cranes (day)
    S(4, 22.6, tin=('whip', 0.3)),                                      # RAHATE SQUARE sign, dusk
    S(4, 85.2, tin=('cut', 0)),                                         # Marathi shop fronts, red car passing
    S(4, 44.0, tin=('xfade', 0.4)),                                     # dusk street, hoardings
    S(4, 54.4, tin=('cut', 0)),                                         # WARDHA 70 km sign, viaduct
    S(4, 94.0, speed=1.7, tin=('whip', 0.3)),                           # highway beside the water
    S(4, 115.0, speed=[(0, 1.4), (2.4, 2.6)], tin=('cut', 0)),          # run-up to the toll pylon
    # --- drop: Samruddhi Mahamarg
    S(4, 126.95, tin=('flash', 0.35), flash_amt=1.0),                  # entry toll: SAMRUDDHI MAHAMARG sign
    S(4, 132.4, speed=1.6, tin=('cut', 0)),                             # lane speed gantry
    S(4, 164.9, speed=[(0, 1.0), (0.8, 0.55), (2.0, 0.55), (2.4, 1.0)], tin=('whip', 0.3)),   # red ST bus overtakes
    S(4, 174.6, tin=('cut', 0)),                                        # HOTEL SAI PALACE
    S(4, 195.6, tin=('xfade', 0.3)),                                    # Santra Highway Inn, passengers
    S(4, 303.0, speed=2.2, tin=('whip', 0.3)),                          # chase cam to the exit pylon
    S(4, 318.15, tin=('flash', 0.3)),                                   # exit toll
    S(2, 341.0, tin=('cut', 0)),                                        # tractor-trolley alongside
    S(2, 392.4, tin=('cut', 0)),                                        # Wardha streets
    S(4, 485.3, tin=('whip', 0.3)),                                     # WARDHA BUS STAND arch
    S(2, 494.6, tin=('cut', 0)),                                        # parked coaches
    S(2, 506.0, tin=('cut', 0)),                                        # platform crowd
    S(4, 576.0, tin=('dip', 0.4), views=[{'src': 576.0, 'hide': [MENU_CHIP]}]),   # garage: Lalpari head-on
    S(8, 580.4, tin=('flash', 0.45), flash_amt=1.0,
      views=[{'src': 580.4, 'hide': [MENU_CHIP]}]),                    # title: Lalpari turning
    S(4, 633.0, tin=('xfade', 0.4)),                                    # route map
]


def at(beat):
    return beat * B


T_TOP = 300      # top text zone
T_BOT = 1222     # below the band


def two_line(a, b, t0, t1):
    return dict(kind='title', text=a, size=100, tracking=4, sub=b, deva=False, sub_size=100,
                sub_fill=(255, 255, 255), t0=t0, t1=t1, y=T_TOP + 40, anim='rise', fin=0.45)


texts = [
    dict(kind='title', text='NAGPUR', size=200, tracking=30, sub='नागपूर, महाराष्ट्र', sub_size=54,
         t0=at(1), t1=at(6.6), y=T_TOP + 40, anim='track', fin=0.7, fout=0.4),
    dict(kind='tag', kicker='NAGPUR', title='METRO VIADUCT', sub='नागपूर मेट्रो', t0=at(7.5), t1=at(11.6),
         center=False, x=40, y=T_BOT, anim='wipe'),
    dict(kind='tag', kicker='NAGPUR', title='RAHATE SQUARE', sub='रहाटे कॉलनी चौक', t0=at(16.3), t1=at(19.7),
         center=False, x=40, y=T_BOT, anim='wipe'),
    dict(kind='title', text='FROM THE CITY...', size=104, tracking=6, t0=at(20.3), t1=at(27.6), y=T_TOP + 90,
         anim='rise', fin=0.5),
    dict(kind='title', text='...TO THE EXPRESSWAY', size=96, tracking=4, t0=at(32.3), t1=at(39.6), y=T_TOP + 90,
         anim='rise', fin=0.5),
    dict(kind='title', text='SAMRUDDHI', size=190, tracking=10, sub='समृद्धी महामार्ग', sub_size=60,
         t0=at(40), t1=at(47.6), y=T_TOP + 30, anim='slam', fin=0.35),
    dict(kind='tag', kicker='TOLL PLAZA', title='EXPRESSWAY ENTRY', sub='समृद्धी महामार्ग – प्रवेश',
         t0=at(40.4), t1=at(43.7), center=False, x=40, y=T_BOT, anim='wipe'),
    dict(kind='tag', kicker='ROADSIDE HOTEL', title='HOTEL SAI PALACE', sub='हॉटेल साई पॅलेस',
         t0=at(52.3), t1=at(55.7), center=False, x=40, y=T_BOT, anim='wipe'),
    dict(kind='tag', kicker='HOTEL HALT', title='SANTRA HIGHWAY INN', sub='संत्रा हायवे इन',
         t0=at(56.4), t1=at(59.7), center=False, x=40, y=T_BOT, anim='wipe'),
    two_line('EVERY HALT.', 'EVERY PASSENGER.', at(52.2), at(59.7)),
    dict(kind='tag', kicker='TOLL PLAZA', title='EXPRESSWAY EXIT', sub='समृद्धी महामार्ग – निर्गमन',
         t0=at(64.3), t1=at(67.7), center=False, x=40, y=T_BOT, anim='wipe'),
    dict(kind='title', text='WARDHA', size=200, tracking=30, sub='वर्धा', sub_size=60, t0=at(68), t1=at(75.6),
         y=T_TOP + 30, anim='slam', fin=0.3),
    dict(kind='tag', kicker='WARDHA', title='BUS STAND', sub='वर्धा बस स्थानक', t0=at(72.3), t1=at(75.7),
         center=False, x=40, y=T_BOT, anim='wipe'),
    two_line('EVERY STOP.', 'EVERY ROUTE.', at(76.1), at(79.8)),
    dict(kind='title', text='LALPARI', size=170, tracking=24, sub='लालपरी', sub_size=60, t0=at(80.3), t1=at(83.8),
         y=T_TOP + 40, anim='track', fin=0.5),
    dict(kind='logo', width=1000, t0=at(84), t1=at(96), y=T_TOP - 10, anim='slam', fin=0.45, fout=0.3),
    dict(kind='text', text='DRIVE THE REAL ROADS OF MAHARASHTRA', size=50, tracking=3, t0=at(85.5), t1=at(91.8),
         y=T_BOT + 20, anim='rise', fin=0.5),
    dict(kind='text', text='महाराष्ट्राच्या खऱ्या रस्त्यांवर', font=DEVA, lang='mr', size=50, fill=(255, 205, 140),
         t0=at(86.2), t1=at(91.8), y=T_BOT + 92, anim='rise', fin=0.5),
    dict(kind='text', text='NAGPUR  ›  WARDHA  ·  VIA SAMRUDDHI', size=52, tracking=2, fill=(255, 205, 140),
         t0=at(92.2), t1=at(96), y=T_BOT + 20, anim='rise', fin=0.35),
    dict(kind='text', text='MORE ROUTES ACROSS MAHARASHTRA', size=46, tracking=3, t0=at(92.6), t1=at(96),
         y=T_BOT + 92, anim='rise', fin=0.35),
    dict(kind='chip', text='FOLLOW FOR UPDATES', size=40, t0=at(93.0), t1=at(96), y=T_BOT + 170, anim='pop',
         fin=0.3),
]

events = [
    dict(t=at(40), kind='shake', amp=18, dur=0.55),
    dict(t=at(64), kind='shake', amp=10, dur=0.4),
    dict(t=at(84), kind='shake', amp=14, dur=0.5),
]

SPEC = dict(
    name='r1', fps=30, bpm=100,
    style=dict(bg='cine', grade='cine', vignette=0.42, grain=7, band_y=700, edges=False),
    shots=shots, texts=texts, events=events, fade_out=0.35,
)
