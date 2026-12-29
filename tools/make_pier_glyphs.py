#!/usr/bin/env python3
"""
The stencil glyphs the pier numbers are painted with (PierNumbers.cs): one 512 x 512 texture of 8 x 4 cells, each 64 x 128
px, black stencil characters on a white plate with a black frame line top and bottom, so a row of cells side by side reads
as one framed plate; the two end caps close the frame at the left and right.
Order of the cells (row by row from the top-left; PierNumbers.Glyphs must match): 0-9 - B F M P R T W, blank, left cap,
right cap.
    python3 tools/make_pier_glyphs.py [out.png]   (default Assets/_Game/Art/Piers/pier_glyphs.png)
"""
import os, sys
from PIL import Image, ImageDraw, ImageFont

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONT = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")
GLYPHS = "0123456789-BFMPRTW"          # then blank, left cap, right cap
CW, CH, COLS, ROWS = 64, 128, 8, 4
PLATE = (246, 244, 236)               # off-white paint on concrete
INK = (18, 18, 18)
FRAME = 7                              # frame line thickness, px (top and bottom)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(PROJECT, "Assets/_Game/Art/Piers/pier_glyphs.png")
    im = Image.new("RGB", (CW * COLS, CH * ROWS), PLATE)
    dr = ImageDraw.Draw(im)
    # one size for every character, set so the digits fill the space between the frame lines less a margin; one baseline
    inner_w, inner_h = CW - 10, CH - 2 * (4 + FRAME) - 22
    probe = ImageFont.truetype(FONT, 200)
    b0 = probe.getbbox("0", anchor="ls")
    size = int(200 * inner_h / (b0[3] - b0[1]))
    font = ImageFont.truetype(FONT, size)
    cap = -font.getbbox("0", anchor="ls")[1]                     # digit height above the baseline, px
    base_y = (CH + cap) // 2                                      # baseline so the digits sit centred in the cell
    cells = list(GLYPHS) + [" ", "<", ">"]
    assert len(cells) <= COLS * ROWS
    for k, ch in enumerate(cells):
        x0, y0 = (k % COLS) * CW, (k // COLS) * CH
        # the frame lines at the top and bottom of every cell (they run on from cell to cell along a plate)
        dr.rectangle((x0, y0 + 4, x0 + CW - 1, y0 + 4 + FRAME - 1), fill=INK)
        dr.rectangle((x0, y0 + CH - 4 - FRAME, x0 + CW - 1, y0 + CH - 5), fill=INK)
        if ch == "<":
            dr.rectangle((x0 + 20, y0 + 4, x0 + 20 + FRAME - 1, y0 + CH - 5), fill=INK)
            dr.rectangle((x0, y0, x0 + 19, y0 + CH - 1), fill=PLATE)        # nothing left of the frame
            continue
        if ch == ">":
            dr.rectangle((x0 + CW - 21 - FRAME + 1, y0 + 4, x0 + CW - 21, y0 + CH - 5), fill=INK)
            dr.rectangle((x0 + CW - 20, y0, x0 + CW - 1, y0 + CH - 1), fill=PLATE)
            continue
        if ch == " ":
            continue
        # the character on the common baseline, centred across the cell; a wide one (M, W) condensed to the cell's width
        bb = font.getbbox(ch, anchor="ls")
        gw = bb[2] - bb[0]
        layer = Image.new("L", (gw + 8, CH), 0)
        ImageDraw.Draw(layer).text((4 - bb[0], base_y), ch, font=font, fill=255, anchor="ls")
        if layer.width - 8 > inner_w:
            layer = layer.resize((inner_w + 8, CH), Image.LANCZOS)
        im.paste(Image.new("RGB", layer.size, INK), (x0 + (CW - layer.width) // 2, y0), layer)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    im.save(out)
    print(f"pier glyphs: {len(cells)} cells -> {out}")


if __name__ == "__main__":
    main()
