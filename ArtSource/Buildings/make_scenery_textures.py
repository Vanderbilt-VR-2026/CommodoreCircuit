"""Tileable textures for the generated Alumni Lawn buildings (the OpenStreetMap ones polished by
AlumniBuildingPolisher.cs), drawn in the same flat style as the imported building models' textures.

Each texture averages to the colour of the shared CampusScenery material it dresses, so the buildings
keep their colours and just gain brick coursing, stone joints, siding, shingles and window frames.

    python3 make_scenery_textures.py [out dir]     (default: Assets/CampusScenery/Textures)

World sizes (metres per tile) live in BuildingTexturer.cs; keep the two in step.
"""
import os
import sys

import numpy as np
from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
    os.path.dirname(__file__), "..", "..", "Assets", "CampusScenery", "Textures")

# Target average colours (sRGB 0-255): the _BaseColor of each material in Assets/CampusScenery/Materials.
TARGET = {
    "Brick":      (153, 74, 56),
    "TanBrick":   (204, 179, 133),
    "Limestone":  (204, 199, 184),
    "WhitePaint": (235, 232, 222),
    "RoofFlat":   (107, 107, 112),
    "RoofSlate":  (66, 71, 82),
    "Windows":    (41, 56, 71),
}


def rng(name):
    # seeded from the name (not hash(), which changes between runs), so re-running gives the same art
    return np.random.default_rng(sum(map(ord, name)) * 7919)


def noise(r, h, w, amount):
    return r.normal(0.0, amount, (h, w, 1))


def match_mean(img, target):
    """Scale each channel so the image averages to the target colour, then clip."""
    img = img.astype(np.float64)
    mean = img.reshape(-1, 3).mean(axis=0)
    img *= np.array(target, dtype=np.float64) / np.maximum(mean, 1e-3)
    # clipping shifts the mean a little; one more pass brings it back
    img = np.clip(img, 0, 255)
    mean = img.reshape(-1, 3).mean(axis=0)
    img *= np.array(target, dtype=np.float64) / np.maximum(mean, 1e-3)
    return np.clip(img, 0, 255).astype(np.uint8)


