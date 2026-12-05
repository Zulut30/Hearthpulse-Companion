"""Cuts the Battlegrounds minion token's game art out of hearthstone.wiki.gg files into Assets/BgKeywords of both UIs.

The pictures are Blizzard artwork taken from the wiki: the owner's decision of 2026-12-03 against legal finding
LEGAL-2026-12-02 2a, extended to the token's frame, gems and tier shield by TASK-2026-12-04-bg-overlay-hsreplay-layout
("Decisions"). Sources, authors and dates: THIRD-PARTY-NOTICES.txt ("Battlegrounds minion tokens").

The token is a minion on the board as the game draws it, in an 88 x 120 unit cell: the oval frame round (44, 62), its
outer edge 33 x 44.3 units (semi-axes) and the portrait inside it 28.6 x 38.8, the tier shield above it, the attack gem
bottom left, the health drop bottom right, the poison vial bottom centre. Every picture that fills the cell (the frames
and the keyword effects) is drawn at 3 pixels a unit, so the views stack them on one box; the small ones (gems, tier
shields) are cut to their own outline at 4 pixels a unit and placed by TokenGeometry.cs, which takes the numbers this
script prints.

- frame.png: the in-play frame of Dormant_ss.png (a dormant minion: a frame without gems), keyed off the board, the
  trigger mark at its bottom painted out from the ring on either side, then trued up (true_up: the left half mirrored
  over the right, the mount at the left and the board shadow gone); frame-golden.png the same metal turned gold, as the
  game's golden minion wears it.
- attack.png, health.png: the attack gem with its sword and the health drop (Attack_icon_large.png,
  Health_icon_large.png), their own pixels; the gem 18 units across (the game's is 15.5 at this frame: a little larger,
  so the number reads at overlay scale 0.7).
- tier-1.png .. tier-7.png: the tavern tier shield with its stars from Battlegrounds card renders of each tier, 27 units
  high, on one canvas (tier 7's last star hangs below the shield).
- taunt: the stone shield of Taunt_ss.jpg, keyed off the parchment, the stat gems painted out, its art oval laid on the
  token's portrait so the shield stands round the frame as in the game;
- divine shield: DivineShield_Bubble2.png, its rim 5 units outside the frame, the gold fill over the art at 60 % and the
  rim brightened, the glow fading out before the box's edge;
- reborn: the cyan spectral oval of Reborn.png (the pixels' cyan excess as alpha), 4 units outside the frame, the parts
  the stat gems hide filled from the mirrored upper half, the cracks over the art at 85 %;
- stealth: the mist inside the frame of Stealth_ss.jpg, the "Zz" and the stat gems painted out, darkened into smoke
  over the portrait.
The poison vial (Poison.png, for Poisonous and Venomous) keeps its own pixels, trimmed.
- deathrattle.png: the skull and crossbones under the in-play Loot Hoarder of Loot_Hoarder_screenshot.jpg, its bone keyed
  off the parchment and the frame (light and cool against warm or dark), the dark sockets inside it kept, a dark edge laid
  under it as the game draws it; 16 units wide, centred on the frame's lower rim.
- portrait-mask.png, portrait-mask-golden.png (--masks, from the frames already cut): the portrait's slot as the game
  cuts it (the buildbgframe technique): a 4-connected flood fill from the slot's middle over the frame's pixels with alpha
  145 or less, grown 2 pixels each way (a 5 x 5 square), so the art runs under the rim. Opaque inside, clear outside.
  The script prints the slot's bounds before growing (TokenGeometry.Aperture / GoldenAperture) and fails when the fill
  leaks out of the frame.

Run (needs Pillow and numpy):
    python -I tools/bgtokens/cut_keyword_effects.py <folder with the downloaded wiki files> [<output folder>]
The frames committed on 2026-12-05 were trued up from the earlier cut, once (each pass resamples the picture):
    python -I tools/bgtokens/cut_keyword_effects.py --true-up-frame
The portrait masks, after any new cut of the frames:
    python -I tools/bgtokens/cut_keyword_effects.py --masks
The Deathrattle mark alone (the other downloads need not be at hand):
    python -I tools/bgtokens/cut_keyword_effects.py --deathrattle <folder with Loot_Hoarder_screenshot.jpg>
"""

