"""Dare to Grow banner textures for Commodore Circuit (style guide: Black #141414, Bright Gold #FFC72C,
Anton display type set italic). Barrier tile repeats seamlessly; arch art is one wide board."""
from PIL import Image, ImageDraw, ImageFont
import math, sys
FONT = sys.argv[1]
BLACK, GOLD, WHITE = (20, 20, 20), (255, 199, 44), (255, 255, 255)
SS = 2  # supersample

def star(d, cx, cy, r, fill):
    pts = []
    for k in range(10):
        a = -math.pi / 2 + k * math.pi / 5
        rr = r if k % 2 == 0 else r * 0.45
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    d.polygon(pts, fill=fill)

def italic_text(text, size, fill, shear=0.2):
    f = ImageFont.truetype(FONT, size)
    l, t, r, b = f.getbbox(text)
    w, h = r - l, b - t
    pad = int(h * shear) + 8
    im = Image.new("RGBA", (w + pad * 2, h + 16), (0, 0, 0, 0))
    ImageDraw.Draw(im).text((pad - l, 8 - t), text, font=f, fill=fill)
    # shear right (italic): x' = x + shear*(H - y)
    H = im.size[1]
    return im.transform(im.size, Image.AFFINE, (1, shear, -shear * H, 0, 1, 0), resample=Image.BICUBIC)

def stripes(d, W, H, s):
    d.rectangle([0, 0, W, int(14 * s)], fill=GOLD)
    d.rectangle([0, H - int(14 * s), W, H], fill=GOLD)
    d.rectangle([0, int(22 * s), W, int(26 * s)], fill=GOLD)
    d.rectangle([0, H - int(26 * s), W, H - int(22 * s)], fill=GOLD)

def barrier_tile(W=2048, H=256):
    s = SS
    im = Image.new("RGB", (W * s, H * s), BLACK)
    d = ImageDraw.Draw(im)
    stripes(d, W * s, H * s, s)
    txt = italic_text("DARE TO GROW", int(150 * s), GOLD)
    tx = (W * s - txt.size[0]) // 2
    ty = (H * s - txt.size[1]) // 2
    im.paste(txt, (tx, ty), txt)
    # stars straddling the seam so the tile repeats cleanly
    for x in (0, W * s):
        star(d, x, H * s / 2, 46 * s, WHITE)
    return im.resize((W, H), Image.LANCZOS)

def arch_board(W=3072, H=256):
    s = SS
    im = Image.new("RGB", (W * s, H * s), BLACK)
    d = ImageDraw.Draw(im)
    stripes(d, W * s, H * s, s)
    # racing checkers at both ends
    cell = 36 * s
    top, bot = int(34 * s), H * s - int(34 * s)
    rows = (bot - top) // cell
    for side in (0, 1):
        for cx in range(6):
            for cy in range(rows):
                if (cx + cy) % 2 == 0:
                    x0 = cx * cell + 24 * s if side == 0 else W * s - 24 * s - (cx + 1) * cell
                    d.rectangle([x0, top + cy * cell, x0 + cell, top + (cy + 1) * cell], fill=GOLD)
    txt = italic_text("DARE TO GROW", int(160 * s), GOLD)
    tx = (W * s - txt.size[0]) // 2
    ty = (H * s - txt.size[1]) // 2
    im.paste(txt, (tx, ty), txt)
    for x in (tx - 90 * s, tx + txt.size[0] + 90 * s):
        star(d, x, H * s / 2, 52 * s, WHITE)
    return im.resize((W, H), Image.LANCZOS)

barrier_tile().save("DareToGrow_BarrierBanner.png")
arch_board().save("DareToGrow_ArchBanner.png")
# preview: barrier tile repeated twice to check the seam
t = Image.open("DareToGrow_BarrierBanner.png")
p = Image.new("RGB", (t.size[0] * 2, t.size[1])); p.paste(t, (0, 0)); p.paste(t, (t.size[0], 0)); p.save("preview_seam.png")
