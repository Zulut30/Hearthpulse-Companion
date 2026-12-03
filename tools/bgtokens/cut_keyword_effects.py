"""Cuts the Battlegrounds minion-token keyword effects out of hearthstone.wiki.gg files into Assets/BgKeywords of both UIs.

The effects are Blizzard artwork taken from the wiki: the owner's decision of 2026-12-03 against legal finding
LEGAL-2026-12-02 2a. Sources, authors and dates: THIRD-PARTY-NOTICES.txt ("Battlegrounds keyword effects").

Every effect but the poison vial is drawn into a 72 x 92 unit frame (the portrait an ellipse of 30 x 36 semi-axes round
(36, 40)) at 3 pixels a unit. The views stack Stealth's veil at that size on the portrait and the others at 11/12 about
the portrait's centre, so they stay 3 units inside the token's 72 x 88 cell:
- taunt: the stone shield of Taunt_ss.jpg, keyed off the parchment, the stat gems painted out, its minion frame mapped
  onto the token's ring (which covers the frame and the art);
- divine shield: DivineShield_Bubble2.png, its rim just outside the ring, the glow fading out before the cell's edge;
- reborn: the cyan spectral ring of Reborn.png (the pixels' cyan excess as alpha), the parts the stat gems hide filled
  from the mirrored upper half;
- stealth: the mist inside the frame of Stealth_ss.jpg, the "Zz" and the stat gems painted out, on the portrait.
The poison vial (Poison.png, for Poisonous and Venomous) keeps its own pixels, trimmed to 32 x 43.

Run (needs Pillow and numpy):
    python -I tools/bgtokens/cut_keyword_effects.py <folder with the downloaded wiki files>
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = [ROOT / "src/Hearthpulse.App/Assets/BgKeywords", ROOT / "src/Hearthpulse.UI/Assets/BgKeywords"]

K = 3  # pixels per unit
CELL = (72, 92)
CENTRE = (36, 40)  # the portrait's centre in the cell


def rgba(folder, name):
    return np.asarray(Image.open(folder / name).convert("RGBA")).astype(np.float64) / 255


def save(name, pixels):
    image = Image.fromarray(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8), "RGBA")
    for folder in OUT:
        folder.mkdir(parents=True, exist_ok=True)
        image.save(folder / name, optimize=True)


def sample(src, xs, ys):
    """Bilinear sample of premultiplied RGBA at float source coordinates; outside the image is transparent."""
    h, w = src.shape[:2]
    x0, y0 = np.floor(xs).astype(int), np.floor(ys).astype(int)
    fx, fy = (xs - x0)[..., None], (ys - y0)[..., None]

    def at(x, y):
        inside = ((x >= 0) & (x < w) & (y >= 0) & (y < h))[..., None]
        return np.where(inside, src[np.clip(y, 0, h - 1), np.clip(x, 0, w - 1)], 0)

    return (at(x0, y0) * (1 - fx) * (1 - fy) + at(x0 + 1, y0) * fx * (1 - fy)
            + at(x0, y0 + 1) * (1 - fx) * fy + at(x0 + 1, y0 + 1) * fx * fy)


def premultiply(p):
    out = p.copy()
    out[..., :3] *= p[..., 3:4]
    return out


def unpremultiply(p):
    out = p.copy()
    alpha = p[..., 3:4]
    out[..., :3] = np.where(alpha > 1e-4, p[..., :3] / np.maximum(alpha, 1e-4), 0)
    return out


def onto_cell(src, source_ellipse, target_axes, size=CELL, supersample=2):
    """Maps src so its ellipse (cx, cy, a, b) lands on an ellipse of target_axes round the portrait's centre."""
    scx, scy, sa, sb = source_ellipse
    ta, tb = target_axes
    w, h = size[0] * K * supersample, size[1] * K * supersample
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float64)
    u = ((xs + 0.5) / (K * supersample) - CENTRE[0]) / ta
    v = ((ys + 0.5) / (K * supersample) - CENTRE[1]) / tb
    out = sample(premultiply(src), scx + u * sa - 0.5, scy + v * sb - 0.5)
    return out, u, v


def shrink(p, supersample=2):
    h, w = p.shape[0] // supersample, p.shape[1] // supersample
    return p.reshape(h, supersample, w, supersample, 4).mean(axis=(1, 3))


def inpaint(rgb, mask, rounds=400):
    """Fills masked pixels by repeated averaging of their neighbours (enough for small spots on stone or mist)."""
    out = rgb.copy()
    out[mask] = rgb[~mask].mean(axis=0)
    for _ in range(rounds):
        padded = np.pad(out, ((1, 1), (1, 1), (0, 0)), mode="edge")
        mean = (padded[:-2, 1:-1] + padded[2:, 1:-1] + padded[1:-1, :-2] + padded[1:-1, 2:]) / 4
        out[mask] = mean[mask]
    return out


def disc(shape, centre, radius):
    ys, xs = np.mgrid[0:shape[0], 0:shape[1]]
    return (xs - centre[0]) ** 2 + (ys - centre[1]) ** 2 <= radius ** 2