import sys
from collections import deque
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = [ROOT / "src/Hearthpulse.App/Assets/BgKeywords", ROOT / "src/Hearthpulse.UI/Assets/BgKeywords"]

K = 3  # pixels per unit of the cell-sized pictures
KS = 4  # pixels per unit of the small ones
BOX = (88, 120)
CENTRE = (44, 62)  # the frame's centre in the box
MINION = (33, 44.3)  # the frame's outer semi-axes
PORTRAIT = (28.6, 38.8)  # the portrait's semi-axes, inside the frame
SS = 2  # supersampling

# Dormant_ss.png: the frame's centre, outer and inner semi-axes in its pixels.
DORMANT = (72.2, 89.5, 60.0, 80.5, 52.0, 70.5)

GEM = 18  # the attack gem's outer diameter, units
ATTACK_AT = (23.0, 89.6)  # the attack gem's centre (the number's), units
HEALTH_AT = (66.4, 89.2)  # the middle of the health drop's round part (the number's)
TIER_HEIGHT = 27  # the tier shield's height, units; its top at 0, centred
VIAL_WIDTH = 12.5  # the poison vial, its top at the frame's lower edge less a quarter of its height

SHIELD_CARDS = {1: "BG20_100", 2: "BG21_015", 3: "BG23_004", 4: "BG24_018", 5: "BG21_004", 6: "BG22_403", 7: "BG25_034"}


def rgba(folder, name):
    return np.asarray(Image.open(folder / name).convert("RGBA")).astype(np.float64) / 255


def to_image(pixels):
    return Image.fromarray(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8), "RGBA")


def save(name, image):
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
    """The box's supersampled pixel centres in units, and their place relative to the frame (1 on its outer edge)."""
    w, h = BOX[0] * K * SS, BOX[1] * K * SS
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float64)
    x, y = (xs + 0.5) / (K * SS), (ys + 0.5) / (K * SS)
    return x, y, (x - CENTRE[0]) / MINION[0], (y - CENTRE[1]) / MINION[1]


def onto_box(src, source_ellipse, target_axes):
    """Maps premultiplied src so its ellipse (cx, cy, a, b) lands on an ellipse of target_axes round the frame's centre."""
    scx, scy, sa, sb = source_ellipse
    ta, tb = target_axes
    x, y, _, _ = grid()
    u, v = (x - CENTRE[0]) / ta, (y - CENTRE[1]) / tb
    return sample(src, scx + u * sa - 0.5, scy + v * sb - 0.5), u, v


def shrink(p):
    h, w = p.shape[0] // SS, p.shape[1] // SS
    return p.reshape(h, SS, w, SS, 4).mean(axis=(1, 3))


def box_image(p):
    return to_image(unpremultiply(shrink(p)))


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


def fill_sector(out, u, v, start, end, blend=6):
    """Replaces the pixels between angles start and end (degrees, 90 is straight down) with the ring on either side of
    them at the same distance from the centre, blended across, so a mark over the ring leaves no gap."""
    angle = np.degrees(np.arctan2(v, u))
    r = np.sqrt(u * u + v * v)
    t = np.clip((angle - start) / (end - start), 0, 1)

    def at(deg):
        rad = np.radians(deg)
        return sample(out, (CENTRE[0] + np.cos(rad) * r * MINION[0]) * K * SS - 0.5, (CENTRE[1] + np.sin(rad) * r * MINION[1]) * K * SS - 0.5)

    across = at(start) * (1 - t[..., None]) + at(end) * t[..., None]
    weight = np.clip(np.minimum(angle - start, end - angle) / blend + 0.5, 0, 1)
    return out * (1 - weight[..., None]) + across * weight[..., None]


