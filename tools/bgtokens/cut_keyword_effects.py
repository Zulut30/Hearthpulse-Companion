"""Cuts the Battlegrounds minion-token keyword effects out of hearthstone.wiki.gg files into Assets/BgKeywords of both UIs.

The effects are Blizzard artwork taken from the wiki: the owner's decision of 2026-12-03 against legal finding
LEGAL-2026-12-02 2a. Sources, authors and dates: THIRD-PARTY-NOTICES.txt ("Battlegrounds keyword effects").

Every effect but the poison vial fills the token's 88 x 100 effect box (the portrait a 64 x 78 oval round (44, 46)) at
3 pixels a unit, so the views stack them all on one box and tokens with and without effects keep one geometry. Each is
drawn at full strength, as the game shows it, so it reads at overlay scale 0.7:
- taunt: the stone shield of Taunt_ss.jpg, keyed off the parchment, the stat gems painted out, stretched to the box's
  width and height so it stands out round the portrait on every side, with a dark edge that holds on any background;
- divine shield: DivineShield_Bubble2.png, its rim 5 units outside the portrait, the gold fill over the art at 60 %
  and the rim brightened, the glow fading out before the box's edge;
- reborn: the cyan spectral oval of Reborn.png (the pixels' cyan excess as alpha), 4 units outside the portrait, the
  parts the stat gems hide filled from the mirrored upper half, the cracks over the art at 85 %;
- stealth: the mist inside the frame of Stealth_ss.jpg, the "Zz" and the stat gems painted out, darkened into smoke
  over the portrait, a little of it drifting past the rim.
The poison vial (Poison.png, for Poisonous and Venomous) keeps its own pixels, trimmed to 32 x 43.

Run (needs Pillow and numpy):
    python -I tools/bgtokens/cut_keyword_effects.py <folder with the downloaded wiki files> [<output folder>]
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = [ROOT / "src/Hearthpulse.App/Assets/BgKeywords", ROOT / "src/Hearthpulse.UI/Assets/BgKeywords"]

K = 3  # pixels per unit
BOX = (88, 100)
CENTRE = (44, 46)  # the portrait's centre in the box
PORTRAIT = (32, 39)  # the portrait's semi-axes
SS = 2  # supersampling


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


def grid():
    """The box's supersampled pixel centres in units, and their place relative to the portrait (1 on its rim)."""
    w, h = BOX[0] * K * SS, BOX[1] * K * SS
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float64)
    x, y = (xs + 0.5) / (K * SS), (ys + 0.5) / (K * SS)
    return x, y, (x - CENTRE[0]) / PORTRAIT[0], (y - CENTRE[1]) / PORTRAIT[1]


def onto_box(src, source_ellipse, target_axes):
    """Maps premultiplied src so its ellipse (cx, cy, a, b) lands on an ellipse of target_axes round the portrait's centre."""
    scx, scy, sa, sb = source_ellipse
    ta, tb = target_axes
    x, y, _, _ = grid()
    u, v = (x - CENTRE[0]) / ta, (y - CENTRE[1]) / tb
    return sample(src, scx + u * sa - 0.5, scy + v * sb - 0.5), u, v


def shrink(p):
    h, w = p.shape[0] // SS, p.shape[1] // SS
    return p.reshape(h, SS, w, SS, 4).mean(axis=(1, 3))


def edge_fade(p, units=2):
    """Fades premultiplied pixels out over the last units of the box, so nothing reaches a neighbour token."""
    h, w = p.shape[:2]
    ys, xs = np.mgrid[0:h, 0:w]
    edge = np.minimum.reduce([xs, w - 1 - xs, ys, h - 1 - ys]) / (units * K * SS)
    return p * np.clip(edge, 0, 1)[..., None]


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


def outline(p, width, colour=(0.06, 0.05, 0.05), strength=0.9):
    """Lays a dark edge of width pixels under premultiplied p's silhouette."""
    alpha = Image.fromarray(np.clip(p[..., 3] * 255, 0, 255).astype(np.uint8))
    grown = np.asarray(alpha.filter(ImageFilter.MaxFilter(2 * width + 1)).filter(ImageFilter.GaussianBlur(width / 2))).astype(np.float64) / 255
    under = np.dstack([np.array(colour)[None, None, :] * grown[..., None] * strength, grown * strength])
    return p + under * (1 - p[..., 3:4])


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
    # The art inside the minion frame goes: the token's portrait takes its place.
    ys, xs = np.mgrid[0:h, 0:w]
    art = ((xs - 67) / 47) ** 2 + ((ys - 83.5) / 62) ** 2 < 1
    alpha = np.where(art, 0, alpha)
    # Stone a little lighter and harder, so it reads as grey stone over a dark plate.
    colour = np.clip((colour - 110) * 1.25 + 135, 0, 255)
    pixels = premultiply(np.dstack([colour / 255, alpha]))
    # The shield's outline onto the box less a unit a side: its frame lands just outside the portrait, and the shield
    # stands out round it - wide at the shoulders, the point below the stats.
    ys_, xs_ = np.nonzero(alpha > 0.5)
    left, right, top, bottom = xs_.min(), xs_.max() + 1, ys_.min(), ys_.max() + 1
    x, y, _, _ = grid()
    tx0, tx1, ty0, ty1 = 1.5, BOX[0] - 1.5, 1.0, BOX[1] - 1.0
    out = sample(pixels, left + (x - tx0) / (tx1 - tx0) * (right - left) - 0.5, top + (y - ty0) / (ty1 - ty0) * (bottom - top) - 0.5)
    out = outline(out, 3)
    save("taunt.png", unpremultiply(shrink(out)))


