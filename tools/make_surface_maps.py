"""The surfaces of made things for STBus/Object: tileable 512 px maps, normal in R and G, height in B, smoothness in A.
paint (sprayed: faint orange peel, wipe scratches), metal (brushed, dents), rubber (grained), plaster (trowelled, pitted),
wood (grain), cloth (woven). All made from noise here, nothing downloaded. Run from the project's folder."""
import numpy as np, os
from PIL import Image
N = 512; OUT = "Assets/_Game/Resources/Gfx/"
rs = np.random.RandomState(11)
def noise(lo, hi, sx=1.0, sy=1.0):
    """Tileable noise with waves between lo and hi per picture (stretched by sx, sy)."""
    fx = np.fft.fftfreq(N) * N * sx; fy = np.fft.fftfreq(N)[:, None] * N * sy
    f = np.hypot(fx, fy); band = ((f >= lo) & (f <= hi)) / np.maximum(f, 1.0) ** 1.0
    n = np.fft.ifft2(np.fft.fft2(rs.randn(N, N)) * band).real
    return n / n.std()
def unit(h): h = h - np.percentile(h, 1); return np.clip(h / np.percentile(h, 99), 0, 1)
def save(name, h, relief, smooth):
    h = unit(h); s = np.clip(0.5 + smooth, 0, 1)
    nx = (np.roll(h, 1, 1) - np.roll(h, -1, 1)) * relief; ny = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * relief
    im = np.stack([0.5 + nx.clip(-1, 1) / 2, 0.5 + ny.clip(-1, 1) / 2, h, s], -1)
    Image.fromarray((im * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT + "surface_" + name + ".png")
    print("%-8s slope %.3f  height %.2f  smooth %.2f..%.2f" % (name, np.hypot(nx, ny).mean(), h.mean(), s.min(), s.max()))
def scratches(n, length):
    a = np.zeros((N, N))
    for _ in range(n):
        x, y, t = rs.rand() * N, rs.rand() * N, rs.normal(0, 0.35)
        for k in range(int(length * (0.3 + rs.rand()))): a[int(y + k * np.sin(t)) % N, int(x + k * np.cos(t)) % N] = 1
    return a
sc = scratches(70, 130)
save("paint", noise(20, 60) * 0.5 + noise(2, 6) - sc * 1.5, 0.9, 0.10 * noise(2, 9) / 2 - 0.35 * sc)
save("metal", noise(1, 90, 0.05, 1.0) * 0.7 + noise(3, 9) * 0.9, 1.1, 0.12 * noise(2, 12) - 0.12 * np.abs(noise(1, 90, 0.05, 1.0)) / 2)
save("rubber", noise(40, 130), 1.5, 0.08 * noise(3, 14))
pits = np.clip(noise(18, 50) - 1.5, 0, 3)
save("plaster", noise(2, 10) * 1.0 + noise(30, 120) * 0.45 - pits * 1.6, 3.2, 0.10 * noise(3, 20) - 0.05)
g = noise(1, 60, 1.0, 0.07)
save("wood", g + 0.4 * noise(30, 120, 1.0, 0.2), 2.0, 0.12 * g / 2)
y, x = np.mgrid[0:N, 0:N] * (2 * np.pi * 64 / N)
weave = np.where((np.floor(x / np.pi) + np.floor(y / np.pi)) % 2 == 0, np.abs(np.sin(x)), np.abs(np.sin(y)))
save("cloth", weave + 0.25 * noise(4, 40), 1.6, 0.05 * noise(3, 20))
