"""Cover thumbnails (1080x1920) for the three reels, built from real frames of each reel (complete frames).

usage: thumbs.py OUTDIR
Key content stays inside y 240..1680 so the 3:4 profile-grid crop keeps it.
"""
import sys, os
SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)
from PIL import Image, ImageChops, ImageFilter, ImageDraw
import fx
from source import grab, SW, SH

OW, OH = 1080, 1920
BW, BH = 1080, round(SH * 1080 / SW)
WATERMARK = (2205, 1046, 2340, 1080)


def band(t, grade):
    im = grab(t).resize((BW, BH), Image.LANCZOS)
    fx.hide_rect(im, [c * BW / SW for c in WATERMARK])
    return im.filter(fx.make_lut(grade)).convert('RGBA')


def shadowed(canvas, b, x, y, edges=False):
    sh = Image.new('L', (b.width + 80, b.height + 80), 0)
    ImageDraw.Draw(sh).rectangle([40, 40, 40 + b.width, 40 + b.height], fill=200)
    sh = sh.filter(ImageFilter.GaussianBlur(22))
    blk = Image.new('RGBA', sh.size, (0, 0, 0, 255)); blk.putalpha(sh)
    canvas.alpha_composite(blk, (x - 40, y - 30))
    canvas.alpha_composite(b, (x, y))
    if edges:
        e = fx.gradient_bar(b.width, 5)
        canvas.alpha_composite(e, (x, y - 5)); canvas.alpha_composite(e, (x, y + b.height))


def centered(canvas, el, y):
    canvas.alpha_composite(el, ((OW - el.width) // 2, y))


def logo(width):
    lg = Image.open(fx.LOGO).convert('RGBA')
    return lg.resize((width, round(lg.height * width / lg.width)), Image.LANCZOS)


def pill(txt, size=34):
    lab = fx.text_img(txt, fx.RAJ_B, size, shadow=(4, 1, 0.9))
    pad = Image.new('RGBA', (lab.width + 36, lab.height + 16), (0, 0, 0, 0))
    g = fx.gradient_bar(pad.width, pad.height)
    m = Image.new('L', pad.size, 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, pad.width - 1, pad.height - 1], radius=pad.height // 2, fill=235)
    g.putalpha(m); pad.alpha_composite(g); pad.alpha_composite(lab, (18, 8))
    return pad


def cover_r1():
    c = fx.Backdrop('cine', 760, BH).frame(3.0)
    centered(c, logo(940), 250)
    centered(c, fx.text_img('CINEMATIC TRAILER', fx.RAJ_B, 58, fill=fx.CREAM, tracking=10, shadow=(6, 2, 0.8)), 505)
    shadowed(c, band(127.6, 'cine'), 0, 600)
    shadowed(c, band(5.2, 'cine'), 0, 600 + BH + 30)
    y = 600 + 2 * BH + 64
    centered(c, fx.text_img('NAGPUR  ›  SAMRUDDHI  ›  WARDHA', fx.RAJ_B, 62, tracking=3, shadow=(6, 2, 0.8)), y)
    centered(c, fx.text_img('नागपूर – समृद्धी महामार्ग – वर्धा', fx.DEVA_B, 46, fill=(255, 205, 140),
                            shadow=(5, 2, 0.8), lang='mr'), y + 80)
    return ImageChops.multiply(c.convert('RGB'), fx.vignette_mask(OW, OH, 0.4))


def cover_r2():
    bd = fx.Backdrop('paithani', 700, BH)
    c = bd.frame(1.0)
    centered(c, fx.text_img('REAL GAMEPLAY', fx.RAJ_B, 150, tracking=4, shadow=(10, 3, 0.85)), 255)
    centered(c, fx.text_img('ORIGINAL GAME SOUND  ·  NO CUTSCENES', fx.RAJ_B, 46, fill=(255, 205, 140), tracking=3,
                            shadow=(5, 2, 0.8)), 425)
    pt = bd.paithani
    y1 = 560
    c.alpha_composite(pt, (0, y1 - pt.height - 6))
    shadowed(c, band(76.5, 'natural'), 0, y1)
    c.alpha_composite(pt, (0, y1 + BH + 6))
    y2 = y1 + BH + pt.height + 24
    shadowed(c, band(323.5, 'natural'), 0, y2)
    c.alpha_composite(pt, (0, y2 + BH + 6))
    for txt, yy in (('COCKPIT VIEW', y1), ('CHASE CAMERA', y2)):
        p = pill(txt)
        c.alpha_composite(p, ((OW - p.width) // 2, yy + BH - p.height - 26))
    centered(c, logo(620), y2 + BH + 70)
    return c.convert('RGB')


def cover_r3():
    c = fx.Backdrop('glow', 760, BH).frame(5.0)
    centered(c, fx.text_img('POV:', fx.RAJ_B, 110, fill=(255, 205, 140), shadow=(8, 3, 0.85)), 250)
    centered(c, fx.text_img('YOU DRIVE THE ST BUS', fx.RAJ_B, 112, tracking=2, shadow=(10, 3, 0.85)), 360)
    y = 520
    for k, ts in enumerate((287.0, 405.4, 497.0)):
        shadowed(c, band(ts, 'punchy'), 0, y + k * (BH + 14), edges=True)
    centered(c, logo(760), y + 3 * (BH + 14) + 30)
    return ImageChops.multiply(c.convert('RGB'), fx.vignette_mask(OW, OH, 0.3))


if __name__ == '__main__':
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for name, fn in (('STBusSimulator_Cinematic_Trailer_thumbnail.jpg', cover_r1),
                     ('STBusSimulator_Real_Gameplay_thumbnail.jpg', cover_r2),
                     ('STBusSimulator_Viral_Teaser_thumbnail.jpg', cover_r3)):
        im = fn()
        p = os.path.join(out, name)
        im.save(p, quality=93, subsampling=0)
        print(p, im.size)
