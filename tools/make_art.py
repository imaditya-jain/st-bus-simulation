#!/usr/bin/env python3
"""
Generates the game's 2D art that needs proper Marathi (Devanagari) text, which Unity's built-in text cannot shape:
  Map/     map_maharashtra.png (whole state), map_vidarbha.png (close-up of the routes)  - Natural Earth, public domain
  Town/    town_atlas.png + town_atlas_emit.png: building facades, shop fronts with Marathi/English signboards, houses
  Signs/   green direction plates, yellow warning boards, blue expressway boards, red bus-stand name boards
  DestBoards/  orange LED destination boards for the bus (loaded at run time from Resources)
Needs Pillow built with libraqm (complex text layout) and the Noto Sans Devanagari font (OFL).
Usage: python3 tools/make_art.py <output folder>     (the project copies the folder into Assets/_Game)
"""
import json, math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont, features

OUT = sys.argv[1] if len(sys.argv) > 1 else "Staging/Art"
HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
DEVA = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf"
DEVA_REG = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Regular.ttf"
LATIN = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")
LATIN_SEMI = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-SemiBold.ttf")
assert features.check("raqm"), "Pillow needs libraqm for Devanagari"
LAYOUT = ImageFont.Layout.RAQM

def font(path, size): return ImageFont.truetype(path, size, layout_engine=LAYOUT)
def mr(size, bold=True): return font(DEVA if bold else DEVA_REG, size)
def en(size, bold=True): return font(LATIN if bold else LATIN_SEMI, size)

def text_c(d, cx, cy, s, f, fill, lang=None):
    kw = {"language": lang} if lang else {}
    box = d.textbbox((0, 0), s, font=f, **kw)
    w, h = box[2] - box[0], box[3] - box[1]
    d.text((cx - w / 2 - box[0], cy - h / 2 - box[1]), s, font=f, fill=fill, **kw)
    return w

def fit(d, s, path_font, size, maxw, lang=None):
    """Largest font size (<= size) for which s fits maxw."""
    kw = {"language": lang} if lang else {}
    while size > 10:
        f = path_font(size)
        box = d.textbbox((0, 0), s, font=f, **kw)
        if box[2] - box[0] <= maxw: return f
        size -= 2
    return path_font(size)

def save(img, *parts):
    p = os.path.join(OUT, *parts)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    img.save(p, optimize=True)
    return p

# ----------------------------------------------------------------------------- places
PLACES = {  # id: (Marathi, English, lat, lon, kind)  kind 0 big city, 1 town / stop, 2 context
    "NAGPUR": ("नागपूर", "Nagpur", 21.146, 79.088, 0), "WARDHA": ("वर्धा", "Wardha", 20.745, 78.602, 0),
    "AMRAVATI": ("अमरावती", "Amravati", 20.932, 77.759, 0), "BUTIBORI": ("बुटीबोरी", "Butibori", 20.928, 79.007, 1),
    "SELOO": ("सेलू", "Seloo", 20.83, 78.71, 1), "KONDHALI": ("कोंढाळी", "Kondhali", 21.150, 78.620, 1),
    "KARANJA": ("कारंजा (लाड)", "Karanja (Lad)", 20.482, 77.489, 1), "TALEGAON": ("तळेगाव", "Talegaon", 21.104, 78.203, 1),
    "JALNA": ("जालना", "Jalna", 19.841, 75.886, 0), "MEHKAR": ("मेहकर", "Mehkar", 20.150, 76.570, 1),
    "IGATPURI": ("इगतपुरी", "Igatpuri", 19.695, 73.563, 1), "THANE": ("ठाणे", "Thane", 19.186, 72.976, 0),
    "KASARA": ("कसारा", "Kasara", 19.636, 73.476, 2), "BHIWANDI": ("भिवंडी", "Bhiwandi", 19.296, 73.063, 2),
    "KALYAN": ("कल्याण", "Kalyan", 19.243, 73.130, 2), "MURBAD": ("मुरबाड", "Murbad", 19.254, 73.389, 2),
    "AHMEDNAGAR": ("अहिल्यानगर", "Ahilyanagar", 19.095, 74.749, 2), "KOPARGAON": ("कोपरगाव", "Kopargaon", 19.883, 74.477, 2),
    "PULGAON": ("पुलगाव", "Pulgaon", 20.725, 78.320, 1), "DHAMANGAON": ("धामणगाव", "Dhamangaon", 20.790, 78.130, 1),
    "HINGANGHAT": ("हिंगणघाट", "Hinganghat", 20.548, 78.841, 1), "KATOL": ("काटोल", "Katol", 21.270, 78.585, 2),
    "ARVI": ("आर्वी", "Arvi", 20.990, 78.230, 2), "UMRED": ("उमरेड", "Umred", 20.850, 79.330, 2),
    "MUMBAI": ("मुंबई", "Mumbai", 19.076, 72.878, 0), "PUNE": ("पुणे", "Pune", 18.501, 73.859, 0),
    "NASHIK": ("नाशिक", "Nashik", 19.997, 73.790, 0), "SAMBHAJINAGAR": ("छ. संभाजीनगर", "Chh. Sambhajinagar", 19.876, 75.343, 0),
    "KOLHAPUR": ("कोल्हापूर", "Kolhapur", 16.705, 74.243, 0), "SOLAPUR": ("सोलापूर", "Solapur", 17.660, 75.906, 0),
    "NANDED": ("नांदेड", "Nanded", 19.138, 77.321, 0), "AKOLA": ("अकोला", "Akola", 20.702, 77.008, 0),
    "CHANDRAPUR": ("चंद्रपूर", "Chandrapur", 19.962, 79.296, 0), "YAVATMAL": ("यवतमाळ", "Yavatmal", 20.389, 78.120, 0),
    "JALGAON": ("जळगाव", "Jalgaon", 21.004, 75.563, 0), "LATUR": ("लातूर", "Latur", 18.401, 76.560, 2),
    "SATARA": ("सातारा", "Satara", 17.680, 74.018, 2), "RATNAGIRI": ("रत्नागिरी", "Ratnagiri", 16.994, 73.300, 2),
    "GONDIA": ("गोंदिया", "Gondia", 21.460, 80.192, 0), "SHIRDI": ("शिर्डी", "Shirdi", 19.766, 74.477, 1),
    "SANGLI": ("सांगली", "Sangli", 16.852, 74.581, 2), "BHANDARA": ("भंडारा", "Bhandara", 21.167, 79.650, 0),
    "KARANJA_GHADGE": ("कारंजा (घाडगे)", "Karanja (Ghadge)", 21.163, 78.410, 1), "JAM": ("जाम", "Jam", 20.66, 78.88, 1),
    "BADNERA": ("बडनेरा", "Badnera", 20.856, 77.733, 1), "MURTIZAPUR": ("मूर्तिजापूर", "Murtizapur", 20.735, 77.370, 1),
    "WASHIM": ("वाशिम", "Washim", 20.103, 77.135, 0), "MANGRULPIR": ("मंगरूळपीर", "Mangrulpir", 20.315, 77.343, 1),
    "MANORA": ("मानोरा", "Manora", 20.219, 77.556, 1), "MALEGAON": ("मालेगाव", "Malegaon", 20.237, 77.000, 1),
    "RISOD": ("रिसोड", "Risod", 19.978, 76.790, 1), "MEDSHI": ("मेडशी", "Medshi", 20.327, 76.942, 2),
    "PARATWADA": ("परतवाडा", "Paratwada", 21.299, 77.517, 1), "CHIKHALDARA": ("चिखलदरा", "Chikhaldara", 21.402, 77.329, 1),
    "LONAVALA": ("लोणावळा", "Lonavala", 18.755, 73.402, 1), "KHOPOLI": ("खोपोली", "Khopoli", 18.788, 73.344, 1),
    "KHANDALA": ("खंडाळा", "Khandala", 18.756, 73.375, 2), "TALEGAON_DABHADE": ("तळेगाव दाभाडे", "Talegaon Dabhade", 18.734, 73.673, 1),
    "BULDHANA": ("बुलढाणा", "Buldhana", 20.531, 76.184, 0), "GADCHIROLI": ("गडचिरोली", "Gadchiroli", 20.180, 79.995, 0),
    "ACHALPUR": ("अचलपूर", "Achalpur", 21.257, 77.510, 2), "DARYAPUR": ("दर्यापूर", "Daryapur", 20.928, 77.326, 2),
    "PUSAD": ("पुसद", "Pusad", 19.913, 77.575, 2), "KHAMGAON": ("खामगाव", "Khamgaon", 20.708, 76.565, 2),
    "BALLARPUR": ("बल्लारपूर", "Ballarpur", 19.846, 79.348, 2),
}

