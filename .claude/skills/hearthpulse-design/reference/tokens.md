# Hearthpulse design tokens (reference)

Source of truth: `src/Hearthpulse.App/Themes/Theme.xaml` (WPF) and `src/Hearthpulse.UI/Themes/Theme.axaml`
(Avalonia). Values below are the built-in **Tavern** palette. Under another theme the WPF app recolours every hex in
Theme.xaml through `ThemePalette.Map` (see SKILL.md), so never copy these hex values into a view - reference the key.

## Base colours (`<Color x:Key="...Color">`, identical in both files)

| Key | Hex | Brush key | Use |
|---|---|---|---|
| BgColor | #140D08 | `Bg` | window background, ink |
| SurfaceColor | #21160E | `Surface` | lowest panel |
| Surface2Color | #2B1D12 | `Surface2` | panel fill |
| Surface3Color | #3A2817 | `Surface3` | raised plate, live bar |
| Surface4Color | #4A331E | `Surface4` | pills, chips, icon-button fill |
| BorderColor | #3D2A19 | `Border`, `PanelEdge` | hairlines, chart grid |
| OutlineColor | #6E4E2C | `Outline` | stronger edge (live bar) |
| TextColor | #F4E7C9 | `Text` | body text (parchment) |
| MutedColor | #CDB894 | `Muted`, `TierC` | secondary text, icons, labels |
| FaintColor | #8F7A5C | `Faint` | separators, glyphs, empty-box placeholders, disabled (below AA: not for text to be read) |
| AccentColor | #E9B949 | `Accent` | gold accent |
| AccentDeepColor | #C48E2C | `AccentDeep` | darker gold |
| AccentContainerColor | #5A3D17 | `AccentContainer` | icon cookie fill behind gold glyphs |
| SecondaryContainerColor | #3F2C19 | `SecondaryContainer` | neutral container |
| PositiveColor | #8CCF63 | `Positive` | wins, gains (fixed) |
| NegativeColor | #EC6A52 | `Negative`, `TierD` | losses, errors (fixed) |
| InfoColor | #6FB8F2 | `Info` | neutral information (fixed) |

## Other brushes (both files unless noted)

| Key | Value | Use |
|---|---|---|
| AccentSoft | #1FE9B949 | faint gold wash |
| AccentLine | #99E9B949 | gold line |
| OnAccent | #2A1906 | text on gold (PrimaryButton, chart tag) |
| OnAccentContainer | #FBE3A6 | text on AccentContainer |
| OnSecondaryContainer | #EBDDBD | ghost-button text |
| PositiveSoft / NegativeSoft | #228CCF63 / #24EC6A52 | tinted backgrounds (fixed) |
| Hover / Pressed | #12F4E7C9 / #1FF4E7C9 | state layers |
| Decor / DecorStrong | #0EE9B949 / #16E9B949 | decorative shapes |
| OverlayPanel | #F0201510 | overlay panel fill |
| OverlayPanelSolid | WPF: gradient #FA2C1F14→#FA1C130C; Avalonia: solid #FA201510 | opaque overlay panel |
| OverlayPopupSolid | same as OverlayPanelSolid | the card pool popup beside a hand card; not in `OverlayViewModel.BackdropBrushes`, so the Overlay opacity setting never fades it (it lies over the busiest part of the board) |
| OverlayBorder | #40E9B949 | overlay panel edge |
| OverlayBadgeShade | #CC140D08 | shade behind overlay badges (both files) |
| OverlayPlaceholder | #E6201510 | layout-mode placeholder (WPF only) |
| Row | #2E1F13 | list row plate |
| TileFade | gradient from Row | card-tile art fade |
| Ink | = BgColor | ink behind small art badges |
| GoldTrim | #8A6533 | ornament/frame trim, Wave default stroke |
| SelectedEdge | #A27839 | selected plate edge |
| SelectedFill, PrimaryFill, PrimaryFillHover | gradients | selected plate, gold button |
| ManaGem | #3D7BE0 | flat mana blue (fixed); cost badges draw the `ManaCost` control (`Assets/mana-gem.png`), not this brush |
| RarityCommon/Rare/Epic/Legendary | #D8CDB8 / #5B9BFF / #B98AF5 / #FFB547 | rarity (fixed) |
| TierS/A/B/C/D | #FFC857 / #8CCF63 / #7CC0FF / Muted / Negative | tier letters (fixed) |
| TierTripleColor / TierTripleClearColor / TierTripleGlow | #FFC857 / #00FFC857 / ring | the triple glow over a shop minion (fixed): clear to 0.62 of the radius, the brightest at 0.78, 70 % |
| KeywordShield(Color) | #FFE27A | Battlegrounds Divine Shield glyph (fixed, like every `Keyword*`: the game's colours in all presets) |
| KeywordTaunt | #C9C7C2 | Taunt glyph |
| KeywordWindfury | #D9E8F5FF | Windfury and Mega-Windfury: the glyph and the lobby popup token's gusts |
| KeywordReborn(Color) | #6FE6D6 | Reborn glyph |
| KeywordPoison | #5BEB8B | Poisonous and Venomous glyphs (colder than `Positive`) |
| KeywordStealth(Color) | #A99FC6 | Stealth glyph |
| KeywordStatPlain | #FFFFFF | a minion token's attack or health as printed (or a card missing from the data) |
| KeywordStatBuffed | #38F424 | a token's number above the card's base (the game's green) |
| KeywordStatDamaged | #FF5A4C | a token's damaged health (stronger than buffed) |
| KeywordStatOutline | #050508 | the dark edge round a token's numbers, never under 2 screen pixels |
| TribePlate / TribeRim / TribeSymbol / TribeNeutral / Tribe<Key> | #140D08 / #A27839 / #F4E7C9 / #343434 / dark tribe colours | Battlegrounds tribe emblem (fixed, like `Keyword*`): plate under the card portrait, the one rim, the symbol, the MIXED/ALL disc and each tribe's disc under its fallback symbol |