def frame(folder):
    src = rgba(folder, "Dormant_ss.png")
    rgb = src[..., :3] * 255
    warm = rgb[..., 0] - rgb[..., 2]
    h, w = warm.shape
    cx, cy, ao, bo, ai, bi = DORMANT
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float64)
    r_out = np.sqrt(((xs - cx) / ao) ** 2 + ((ys - cy) / bo) ** 2)
    r_in = np.sqrt(((xs - cx) / ai) ** 2 + ((ys - cy) / bi) ** 2)
    # The board round the frame is warm tan, the frame grey: alpha falls as a pixel turns warm, its colour unmixed from
    # the board's. The portrait inside is cut on the inner ellipse, a pixel's width soft.
    board = np.median(rgb[(warm > 50) & (r_out > 1.15)], axis=0)
    keyed = np.clip((52 - warm) / 30, 0, 1)
    inside = np.clip((r_in - 1) * ai + 0.5, 0, 1)
    alpha = keyed * inside * (r_out < 1.14)
    colour = np.where(keyed[..., None] > 0.05, (rgb - (1 - keyed[..., None]) * board) / np.maximum(keyed[..., None], 0.05), 0)
    pixels = premultiply(np.dstack([np.clip(colour, 0, 255) / 255, alpha]))
    out, u, v = onto_box(pixels, (cx, cy, ao, bo), MINION)
    # The trigger mark over the bottom of the ring, and the disc it sits on, go: the ring on either side closes over them.
    out = fill_sector(out, u, v, 64, 116)
    save_frames(true_up(out, u, v))


def true_up(out, u, v):
    """Makes the cut ring the game's: even on both sides and round the portrait. The screenshot's ring is lit warm on the
    right, so the key took its outer half there (2.7 units of ring against 5 on the left) and the art looked shifted right;
    the left half is mirrored over it. The mount at the ring's left (170 degrees) poked out above the attack gem, and the
    board shadow under the ring turned into a smear of gold on the golden frame: both go."""
    out = fill_sector(out, u, v, 158, 180)
    x, y, _, _ = grid()
    mirrored = sample(out, (2 * CENTRE[0] - x) * K * SS - 0.5, y * K * SS - 0.5)
    right = np.clip((x - CENTRE[0]) / 1.5 + 0.5, 0, 1)[..., None]
    out = out * (1 - right) + mirrored * right
    r = np.sqrt(u * u + v * v)
    return out * np.clip((1.03 - r) / 0.03, 0, 1)[..., None]


def save_frames(out):
    save("frame.png", box_image(out))
    save("frame-golden.png", box_image(gild(out)))


def true_up_cut_frame():
    """Applies true_up to the frame.png already cut (hearthstone.wiki.gg refuses scripted downloads, so the source may be
    out of reach): the picture is read back at the supersampled size and saved with its golden twin."""
    cut = Image.open(OUT[0] / "frame.png").convert("RGBA")
    big = cut.resize((cut.width * SS, cut.height * SS), Image.BILINEAR)
    pixels = premultiply(np.asarray(big).astype(np.float64) / 255)
    _, _, u, v = grid()
    save_frames(true_up(pixels, u, v))


def gild(premultiplied):
    """The frame's grey metal as gold: its light kept, its colour taken from a ramp of dark bronze to pale gold."""
    p = unpremultiply(premultiplied)
    light = p[..., :3].mean(axis=2)
    light = np.clip((light - 0.18) / 0.62, 0, 1)
    stops = np.array([[0.0, 0.16, 0.10, 0.03], [0.45, 0.62, 0.44, 0.12], [0.75, 0.93, 0.76, 0.30], [1.0, 1.0, 0.95, 0.70]])
    gold = np.dstack([np.interp(light, stops[:, 0], stops[:, i]) for i in (1, 2, 3)])
    return premultiply(np.dstack([gold, p[..., 3]]))


