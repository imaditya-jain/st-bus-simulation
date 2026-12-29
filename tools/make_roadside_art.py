#!/usr/bin/env python3
"""
Roadside pictures for the highway (written to Assets/_Game/Art/Signs, loaded by name as sign materials):
  hoarding_0..7   12 m x 4 m hoardings with Marathi and English adverts for made-up local businesses
  pump_fascia     the canopy band of the (made-up) "Sahyadri Fuels" petrol pumps, pump_totem its price pole board
  hotel_0..3      name boards of highway hotels and lodges
  halt_fascia_0..3, halt_totem, halt_rest, halt_wc   the premium hotel halts (HotelHalt): the food plaza's fascia, the
                  "authorised bus halt" pylon with its facilities, the drivers' and conductors' rest room, the toilets
  dir_*           are made by make_art.py (direction boards)
All brands are invented: no real company names or logos. Fonts: Noto Sans Devanagari (OFL), Rajdhani (OFL).

    python3 tools/make_roadside_art.py
"""
import os
import random
from PIL import Image, ImageDraw, ImageFont

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(PROJECT, "Assets", "_Game", "Art", "Signs")
DEVA = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf"
LATIN = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")
LAYOUT = ImageFont.Layout.RAQM


def mr(size): return ImageFont.truetype(DEVA, size, layout_engine=LAYOUT)
def en(size): return ImageFont.truetype(LATIN, size, layout_engine=LAYOUT)


def fit(d, text, mk, size, maxw, lang=None):
    while size > 12:
        f = mk(size)
        w = d.textlength(text, font=f, language=lang) if lang else d.textlength(text, font=f)
        if w <= maxw:
            return f
        size -= 4
    return mk(size)


def text(d, xy, s, f, fill, anchor="mm", lang=None, stroke=0, stroke_fill=None):
    kw = {"language": lang} if lang else {}
    d.text(xy, s, font=f, fill=fill, anchor=anchor, stroke_width=stroke, stroke_fill=stroke_fill, **kw)


def gradient(W, H, top, bottom):
    img = Image.new("RGB", (W, H), top)
    px = img.load()
    for y in range(H):
        t = y / (H - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        for x in range(W):
            px[x, y] = c
    return img


def save(img, name):
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, name + ".png"))
    print("  ", name)


# (Marathi headline, English line, small print, top colour, bottom colour, text colour, accent)
HOARDINGS = [
    ("सह्याद्री चहा", "SAHYADRI TEA - Kadak, every time", "Since 1978 - Nagpur", (150, 20, 20), (90, 10, 10), (255, 230, 120), (255, 200, 40)),
    ("विदर्भ सिमेंट", "VIDARBHA CEMENT - Strong homes", "Ghar majboot, swapna majboot", (60, 60, 70), (20, 20, 25), (255, 255, 255), (230, 120, 20)),
    ("माऊली ॲग्रो बियाणे", "MAULI AGRO SEEDS - Cotton, Soybean", "Shetkaryancha vishwas", (20, 110, 40), (10, 60, 20), (255, 255, 255), (250, 210, 40)),
    ("गणेश टायर्स", "GANESH TYRES - For trucks and buses", "Highway Service 24x7", (20, 20, 20), (60, 60, 60), (255, 210, 0), (255, 210, 0)),
    ("संत्रानगरी ज्यूस", "SANTRANAGARI ORANGE JUICE", "Nagpurchi chav", (245, 130, 20), (200, 80, 10), (255, 255, 255), (40, 120, 30)),
    ("लालपरी ट्रॅव्हल्स", "Book your MSRTC seat online - safe journey", "Pravashanchya sevesathi", (180, 20, 30), (230, 170, 20), (255, 255, 255), (255, 255, 255)),
    ("सुरक्षित प्रवास", "DRIVE SLOW - Wear seat belt - Do not drink and drive", "Road safety - Maharashtra", (10, 70, 150), (5, 35, 90), (255, 255, 255), (255, 210, 0)),
    ("शिवनेरी मोबाईल्स", "SHIVNERI MOBILES - 5G phones, easy EMI", "Akola - Amravati - Washim", (90, 30, 140), (40, 10, 80), (255, 255, 255), (0, 220, 220)),
]

HOTELS = [
    ("हॉटेल साई पॅलेस", "HOTEL SAI PALACE", "Family Restaurant - Lodging - A/C Rooms", (250, 245, 230), (160, 20, 20)),
    ("हॉटेल जय मल्हार", "HOTEL JAI MALHAR", "Pure Veg - Family Garden Restaurant", (255, 215, 60), (120, 30, 10)),
    ("हॉटेल राजयोग", "HOTEL RAJYOG", "Veg / Non-Veg - Truck Parking - Bath", (20, 90, 60), (255, 255, 255)),
    ("न्यू हायवे लॉज", "NEW HIGHWAY LODGE", "Rooms 24 hours - Restaurant - Parking", (30, 40, 110), (255, 220, 80)),
]


