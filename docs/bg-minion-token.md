# Battlegrounds minion token

One control, `MinionToken` (WPF `src/Hearthpulse.App/Overlay/MinionToken.cs`, Avalonia
`src/Hearthpulse.UI/Overlay/MinionToken.cs`), draws a Battlegrounds minion as the game draws it on the board. It is bound
to a `MinionFace` (`src/Hearthpulse.Core/Battlegrounds/MinionFace.cs`): card id, attack, health, golden, base stats from
the card data, damaged, marks, tier. The opponent popup (`lobby-popup`) shows it at 88 x 120; the match page uses the
same control at other heights (TASK-2026-12-05-bg-board-tokens).

## Geometry

Everything is drawn in units of an 88 x 120 cell, scaled by `ActualHeight / 120`; the control takes any size with that
aspect. Boxes live in `src/Hearthpulse.Presentation/Overlay/TokenGeometry.cs` and are the numbers
`tools/bgtokens/cut_keyword_effects.py` prints for the pictures it cuts into `Assets/BgKeywords` of both UIs.

The portrait follows the owner's buildbgframe technique (rules only, none of its code, sprites or fonts):

- The mask is the frame's own slot: a 4-connected flood fill from the slot's middle (frame pixel 132, 186) over pixels
  with alpha 145 or less, grown 2 pixels each way so the art runs under the rim. `--masks` writes
  `portrait-mask.png` / `portrait-mask-golden.png` and prints the slot's bounds, which are `TokenGeometry.Aperture` /
  `GoldenAperture` (15.33, 23.33, 57.33 x 77.67 units). Re-run it after any new cut of the frames;
  `MinionTokenFrameTests` fails when the masks and the frames disagree.
- The art (CardArt's portrait, white margins already trimmed by `ArtTrim`) fills the slot plus `ApertureMargin` (1 unit)
  each side, scaled to fill, centred at 0.50 across and 0.46 down: `TokenGeometry.ArtSource`.

## Layers

`TokenGeometry.PartsOf`, bottom up: Taunt's shield, portrait, Stealth mist, frame (or the golden frame), Reborn ring,
Divine Shield bubble, Windfury gusts (or Mega-Windfury's), Deathrattle mark, tier shield, attack gem and number, health
drop and number, poison vial (Poisonous or Venomous). Deathrattle and the vial share the bottom of the frame: with both,
the vial is drawn. Deathrattle is the card's printed mechanic (`MinionFaces.Build`), not an entity tag.

## Numbers

- `StatNumber.Short`, one rule for the whole app (the replay library's board too): whole up to 999, then the language's suffix
  (English `k`, `M`, `B`; Russian Cyrillic `к`, `М`, `Б`, keys `Overlay.Stat.*`; owner, 2026-12-09), one decimal while
  the whole part is one digit, rounded to the nearest with halves up in decimal (1383 is "1,4к" in Russian and "1.4k" in
  English, 1950 "2k", 999 500 "1M"). The exact number stays in the
  accessible name and the tooltip.
- Colours by `StatTone`: `KeywordStatPlain` as printed (or a card missing from the data), `KeywordStatBuffed` above the
  card's base, `KeywordStatDamaged` for damaged health (stronger than buffed); outline `KeywordStatOutline`, never under
  2 screen pixels (`TokenGeometry.NumberOutlineAt`). The keys start with `Keyword`, so no theme recolours them.

## Portrait cache

`TokenPortraits` (one per UI) composes the masked portrait once per `(card id, golden)` on the UI thread, at 2 pixels a
unit over `TokenGeometry.PortraitBox` (the slot plus `ApertureMargin`, one unit each side, so the mask grown past the
slot is covered), from art CardArt already holds in memory; at most 128 are kept, the one used longest ago
goes first. Drawing a token never decodes art or builds a mask. Until the art is in memory the slot is filled with
`Surface4` through the same mask, and the token draws again when CardArt delivers it (posted to the dispatcher: art
already on disk ends the load inside the draw that asked for it). Avalonia disposes an evicted portrait's surface once
that pass is over.

## Assets

All in `src/Hearthpulse.{App,UI}/Assets/BgKeywords`, the same bytes in both UIs, sources and dates in
`THIRD-PARTY-NOTICES.txt` ("Battlegrounds minion tokens"). `deathrattle.png` is cut from the wiki's
`Loot_Hoarder_screenshot.jpg` (`--deathrattle <folder>`); the masks come from the frames. The client's own files (the
Belwe font, the wind textures) and HearthSim's Joust sprites are not used (owner, 2026-12-05).

## Checks

`TokenGeometryTests`, `TokenPortraitCacheTests`, `MinionTokenFrameTests`, `LobbyPopupTests` (Presentation.Tests);
`StatNumberTests`, `LocBindingTests.BgBadges`, `BgBadgesMarkupTests`, `ThemeContrastTests` (Hearthpulse.Tests). Render
group `bgtokens` draws `bg-tokens.png`, the sixteen cases at 120, 96 and 76 high; `lobbypopup` draws
`overlay-popup-tokens-*`.