# ----------------------------------------------------------------------------- maps
MAP = json.load(open(os.path.join(HERE, "data/maharashtra_map.json")))

class Proj:
    def __init__(self, lon0, lon1, lat0, lat1, width):
        self.lon0, self.lon1, self.lat0, self.lat1 = lon0, lon1, lat0, lat1
        self.kx = width / (lon1 - lon0)
        self.ky = self.kx / math.cos(math.radians((lat0 + lat1) / 2))
        self.w, self.h = width, int(round((lat1 - lat0) * self.ky))
    def __call__(self, lon, lat): return ((lon - self.lon0) * self.kx, (self.lat1 - lat) * self.ky)

def draw_map(proj, ss, show_regions, labels, highlight=None, rivers=True, zoom=False, label_scale=1.0):
    W, H = proj.w * ss, proj.h * ss
    sea = (9, 26, 40)
    img = Image.new("RGB", (W, H), sea)
    # soft vertical gradient on the sea
    grad = Image.linear_gradient("L").resize((W, H))
    img = Image.composite(Image.new("RGB", (W, H), (12, 34, 52)), img, grad)
    d = ImageDraw.Draw(img)
    P = lambda lon, lat: tuple(v * ss for v in proj(lon, lat))
    for name, rings in MAP["neighbours"].items():
        for r in rings:
            d.polygon([P(*p) for p in r], fill=(24, 31, 40), outline=(52, 62, 74))
    land = Image.new("L", (W, H), 0)
    ld = ImageDraw.Draw(land)
    for r in MAP["maharashtra"]: ld.polygon([P(*p) for p in r], fill=255)
    # land: warm olive with a little noise, darker towards the coast
    rnd = random.Random(3)
    base = Image.new("RGB", (W, H), (44, 64, 50) if not zoom else (58, 78, 56))
    noise = Image.effect_noise((W // 8, H // 8), 22).resize((W, H), Image.BILINEAR)
    base = Image.composite(Image.new("RGB", (W, H), (66, 86, 60) if not zoom else (80, 98, 66)), base, noise)
    if zoom:
        # patchwork of fields (cotton, soybean, fallow) seen from above
        pal = [(74, 96, 58), (92, 108, 62), (104, 96, 66), (82, 104, 70), (66, 86, 56), (112, 104, 74), (88, 90, 60)]
        small = Image.new("RGB", (W // (34 * ss), H // (28 * ss)))
        sp = small.load()
        for yy in range(small.size[1]):
            for xx in range(small.size[0]): sp[xx, yy] = pal[rnd.randrange(len(pal))]
        fields = small.rotate(8, resample=Image.NEAREST, expand=False, fillcolor=pal[0]).resize((W, H), Image.NEAREST).filter(ImageFilter.GaussianBlur(2.5 * ss))
        base = Image.blend(base, fields, 0.55)
    img.paste(base, (0, 0), land)
    # glow along the state border
    if not zoom:
        edge = land.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.GaussianBlur(6 * ss))
        img = Image.composite(Image.new("RGB", (W, H), (255, 190, 40)), img, edge.point(lambda v: min(255, v * 2)))
    d = ImageDraw.Draw(img)
    if not zoom:
        for r in MAP["maharashtra"]: d.line([P(*p) for p in r] + [P(*r[0])], fill=(255, 196, 46), width=3 * ss)
    if rivers:
        for rv in MAP["rivers"]:
            for line in rv["lines"]:
                d.line([P(*p) for p in line], fill=(70, 140, 200), width=(3 if zoom else 2) * ss)
    if zoom and False:
        # the Wardha river (approximate course) and minor roads for context
        wr = [(78.02, 21.40), (78.10, 21.22), (78.22, 21.05), (78.28, 20.88), (78.32, 20.73), (78.44, 20.62), (78.56, 20.55)]
        d.line([P(*p) for p in wr], fill=(70, 140, 200), width=7 * ss, joint="curve")
        text_c(d, *P(78.17, 21.17), "वर्धा नदी", mr(22 * ss), (120, 180, 230), "mr")
        for a, b in [("NAGPUR", "KATOL"), ("WARDHA", "HINGANGHAT"), ("NAGPUR", "UMRED"), ("KATOL", "KONDHALI")]:
            pa, pb = PLACES[a], PLACES[b]
            d.line([P(pa[3], pa[2]), P(pb[3], pb[2])], fill=(150, 150, 130), width=3 * ss)
    if highlight:
        (lo0, la0, lo1, la1) = highlight
        a, b = P(lo0, la1), P(lo1, la0)
        for k in range(0, int(b[0] - a[0]), 24 * ss):
            d.line([(a[0] + k, a[1]), (min(a[0] + k + 12 * ss, b[0]), a[1])], fill=(255, 196, 46), width=3 * ss)
            d.line([(a[0] + k, b[1]), (min(a[0] + k + 12 * ss, b[0]), b[1])], fill=(255, 196, 46), width=3 * ss)
        for k in range(0, int(b[1] - a[1]), 24 * ss):
            d.line([(a[0], a[1] + k), (a[0], min(a[1] + k + 12 * ss, b[1]))], fill=(255, 196, 46), width=3 * ss)
            d.line([(b[0], a[1] + k), (b[0], min(a[1] + k + 12 * ss, b[1]))], fill=(255, 196, 46), width=3 * ss)
    for pid in labels:
        m, e, lat, lon, kind = PLACES[pid]
        x, y = P(lon, lat)
        if x < 0 or y < 0 or x > W or y > H: continue
        zs = (1.35 if zoom else 1) * label_scale
        r = (9 if kind == 0 else 6 if kind == 1 else 5) * ss * (1.3 if zoom else 1) * max(0.8, label_scale)
        d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 255, 255) if kind != 2 else (190, 196, 204), outline=(10, 14, 20), width=2 * ss)
        fe = en(int((40 if kind == 0 else 32 if kind == 1 else 28) * ss * zs))
        fm = mr(int((26 if kind == 0 else 22 if kind == 1 else 20) * ss * zs))
        col = (255, 255, 255) if kind != 2 else (200, 206, 214)
        dx = r + 8 * ss
        d.text((x + dx + 2 * ss, y - 30 * ss * zs + 2 * ss), e, font=fe, fill=(0, 0, 0))
        d.text((x + dx, y - 30 * ss * zs), e, font=fe, fill=col)
        d.text((x + dx, y + 12 * ss * zs * 1.1), m, font=fm, fill=(255, 205, 90) if kind != 2 else (200, 180, 120), language="mr")
    return img.resize((proj.w, proj.h), Image.LANCZOS)

def make_maps():
    full = Proj(72.2, 81.2, 15.4, 22.4, 1600)
    vid = (75.9, 18.9, 80.9, 21.9)            # all of Vidarbha: Buldhana to Gondia, Gadchiroli to Melghat
    img = draw_map(full, 2, True, [k for k, v in PLACES.items() if v[4] == 0 or k in ("SHIRDI", "SATARA", "RATNAGIRI", "GONDIA", "LATUR", "YAVATMAL")], highlight=vid)
    d = ImageDraw.Draw(img)
    text_c(d, 1300, 1080, "महाराष्ट्र", mr(90), (255, 196, 46), "mr")
    text_c(d, 1300, 1170, "MAHARASHTRA", en(64), (255, 255, 255))
    sea = Image.new("RGBA", (420, 60), (0, 0, 0, 0))
    text_c(ImageDraw.Draw(sea), 210, 30, "ARABIAN SEA", en(34, False), (90, 150, 200))
    img.paste(sea.rotate(90, expand=True), (8, 820), sea.rotate(90, expand=True))
    save(img, "Map", "map_maharashtra.png")
    zp = Proj(vid[0], vid[2], vid[1], vid[3], 1600)
    skip = ("MEDSHI", "KHANDALA", "JAM", "BADNERA", "ACHALPUR", "KATOL", "UMRED")
    zimg = draw_map(zp, 2, True, [k for k, v in PLACES.items() if vid[0] < v[3] < vid[2] and vid[1] < v[2] < vid[3] and k not in skip], rivers=True, zoom=True, label_scale=0.62)
    d = ImageDraw.Draw(zimg)
    text_c(d, 1440, 960, "विदर्भ", mr(64), (255, 196, 46), "mr")
    text_c(d, 1440, 1015, "VIDARBHA", en(40), (255, 255, 255))
    save(zimg, "Map", "map_vidarbha.png")
    pp = Proj(73.2, 74.05, 18.42, 18.92, 1200)
    pimg = draw_map(pp, 2, True, [k for k, v in PLACES.items() if 73.2 < v[3] < 74.05 and 18.42 < v[2] < 18.92], rivers=True, zoom=True)
    d = ImageDraw.Draw(pimg)
    text_c(d, 1030, 640, "पुणे परिसर", mr(46), (255, 196, 46), "mr")
    text_c(d, 1030, 682, "PUNE REGION", en(30), (255, 255, 255))
    save(pimg, "Map", "map_pune.png")
    return {"full": [full.lon0, full.lon1, full.lat0, full.lat1, full.w, full.h], "zoom": [zp.lon0, zp.lon1, zp.lat0, zp.lat1, zp.w, zp.h],
            "pune": [pp.lon0, pp.lon1, pp.lat0, pp.lat1, pp.w, pp.h]}

# ----------------------------------------------------------------------------- town atlas
CELL, PAD = 256, 6
SHOPS = [
    ("श्री गणेश किराणा", "SHREE GANESH KIRANA", (200, 40, 30)), ("साई मेडिकल", "SAI MEDICAL", (20, 120, 60)),
    ("महालक्ष्मी ज्वेलर्स", "MAHALAXMI JEWELLERS", (150, 20, 60)), ("अमृत चहा", "AMRUT TEA", (230, 120, 20)),
    ("साई मोबाईल", "SAI MOBILE", (30, 70, 170)), ("हॉटेल प्रसाद", "HOTEL PRASAD", (190, 30, 30)),
    ("बालाजी हार्डवेअर", "BALAJI HARDWARE", (40, 40, 45)), ("पाटील कापड केंद्र", "PATIL CLOTH CENTRE", (110, 40, 140)),
    ("वडापाव सेंटर", "VADAPAV CENTRE", (240, 170, 20)), ("जय भवानी स्वीट्स", "JAI BHAVANI SWEETS", (220, 80, 20)),
    ("मराठा बँक", "MARATHA BANK", (20, 60, 120)), ("ओम ऑटो पार्ट्स", "OM AUTO PARTS", (60, 60, 70)),
    ("विठ्ठल भांडार", "VITTHAL BHANDAR", (160, 90, 20)), ("न्यू इंडिया टेलर्स", "NEW INDIA TAILORS", (20, 110, 110)),
    ("शिवाजी पुस्तकालय", "SHIVAJI BOOK DEPOT", (130, 30, 30)), ("गजानन फर्निचर", "GAJANAN FURNITURE", (90, 55, 25)),
]
WALLS = [(232, 222, 196), (196, 218, 232), (238, 200, 200), (240, 226, 160), (245, 245, 240), (226, 180, 120),
         (190, 190, 186), (196, 226, 190), (230, 190, 220), (210, 200, 230), (250, 215, 170), (180, 210, 210),
         (225, 225, 210), (200, 170, 150), (240, 240, 200), (170, 190, 220)]

def cell_box(col, row): return (col * CELL + PAD, row * CELL + PAD, (col + 1) * CELL - PAD, (row + 1) * CELL - PAD)

def grime(d, box, rnd, amount=40):
    """Rain streaks and weathering under sills: faint, wide, a few per cell."""
    x0, y0, x1, y1 = box
    for _ in range(max(3, amount // 6)):
        x = rnd.randint(x0, x1 - 8); y = rnd.randint(y0, y1 - 10)
        d.line([(x, y), (x, min(y1, y + rnd.randint(30, 120)))], fill=(40, 30, 20, rnd.randint(8, 18)), width=rnd.randint(4, 10))

def make_town():
    rnd = random.Random(11)
    A = Image.new("RGB", (CELL * 8, CELL * 8), (128, 128, 128))          # RGB + an RGBA drawing context = soft blended dirt
    E = Image.new("RGB", (CELL * 8, CELL * 8), (0, 0, 0))
    d = ImageDraw.Draw(A, "RGBA"); de = ImageDraw.Draw(E)
    # rows 0-1: upper-floor bays (two windows, sill, grille, sometimes an AC box or a balcony rail)
    for k in range(16):
        col, row = k % 8, k // 8
        x0, y0, x1, y1 = cell_box(col, row)
        wall = WALLS[k]
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=wall + (255,))
        d.rectangle([x0 - PAD, y1 - 10, x1 + PAD, y1 + PAD], fill=tuple(int(c * 0.8) for c in wall) + (255,))   # floor band
        for wx in (0, 1):
            ax = x0 + 26 + wx * 118; ay = y0 + 50
            d.rectangle([ax - 6, ay - 6, ax + 86, ay + 126], fill=tuple(int(c * 0.75) for c in wall) + (255,))
            glass = (40, 56, 70) if rnd.random() < 0.7 else (70, 90, 100)
            d.rectangle([ax, ay, ax + 80, ay + 120], fill=glass + (255,))
            for gx in range(ax + 10, ax + 80, 14): d.line([(gx, ay), (gx, ay + 120)], fill=(30, 30, 30, 200), width=2)   # grille
            d.rectangle([ax - 8, ay + 124, ax + 88, ay + 132], fill=(200, 200, 196, 255))                             # sill
            if rnd.random() < 0.55:
                de.rectangle([ax, ay, ax + 80, ay + 120], fill=(255, 210, 140) if rnd.random() < 0.7 else (200, 230, 255))
        if k % 3 == 0:
            d.rectangle([x0 + 150, y0 + 190, x0 + 210, y0 + 228], fill=(225, 225, 225, 255))                          # AC unit
            d.ellipse([x0 + 160, y0 + 196, x0 + 186, y0 + 222], fill=(120, 120, 120, 255))
        if k % 4 == 1:
            for bx in range(x0, x1, 12): d.line([(bx, y1 - 70), (bx, y1 - 14)], fill=(50, 50, 50, 255), width=3)     # balcony rail
            d.line([(x0, y1 - 70), (x1, y1 - 70)], fill=(50, 50, 50, 255), width=5)
        grime(d, (x0, y0, x1, y1), rnd)
    # rows 2-3: shop fronts with signboards
    for k, (m, e, colr) in enumerate(SHOPS):
        col, row = k % 8, 2 + k // 8
        x0, y0, x1, y1 = cell_box(col, row)
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=WALLS[(k + 5) % 16] + (255,))
        d.rectangle([x0, y0 + 4, x1, y0 + 78], fill=colr + (255,))                                                  # signboard
        fm = fit(d, m, lambda s: mr(s), 40, x1 - x0 - 16, "mr")
        text_c(d, (x0 + x1) / 2, y0 + 30, m, fm, (255, 255, 255), "mr")
        fe = fit(d, e, lambda s: en(s), 26, x1 - x0 - 16)
        text_c(d, (x0 + x1) / 2, y0 + 64, e, fe, (255, 240, 200))
        # the board's night glow is the board itself, lettering and all (a backlit sign; a flat colour block had hidden
        # the shop's name after dark): pasted below, once its grime is on
        # shop opening: shutter half up, dark interior with shelves and goods
        d.rectangle([x0 + 10, y0 + 92, x1 - 10, y1], fill=(34, 30, 28, 255))
        for sy in range(y0 + 112, y1 - 10, 26):
            d.line([(x0 + 16, sy), (x1 - 16, sy)], fill=(90, 70, 50, 255), width=4)
            for gx in range(x0 + 20, x1 - 20, 18):
                d.rectangle([gx, sy - 18, gx + 12, sy - 2], fill=(rnd.randint(80, 240), rnd.randint(60, 200), rnd.randint(40, 180), 255))
        sh = y0 + 92 + rnd.randint(20, 50)
        for ly in range(y0 + 92, sh, 6): d.line([(x0 + 10, ly), (x1 - 10, ly)], fill=(150, 152, 156, 255), width=4)
        de.rectangle([x0 + 10, sh, x1 - 10, y1], fill=(120, 95, 60))                                                # lit shop at night
        grime(d, (x0, y0, x1, y1), rnd, 20)
        E.paste(A.crop((x0, y0 + 4, x1 + 1, y0 + 79)), (x0, y0 + 4))                                                 # lit signboard
    # row 4: plain side walls, row 5: roofs (concrete terrace, tin, parapet, water tank top, tiles)
    for k in range(8):
        x0, y0, x1, y1 = cell_box(k, 4)
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=WALLS[k * 2] + (255,))
        grime(d, (x0, y0, x1, y1), rnd, 60)
        x0, y0, x1, y1 = cell_box(k, 5)
        roof = [(150, 150, 146), (120, 124, 130), (170, 160, 150), (110, 60, 40), (140, 140, 136), (100, 104, 112), (160, 150, 130), (125, 70, 50)][k]
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=roof + (255,))
        if k in (1, 5):
            for ly in range(y0, y1, 16): d.line([(x0, ly), (x1, ly)], fill=tuple(int(c * 0.8) for c in roof) + (255,), width=6)   # corrugated tin
        if k in (3, 7):
            for ly in range(y0, y1, 22):
                for lx in range(x0 + (ly // 22 % 2) * 14, x1, 28): d.arc([lx, ly, lx + 28, ly + 26], 0, 180, fill=(80, 40, 25, 255), width=3)   # clay tiles
        grime(d, (x0, y0, x1, y1), rnd, 30)
    # row 6: village houses (door, window, a little verandah shade)
    for k in range(8):
        x0, y0, x1, y1 = cell_box(k, 6)
        wall = [(214, 190, 150), (180, 200, 220), (230, 210, 170), (200, 170, 140), (220, 220, 210), (190, 150, 120), (240, 220, 190), (170, 190, 170)][k]
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=wall + (255,))
        d.rectangle([x0, y1 - 30, x1, y1], fill=(120, 110, 100, 255))                                               # plinth
        d.rectangle([x0 + 30, y0 + 70, x0 + 100, y1 - 30], fill=(90, 55, 30, 255))                                  # door
        d.line([(x0 + 65, y0 + 70), (x0 + 65, y1 - 30)], fill=(60, 35, 20, 255), width=3)
        d.rectangle([x0 + 140, y0 + 90, x0 + 210, y0 + 160], fill=(40, 50, 60, 255))                                 # window
        for gx in range(x0 + 148, x0 + 210, 12): d.line([(gx, y0 + 90), (gx, y0 + 160)], fill=(20, 20, 20, 255), width=2)
        if rnd.random() < 0.6: de.rectangle([x0 + 140, y0 + 90, x0 + 210, y0 + 160], fill=(255, 190, 110))
        if k % 2 == 0:
            d.text((x0 + 120, y0 + 20), "॥ श्री ॥", font=mr(26), fill=(170, 40, 20), language="mr")                  # painted blessing
        grime(d, (x0, y0, x1, y1), rnd, 50)
    # row 7: special buildings
    specials = [("मंदिर", "", (240, 140, 40)), ("पेट्रोल पंप", "PETROL PUMP", (20, 90, 160)), ("बँक", "BANK", (20, 60, 120)),
                ("शाळा", "SCHOOL", (160, 40, 40)), ("रुग्णालय", "HOSPITAL", (200, 30, 30)), ("ग्रामपंचायत", "GRAM PANCHAYAT", (40, 110, 60)),
                ("पोलीस ठाणे", "POLICE STATION", (30, 40, 90)), ("चित्रपटगृह", "CINEMA", (110, 20, 90))]
    for k, (m, e, colr) in enumerate(specials):
        x0, y0, x1, y1 = cell_box(k, 7)
        d.rectangle([x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD], fill=(236, 232, 222, 255) if k else (250, 170, 70, 255))
        d.rectangle([x0, y0 + 6, x1, y0 + 92], fill=colr + (255,))
        text_c(d, (x0 + x1) / 2, y0 + 36, m, fit(d, m, lambda s: mr(s), 44, x1 - x0 - 12, "mr"), (255, 255, 255), "mr")
        if e: text_c(d, (x0 + x1) / 2, y0 + 76, e, fit(d, e, lambda s: en(s), 26, x1 - x0 - 12), (255, 240, 200))
        E.paste(A.crop((x0, y0 + 6, x1 + 1, y0 + 93)), (x0, y0 + 6))                                                 # lit board, lettering too
        if k == 0:   # temple: arch doorway, bells
            d.pieslice([x0 + 70, y0 + 110, x1 - 70, y0 + 230], 180, 360, fill=(120, 40, 20, 255))
            d.rectangle([x0 + 70, y0 + 170, x1 - 70, y1], fill=(120, 40, 20, 255))
        else:
            d.rectangle([x0 + 20, y0 + 120, x1 - 20, y1 - 8], fill=(50, 60, 70, 255))
            for gx in range(x0 + 20, x1 - 20, 36): d.line([(gx, y0 + 120), (gx, y1 - 8)], fill=(220, 220, 220, 255), width=4)
            de.rectangle([x0 + 22, y0 + 122, x1 - 22, y1 - 10], fill=(150, 130, 90))
    save(A, "Town", "town_atlas.png")
    save(E, "Town", "town_atlas_emit.png")

# ----------------------------------------------------------------------------- signs
def plate(pid, out_name=None):
    m, e = PLACES[pid][0], PLACES[pid][1].upper()
    W, H = 768, 300
    img = Image.new("RGB", (W, H), (6, 104, 58)); d = ImageDraw.Draw(img)
    d.rounded_rectangle([10, 10, W - 10, H - 10], 22, outline=(255, 255, 255), width=8)
    text_c(d, W / 2, 105, m, fit(d, m, lambda s: mr(s), 120, W - 80, "mr"), (255, 255, 255), "mr")
    text_c(d, W / 2, 222, e, fit(d, e, lambda s: en(s), 96, W - 80), (255, 255, 255))
    save(img, "Signs", (out_name or "plate_" + pid) + ".png")

def board(name, m, e, bg, fg, W=768, H=420, border=None):
    img = Image.new("RGB", (W, H), bg); d = ImageDraw.Draw(img)
    d.rounded_rectangle([10, 10, W - 10, H - 10], 26, outline=border or fg, width=10)
    lines = 2 if e else 1
    text_c(d, W / 2, H * (0.36 if lines == 2 else 0.5), m, fit(d, m, lambda s: mr(s), 130, W - 90, "mr"), fg, "mr")
    if e: text_c(d, W / 2, H * 0.74, e, fit(d, e, lambda s: en(s), 100, W - 90), fg)
    save(img, "Signs", name + ".png")

def lane_limits():
    """The Samruddhi lane-wise speed limit board (one panel over each lane of a carriageway, as the driver sees it):
    left lane 80 (heavy vehicles), middle lane 100 (buses and cars), right lane by the median 120 (cars)."""
    W, H = 2048, 600
    img = Image.new("RGB", (W, H), (16, 64, 150)); d = ImageDraw.Draw(img)
    d.rounded_rectangle([8, 8, W - 8, H - 8], 26, outline=(255, 255, 255), width=10)
    text_c(d, W * 0.3, 62, "वेग मर्यादा (कि.मी. प्रति तास)", mr(60), (255, 255, 255), "mr")       # each script in its own font
    text_c(d, W * 0.74, 60, "SPEED LIMIT  km/h", en(64), (255, 255, 255))
    d.line([(30, 112), (W - 30, 112)], fill=(255, 255, 255), width=6)
    panels = [(80, "अवजड वाहने", "HEAVY VEHICLES"), (100, "बस व कार", "BUS & CAR"), (120, "कार", "CARS")]
    pw = W / 3
    for k, (kmh, m_, e_) in enumerate(panels):
        cx = pw * (k + 0.5)
        if k > 0: d.line([(pw * k, 112), (pw * k, H - 30)], fill=(255, 255, 255), width=6)
        r = 150; cy = 280
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(255, 255, 255))
        d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(206, 20, 24), width=30)
        text_c(d, cx, cy + 6, str(kmh), en(170 if kmh < 100 else 140), (10, 10, 10))
        text_c(d, cx, 488, m_, fit(d, m_, lambda s: mr(s), 62, pw - 70, "mr"), (255, 255, 255), "mr")
        text_c(d, cx, 552, e_, fit(d, e_, lambda s: en(s), 56, pw - 70), (255, 236, 180))
    save(img, "Signs", "gantry_lanes.png")

