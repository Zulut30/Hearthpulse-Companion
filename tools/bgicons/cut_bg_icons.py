"""Cuts the Battlegrounds tribe and tavern-tier pictures out of hearthstone.wiki.gg files into Assets/BgIcons of both UIs.

The pictures are Blizzard artwork taken from the wiki: the owner's decision of 2026-12-03 (task
TASK-2026-12-03-bg-hub-icons-reconnect, the same decision as the keyword effects of tools/bgtokens). Sources and dates:
THIRD-PARTY-NOTICES.txt ("Battlegrounds tribe and tavern tier pictures").

- tribe-<key>.png: the wiki's minion-type tiles (<Tribe>_static.png, 215 x 305) cut to a disc round the creature's head,
  96 px across: a medallion of 28 units at overlay scale 1.6 still has two pixels a unit.
- tier-shield.png: the tavern tier shield of a Battlegrounds card (stone frame, magenta plate), 120 px high, its stars
  removed: the views write the tier's number on it. The renders of five cards of tiers 1-5 lie on one grid, so the
  shield is where they agree; the card frame round it agrees too, so the outline is the shield's left half (it borders
  the transparent margin) mirrored, and the plate takes, pixel by pixel, the render that shows plate there and not a star.

Run (needs Pillow and numpy):
    python -I tools/bgicons/cut_bg_icons.py <folder with the downloaded wiki files> [<output folder>]
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = [ROOT / "src/Hearthpulse.App/Assets/BgIcons", ROOT / "src/Hearthpulse.UI/Assets/BgIcons"]

# Key (a Races.ById name, lower case) -> wiki tile, and the disc on it: centre x, y and radius in the tile's pixels.
# Each disc is centred on the tile's subject (the head, the fel orb, the whole skull and bones), so the picture sits
# centred in its medallion (task 2026-12-04: the owner found the old crops "crooked").
TRIBES = {
    "beast": ("Beast_static.png", 124, 122, 60),
    "demon": ("Demon_static.png", 134, 156, 52),
    "dragon": ("Dragon_static.png", 88, 116, 60),
    "elemental": ("Elemental_static.png", 104, 124, 66),
    "mechanical": ("Mech_static.png", 90, 100, 56),
    "murloc": ("Murloc_static.png", 106, 110, 62),
    "naga": ("Naga_static.png", 100, 80, 54),
    "pirate": ("Pirate_static.png", 108, 142, 80),
    "quilboar": ("Quilboar_static.png", 108, 100, 50),
    "undead": ("Undead_static.png", 96, 74, 50),
}
TRIBE_PX = 96

# Card renders of tiers 1 to 5, 1359 x 1767: their stars sit in different places, the shield on the same pixels.
SHIELD_CARDS = ["BG20_100", "BG21_015", "BG23_004", "BG24_018", "BG21_004"]
SHIELD_PX = 120


def save(name, image):
    for folder in OUT:
        folder.mkdir(parents=True, exist_ok=True)
        image.save(folder / name, optimize=True)


def tribe(folder, key, source, cx, cy, r):
    ss = 4
    tile = Image.open(folder / source).convert("RGBA")
    disc = tile.crop((cx - r, cy - r, cx + r, cy + r)).resize((TRIBE_PX, TRIBE_PX), Image.LANCZOS)
    mask = Image.new("L", (TRIBE_PX * ss, TRIBE_PX * ss), 0)
    ImageDraw.Draw(mask).ellipse((0, 0, TRIBE_PX * ss - 1, TRIBE_PX * ss - 1), fill=255)
    disc.putalpha(mask.resize((TRIBE_PX, TRIBE_PX), Image.LANCZOS))
    save(f"tribe-{key}.png", disc)


def inpaint(rgb, mask, rounds=300):
    out = rgb.copy()
    out[mask] = rgb[~mask].mean(axis=0)
    for _ in range(rounds):
        padded = np.pad(out, ((1, 1), (1, 1), (0, 0)), mode="edge")
        # Up and down count twice: the plate's grain runs down.
        mean = (2 * padded[:-2, 1:-1] + 2 * padded[2:, 1:-1] + padded[1:-1, :-2] + padded[1:-1, 2:]) / 6
        out[mask] = mean[mask]
    return out


def shield(folder):
    cards = [np.asarray(Image.open(folder / f"{c}_Battlegrounds.png").convert("RGBA")).astype(np.float64) for c in SHIELD_CARDS]
    if any(c.shape[:2] != (1767, 1359) for c in cards):
        raise SystemExit("the shield needs the 1359 x 1767 renders")
    x0, y0 = 135, 123
    stack = np.stack([c[y0:y0 + 407, x0:x0 + 367] for c in cards])
    pairs = [(a, b) for a in range(len(cards)) for b in range(a + 1, len(cards))]
    diff = np.max([np.abs(stack[a, ..., :3] - stack[b, ..., :3]).max(axis=2) for a, b in pairs], axis=0)
    agree = (diff < 18) & (stack[..., 3].min(axis=0) > 200)
    h, w = agree.shape
    axis = 176.5  # the shield's middle: its outer edges at the horns and shoulders lie symmetric round it
    half = int(axis) + 1
    left = agree[:, :half].copy()
    ys, xs = np.mgrid[0:h, 0:w]
    ys, xs = ys[:, :half], xs[:, :half]
    # Below the shoulders the card's own frame joins the shield: its lower edge is the line the visible part of the
    # diagonal follows, (84, 328) to (163, 370), down to the point.
    edge = 84 + (ys - 328) * (79 / 42)
    left &= ~((ys >= 300) & (xs < edge))
    left &= ys < 377
    # The plate between the frame is a hole of the left half (its stars differ): fill what the outside does not reach.
    marks = Image.fromarray(np.pad(~left, ((1, 1), (1, 0)), constant_values=True).astype(np.uint8) * 255, "L").copy()
    ImageDraw.floodfill(marks, (0, 0), 128)
    left = (np.asarray(marks) != 128)[1:-1, 1:]
    mirrored = np.zeros((h, w), bool)
    mirrored[:, :half] = left
    for x in range(half, w):
        source = int(round(2 * axis - x))
        if 0 <= source < half:
            mirrored[:, x] = left[:, source]
    # The plate: per pixel the card whose pixel is most magenta (blue over green): plate, not a star.
    best = np.argmax(stack[..., 2] - stack[..., 1], axis=0)
    rgb = np.take_along_axis(stack, best[None, ..., None], axis=0)[0][..., :3]
    # Where every render had a star's dark rim, the plate is painted in from round it (the number covers that middle).
    rows, cols = np.mgrid[0:h, 0:w]
    middle = (cols > 105) & (cols < 250) & (rows > 130) & (rows < 270)
    rgb = inpaint(rgb, middle & (rgb[..., 2] - rgb[..., 1] < 60))
    rgba = np.dstack([rgb, mirrored * 255.0])
    ys_, xs_ = np.nonzero(mirrored)
    crop = rgba[ys_.min():ys_.max() + 1, xs_.min():xs_.max() + 1]
    image = Image.fromarray(np.clip(np.rint(crop), 0, 255).astype(np.uint8), "RGBA")
    # Premultiplied resize, so the transparent margin does not bleed dark into the edge.
    image = image.convert("RGBa").resize((round(image.width * SHIELD_PX / image.height), SHIELD_PX), Image.LANCZOS).convert("RGBA")
    save("tier-shield.png", image)


def main():
    global OUT
    folder = Path(sys.argv[1])
    if len(sys.argv) > 2:
        OUT = [Path(sys.argv[2])]
    for key, spec in TRIBES.items():
        tribe(folder, key, *spec)
    # The shield needs the five card renders; a folder with the tribe tiles alone recuts only the tribes.
    if all((folder / f"{c}_Battlegrounds.png").exists() for c in SHIELD_CARDS):
        shield(folder)


if __name__ == "__main__":
    main()
