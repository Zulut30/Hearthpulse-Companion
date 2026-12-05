"""Cuts the Battlegrounds tribe emblems out of card portraits into Assets/BgIcons of both UIs (tribe-<key>.png).

Each emblem is a round crop of the HearthstoneJSON portrait (art.hearthstonejson.com/v1/256x/<card id>.jpg, Blizzard
artwork) of one minion of that tribe, framed on the creature's face. The owner's decision of 2026-12-05 (task
TASK-2026-12-05-bg-overlay-polish-2) extends the acceptance of Blizzard artwork of 2026-12-03 to these pictures.
Sources: THIRD-PARTY-NOTICES.txt ("Battlegrounds tribe and tavern tier pictures").

The cards are picked so the tribes differ by colour and outline at 14 to 28 units. Each portrait is pinned by its
SHA-256: a changed file stops the run. The frame (centre x, y and radius in the 256 px portrait) is chosen per card;
the tool checks it: the centroid of the crop's edge energy must lie within 3 % of the disc's diameter of its middle,
so the subject sits centred in the emblem (task AC1, review M1), and prints the offset of every tribe.

Run (needs Pillow and numpy):
    python -I tools/bgicons/fetch_tribe_emblems.py [--portraits <folder with <card id>.jpg>] [<output folder>]
A portrait missing from that folder (for example the app's cache/images/portrait) is downloaded.
"""

import hashlib
import io
import sys
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = [ROOT / "src/Hearthpulse.App/Assets/BgIcons", ROOT / "src/Hearthpulse.UI/Assets/BgIcons"]
SERVER = "https://art.hearthstonejson.com/v1/256x/"

# Key (a Races.ById name, lower case) -> card id, SHA-256 of its 256x portrait, frame (centre x, centre y, radius).
TRIBES = {
    "aberration": ("BG36_101", "72a72de996d3546eb65fc52a341693f694b38291cf91a8c6a2091a36a13e750c", (120, 74, 54)),
    "beast": ("BGS_018", "362206e4ebdd6ffab54c4bd8c838f6125fd654f6ad85b09aa915b9878d79468d", (144, 114, 52)),
    "demon": ("BGS_004", "48358d0ef38962ab6481fc81831aee7aa67cf943a3c379396b1f550ca33c5459", (116, 80, 60)),
    "dragon": ("BGS_019", "a8e1e3181936f9d2fc06e64859c5e8bfd0d766a399d5acb6d246dcc7e8aae0f5", (146, 100, 52)),
    "elemental": ("BGS_116", "c0e9f562ade05ec61f7d0fe6a256fdffe4904e975700748349dce42f1431c173", (140, 116, 58)),
    "mechanical": ("BG26_147", "b01af829e57524840e1982056ca2c58b340dc934dca58d7c3d54591d051ff65c", (126, 70, 48)),
    "murloc": ("EX1_506", "2d2bf34a117e289541451bce8af38ac837a36c505aaeb2ba42e20127ecb63fb7", (98, 88, 56)),
    "naga": ("BG23_000", "5f90622473c63cf493c83bf5ec5b1369cc00295f48cc2011966a2e8eb315c36e", (126, 82, 44)),
    "pirate": ("BG26_814", "ea22dd648bedd57de8d09688e312874b28c1db0c116c4a05a4dac6e7584b86ff", (128, 100, 70)),
    "quilboar": ("BG36_333", "baf77de4edd9fce70fee13b17efde5bad8d99e3678775d3e9c79f166eaa3c2f0", (126, 78, 60)),
    "undead": ("BG25_022", "119c11e8586f04ff54a32af13d503f32d3c09a3e7811d680f60f34eb11754444", (116, 110, 64)),
}

# A 40-unit medallion at overlay scale 1.6 on a 125 % screen is 80 px: 128 keeps more than a pixel a pixel.
PX = 128
CENTRE_TOLERANCE = 0.03


def portrait(card, sha256, folder):
    local = folder / f"{card}.jpg" if folder else None
    if local and local.exists():
        data = local.read_bytes()
    else:
        request = urllib.request.Request(SERVER + card + ".jpg", headers={"User-Agent": "Hearthpulse-tools"})
        with urllib.request.urlopen(request, timeout=30) as response:
            data = response.read()
    digest = hashlib.sha256(data).hexdigest()
    if digest != sha256:
        raise SystemExit(f"{card}: SHA-256 {digest}, expected {sha256}")
    return Image.open(io.BytesIO(data)).convert("RGB")


def disc(image, frame):
    """The frame cut out and scaled to PX x PX, anti-aliased (4x supersampled), transparent outside the disc."""
    cx, cy, r = frame
    if cx - r < 0 or cy - r < 0 or cx + r > image.width or cy + r > image.height:
        raise SystemExit(f"frame {frame} leaves the portrait")
    crop = image.crop((cx - r, cy - r, cx + r, cy + r)).resize((PX, PX), Image.LANCZOS).convert("RGBA")
    ss = 4
    mask = Image.new("L", (PX * ss, PX * ss), 0)
    ImageDraw.Draw(mask).ellipse((0, 0, PX * ss - 1, PX * ss - 1), fill=255)
    crop.putalpha(mask.resize((PX, PX), Image.LANCZOS))
    return crop


def centre_offset(emblem):
    """Where the crop's detail lies: the centroid of its edge energy inside the disc, off the middle, as a share of PX."""
    grey = emblem.convert("RGB").convert("L").filter(ImageFilter.FIND_EDGES)
    energy = np.asarray(grey, dtype=np.float64)
    ys, xs = np.mgrid[0:PX, 0:PX] + 0.5
    inside = np.hypot(xs - PX / 2, ys - PX / 2) < PX / 2 - 3  # the cut's own edge is no detail
    energy = energy * inside
    total = energy.sum()
    return ((xs * energy).sum() / total - PX / 2) / PX, ((ys * energy).sum() / total - PX / 2) / PX


def main():
    args = sys.argv[1:]
    folder = None
    if args[:1] == ["--portraits"]:
        if len(args) < 2:
            sys.exit("--portraits needs a folder")
        folder, args = Path(args[1]), args[2:]
    out = [Path(args[0])] if args else OUT
    emblems, off = {}, []
    for key, (card, sha256, frame) in TRIBES.items():
        emblems[key] = disc(portrait(card, sha256, folder), frame)
        dx, dy = centre_offset(emblems[key])
        print(f"tribe-{key}.png: {card} frame {frame}, detail off the middle by ({dx:+.1%}, {dy:+.1%})")
        if max(abs(dx), abs(dy)) > CENTRE_TOLERANCE:
            off.append(card)
    if off:
        raise SystemExit(f"the subject is off the middle in {', '.join(off)}: move their frames")
    for key, emblem in emblems.items():
        for target in out:
            target.mkdir(parents=True, exist_ok=True)
            emblem.save(target / f"tribe-{key}.png", optimize=True)


if __name__ == "__main__":
    main()