def stand_board(pid, m, e):
    W, H = 2048, 300
    img = Image.new("RGB", (W, H), (170, 24, 20)); d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 18], fill=(255, 190, 30)); d.rectangle([0, H - 18, W, H], fill=(255, 190, 30))
    text_c(d, W / 2, 112, m, fit(d, m, lambda s: mr(s), 120, W - 120, "mr"), (255, 255, 255), "mr")
    text_c(d, W / 2, 228, e, fit(d, e, lambda s: en(s), 84, W - 120), (255, 236, 180))
    save(img, "Signs", "stand_" + pid + ".png")

def dest_board(pid):
    m = PLACES[pid][0] if pid in PLACES else pid
    W, H = 1024, 192
    img = Image.new("RGB", (W, H), (8, 6, 4)); d = ImageDraw.Draw(img)
    text_c(d, W / 2, H / 2 + 4, m, fit(d, m, lambda s: mr(s), 150, W - 60, "mr"), (255, 150, 20), "mr")
    # LED look: dark grid between the dots
    for x in range(0, W, 6): d.line([(x, 0), (x, H)], fill=(0, 0, 0), width=2)
    for y in range(0, H, 6): d.line([(0, y), (W, y)], fill=(0, 0, 0), width=2)
    save(img, "DestBoards", pid + ".png")