A Battlegrounds minion is one `MinionToken` bound to a `MinionFace`, drawn as the game draws it on the board: the art cut
to the frame's own slot (masks from the frames, the buildbgframe technique), the frame (gold for a golden minion), the
effects as the game's pictures (`Assets/BgKeywords`, cut by `tools/bgtokens/cut_keyword_effects.py`, credited in
`THIRD-PARTY-NOTICES.txt`), the Deathrattle mark or the poison vial at the bottom, the tier shield, and the numbers in the
four `KeywordStat*` colours with `StatNumber` writing them ("999", "1,4к" / "1.4k", "12k", "1,2М"; Cyrillic к/М/Б in
Russian, k/M/B in English). Any height of the 88:120 aspect; the overlay's popup draws it at 120. Layers, sizes, cache and checks:
[docs/bg-minion-token.md](../../../../docs/bg-minion-token.md).

"Gilded Tavern" gradients (both files): `GildedText` (Display headings), `StatText` (Stat numbers), `WindowFill`,
`ContentEdge`, `CardFill` (opaque, lit top), `CardEdge` (solid `BorderColor`, no gold: main-window cards), `PopupEdge` (the gold rim lit on top: tooltips, drop-downs, menus, flyouts, share pictures), `GhostFill`, `GhostEdge`, `PrimaryEdge`,
`BestEdge`, `BestHalo` (gold glow behind the recommended option, a gradient not a bitmap effect), `Sheen`,
`GrooveFill`, `GrooveEdge` (SegmentBar), `NavSelectedFill`, `NavSelectedEdge`, `OverlayCardFill`, `OverlayEdge`.
`SidebarFill` (the sidebar's plain `Bg`, behind the beta badge). The unused aliases `GoldFill`, `PanelFill`, `OverlayFill`
and `WindowBg` were removed in Nov 2026: use `Accent`, `Surface`, `OverlayPanel` and `Bg`.

Theme character (both files; `ThemeFileTests` keeps the colour, brush and geometry keys of the two files identical):

| Key | Tavern value | Use |
|---|---|---|
| `Accent2Color` / `Accent2` | #4FC2A8 (patina teal) | second accent: decoration only, never meaning; each preset turns it to its own hue |
| `Accent2Soft` / `Accent2Line` | #1F4FC2A8 / #994FC2A8 | second-accent wash and line |
| `Glow` / `Accent2Glow` | radial gradients | soft halo behind a highlighted element (no bitmap effect, overlay-safe) |
| `EdgeLight` | horizontal gradient | lit top hairline of a raised plate (selected Segment/Tab) |
| `MotifInk` / `MotifInk2` | #17E9B949 / #244FC2A8 | backdrop motif lines / dots |
| `Motif<Name>`, `Motif<Name>Alt` | geometries in a 1000x1000 box | original line art per preset: Tavern rosette, Frost crystal, Fel sigil, Arcane orbits, Ember flames, Tide wave, Shadow crescent, Grove leaves, Void spiral, Bloodsteel blades, Sands pyramid, Midnight stars, Mech cog (`tools/themes/motifs.py`) |
| `MotifBrush` | DrawingBrush, Uniform | the active theme's motif alone (lines in AccentLine, dots in Accent2) for a square decoration |
| `ContentFill` | DrawingBrush, cached | content plate: lamplight top left, a second-accent wash and the motif carved faintly into the bottom right |

Page banner (direction B, `PageBanner` in `Controls/` of both UIs, TASK-2026-12-05-main-window-banner): the page's hero
lives in a card at the top of each page; the content plate has one frame (`ContentEdge`) and no art under the pages.

| Key | Kind | Use |
|---|---|---|
| `BannerArtFade` | opacity mask, horizontal | the hero's box (the banner's right 52 %, at most 640; 44 % under 640) fades in from its left edge: 0 -> 0.5 at 25 % -> 1 at 50 %; the art at 0.9 times `BackgroundIntensity`, its own colours (`CardArt.Glow`, 0.5) under it; WPF caches the art layer as a bitmap |
| `BannerShade` | vertical, `BgColor` | transparent to 45 %, 0.85 at the bottom over the whole banner: the KPI tiles overlap this floor |
| `KpiShadow` | WPF `DropShadowEffect` in `Main/MainLook.xaml` (the theme has no effects: the overlay) / Avalonia `BoxShadows` in the theme | neutral black shadow of the KPI row over the banner: one effect on `BannerOverlap` (WPF), a box shadow per `kpiTile` inside `bannerOverlap` (Avalonia) |
| `PageHeroFade` | opacity mask | the hero previews in Settings > Appearance (`SettingsLook`) dissolve to the left |
| `CardFill` | opaque | cards are solid: no hero lies under them |
| `NavSelectedGlow` | radial gold | glow round the open page's sidebar icon (WPF `NavPill`, Avalonia `NavItem` "Selected") |
| `GlyphGold`, `GlyphGoldFlat`, `GlyphGoldLit`, `GlyphGoldEdge`, `GlyphOutline`, `GlyphBevelLight`, `GlyphBevelDark`, `GlyphGloss` | gold | `Controls/GoldGlyph`: game-icons.net glyphs (`GameIcons`, path data in shared `GameIconData`) in engraved gold from 24 px, flat gold in a dark outline below; the sidebar (`Tag` = a `GameIcons` geometry) |