def divine_shield(folder):
    src = premultiply(rgba(folder, "DivineShield_Bubble2.png"))
    out, u, v = onto_box(src, (258, 240, 150, 204), (37, 44))
    r = np.sqrt(u * u + v * v)
    # The fill over the art at 60 % (the art still shows through, tinted gold); the rim and the glow past it full and lit.
    fill = np.clip((r - 0.78) / 0.14, 0, 1)
    out *= (0.6 + 0.4 * fill)[..., None]
    lit = np.exp(-((r - 0.99) / 0.05) ** 2)
    out[..., :3] = out[..., :3] + (out[..., 3:4] - out[..., :3]) * (0.55 * lit)[..., None]
    out = edge_fade(out)
    save("divine-shield.png", unpremultiply(shrink(out)))


def reborn(folder):
    src = rgba(folder, "Reborn.png")
    rgb = src[..., :3]
    cyan = np.minimum(rgb[..., 1], rgb[..., 2]) - rgb[..., 0]
    alpha = np.clip((cyan - 0.06) / 0.3, 0, 1)
    pixels = np.dstack([rgb, alpha])
    pixels[:, 156:] = 0  # only the left minion
    pixels = premultiply(pixels)
    # The oval's outer edge 4 units outside the portrait, as the spectral glow sits round the minion in the game.
    ellipse, target = (88, 109, 61.5, 82.5), (36, 43)
    out, u, v = onto_box(pixels, ellipse, target)
    # The stat gems sit on the lower ring left and right: those sectors take the mirrored upper half instead, blended
    # in over 10 degrees at each side.
    mirrored, _, _ = onto_box(pixels, (ellipse[0], ellipse[1], ellipse[2], -ellipse[3]), target)
    angle = np.degrees(np.arctan2(v, u))
    sector = np.maximum(np.clip(np.minimum(angle - 10, 72 - angle) / 10, 0, 1), np.clip(np.minimum(angle - 108, 170 - angle) / 10, 0, 1))
    out = out * (1 - sector[..., None]) + mirrored * sector[..., None]
    r = np.sqrt(u * u + v * v)
    # The cracks over the art at 85 %; the rim full; nothing past the glow.
    out *= (np.clip((1.12 - r) / 0.1, 0, 1) * (0.85 + 0.15 * np.clip((r - 0.7) / 0.15, 0, 1)))[..., None]
    out = edge_fade(out)
    save("reborn.png", unpremultiply(shrink(out)))


def stealth(folder):
    src = rgba(folder, "Stealth_ss.jpg")
    rgb = src[..., :3] * 255
    green = (rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])) > 25
    spots = np.asarray(Image.fromarray(green.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(5))) > 0
    spots |= disc(green.shape, (44, 152), 16) | disc(green.shape, (120, 152), 16)
    mist = inpaint(rgb, spots)
    # Darkened into smoke: the mist's light and dark kept apart, pulled down and a little violet.
    grey = mist.mean(axis=2, keepdims=True)
    smoke = np.clip((grey - grey.mean()) * 2.2 + 70, 0, 255) * np.array([0.92, 0.88, 1.08])
    pixels = premultiply(np.dstack([np.clip(smoke, 0, 255) / 255, np.ones(green.shape)]))
    out, u, v = onto_box(pixels, (82.5, 102, 49.5, 70), (33, 40))
    r = np.sqrt(u * u + v * v)
    # Over the portrait at 85 %, as the game hides a stealthed minion; a soft edge drifts a unit past the rim.
    out *= (np.clip((1.0 - r) / 0.06, 0, 1) * 0.85)[..., None]
    save("stealth.png", unpremultiply(shrink(out)))


def poison(folder):
    src = Image.open(folder / "Poison.png").convert("RGBA")
    src = src.crop(src.getbbox())
    for out in OUT:
        out.mkdir(parents=True, exist_ok=True)
        src.save(out / "poison.png", optimize=True)


def main():
    global OUT
    folder = Path(sys.argv[1])
    if len(sys.argv) > 2:
        OUT = [Path(sys.argv[2])]
    taunt(folder)
    divine_shield(folder)
    reborn(folder)
    stealth(folder)
    poison(folder)


if __name__ == "__main__":
    main()