def make_signs():
    for pid in PLACES: plate(pid)
    board("warn_breaker", "गतिरोधक", "SPEED BREAKER", (255, 196, 20), (10, 10, 10))
    board("warn_bridge", "पुढे पूल", "BRIDGE AHEAD", (255, 196, 20), (10, 10, 10))
    board("warn_busstop", "बस थांबा", "BUS STOP", (255, 196, 20), (10, 10, 10))
    board("warn_slow", "हळू चला", "GO SLOW", (255, 196, 20), (10, 10, 10))
    board("warn_curve", "पुढे वळण", "CURVE AHEAD", (255, 196, 20), (10, 10, 10))
    board("warn_village", "गाव जवळ", "VILLAGE AHEAD", (255, 196, 20), (10, 10, 10))
    board("welcome", "आपले स्वागत आहे", "WELCOME", (6, 104, 58), (255, 255, 255))
    board("gantry_samruddhi", "समृद्धी महामार्ग", "SAMRUDDHI MAHAMARG", (16, 64, 150), (255, 255, 255), 1280, 360)
    board("gantry_limit", "बस वेग मर्यादा 80", "BUS SPEED LIMIT 80", (16, 64, 150), (255, 255, 255), 1280, 360)
    lane_limits()
    board("nh53", "राष्ट्रीय महामार्ग 53", "NATIONAL HIGHWAY 53", (6, 104, 58), (255, 255, 255), 1280, 360)
    board("thank_you", "धन्यवाद, पुन्हा भेटू", "THANK YOU, VISIT AGAIN", (6, 104, 58), (255, 255, 255), 1024, 360)
    board("warn_ghat", "घाट रस्ता", "GHAT ROAD", (255, 196, 20), (10, 10, 10))
    board("nh44", "राष्ट्रीय महामार्ग 44", "NATIONAL HIGHWAY 44", (6, 104, 58), (255, 255, 255), 1280, 360)
    board("work_construction", "बांधकाम चालू आहे", "CONSTRUCTION WORK", (16, 64, 150), (255, 255, 255), 1024, 560)
    board("work_road", "काम चालू आहे", "ROAD WORK AHEAD", (255, 196, 20), (10, 10, 10))
    for sid, m_, e_ in [("HINGANGHAT", "हिंगणघाट बस स्थानक", "HINGANGHAT BUS STAND"), ("AKOLA", "अकोला बस स्थानक", "AKOLA BUS STAND"),
                        ("WASHIM", "वाशिम बस स्थानक", "WASHIM BUS STAND"), ("KARANJA", "कारंजा (लाड) बस स्थानक", "KARANJA LAD BUS STAND"),
                        ("RISOD", "रिसोड बस स्थानक", "RISOD BUS STAND"), ("MANORA", "मानोरा बस स्थानक", "MANORA BUS STAND"),
                        ("CHIKHALDARA", "चिखलदरा बस स्थानक", "CHIKHALDARA BUS STAND"), ("PUNE", "स्वारगेट बस स्थानक, पुणे", "SWARGATE BUS STAND, PUNE"),
                        ("KHOPOLI", "खोपोली बस स्थानक", "KHOPOLI BUS STAND")]:
        stand_board(sid, m_, e_)
    stand_board("NAGPUR", "गणेशपेठ बस स्थानक, नागपूर", "GANESHPETH BUS STAND, NAGPUR")
    stand_board("WARDHA", "वर्धा बस स्थानक", "WARDHA BUS STAND")
    stand_board("JALNA", "जालना बस स्थानक", "JALNA BUS STAND")
    stand_board("SAMBHAJINAGAR", "मध्यवर्ती बस स्थानक, छ. संभाजीनगर", "CENTRAL BUS STAND, CHH. SAMBHAJINAGAR")
    stand_board("SHIRDI", "शिर्डी बस स्थानक", "SHIRDI BUS STAND")
    stand_board("IGATPURI", "इगतपुरी बस स्थानक", "IGATPURI BUS STAND")
    stand_board("THANE", "खोपट बस स्थानक, ठाणे", "KHOPAT BUS STAND, THANE")
    stand_board("AMRAVATI", "अमरावती बस स्थानक", "AMRAVATI BUS STAND")
    for pid in PLACES: dest_board(pid)