`ThemeChoice` (WPF picker) also carries each preset's `Secondary` brush and `Motif` geometry.

Avalonia-only: Fluent overrides `SystemAccentColor*`, `ScrollBar*`, `Slider*` so built-in Fluent controls use the
same gold/wood palette.

## Fonts

| Key | WPF | Avalonia |
|---|---|---|
| UiFont | `Segoe UI Variable Text, Segoe UI` | `fonts:Inter#Inter`; replaced on Windows at startup with `Segoe UI Variable Text, Segoe UI` (`HearthpulseApp.axaml.cs`) |
| DisplayFont | `pack://application:,,,/Assets/Fonts/#Montserrat` | `avares://Hearthpulse.UI/Assets/Fonts#Montserrat` |
| IconFont | `pack://application:,,,/Assets/Fonts/#Material Design Icons` | `avares://Hearthpulse.UI/Assets/Fonts#Material Design Icons` |

Font files (both projects, `Assets/Fonts/`): `Montserrat-Bold.ttf`, `Montserrat-ExtraBold.ttf`,
`MaterialDesignIcons.ttf`. Icons are MDI code points written as XML entities, e.g. `&#xF02DC;` (Home nav),
`&#xF0787;` (Battlegrounds), `&#xF063A;` (Constructed), `&#xF02DA;` (History), `&#xF08BB;` (Settings),
`&#xF012A;` (Rating ornament), `&#xF01BE;` (arrange overlay), `&#xF0EB7;` (live bar).