def running_bond(name, size, unit_w, course_h, joint, face_spread, mortar, face, speckle):
    """Bricks or stone blocks in running bond. Every unit gets its own shade; joints are lighter."""
    r = rng(name)
    h = w = size
    img = np.zeros((h, w, 3))
    rows = h // course_h
    for row in range(rows):
        y0 = row * course_h
        if callable(unit_w):
            # varied lengths that add up to exactly one tile width, so the row still wraps seamlessly
            widths = []
            while sum(widths) < w:
                widths.append(unit_w(r))
            widths[-1] -= sum(widths) - w
            if widths[-1] < 64:
                last = widths.pop()
                widths[-1] += last
            x = -int(r.integers(0, w))
        else:
            widths = [unit_w] * (w // unit_w)
            x = -((unit_w // 2) if row % 2 else 0)
        for uw in widths:
            shade = 1.0 + r.normal(0, face_spread)
            tint = np.array(face) * shade * (1 + r.normal(0, face_spread * 0.15, 3))
            for xx in range(x, x + uw):
                img[y0:y0 + course_h, xx % w] = tint
            # vertical joint at the unit's left edge
            for xx in range(x, x + joint):
                img[y0:y0 + course_h, xx % w] = mortar
            x += uw
        img[y0:y0 + joint, :] = mortar      # bed joint
    img += noise(r, h, w, speckle)
    return img


def brick(name, face, mortar, spread=0.09, clinkers=40, clinker_shade=0.72):
    # 512 px = 2.4 m square: 32 courses of 75 mm, bricks on a 300 mm pitch.
    img = running_bond(name, 512, 64, 16, 3, spread, mortar, face, 6.0)
    # a few darker clinkers, as in the imported models' brick
    r = rng(name + "clinker")
    for _ in range(clinkers):
        row, col = r.integers(0, 32), r.integers(0, 8)
        off = 32 if row % 2 else 0
        x0 = (col * 64 - off + 3) % 512
        xs = [(x0 + i) % 512 for i in range(61)]
        img[row * 16 + 3: row * 16 + 16][:, xs] *= clinker_shade
    return img


def limestone(name):
    # 512 px = 2.4 m: four 600 mm courses of ashlar, blocks 0.75-1.2 m long.
    face = (205, 200, 186)
    img = running_bond(name, 512, lambda r: int(r.choice([160, 192, 224, 256])), 128, 3,
                       0.018, (226, 222, 212), face, 7.0)
    return img


def siding(name):
    # 512 px = 2.4 m: sixteen 150 mm clapboards, each with a shadow line under its lap.
    r = rng(name)
    img = np.zeros((512, 512, 3))
    board = 32
    for i in range(512 // board):
        y0 = i * board
        shade = 1.0 + r.normal(0, 0.012)
        for y in range(board):
            # boards lean out at the bottom, so they catch a touch more light there
            img[y0 + y] = np.array((236, 233, 223)) * shade * (0.97 + 0.04 * y / board)
        img[y0 + board - 3: y0 + board] = (196, 193, 184)   # shadow under the lap
    img += noise(r, 512, 512, 2.5)
    # faint vertical grain
    grain = r.normal(0, 2.0, (1, 512, 1))
    img += grain
    return img


def slate(name):
    # 512 px = 2.4 m: 16 courses of 150 mm, slates 300 mm wide (like BCC_Slate / Carmichael_Slate).
    face = (70, 75, 86)
    img = running_bond(name, 512, 64, 32, 3, 0.10, (40, 43, 50), face, 4.0)
    # each slate's lower edge casts a thin shadow
    for row in range(16):
        img[row * 32 + 29: row * 32 + 32] *= 0.78
    return img


def roof_flat(name):
    # 512 px = 4.8 m: gravel-surfaced membrane with seams every 1.2 m.
    r = rng(name)
    img = np.ones((512, 512, 3)) * np.array((107, 107, 112))
    img += noise(r, 512, 512, 14.0)
    # coarse gravel clumps
    coarse = r.normal(0, 6.0, (64, 64, 1))
    img += np.kron(coarse, np.ones((8, 8, 1)))
    for x in range(0, 512, 128):
        img[:, x:x + 2] *= 0.82
        img[:, x + 2:x + 3] *= 1.08
    return img


def glass(name):
    # One window, 256 x 512, stretched over each window pane: dark frame, centre mullion, a transom
    # two-thirds up, and the sky's reflection fading down the glass.
    r = rng(name)
    h, w = 512, 256
    img = np.zeros((h, w, 3))
    for y in range(h):
        t = y / h                       # 0 at the top of the image
        sky = np.array((92, 116, 140)) * (1 - t) + np.array((24, 34, 46)) * t
        img[y] = sky
    # a soft diagonal reflection streak
    yy, xx = np.mgrid[0:h, 0:w]
    streak = np.exp(-(((xx * 1.6 - yy * 0.6) - 150) / 38.0) ** 2) * 22
    img += streak[..., None]
    img += noise(r, h, w, 1.5)
    frame = np.array((28, 30, 33))
    f = 14
    img[:f] = frame
    img[-f:] = frame
    img[:, :f] = frame
    img[:, -f:] = frame
    img[:, w // 2 - 5: w // 2 + 5] = frame          # mullion
    tr = int(h * 0.33)
    img[tr - 5: tr + 5] = frame                     # transom
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    made = {
        "Brick":      brick("Brick", (158, 74, 55), (196, 184, 168)),
        "TanBrick":   brick("TanBrick", (206, 178, 128), (226, 216, 196), spread=0.05, clinkers=25, clinker_shade=0.86),
        "Limestone":  limestone("Limestone"),
        "WhitePaint": siding("WhitePaint"),
        "RoofSlate":  slate("RoofSlate"),
        "RoofFlat":   roof_flat("RoofFlat"),
        "Windows":    glass("Windows"),
    }
    for name, img in made.items():
        out = match_mean(img, TARGET[name])
        path = os.path.join(OUT, f"Campus_{name}.png")
        Image.fromarray(out, "RGB").save(path, optimize=True)
        mean = out.reshape(-1, 3).mean(axis=0)
        print(f"{path}: {out.shape[1]}x{out.shape[0]}, mean {tuple(int(round(m)) for m in mean)} "
              f"(target {TARGET[name]})")


if __name__ == "__main__":
    main()
