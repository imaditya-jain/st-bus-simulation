#!/usr/bin/env python3
"""
The pictures the graphics effects read (Assets/_Game/Scripts/Gfx), made here so that nothing needs a licence:

    Assets/_Game/Resources/Gfx/
      noise.png          four soft tileable noises, one per channel (puddles, wear, mist, wind)
      ripple.png         rings of raindrops: how far through a ring (R), which way it leans (GB), when it falls (A)
      water.png          small waves, tileable: slope (RG), height (B), foam (A)
      smoke.png          2 x 2 puffs for dust, smoke and spray mist
      droplets.png       2 x 2 clusters of drops thrown up by a tyre
      leaves.png         2 x 2 dry leaves
      spark.png          a spark's streak; also insects, seen small
      ground_height_forest.png, ground_height_rock.png
                         how high the ground's own photographed surface stands (dry ground, grass, black soil, forest floor or
                         rock: the terrain's four layers), worked out from their normal maps (GroundPatch raises it)

    python3 tools/make_gfx_textures.py            # all of them (--ground: only the ground heights)
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.join("Assets", "_Game")
OUT = os.path.join(ROOT, "Resources", "Gfx")


def save(name, a, mode="RGBA"):
    path = os.path.join(OUT, name + ".png")
    Image.fromarray((np.clip(a, 0, 1) * 255.0 + 0.5).astype(np.uint8), mode).save(path)
    print("%-22s %4d KB  mean %s" % (name, os.path.getsize(path) // 1024, np.round(a.reshape(-1, a.shape[-1]).mean(0), 2)))


def spectrum_noise(n, seed, lo, hi, power):
    """Tileable noise: random phases on whole-number frequencies lo..hi, weaker towards the high ones."""
    r = np.random.default_rng(seed)
    f = np.fft.fftfreq(n) * n
    k = np.hypot(*np.meshgrid(f, f))
    amp = np.where((k >= lo) & (k <= hi), np.maximum(k, 1.0) ** -power, 0.0)
    z = np.fft.ifft2(amp * np.exp(2j * np.pi * r.random((n, n)))).real
    return z


def evened(z):
    """Values spread evenly over 0..1 (a threshold t then covers a share t of the ground)."""
    order = z.ravel().argsort().argsort().reshape(z.shape)
    return (order + 0.5) / z.size


def noise():
    n = 256
    save("noise", np.stack([evened(spectrum_noise(n, 11, 1, 40, 1.7)), evened(spectrum_noise(n, 23, 2, 60, 1.5)),
                            evened(spectrum_noise(n, 37, 3, 90, 1.3)), evened(spectrum_noise(n, 51, 1, 24, 2.0))], -1))


def ripple():
    n, r = 256, np.random.default_rng(5)
    out = np.zeros((n, n, 4)); out[..., 1:3] = 0.5
    y, x = np.mgrid[0:n, 0:n] + 0.5
    placed = []
    for size, tries in ((30, 60), (22, 200), (15, 700), (10, 1600)):
        for _ in range(tries):
            cx, cy = r.random(2) * n
            if any(np.hypot((cx - a + n / 2) % n - n / 2, (cy - b + n / 2) % n - n / 2) < size + s + 1 for a, b, s in placed):
                continue
            placed.append((cx, cy, size))
            dx, dy = (x - cx + n / 2) % n - n / 2, (y - cy + n / 2) % n - n / 2
            d = np.hypot(dx, dy)
            on = d < size
            out[on, 0] = 1.0 - d[on] / size
            out[on, 1] = 0.5 + 0.5 * dx[on] / np.maximum(d[on], 1e-3)
            out[on, 2] = 0.5 + 0.5 * dy[on] / np.maximum(d[on], 1e-3)
            out[on, 3] = r.random()
    save("ripple", out)


def water():
    """A light wind's waves: many small ones crossing, none a visible straight train."""
    n = 256
    h = spectrum_noise(n, 71, 3, 70, 1.9)
    h /= h.std()
    h = h + 0.22 * np.sign(h) * h * h                                # crests a little sharper than troughs
    gy, gx = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5, (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    s = np.percentile(np.hypot(gx, gy), 99.5)
    foam = np.clip((evened(spectrum_noise(n, 83, 4, 100, 1.0)) - 0.55) / 0.45, 0, 1) ** 1.5
    save("water", np.stack([0.5 - 0.5 * np.clip(gx / s, -1, 1), 0.5 - 0.5 * np.clip(gy / s, -1, 1), evened(h), foam], -1))


def sheet(cell, draw):
    out = np.zeros((cell * 2, cell * 2, 4))
    for k in range(4):
        out[(k >> 1) * cell:((k >> 1) + 1) * cell, (k & 1) * cell:((k & 1) + 1) * cell] = draw(cell, k)
    return out


def puff(n, k):
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
    r = np.random.default_rng(100 + k)
    a = np.zeros((n, n))
    # a heap of round billows, thick in the middle, each lit from above
    light = np.zeros((n, n)); weight = np.full((n, n), 1e-4)
    for _ in range(34):
        ang, rad = r.random() * 6.283, 0.50 * np.sqrt(r.random())
        size = (0.44 - 0.42 * rad) * (0.75 + 0.5 * r.random())
        cx, cy = np.cos(ang) * rad, np.sin(ang) * rad
        d = np.hypot(x - cx, y - cy) / size
        b = np.clip(1 - d * d, 0, 1) ** 1.5
        a = 1 - (1 - a) * (1 - 0.42 * b)
        light += b * (0.5 - 0.5 * (y - cy) / size); weight += b
    fine = evened(spectrum_noise(n, 200 + k, 3, 40, 1.4))
    a = a * (0.62 + 0.38 * fine)
    a *= np.clip((1 - np.hypot(x, y)) * 3.5, 0, 1)                   # nothing cut off at the picture's edge
    shade = 0.70 + 0.30 * np.clip(light / weight, 0, 1)
    return np.dstack([shade, shade, shade, np.clip(a * 1.12, 0, 1)])


def drops(n, k):
    im = Image.new("L", (n * 4, n * 4), 0)
    d = ImageDraw.Draw(im)
    r = np.random.default_rng(300 + k)
    for _ in range(70):
        ang, rad = r.random() * 6.283, r.random() ** 0.7 * 0.42
        cx, cy = (0.5 + np.cos(ang) * rad) * n * 4, (0.5 + np.sin(ang) * rad) * n * 4
        s = (0.35 + 1.5 * r.random() ** 3) * n * 0.05 * (1.1 - rad)
        long_ = 1.0 + 1.6 * r.random()
        d.ellipse([cx - s, cy - s * long_, cx + s, cy + s * long_], fill=int(120 + 135 * r.random()))
    a = np.asarray(im.filter(ImageFilter.GaussianBlur(2.0)).resize((n, n), Image.LANCZOS), dtype=float) / 255.0
    white = np.ones((n, n))
    return np.dstack([white * 0.96, white * 0.98, white, a])


def leaf(n, k):
    s = 4
    im = Image.new("RGBA", (n * s, n * s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    long_, wide = (0.42, 0.13) if k in (0, 2) else (0.38, 0.22)      # neem and bamboo narrow, teak and peepal broad
    base = [(139, 101, 48), (158, 122, 60), (116, 78, 40), (171, 138, 74)][k]
    pts = []
    for t in np.linspace(0, 1, 40):
        pts.append((0.5 + wide * np.sin(np.pi * t) ** (0.8 if k % 2 else 1.1) * (1.0 + 0.06 * np.sin(t * 40 + k)), 0.5 - long_ + 2 * long_ * t))
    outline = pts + [(1 - x, y) for x, y in reversed(pts)]
    d.polygon([(x * n * s, y * n * s) for x, y in outline], fill=base + (255,))
    dark, pale = tuple(int(c * 0.72) for c in base), tuple(min(255, int(c * 1.25)) for c in base)
    d.line([(0.5 * n * s, (0.5 - long_) * n * s), (0.5 * n * s, (0.5 + long_ + 0.05) * n * s)], fill=pale + (255,), width=s * 2)
    for t in np.linspace(0.16, 0.84, 7):
        y = 0.5 - long_ + 2 * long_ * t
        w = wide * np.sin(np.pi * t) * 0.85
        for sgn in (-1, 1):
            d.line([(0.5 * n * s, y * n * s), ((0.5 + sgn * w) * n * s, (y - 0.05) * n * s)], fill=dark + (255,), width=s)
    a = np.asarray(im.resize((n, n), Image.LANCZOS), dtype=float) / 255.0
    return a


def spark():
    n = 64
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1
    core = np.exp(-(x * 7.0) ** 2) * np.clip(1 - np.abs(y), 0, 1) ** 0.8
    halo = np.exp(-(x * 2.6) ** 2 - (y * 1.8) ** 2) * 0.35 * np.clip(1 - np.hypot(x, y), 0, 1)
    a = np.clip(core + halo, 0, 1)
    save("spark", np.dstack([np.ones((n, n)), np.full((n, n), 0.97), np.full((n, n), 0.9), a]))


def height_from_normals(path, size):
    """The surface whose slopes are the normal map's (Frankot and Chellappa: a least-squares fit, exact on a tileable
    picture), its broad swells taken out: they are the terrain's own business."""
    im = Image.open(path).convert("RGB").resize((size, size), Image.BOX)
    v = np.asarray(im, dtype=np.float64) / 127.5 - 1.0
    nz = np.maximum(v[..., 2], 0.2)
    p, q = -v[..., 0] / nz, v[..., 1] / nz                          # slope along x, along the picture's rows (y down, GL normals)
    f = np.fft.fftfreq(size) * 2 * np.pi
    u, w = np.meshgrid(f, f)
    k2 = u * u + w * w
    k2[0, 0] = 1.0
    z = (-1j * u * np.fft.fft2(p) - 1j * w * np.fft.fft2(q)) / k2
    swell = 1.0 - np.exp(-k2 / (2 * np.pi / size * 2.5) ** 2)
    z = np.fft.ifft2(z * swell).real
    # a photograph's dark lines are its cracks and hollows. dry_ground_01's normal map is inside out (its cracks stand up as
    # ridges; RoadBuilder gives that terrain layer a negative normal strength for the same reason)
    grey = np.asarray(Image.open(path.replace("_nor_gl_", "_diff_")).convert("L").resize((size, size), Image.BOX), dtype=np.float64)
    fine = np.fft.ifft2(np.fft.fft2(grey) * (1.0 - np.exp(-k2 / (2 * np.pi / size * 8) ** 2))).real
    match = np.corrcoef(fine.ravel(), z.ravel())[0, 1]
    print("  %-34s dark is low: %+.2f%s" % (os.path.basename(path), match, "  turned over" if match < -0.15 else ""))
    if match < -0.15:
        z = -z
    lo, hi = np.percentile(z, 0.5), np.percentile(z, 99.5)
    return np.clip((z - lo) / (hi - lo), 0, 1)


def ground():
    size = 512
    tex = os.path.join(ROOT, "Textures")
    layers = [os.path.join(tex, "PolyHaven", "dry_ground_01_nor_gl_2k.jpg"), os.path.join(tex, "AmbientCG", "Grass004_nor_gl_2k.jpg"),
              os.path.join(tex, "PolyHaven", "farm_soil_nor_gl_2k.jpg")]
    three = [height_from_normals(p, size) for p in layers]
    for last in ("forest_leaves_02", "rock_face_03"):
        h = height_from_normals(os.path.join(tex, "PolyHaven", last + "_nor_gl_2k.jpg"), size)
        save("ground_height_" + ("forest" if last.startswith("forest") else "rock"), np.stack(three + [h], -1))


if __name__ == "__main__":
    if not os.path.isdir(ROOT):
        sys.exit("run this from the project's folder")
    os.makedirs(OUT, exist_ok=True)
    if "--ground" not in sys.argv:
        noise()
        ripple()
        water()
        save("smoke", sheet(128, puff))
        save("droplets", sheet(128, drops))
        save("leaves", sheet(128, leaf))
        spark()
    ground()