def small(name, image, scale):
    """Trims image to its outline, scales it by scale (units a source pixel) at KS pixels a unit; returns its size in units."""
    image = image.crop(image.getbbox())
    size = (round(image.width * scale * KS), round(image.height * scale * KS))
    save(name, image.convert("RGBa").resize(size, Image.LANCZOS).convert("RGBA"))
    return image.width * scale, image.height * scale


def gems(folder):
    attack = Image.open(folder / "Attack_icon_large.png").convert("RGBA")
    a = np.asarray(attack).astype(np.float64)
    gold = (a[..., 0] > 150) & (a[..., 1] > 100) & (a[..., 2] < 90) & (a[..., 3] > 128)
    ys, xs = np.nonzero(gold)
    # The gold fill and the stone rim round it: the rim is an eighth of the fill's diameter on each side.
    fill = xs.max() - xs.min() + 1
    centre = ((xs.min() + xs.max() + 1) / 2, (ys.min() + ys.max() + 1) / 2)
    scale = GEM / (fill * 1.25)
    left, top = attack.getbbox()[:2]
    width, height = small("attack.png", attack, scale)
    print(f"Attack: X {ATTACK_AT[0] - (centre[0] - left) * scale:.2f}, Y {ATTACK_AT[1] - (centre[1] - top) * scale:.2f}, W {width:.2f}, H {height:.2f}")

    health = Image.open(folder / "Health_icon_large.png").convert("RGBA")
    a = np.asarray(health).astype(np.float64)
    red = (a[..., 0] > 120) & (a[..., 1] < 80) & (a[..., 2] < 80) & (a[..., 3] > 128)
    ys, xs = np.nonzero(red)
    fill = xs.max() - xs.min() + 1
    # The number sits in the drop's round part: a circle of the fill's width resting on its bottom.
    centre = ((xs.min() + xs.max() + 1) / 2, ys.max() + 1 - fill / 2)
    scale = GEM / (fill * 1.25)
    left, top = health.getbbox()[:2]
    width, height = small("health.png", health, scale)
    print(f"Health: X {HEALTH_AT[0] - (centre[0] - left) * scale:.2f}, Y {HEALTH_AT[1] - (centre[1] - top) * scale:.2f}, W {width:.2f}, H {height:.2f}")


def shield_mask(cards):
    """The tier shield's outline on the card renders' grid (as tools/bgicons/cut_bg_icons.py finds it): where five renders
    of tiers 1-5 agree, its left half mirrored, the plate between the rim filled."""
    x0, y0 = 135, 123
    stack = np.stack([c[y0:y0 + 407, x0:x0 + 367] for c in cards])
    diff = np.max([np.abs(stack[a, ..., :3] - stack[b, ..., :3]).max(axis=2) for a in range(5) for b in range(a + 1, 5)], axis=0)
    agree = (diff < 18) & (stack[..., 3].min(axis=0) > 200)
    h, w = agree.shape
    axis = 176.5
    half = int(axis) + 1
    left = agree[:, :half].copy()
    ys, xs = np.mgrid[0:h, 0:w]
    ys, xs = ys[:, :half], xs[:, :half]
    left &= ~((ys >= 300) & (xs < 84 + (ys - 328) * (79 / 42)))
    left &= ys < 377
    marks = Image.fromarray(np.pad(~left, ((1, 1), (1, 0)), constant_values=True).astype(np.uint8) * 255, "L").copy()
    ImageDraw.floodfill(marks, (0, 0), 128)
    left = (np.asarray(marks) != 128)[1:-1, 1:]
    mask = np.zeros((h, w), bool)
    mask[:, :half] = left
    for x in range(half, w):
        source = int(round(2 * axis - x))
        if 0 <= source < half:
            mask[:, x] = left[:, source]
    return mask, (x0, y0)