def taunt(folder):
    src = rgba(folder, "Taunt_ss.jpg")
    rgb = src[..., :3] * 255
    warm = rgb[..., 0] - rgb[..., 2]
    # The parchment round the shield: warm pixels joined to the picture's edge.
    # A copy: an image made by fromarray shares the array's read-only buffer, and floodfill would change nothing.
    marks = Image.fromarray(np.where(warm > 62, 255, 0).astype(np.uint8), "L").copy()
    h, w = warm.shape
    for seed in [(x, 0) for x in range(0, w, 4)] + [(x, h - 1) for x in range(0, w, 4)] + [(0, y) for y in range(0, h, 4)] + [(w - 1, y) for y in range(0, h, 4)]:
        if marks.getpixel(seed) == 255:
            ImageDraw.floodfill(marks, seed, 128)
    parchment = np.asarray(marks) == 128
    # The shield's rim keys out smoothly: alpha falls as a pixel turns parchment-warm; the colour is unmixed from it.
    near = np.asarray(Image.fromarray(parchment.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(5))) > 0
    alpha = np.where(parchment, 0, np.where(near, np.clip((100 - warm) / 60, 0, 1), 1))
    paper = np.array([222, 182, 108], dtype=np.float64)
    colour = np.where(alpha[..., None] > 0.05, (rgb - (1 - alpha[..., None]) * paper) / np.maximum(alpha[..., None], 0.05), 0)
    colour = np.clip(colour, 0, 255)
    # The attack and health gems sit on the frame: painted out, the token draws its own.
    gems = disc(alpha.shape, (29, 127), 15) | disc(alpha.shape, (101, 126), 15)
    colour = inpaint(colour, gems & (alpha > 0))
    pixels = np.dstack([colour / 255, alpha])
    # The minion frame's outer edge goes onto the token's ring (30 x 36), which covers it and the art.
    out, u, v = onto_cell(pixels, (67, 83.5, 52.5, 69), (30, 36))
    out[u * u + v * v < 0.9 ** 2] = 0
    save("taunt.png", unpremultiply(shrink(out)))


def divine_shield(folder):
    src = rgba(folder, "DivineShield_Bubble2.png")
    out, u, v = onto_cell(src, (258, 240, 150, 204), (33, 39))
    # The glow fades out over the last 3 units of the cell, so it never reaches a neighbour token.
    h, w = out.shape[:2]
    ys, xs = np.mgrid[0:h, 0:w]
    edge = np.minimum.reduce([xs, w - 1 - xs, ys, h - 1 - ys]) / (3 * K * 2)
    out *= np.clip(edge, 0, 1)[..., None]
    # The bubble's gold fill at 70 %: the minion under it stays recognisable at the token's size.
    out *= (0.7 + 0.3 * np.clip((np.sqrt(u * u + v * v) - 0.75) / 0.15, 0, 1))[..., None]
    save("divine-shield.png", unpremultiply(shrink(out)))


def reborn(folder):
    src = rgba(folder, "Reborn.png")
    rgb = src[..., :3]
    cyan = np.minimum(rgb[..., 1], rgb[..., 2]) - rgb[..., 0]
    alpha = np.clip((cyan - 0.12) / 0.45, 0, 1)
    pixels = np.dstack([rgb, alpha])
    pixels[:, 156:] = 0  # only the left minion
    # The ring's outer edge goes just outside the token's ring, as the glow sits round the minion frame in the game.
    ellipse, target = (88, 109, 61.5, 82.5), (33, 39.5)
    out, u, v = onto_cell(pixels, ellipse, target)
    # The stat gems sit on the lower ring left and right: those sectors take the mirrored upper half instead, blended
    # in over 10 degrees at each side.
    mirrored, _, _ = onto_cell(pixels, (ellipse[0], ellipse[1], ellipse[2], -ellipse[3]), target)
    angle = np.degrees(np.arctan2(v, u))
    sector = np.maximum(np.clip(np.minimum(angle - 10, 72 - angle) / 10, 0, 1), np.clip(np.minimum(angle - 108, 170 - angle) / 10, 0, 1))
    out = out * (1 - sector[..., None]) + mirrored * sector[..., None]
    r = np.sqrt(u * u + v * v)
    # The cracks over the art at 55 %, so the minion still reads under them; nothing past the glow.
    out *= (np.clip((1.1 - r) / 0.1, 0, 1) * (0.55 + 0.45 * np.clip((r - 0.7) / 0.15, 0, 1)))[..., None]
    save("reborn.png", unpremultiply(shrink(out)))


def stealth(folder):
    src = rgba(folder, "Stealth_ss.jpg")
    rgb = src[..., :3] * 255
    green = (rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])) > 25
    spots = np.asarray(Image.fromarray(green.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(5))) > 0
    spots |= disc(green.shape, (44, 152), 16) | disc(green.shape, (120, 152), 16)
    mist = inpaint(rgb, spots)
    pixels = np.dstack([mist / 255, np.ones(green.shape)])
    out, u, v = onto_cell(pixels, (82.5, 102, 49.5, 70), (28.5, 34.5))
    r = np.sqrt(u * u + v * v)
    # A veil over the portrait: mostly opaque, as the game shows a stealthed minion, soft at the oval's edge.
    out *= (np.clip((1 - r) / 0.04, 0, 1) * 0.86)[..., None]
    save("stealth.png", unpremultiply(shrink(out)))


def poison(folder):
    src = Image.open(folder / "Poison.png").convert("RGBA")
    src = src.crop(src.getbbox())
    for out in OUT:
        out.mkdir(parents=True, exist_ok=True)
        src.save(out / "poison.png", optimize=True)


def main():
    folder = Path(sys.argv[1])
    taunt(folder)
    divine_shield(folder)
    reborn(folder)
    stealth(folder)
    poison(folder)


if __name__ == "__main__":
    main()
