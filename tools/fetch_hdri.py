#!/usr/bin/env python3
"""
Photographed skies for the game's image-based lighting (HdriLighting): CC0 "pure sky" HDRIs from Poly Haven, one for each
part of the day and one overcast, made ready for the game:

    - 512 x 256, linear light, stored as Radiance .hdr in Assets/_Game/Resources/Hdri/<key>.hdr
    - the sun's disc taken out: the game's own directional light is the sun, a second one in the reflections
      would burn white spots into every panel
    - turned so the sun stands in the middle of the picture: the game turns it on to where its own sun is
    - brightness evened out (the upper sky's mean is 1): the game sets how bright each hour is
    - hdri.json: for each sky its ambient light as spherical harmonics (the coefficients in Unity's own order and scale),
      the sun's height in the photograph, the colours of the horizon and the zenith

    python3 -I tools/fetch_hdri.py [--all] [--sheet sheet.png]
"""
import json
import math
import os
import re
import sys
import urllib.request
from concurrent.futures import ThreadPoolExecutor

import numpy as np

OUT = os.path.join("Assets", "_Game", "Resources", "Hdri")
HOST = "https://dl.polyhaven.org/"
UA = {"User-Agent": "asset-fetch/1.0"}
W, H = 512, 256

SKIES = {                                                    # key: Poly Haven id
    "night": "qwantani_night_puresky",
    "dusk": "qwantani_dusk_2_puresky",
    "sunset": "qwantani_sunset_puresky",
    "golden": "qwantani_late_afternoon_puresky",
    "day": "kloofendal_48d_partly_cloudy_puresky",
    "overcast": "kloofendal_overcast_puresky",
}


def get(url, limit):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
        data = r.read(limit + 1)
    if len(data) > limit:
        sys.exit("too large: " + url)
    return data


def read_hdr(data):
    """A Radiance picture (run-length coded RGBE) as float32 linear RGB."""
    if not data.startswith(b"#?"):
        sys.exit("not a Radiance picture")
    m = re.search(rb"\n\n-Y (\d+) \+X (\d+)\n", data[:4096])
    if not m:
        sys.exit("unexpected Radiance header")
    h, w = int(m[1]), int(m[2])
    if not (8 <= w <= 8192 and 8 <= h <= 4096):
        sys.exit("unexpected size %d x %d" % (w, h))
    p, buf = m.end(), np.frombuffer(data, np.uint8)
    out = np.zeros((h, 4, w), np.uint8)
    for y in range(h):
        if not (buf[p] == 2 and buf[p + 1] == 2 and (int(buf[p + 2]) << 8 | int(buf[p + 3])) == w):
            sys.exit("unexpected coding in line %d" % y)
        p += 4
        for c in range(4):
            x = 0
            while x < w:
                n = int(buf[p]); p += 1
                if n > 128:
                    n -= 128
                    if n == 0 or x + n > w:
                        sys.exit("broken line %d" % y)
                    out[y, c, x:x + n] = buf[p]; p += 1
                else:
                    if n == 0 or x + n > w:
                        sys.exit("broken line %d" % y)
                    out[y, c, x:x + n] = buf[p:p + n]; p += n
                x += n
    rgbe = out.transpose(0, 2, 1).astype(np.float32)
    scale = np.where(rgbe[..., 3] > 0, np.exp2(rgbe[..., 3] - 136.0), 0.0)
    return (rgbe[..., :3] * scale[..., None]).astype(np.float32)


def write_hdr(path, rgb):
    h, w, _ = rgb.shape
    top = rgb.max(axis=2)
    mant, expo = np.frexp(top)
    k = np.where(top > 1e-32, mant * 256.0 / np.maximum(top, 1e-32), 0)
    rgbe = np.zeros((h, w, 4), np.uint8)
    rgbe[..., :3] = np.clip(rgb * k[..., None], 0, 255)
    rgbe[..., 3] = np.where(top > 1e-32, expo + 128, 0)
    b = bytearray(b"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y %d +X %d\n" % (h, w))
    for y in range(h):
        b += bytes((2, 2, w >> 8, w & 255))
        for c in range(4):
            line = rgbe[y, :, c].tobytes()
            for i in range(0, w, 128):
                part = line[i:i + 128]
                b.append(len(part)); b += part
    with open(path, "wb") as f:
        f.write(b)


def lum(a):
    return a @ np.array([0.2126, 0.7152, 0.0722], np.float32)