def tiers(folder):
    cards = {}
    for tier, card in SHIELD_CARDS.items():
        image = Image.open(folder / f"{card}_Battlegrounds.png").convert("RGBA")
        if image.size != (1359, 1767):
            # The smaller renders lie on the same grid.
            image = image.resize((1359, 1767), Image.LANCZOS)
        cards[tier] = np.asarray(image).astype(np.float64)
    mask, (x0, y0) = shield_mask([cards[t] for t in range(1, 6)])
    h, w = mask.shape
    ys, xs = np.nonzero(mask)
    shield_top, shield_bottom = ys.min(), ys.max() + 1
    shield_height = shield_bottom - shield_top
    rows, cols = np.mgrid[0:h, 0:w]
    # Tier 7's last star hangs below the shield's point: there its gold and dark rim join the outline, nowhere else (the
    # card's own art round the shield has gold too).
    hanging = (np.abs(cols - 176.5) < 48) & (rows > shield_bottom - 60)
    crops = {}
    for tier, card in cards.items():
        crop = card[y0:y0 + h, x0:x0 + w]
        alpha = mask.astype(np.float64)
        if tier == 7:
            yellow = (crop[..., 0] > 170) & (crop[..., 1] > 140) & (crop[..., 2] < 110) & hanging
            rim = np.asarray(Image.fromarray(yellow.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(13))) > 0
            alpha = np.maximum(alpha, rim & ~mask & hanging)
            alpha = np.asarray(Image.fromarray((alpha * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))).astype(np.float64) / 255
            alpha = np.where(mask, 1.0, alpha)
        crops[tier] = np.dstack([crop[..., :3], alpha * 255])
    union = np.zeros((h, w), bool)
    for crop in crops.values():
        union |= crop[..., 3] > 8
    uy, ux = np.nonzero(union)
    left, top, right, bottom = ux.min(), uy.min(), ux.max() + 1, uy.max() + 1
    scale = TIER_HEIGHT / shield_height
    size = (round((right - left) * scale * KS), round((bottom - top) * scale * KS))
    for tier, crop in crops.items():
        image = Image.fromarray(np.clip(np.rint(crop[top:bottom, left:right]), 0, 255).astype(np.uint8), "RGBA")
        save(f"tier-{tier}.png", image.convert("RGBa").resize(size, Image.LANCZOS).convert("RGBA"))
    width = (right - left) * scale
    print(f"Tier: X {CENTRE[0] - width / 2:.2f}, Y {(top - shield_top) * scale:.2f}, W {width:.2f}, H {(bottom - top) * scale:.2f}")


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
    gems_ = disc(alpha.shape, (29, 127), 15) | disc(alpha.shape, (101, 126), 15)
    colour = inpaint(colour, gems_ & (alpha > 0))
    # The art and the oval frame round it go: the token's portrait and frame take their place.
    ys, xs = np.mgrid[0:h, 0:w]
    art = ((xs - 67) / 47) ** 2 + ((ys - 83.5) / 62) ** 2 < 1
    alpha = np.where(art, 0, alpha)
    colour = np.clip((colour - 110) * 1.25 + 135, 0, 255)
    pixels = premultiply(np.dstack([colour / 255, alpha]))
    # The art oval on the token's portrait: the shield stands round the frame as the game draws it.
    out, _, _ = onto_box(pixels, (67, 83.5, 47, 62), PORTRAIT)
    out = outline(out, 3)
    save("taunt.png", box_image(edge_fade(out, 1)))


def divine_shield(folder):
    src = premultiply(rgba(folder, "DivineShield_Bubble2.png"))
    out, u, v = onto_box(src, (258, 240, 150, 204), (MINION[0] + 5, MINION[1] + 5))
    r = np.sqrt(u * u + v * v)
    # The fill over the art at 60 % (the art still shows through, tinted gold); the rim and the glow past it full and lit.
    fill = np.clip((r - 0.78) / 0.14, 0, 1)
    out *= (0.6 + 0.4 * fill)[..., None]
    lit = np.exp(-((r - 0.99) / 0.05) ** 2)
    out[..., :3] = out[..., :3] + (out[..., 3:4] - out[..., :3]) * (0.55 * lit)[..., None]
    save("divine-shield.png", box_image(edge_fade(out)))