def make_tiles():
    """Tiling textures for the real cities' plain walls (4 colours) and roofs: one bay (4 m) by one floor (3 m)."""
    rnd = random.Random(5)
    # eight modern wall styles, one bay (4 m) by one floor (3 m) each, 512 x 512; the bottom fifth of every tile is the
    # floor's slab band (the parapets and plinths show only that), the window or glass above it
    S = 512
    BAND = int(S * 0.8)            # y where the slab band starts

    def glass(d, box, tint, frame, mullions=0, sky=True):
        x0, y0, x1, y1 = box
        for y in range(y0, y1):
            t = (y - y0) / max(1, y1 - y0)
            c = tuple(int(tint[i] * (0.75 + 0.45 * (1 - t)) if sky else tint[i]) for i in range(3))
            d.line([(x0, y), (x1, y)], fill=c)
        # a soft reflection streak
        d.polygon([(x0 + (x1 - x0) * 0.15, y0), (x0 + (x1 - x0) * 0.32, y0), (x0 + (x1 - x0) * 0.12, y1), (x0, y1), (x0, y1 - 1)], fill=(255, 255, 255, 26))
        d.rectangle(box, outline=frame, width=6)
        for k in range(1, mullions + 1):
            mx = x0 + (x1 - x0) * k / (mullions + 1)
            d.line([(mx, y0), (mx, y1)], fill=frame, width=6)

    def band(d, colour, edge=None):
        d.rectangle([0, BAND, S, S], fill=colour)
        d.line([(0, BAND), (S, BAND)], fill=edge or tuple(int(c * 0.8) for c in colour), width=5)

    def ac(d, x, y):
        d.rectangle([x, y, x + 74, y + 48], fill=(232, 232, 228), outline=(150, 150, 150), width=3)
        d.ellipse([x + 30, y + 8, x + 64, y + 42], outline=(120, 120, 120), width=3)

    def weather(img, d, n=14):
        for _ in range(n):
            x = rnd.randint(0, S - 10); y = rnd.randint(0, BAND - 40)
            d.line([(x, y), (x, y + rnd.randint(30, 110))], fill=(40, 34, 28, 12), width=rnd.randint(6, 14))

    styles = []
    # 0 cream plaster, two aluminium-framed windows with sunshades (chajja), an AC unit
    def s0(img, d):
        wall = (232, 222, 196); d.rectangle([0, 0, S, S], fill=wall)
        for wx in (70, 300):
            d.rectangle([wx - 14, 96, wx + 156, 112], fill=(205, 196, 172))             # chajja
            glass(d, (wx, 120, wx + 142, 330), (70, 110, 140), (205, 210, 214), 1)
            d.rectangle([wx - 10, 330, wx + 152, 344], fill=(214, 214, 208))             # sill
        ac(d, 214, 356); band(d, (214, 200, 170)); weather(img, d)
    # 1 light grey aluminium cladding with a long ribbon window
    def s1(img, d):
        d.rectangle([0, 0, S, S], fill=(206, 210, 214))
        for x in range(0, S, 128): d.line([(x, 0), (x, BAND)], fill=(186, 190, 196), width=3)
        glass(d, (0, 120, S, 300), (40, 92, 112), (60, 64, 70), 3)
        d.rectangle([0, 300, S, 318], fill=(236, 238, 240)); band(d, (238, 240, 242), (170, 174, 180))
    # 2 peach apartment: a balcony slab, glass-and-steel railing, sliding door behind, a plant
    def s2(img, d):
        d.rectangle([0, 0, S, S], fill=(236, 190, 160))
        glass(d, (90, 60, 420, 330), (80, 120, 150), (230, 230, 230), 2)
        d.rectangle([40, 300, 472, 330], fill=(240, 238, 232))                           # balcony slab edge
        d.rectangle([48, 220, 464, 300], fill=(160, 200, 210, 90), outline=(120, 124, 128), width=5)   # glass railing
        d.line([(48, 222), (464, 222)], fill=(90, 94, 100), width=7)
        d.ellipse([400, 250, 452, 300], fill=(40, 110, 50)); d.rectangle([414, 284, 438, 300], fill=(150, 80, 50))
        band(d, (222, 176, 146)); weather(img, d, 8)
    # 3 sky-blue glass curtain wall with silver mullions and a spandrel at each floor
    def s3(img, d):
        glass(d, (0, 0, S, BAND), (60, 120, 165), (200, 206, 212), 3)
        d.rectangle([0, BAND - 40, S, BAND], fill=(40, 58, 70)); band(d, (200, 206, 212), (150, 156, 162))
    # 4 off-white office: vertical fins in front of tall windows
    def s4(img, d):
        d.rectangle([0, 0, S, S], fill=(238, 236, 230))
        glass(d, (40, 50, 472, 350), (58, 88, 104), (90, 96, 100), 1)
        for x in range(30, S, 64): d.rectangle([x, 30, x + 16, BAND], fill=(246, 244, 238), outline=(205, 202, 196), width=2)
        band(d, (226, 224, 218))
    # 5 red brick cladding, big black-framed windows
    def s5(img, d):
        d.rectangle([0, 0, S, S], fill=(160, 74, 52))
        for y in range(0, BAND, 22):
            off = 0 if (y // 22) % 2 == 0 else 32
            d.line([(0, y), (S, y)], fill=(205, 190, 175), width=3)
            for x in range(-off, S, 64): d.line([(x, y), (x, y + 22)], fill=(205, 190, 175), width=3)
        for wx in (56, 286):
            glass(d, (wx, 90, wx + 170, 340), (60, 80, 92), (25, 25, 25), 1)
        band(d, (120, 120, 118))
    # 6 pale yellow plaster, French windows behind a grill, an AC unit
    def s6(img, d):
        d.rectangle([0, 0, S, S], fill=(240, 226, 160))
        for wx in (64, 296):
            glass(d, (wx, 70, wx + 150, 350), (66, 98, 118), (240, 240, 236), 1)
            for gx in range(wx + 10, wx + 150, 22): d.line([(gx, 210), (gx, 350)], fill=(60, 60, 60), width=4)
            d.line([(wx, 210), (wx + 150, 210)], fill=(60, 60, 60), width=5)
        ac(d, 220, 120); band(d, (226, 208, 140)); weather(img, d)
    # 7 charcoal with teal glass in white frames
    def s7(img, d):
        d.rectangle([0, 0, S, S], fill=(74, 78, 84))
        for wx in (50, 280):
            d.rectangle([wx - 12, 78, wx + 194, 346], fill=(240, 240, 240))
            glass(d, (wx, 90, wx + 182, 334), (40, 120, 120), (240, 240, 240), 1)
        band(d, (96, 100, 106), (60, 62, 66))
    styles = [s0, s1, s2, s3, s4, s5, s6, s7]
    for k, fn in enumerate(styles):
        img = Image.new("RGB", (S, S), (200, 200, 200)); d = ImageDraw.Draw(img, "RGBA")
        fn(img, d)
        save(img, "Town", f"wall_tile_{k}.png")
    img = Image.new("RGB", (128, 128), (140, 138, 132)); d = ImageDraw.Draw(img, "RGBA")
    for _ in range(300):
        x, y = rnd.randint(0, 127), rnd.randint(0, 127); g = rnd.randint(-18, 18)
        d.point((x, y), fill=(140 + g, 138 + g, 132 + g, 255))
    for y in range(0, 128, 32): d.line([(0, y), (128, y)], fill=(110, 108, 104), width=2)
    save(img, "Town", "roof_tile.png")

def make_city_signs():
    """One signboard sheet per real city (4 x 12 boards): the real names of its shops and places, in the order the game reads them."""
    real = os.path.join(HERE, "data", "real")
    colours = [(200, 40, 30), (20, 110, 60), (30, 70, 170), (150, 20, 60), (230, 120, 20), (40, 40, 45), (110, 40, 140), (20, 110, 110)]
    done = set()
    for f in sorted(os.listdir(real)) if os.path.isdir(real) else []:
        if not f.startswith("plan_"): continue
        plan = json.load(open(os.path.join(real, f), encoding="utf-8"))
        for which, cid in (("city_start", plan["from"]), ("city_end", plan["to"])):
            if cid in done: continue
            done.add(cid)
            places = plan.get(which, {}).get("places", [])[:48]
            W, H = 1024, 1536
            img = Image.new("RGB", (W, H), (30, 30, 30)); d = ImageDraw.Draw(img)
            for i, pl in enumerate(places):
                x0, y0 = (i % 4) * 256, (i // 4) * 128
                col = colours[i % len(colours)]
                d.rectangle([x0 + 2, y0 + 2, x0 + 253, y0 + 125], fill=col)
                mrn = pl.get("mr") or ""
                en_name = pl["name"]
                if any("\u0900" <= ch <= "\u097f" for ch in en_name) and not mrn: mrn, en_name = en_name, ""
                if mrn:
                    text_c(d, x0 + 128, y0 + 44, mrn, fit(d, mrn, lambda s: mr(s), 44, 240, "mr"), (255, 255, 255), "mr")
                    if en_name: text_c(d, x0 + 128, y0 + 96, en_name.upper(), fit(d, en_name.upper(), lambda s: en(s), 28, 240), (255, 236, 180))
                else:
                    text_c(d, x0 + 128, y0 + 64, en_name.upper(), fit(d, en_name.upper(), lambda s: en(s), 40, 240), (255, 255, 255))
            save(img, "Town", f"signs_{cid}.png")
            print("   signs for", cid, len(places))

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    if os.environ.get("ONLY") == "lanes":          # ONLY=lanes python3 tools/make_art.py Staging/Art: just the lane-limit board
        lane_limits(); sys.exit(0)
    info = make_maps()
    make_town()
    make_tiles()
    make_signs()
    make_city_signs()
    places = {k: [v[2], v[3]] for k, v in PLACES.items()}
    json.dump({"maps": info, "places": places}, open(os.path.join(OUT, "Map", "map_info.json"), "w"), indent=1)
    print("art written to", OUT, info)
