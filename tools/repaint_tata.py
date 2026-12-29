#!/usr/bin/env python3
"""
Repaints the downloaded Tata 1615 lorry's textures (made for Bangladesh) for a Maharashtra lorry, without badges:
  main_back       the Dhaka plate and the Bengali "all Bangladesh" lettering painted out; "HORN OK PLEASE" and
                  "NATIONAL PERMIT" (Marathi above English) as Indian lorries carry them; an MH 32 (Wardha) plate
  license_plate   yellow commercial number plates (MH 32 Q 7845, an invented number) instead of the green Dhaka plates
  body            the TATA wordmark, the transport company's name and the modeller's credit painted out (cab yellow)
The originals stay beside them as *_orig.tga (made once), so the script can be run again.

    python3 tools/repaint_tata.py
"""
import os
import shutil
import sys

from PIL import Image, ImageDraw, ImageFont, features

DIR = os.path.join("Assets", "_Game", "Models", "Incoming", "tata1615", "Textures")
DEVA = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf"
LATIN = os.path.join("Assets", "_Game", "Resources", "Fonts", "Rajdhani-Bold.ttf")
LAYOUT = ImageFont.Layout.RAQM if features.check("raqm") else ImageFont.Layout.BASIC


def font(path, size):
    return ImageFont.truetype(path, size, layout_engine=LAYOUT)


def load(name):
    path = os.path.join(DIR, name + ".tga")
    orig = os.path.join(DIR, name + "_orig.tga")
    if not os.path.exists(orig):
        shutil.copyfile(path, orig)
    return Image.open(orig).convert("RGB"), path


def centred(d, cx, cy, text, f, fill, lang=None):
    kw = {"language": lang} if lang and LAYOUT == ImageFont.Layout.RAQM else {}
    b = d.textbbox((0, 0), text, font=f, **kw)
    d.text((cx - (b[0] + b[2]) / 2, cy - (b[1] + b[3]) / 2), text, font=f, fill=fill, **kw)


def plate(d, box, text):
    """An Indian commercial number plate: yellow, black lettering, a thin black border."""
    x0, y0, x1, y1 = box
    d.rounded_rectangle(box, radius=max(4, (y1 - y0) // 10), fill=(250, 204, 21), outline=(10, 10, 10), width=max(2, (y1 - y0) // 22))
    size = int((y1 - y0) * 0.62)
    f = font(LATIN, size)
    while d.textbbox((0, 0), text, font=f)[2] > (x1 - x0) * 0.9 and size > 8:
        size -= 2
        f = font(LATIN, size)
    centred(d, (x0 + x1) / 2, (y0 + y1) / 2, text, f, (12, 12, 12))


def main():
    if not os.path.isdir(DIR):
        sys.exit("missing " + DIR + " (import the model first: IncomingModels.Preview)")
    number = "MH 32 Q 7845"

    # the back panel: blue; the plate and the Bengali line painted out, the Indian lorry lettering instead
    im, path = load("tata1615_main_back")
    d = ImageDraw.Draw(im)
    blue = im.getpixel((540, 300))
    d.rectangle([0, 700, 1080, 1080], fill=blue)
    plate(d, (40, 735, 300, 815), number)
    centred(d, 690, 760, "हॉर्न ओके प्लीज", font(DEVA, 70), (255, 236, 90), "mr")
    centred(d, 690, 850, "HORN OK PLEASE", font(LATIN, 88), (255, 255, 255))
    centred(d, 330, 962, "राष्ट्रीय परवाना", font(DEVA, 46), (255, 255, 255), "mr")       # each script in its own font
    centred(d, 790, 960, "NATIONAL PERMIT", font(LATIN, 54), (255, 255, 255))
    im.save(path)

    # the number plates
    im, path = load("tata1615_license_plate")
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, 1080, 1080], fill=(250, 204, 21))
    plate(d, (150, 180, 930, 420), number)
    plate(d, (150, 700, 930, 940), number)
    im.save(path)

    # the cab: the wordmark, the company's name and the credit painted out
    im, path = load("tata1615_body")
    d = ImageDraw.Draw(im)
    d.rectangle([30, 10, 440, 300], fill=im.getpixel((470, 150)))        # each patch in the paint just beside it
    d.rectangle([730, 60, 1110, 205], fill=im.getpixel((1140, 130)))
    im.save(path)
    print("tata1615: back panel, plates and cab repainted (originals kept as *_orig.tga)")


if __name__ == "__main__":
    main()