def reborn(folder):
    src = rgba(folder, "Reborn.png")
    rgb = src[..., :3]
    cyan = np.minimum(rgb[..., 1], rgb[..., 2]) - rgb[..., 0]
    alpha = np.clip((cyan - 0.06) / 0.3, 0, 1)
    pixels = np.dstack([rgb, alpha])
    pixels[:, 156:] = 0  # only the left minion
    pixels = premultiply(pixels)
    # The oval's outer edge 4 units outside the frame, as the spectral glow sits round the minion in the game.
    ellipse, target = (88, 109, 61.5, 82.5), (MINION[0] + 4, MINION[1] + 4)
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
    save("reborn.png", box_image(edge_fade(out)))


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
    out, u, v = onto_box(pixels, (82.5, 102, 49.5, 70), (PORTRAIT[0] + 1, PORTRAIT[1] + 1))
    r = np.sqrt(u * u + v * v)
    # Over the portrait at 85 %, as the game hides a stealthed minion, up to the frame.
    out *= (np.clip((1.0 - r) / 0.06, 0, 1) * 0.85)[..., None]
    save("stealth.png", box_image(out))


def poison(folder):
    src = Image.open(folder / "Poison.png").convert("RGBA")
    src = src.crop(src.getbbox())
    save("poison.png", src)
    height = VIAL_WIDTH * src.height / src.width
    print(f"Vial: X {CENTRE[0] - VIAL_WIDTH / 2:.2f}, Y {CENTRE[1] + MINION[1] - height / 4:.2f}, W {VIAL_WIDTH:.2f}, H {height:.2f}")


SLOT_SEED = (132, 186)  # a pixel in the middle of the frame's slot, frame pixels
SLOT_ALPHA = 145  # a pixel this clear or clearer is the slot
SLOT_GROW = 2  # pixels the mask runs under the rim
DEATHRATTLE_WIDTH = 16  # units
DEATHRATTLE_AT = (44, 107)  # the mark's centre: the frame's lower rim


def slot(alpha):
    """The frame's slot: a 4-connected flood fill from SLOT_SEED over pixels with alpha SLOT_ALPHA or less."""
    h, w = alpha.shape
    hole = np.zeros((h, w), bool)
    x, y = SLOT_SEED
    hole[y, x] = True
    queue = deque([SLOT_SEED])
    while queue:
        x, y = queue.popleft()
        for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            if 0 <= nx < w and 0 <= ny < h and not hole[ny, nx] and alpha[ny, nx] <= SLOT_ALPHA:
                hole[ny, nx] = True
                queue.append((nx, ny))
    return hole


def masks():
    for frame_name, mask_name, constant in (("frame.png", "portrait-mask.png", "Aperture"),
                                             ("frame-golden.png", "portrait-mask-golden.png", "GoldenAperture")):
        alpha = np.asarray(Image.open(OUT[0] / frame_name).convert("RGBA"))[..., 3]
        hole = slot(alpha)
        ys, xs = np.nonzero(hole)
        left, top, right, bottom = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1
        width, height = (right - left) / K, (bottom - top) / K
        # A fill that leaked through a gap in the ring would take the whole box.
        if not (50 <= width <= 66 and 70 <= height <= 86):
            raise SystemExit(f"{frame_name}: the slot is {width:.2f} x {height:.2f} units, the fill leaked out of the frame")
        grown = Image.fromarray(hole.astype(np.uint8) * 255, "L").filter(ImageFilter.MaxFilter(2 * SLOT_GROW + 1))
        mask = Image.new("RGBA", grown.size, (255, 255, 255, 0))
        mask.putalpha(grown)
        save(mask_name, mask)
        print(f"{constant}: X {left / K:.2f}, Y {top / K:.2f}, W {width:.2f}, H {height:.2f}")