## Type ramp

| WPF style (`TextBlock`) | Avalonia class | Font | Size | Weight | Colour |
|---|---|---|---|---|---|
| `Base` | (inherited from view: UiFont 13) | UiFont | 13 | Normal | Text |
| `Display` | `display` | DisplayFont | 32 (`FontSizeDisplay`) | ExtraBold | `GildedText` |
| - (local `FontSize`) | - | DisplayFont | 64 (`FontSizeHero`: the Recap page's hero number only) | ExtraBold | `GildedText` |
| `H1` | - | DisplayFont | 32 | ExtraBold | Text |
| `H2` | `h2` | DisplayFont | 16 | Bold | Text |
| `Label` | `label` | UiFont | 12 | SemiBold | Muted |
| `Caption` | `caption` | UiFont | 12 | Normal | Muted |
| `Stat` | `stat` | DisplayFont | 28 | Bold | `StatText` |
| - | `number` | DisplayFont | 16 | SemiBold | - |
| `Icon` | `icon` | IconFont | 18 | Normal | Muted |

WPF windows set base type through the `AppWindow` style (UiFont 13, Text, tabular numerals) rather than an implicit
TextBlock style, so icon glyph TextBlocks inside templates are not restyled.

## Spacing

Margin/Padding stay on 0/1/2/4/8/12/16/24/32, multiples of 4 from 40 being layout offsets (page margins 40, the 120
under a page); `DesignTokenTests` counts the rest per UI. For a value that is the same on all four sides both theme
files define `Thickness` tokens with the same values (the test compares them):

| Key | Value | Typical use |
|---|---|---|
| `Space4` | 4 | popup and menu padding, a tight gap |
| `Space8` | 8 | small plates, a row's inner gap |
| `Space12` | 12 | a plate's inner gap |
| `Space16` | 16 | dense card padding, settings rows |
| `Space24` | 24 | `CardPadding`'s value, the gap between cards |
| `Space32` | 32 | a section break |

`Padding="{StaticResource Space8}"` in WPF and Avalonia alike. Mixed sides (`0,0,0,24`, `8,2`) stay literals on the
scale; there is no token per side. `CardPadding` is not a `Space*` alias: density rewrites it (24 -> 16), the
`Space*` tokens never change. Spacing inside `StackPanel Spacing=` / `Grid` gaps keeps literals on the same scale.

## Surfaces, buttons, inputs

| WPF key | Avalonia selector | Shape |
|---|---|---|
| `Card` (Border) | `Border.card` | `RadiusLarge` 12, `CardPadding` 24, 1px edge, `CardFill`/`CardEdge` |
| `OverlayCard` | `Border.overlayCard` | `RadiusMedium` 8, 1px edge, `OverlayCardFill`/`OverlayEdge` |
| `Pill` | `Border.pill` | Surface4, `RadiusSmall` 4, padding 8,2 |
| `SegmentBar` | `Border.segmentBar` | groove track: `RadiusMedium` (sharp 2), padding 2, 1 px `GrooveEdge` on `GrooveFill` |
| `BannerSegmentBar` (BasedOn SegmentBar) | `Border.segmentBar.banner` | the same groove (the class marks a `PageBanner`'s actions: segments and icons) |
| implicit `c:PageBanner` in `Main/MainLook.xaml` (the theme file is parsed without the app's types) | `ControlTheme` `c:PageBanner` | `CardFill`/`CardEdge`, `RadiusLarge` (sharp 2), `CardPadding` (dense or narrow 16), `MinHeight` 200, 48 free at the bottom; title `Display` in `Text`, subtitle 14 `Muted`; parts `PART_GlowA/ArtA/GlowB/ArtB` (its `HeroSwap`), `PART_Text`, `PART_ArtBox`, `PART_Actions` |
| `BannerOverlap` (Border, `Main/MainLook.xaml`) | `Border.bannerOverlap` | margin 24,-48,24,0, ZIndex 1: the KPI row overlapping the banner's floor |
| `KpiTile` (BasedOn Card) | `Border.kpiTile` | `Surface2`, edge `Border`, `RadiusLarge`, padding 16,12, no gold rule |
| `GhostButton` | `Button.ghost` | padding 18,9, SemiBold 13, template r8, OnSecondaryContainer text |
| `PrimaryButton` (BasedOn GhostButton) | `Button.ghost.primary` (use both classes) | PrimaryFill gold, OnAccent text, Bold, top sheen |
| `IconButton` | `Button.icon` | 32x32 circle, IconFont 17, Muted |
| `CaptionButton`, `CloseCaptionButton` | - | window controls (WPF only) |
| - | `Button.bare` | unstyled button (Avalonia) |
| `NavItem` (RadioButton) | `RadioButton.nav` | height 40, plate 12 in from the sidebar's sides, SemiBold 14, `Tag` = a `GameIcons` geometry drawn by `GoldGlyph` (22 px); WPF selected look is the sliding `NavPill` in MainWindow |
| `Segment` (RadioButton) | `RadioButton.segment` | choice inside a SegmentBar: 12 SemiBold `Muted`, padding 12,6, tabular numbers; chosen: `Accent` on a `SelectedFill` plate r5 with an `EdgeLight` hairline at half strength (fades over `MotionSettle`); hover `Hover`, press `Pressed`; focus `FocusRingSegment` (1 px `Text`, r5). WPF `MetaSegment` + `SegmentPlate` draw the same in one element |
| `Tab` (BasedOn Segment) | - (Avalonia tabs use `segment`) | page tabs |
| `Switch` (CheckBox) | `CheckBox.switch` | Surface4 track with a Muted rim, `PrimaryFill` when on; the knob slides and grows |
| `FocusRing*` | Fluent focus | thin gold outline per shape (Chip, Nav, Row, Round, Switch); `FocusRingSegment` is parchment (`Text`), so it never reads as the chosen segment |
| implicit `Slider`, `ScrollBar`, `TextBox`, `ToolTip` | `TextBox`, `ToolTip`, Fluent slider/scrollbar overrides | |
| - | `Border.row`, `ListBox.plain`, `ListBox.selectable` | Avalonia list rows |

States match in both UIs: hover fades a layer in over 0.12 s (`MotionFast`; out over 0.18 s, `MotionSettle`), a press darkens with
`Pressed` and shrinks buttons to 0.96 (icon buttons 0.9), a selected chip is a raised `SelectedFill` plate with an
`EdgeLight` top hairline, text boxes take an `AccentLine` rim on hover and `Accent` on focus. No transition in the
themes is longer than 0.25 s and none repeats (`ThemeFileTests`).

View-local styles: WPF `Main/MainLook.xaml` resources `TableHead` (`Label` at `FontSizeLabel`), `RowBorder` (padding
10,8, the hover plate 10 past the column on each side; the card page's heads count on it), `TierBadge` (30x26, `RadiusSmall`) - one copy for the pages, the
Collection and Achievements pages merge MainLook before `Meta/MetaResources.xaml`; `Main/MainPages.xaml` resources `NavGroup`, `PageSubtitle`,
`StatTileTemplate`, `GameRowTemplate`, `ThemeTile`, `HueStrip`, `TilesPanel` (`ThemeSwatch` is in `Theme.xaml`); Avalonia
`MainView.axaml` selectors `TextBlock.tableHead`, `Border.tierBadge`, `Grid.navGroup`, `StackPanel.pageSubtitle`,
`ScrollViewer.page`, `Grid.choiceRow`, plus `m|MainView.compact ...` rules.
