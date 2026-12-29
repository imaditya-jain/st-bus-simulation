"""Contact sheet of pictures: python3 -I tools/cgtrader/sheet.py <out.jpg> <cols> <img> [<img> ...]"""
import os, sys
from PIL import Image, ImageDraw

out, cols, files = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
W, H = 420, 300
rows = (len(files) + cols - 1) // cols
sheet = Image.new("RGB", (cols * W, rows * (H + 18)), (30, 30, 30))
d = ImageDraw.Draw(sheet)
for i, f in enumerate(files):
    try:
        im = Image.open(f).convert("RGB")
        im.thumbnail((W, H))
    except Exception:
        continue
    x, y = (i % cols) * W, (i // cols) * (H + 18)
    sheet.paste(im, (x + (W - im.width) // 2, y + 18 + (H - im.height) // 2))
    d.text((x + 4, y + 3), f"{i}: " + os.path.basename(f)[:58], fill=(255, 255, 0))
sheet.save(out, quality=85)
print(out, sheet.size)