def hoarding(i, h):
    m, e, small, top, bottom, fg, accent = h
    W, H = 1536, 512
    img = gradient(W, H, top, bottom)
    d = ImageDraw.Draw(img)
    rnd = random.Random(i)
    # a few bold shapes so each board reads at a glance from far away
    for _ in range(3):
        cx, cy, r = rnd.randint(1100, 1500), rnd.randint(-60, 560), rnd.randint(120, 260)
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=tuple(min(255, c + 25) for c in top))
    d.rectangle([0, H - 86, W, H], fill=accent)
    text(d, (60, 170), m, fit(d, m, mr, 190, 1120, "mr"), fg, "lm", "mr", 3, (0, 0, 0))
    text(d, (64, 330), e, fit(d, e, en, 92, 1380), fg, "lm", None, 2, (0, 0, 0))
    text(d, (W / 2, H - 43), small, fit(d, small, en, 58, W - 120), (20, 20, 20) if sum(accent) > 400 else (255, 255, 255))
    d.rectangle([0, 0, W - 1, H - 1], outline=(240, 240, 240), width=10)
    save(img, f"hoarding_{i}")


def pump():
    W, H = 2048, 256
    img = Image.new("RGB", (W, H), (0, 120, 70))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 40], fill=(250, 200, 20))
    d.rectangle([0, H - 40, W, H], fill=(250, 200, 20))
    for x in (300, 1748):
        text(d, (x, H / 2), "सह्याद्री फ्युएल्स", fit(d, "सह्याद्री फ्युएल्स", mr, 120, 520, "mr"), (255, 255, 255), "mm", "mr")
    text(d, (1024, H / 2), "SAHYADRI FUELS", fit(d, "SAHYADRI FUELS", en, 150, 760), (255, 255, 255))
    save(img, "pump_fascia")
    W, H = 512, 1280
    img = Image.new("RGB", (W, H), (0, 120, 70))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 300], fill=(250, 200, 20))
    text(d, (W / 2, 110), "सह्याद्री", mr(120), (0, 90, 50), "mm", "mr")
    text(d, (W / 2, 235), "FUELS", en(120), (0, 90, 50))
    rows = [("PETROL", "106.31"), ("DIESEL", "92.85"), ("CNG", "89.50")]
    for k, (n, p) in enumerate(rows):
        y = 420 + k * 260
        d.rounded_rectangle([30, y - 100, W - 30, y + 100], 20, fill=(10, 10, 10))
        text(d, (W / 2, y - 50), n, en(70), (255, 255, 255))
        text(d, (W / 2, y + 40), p, en(110), (255, 60, 40))
    save(img, "pump_totem")


def hotel(i, h):
    m, e, small, bg, fg = h
    W, H = 2048, 512
    img = Image.new("RGB", (W, H), bg)
    d = ImageDraw.Draw(img)
    d.rectangle([12, 12, W - 12, H - 12], outline=fg, width=14)
    text(d, (W / 2, 150), m, fit(d, m, mr, 190, W - 200, "mr"), fg, "mm", "mr")
    text(d, (W / 2, 315), e, fit(d, e, en, 150, W - 200), fg)
    text(d, (W / 2, 430), small, fit(d, small, en, 76, W - 200), fg)
    save(img, f"hotel_{i}")


# the premium hotel halts where the buses stop for a meal (invented names)
HALTS = [
    ("सह्याद्री फूड प्लाझा", "SAHYADRI FOOD PLAZA", (24, 32, 44), (255, 190, 60)),
    ("राजगड हायवे रिट्रीट", "RAJGAD HIGHWAY RETREAT", (110, 22, 26), (255, 255, 255)),
    ("वरद फूड कोर्ट", "VARAD FOOD COURT", (14, 84, 70), (255, 236, 160)),
    ("संत्रा हायवे इन", "SANTRA HIGHWAY INN", (236, 112, 20), (255, 255, 255)),
]