def specks(mask, smallest):
    """The 8-connected parts of mask smaller than smallest pixels: JPEG noise and the frame's highlights, not bone."""
    h, w = mask.shape
    seen = np.zeros_like(mask)
    out = np.zeros_like(mask)
    for y0, x0 in zip(*np.nonzero(mask)):
        if seen[y0, x0]:
            continue
        part, queue = [], deque([(y0, x0)])
        seen[y0, x0] = True
        while queue:
            y, x = queue.popleft()
            part.append((y, x))
            for ny in range(max(y - 1, 0), min(y + 2, h)):
                for nx in range(max(x - 1, 0), min(x + 2, w)):
                    if mask[ny, nx] and not seen[ny, nx]:
                        seen[ny, nx] = True
                        queue.append((ny, nx))
        if len(part) < smallest:
            for y, x in part:
                out[y, x] = True
    return out


def deathrattle(folder):
    src = Image.open(folder / "Loot_Hoarder_screenshot.jpg").convert("RGB")
    # The skull and crossbones under the frame; left of x 50 the attack gem's white digit begins.
    rgb = np.asarray(src.crop((50, 128, 104, 174))).astype(np.float64)
    light = rgb.mean(axis=2)
    warm = rgb[..., 0] - rgb[..., 2]
    # Bone is light and cool: the parchment is warm, the frame's metal darker.
    alpha = np.clip((light - 110) / 40, 0, 1) * np.clip((40 - warm) / 20, 0, 1)
    # The sockets and the shading inside the skull are dark: whatever the background fill cannot reach is the mark.
    solid = Image.fromarray(((alpha > 0.5) * 255).astype(np.uint8), "L").filter(ImageFilter.MaxFilter(3))
    marks = Image.fromarray(np.pad(np.asarray(solid), 1), "L").copy()
    ImageDraw.floodfill(marks, (0, 0), 128)
    inside = (np.asarray(marks) != 128)[1:-1, 1:-1] & (np.asarray(solid) == 0)
    alpha = np.where(inside, 1.0, alpha)
    alpha = np.where(specks(alpha > 0.04, 12), 0, alpha)
    ys, xs = np.nonzero(alpha > 0.04)
    alpha, rgb = alpha[ys.min():ys.max() + 1, xs.min():xs.max() + 1], rgb[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    # A clear edge pixel keeps the mark's own colour, not the board's.
    bone = np.median(rgb[alpha > 0.9], axis=0)
    colour = np.where(alpha[..., None] > 0.9, rgb, bone * (light[ys.min():ys.max() + 1, xs.min():xs.max() + 1, None] / bone.mean()).clip(0.6, 1.1))
    pixels = premultiply(np.dstack([np.clip(colour, 0, 255) / 255, alpha]))
    w = DEATHRATTLE_WIDTH * KS
    h = round(w * pixels.shape[0] / pixels.shape[1])
    pad = 3  # room for the edge
    image = to_image(pixels).convert("RGBa").resize((w - 2 * pad, h - 2 * pad), Image.LANCZOS)
    canvas = Image.new("RGBa", (w, h))
    canvas.paste(image, (pad, pad))
    out = outline(np.asarray(canvas).astype(np.float64) / 255, 2, strength=0.95)
    save("deathrattle.png", to_image(unpremultiply(out)))
    height = DEATHRATTLE_WIDTH * h / w
    print(f"Deathrattle: X {DEATHRATTLE_AT[0] - DEATHRATTLE_WIDTH / 2:.2f}, Y {DEATHRATTLE_AT[1] - height / 2:.2f}, W {DEATHRATTLE_WIDTH:.2f}, H {height:.2f}")


def main():
    global OUT
    if sys.argv[1] == "--true-up-frame":
        true_up_cut_frame()
        return

    if sys.argv[1] == "--masks":
        masks()
        return

    if sys.argv[1] == "--deathrattle":
        deathrattle(Path(sys.argv[2]))
        return

    folder = Path(sys.argv[1])
    if len(sys.argv) > 2:
        OUT = [Path(sys.argv[2])]
    frame(folder)
    gems(folder)
    tiers(folder)
    taunt(folder)
    divine_shield(folder)
    reborn(folder)
    stealth(folder)
    poison(folder)
    deathrattle(folder)


if __name__ == "__main__":
    main()