def directions():
    """Each pixel's direction (x east-ish, y up, z towards the picture's middle) and the solid angle it covers."""
    u = (np.arange(W) + 0.5) / W
    v = (np.arange(H) + 0.5) / H
    lon, lat = (u - 0.5) * 2 * math.pi, (0.5 - v) * math.pi
    cl = np.cos(lat)[:, None]
    d = np.stack([np.sin(lon)[None, :] * cl, np.repeat(np.sin(lat)[:, None], W, 1), np.cos(lon)[None, :] * cl], -1)
    return d.astype(np.float32), (cl * (2 * math.pi / W) * (math.pi / H) * np.ones((1, W))).astype(np.float32)


def harmonics(a, d, w):
    """Light falling on a surface facing n, over pi, as Unity's SphericalHarmonicsL2 holds it."""
    x, y, z = d[..., 0], d[..., 1], d[..., 2]
    basis = [0.282095 * np.ones_like(x), 0.488603 * y, 0.488603 * z, 0.488603 * x, 1.092548 * x * y, 1.092548 * y * z,
             0.315392 * (3 * z * z - 1), 1.092548 * x * z, 0.546274 * (x * x - y * y)]
    scale = [0.282095, 0.325735, 0.325735, 0.325735, 0.273137, 0.273137, 0.078848, 0.273137, 0.136568]
    return [[float((a[..., c] * b * w).sum() * s) for b, s in zip(basis, scale)] for c in range(3)]


def shrink(a):
    h, w, _ = a.shape
    if h % H or w % W:
        sys.exit("unexpected size")
    return a.reshape(H, h // H, W, w // W, 3).mean(axis=(1, 3))


def make(key):
    pid = SKIES[key]
    files = json.loads(get("https://api.polyhaven.com/files/" + pid, 4 << 20))
    url = files["hdri"]["1k"]["hdr"]["url"]
    if not url.startswith(HOST):
        sys.exit("unexpected address " + url)
    full = read_hdr(get(url, 16 << 20))
    a = shrink(full)
    d, w = directions()
    # where the sun is: the brightest spot of the softened picture
    l = lum(a)
    soft = sum(np.roll(l, k, 1) for k in range(-3, 4))
    sy, sx = np.unravel_index(int(np.argmax(soft)), soft.shape)
    elevation = float(math.degrees(math.asin(d[sy, sx, 1])))
    a = np.roll(a, W // 2 - sx, axis=1)
    l = lum(a)
    up = d[..., 1] > 0.02
    # the sun out: brighter than twice the open sky's middle value is pressed down softly, to 3.6 times it at most (a bright
    # cloud edge, the glow round a low sun: they still show in the paint and the glass; the disc itself does not)
    mid = float(np.median(l[up]))
    knee, top_ = 2.0 * mid, 3.6 * mid
    pressed = np.where(l > knee, knee + (top_ - knee) * (1 - np.exp(-(l - knee) / (top_ - knee))), l)
    a = a * (pressed / np.maximum(l, 1e-9))[..., None]
    l = lum(a)
    mean = float((l * w)[up].sum() / w[up].sum())
    a = a / mean
    band = (d[..., 1] > 0.0) & (d[..., 1] < 0.12)
    top = d[..., 1] > 0.8

    def colour(m):
        return [round(float((a[..., c] * w)[m].sum() / w[m].sum()), 4) for c in range(3)]

    # the ambient light from the sky alone; the land below is the game's own (its ground colour changes with the hour)
    sky = np.where((d[..., 1] > 0)[..., None], a, 0)
    info = {"key": key, "source": pid, "sun": round(elevation, 2), "horizon": colour(band), "zenith": colour(top),
            "sh": [round(v, 5) for c in harmonics(sky, d, w) for v in c]}
    os.makedirs(OUT, exist_ok=True)
    write_hdr(os.path.join(OUT, key + ".hdr"), a)
    return info, a


def main():
    if not os.path.isdir(os.path.join("Assets", "_Game")):
        sys.exit("run this from the project's folder")
    index = os.path.join(OUT, "hdri.json")
    old = {}
    if os.path.exists(index) and "--all" not in sys.argv:
        old = {s["key"]: s for s in json.load(open(index))["skies"]}
    todo = [k for k in SKIES if k not in old or not os.path.exists(os.path.join(OUT, k + ".hdr"))]
    pics = {}
    with ThreadPoolExecutor(3) as pool:
        for info, a in pool.map(make, todo):
            old[info["key"]] = info
            pics[info["key"]] = a
            print("%-9s sun %5.1f deg   horizon %s   zenith %s" % (info["key"], info["sun"], info["horizon"], info["zenith"]))
    with open(index, "w") as f:
        json.dump({"skies": [old[k] for k in SKIES]}, f, indent=1)
    if "--sheet" in sys.argv and pics:
        from PIL import Image
        rows = [np.clip(p / (1 + p * 0.35), 0, 1) ** (1 / 2.2) for p in pics.values()]
        Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(sys.argv[sys.argv.index("--sheet") + 1])


if __name__ == "__main__":
    main()