def halt_art():
    for i, (m, e, bg, fg) in enumerate(HALTS):
        W, H = 2048, 320
        img = Image.new("RGB", (W, H), bg)
        d = ImageDraw.Draw(img)
        d.rectangle([0, H - 26, W, H], fill=fg)
        text(d, (W * 0.27, 135), m, fit(d, m, mr, 150, W * 0.5 - 60, "mr"), fg, "mm", "mr")
        text(d, (W * 0.74, 110), e, fit(d, e, en, 130, W * 0.48 - 40), fg)
        text(d, (W * 0.74, 225), "RESTAURANT  ·  REST ROOMS  ·  BUS HALT", fit(d, "RESTAURANT  ·  REST ROOMS  ·  BUS HALT", en, 62, W * 0.48 - 40), fg)
        d.line([(W / 2, 40), (W / 2, H - 60)], fill=fg, width=6)
        save(img, f"halt_fascia_{i}")
    # the pylon at the entrance: what the halt offers, Marathi over English
    W, H = 512, 1536
    img = gradient(W, H, (20, 26, 36), (8, 10, 14))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 330], fill=(255, 176, 40))
    text(d, (W / 2, 105), "अधिकृत", mr(96), (20, 20, 20), "mm", "mr")
    text(d, (W / 2, 205), "बस थांबा", mr(96), (20, 20, 20), "mm", "mr")
    text(d, (W / 2, 290), "AUTHORISED BUS HALT", fit(d, "AUTHORISED BUS HALT", en, 52, W - 40), (20, 20, 20))
    rows = [("भोजन", "MEALS", (255, 176, 40)), ("विश्रांती कक्ष", "REST ROOMS", (110, 190, 255)),
            ("स्वच्छतागृह", "TOILETS", (120, 220, 150)), ("बस पार्किंग", "BUS PARKING", (255, 255, 255))]
    for k, (mm, ee, c) in enumerate(rows):
        y = 470 + k * 255
        d.rounded_rectangle([30, y - 105, W - 30, y + 105], 24, outline=c, width=8)
        text(d, (W / 2, y - 35), mm, fit(d, mm, mr, 84, W - 90, "mr"), c, "mm", "mr")
        text(d, (W / 2, y + 55), ee, fit(d, ee, en, 64, W - 90), (255, 255, 255))
    save(img, "halt_totem")
    # the rest room block and the toilets
    for name, m, e, bg, fg in [("halt_rest", "चालक-वाहक विश्रांतीगृह", "DRIVERS' & CONDUCTORS' REST ROOMS", (30, 70, 130), (255, 255, 255)),
                               ("halt_wc", "स्वच्छतागृह", "TOILETS  ·  WASH ROOMS", (240, 240, 235), (20, 90, 60))]:
        W, H = 1536, 320
        img = Image.new("RGB", (W, H), bg)
        d = ImageDraw.Draw(img)
        d.rectangle([10, 10, W - 10, H - 10], outline=fg, width=10)
        text(d, (W / 2, 120), m, fit(d, m, mr, 130, W - 120, "mr"), fg, "mm", "mr")
        text(d, (W / 2, 245), e, fit(d, e, en, 90, W - 120), fg)
        save(img, name)


def direction_board(name, rows):
    """A green highway direction board: one row per way, an arrow, the Marathi and the English name."""
    W, H = 1700, 500
    img = Image.new("RGB", (W, H), (6, 104, 58))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([10, 10, W - 10, H - 10], 28, outline=(255, 255, 255), width=10)
    n = len(rows)
    for k, (arrow, m, e) in enumerate(rows):
        cy = H * (k + 0.5) / n
        ax = 120
        # the arrow: up (straight on / up the flyover) or up-left (keep left onto the service road / into the town)
        if arrow == "up":
            d.polygon([(ax, cy - 80), (ax - 55, cy - 15), (ax - 20, cy - 15), (ax - 20, cy + 75), (ax + 20, cy + 75), (ax + 20, cy - 15), (ax + 55, cy - 15)], fill=(255, 255, 255))
        elif arrow == "left":
            d.polygon([(ax - 70, cy - 70), (ax + 5, cy - 70), (ax - 20, cy - 45), (ax + 60, cy + 35), (ax + 35, cy + 60), (ax - 45, cy - 20), (ax - 70, cy + 5)], fill=(255, 255, 255))
        else:   # up and to the right
            d.polygon([(ax + 70, cy - 70), (ax - 5, cy - 70), (ax + 20, cy - 45), (ax - 60, cy + 35), (ax - 35, cy + 60), (ax + 45, cy - 20), (ax + 70, cy + 5)], fill=(255, 255, 255))
        text(d, (230, cy - 40), m, fit(d, m, mr, 92, W - 300, "mr"), (255, 255, 255), "lm", "mr")
        text(d, (230, cy + 48), e, fit(d, e, en, 76, W - 300), (255, 255, 255), "lm")
        if k < n - 1:
            d.line([(30, H * (k + 1) / n), (W - 30, H * (k + 1) / n)], fill=(255, 255, 255), width=6)
    save(img, name)


def main():
    direction_board("dir_flyover_service", [("up", "उड्डाणपूल", "FLYOVER - through traffic"), ("left", "सर्व्हिस रोड", "SERVICE ROAD - town")])
    direction_board("dir_flyover_town", [("right", "उड्डाणपूल", "FLYOVER - no stop"), ("up", "बस थांबा / शहर", "BUS STOP - town road")])
    for i, h in enumerate(HOARDINGS):
        hoarding(i, h)
    pump()
    for i, h in enumerate(HOTELS):
        hotel(i, h)
    halt_art()


if __name__ == "__main__":
    main()
