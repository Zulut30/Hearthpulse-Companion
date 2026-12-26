---
name: hearthpulse-design
description: Use when changing how Hearthpulse looks - colours and design tokens, theme presets (Tavern/Frost/Fel/Arcane/Ember/Tide/Shadow/Grove/Void/Bloodsteel/Sands/Midnight/Mech), the Appearance tab (gallery, accent swatches, corners, density, interface size), fonts, MDI icons, styles and classes, custom controls (Scallop, Ornament, Wave, charts, CardPreview), page layout rules, motion, or any XAML/AXAML styling in the WPF app or Avalonia preview. Triggers - "тема оформления", "новый пресет", "стиль", "внешний вид", "вкладка Оформление". Also the reference for "no hex in views" and the list of accepted WPF/Avalonia gaps. For the step-by-step recipes use hearthpulse-overlay-panel, hearthpulse-main-page and hearthpulse-visual-check.
---

# Hearthpulse visual design

Look: Hearthstone menus - dark wood and leather surfaces, parchment text, gold trim. Two UIs share the look:

| UI | Project | Theme file | Main view | Overlay |
|---|---|---|---|---|
| WPF (what the Windows installer ships) | `src/Hearthpulse.App` | `Themes/Theme.xaml` | `Main/MainWindow.xaml` | `Overlay/OverlayWindow.xaml` |
| Avalonia "preview" (cross-platform) | `src/Hearthpulse.UI` (+ host `src/Hearthpulse.Desktop`) | `Themes/Theme.axaml` | `Main/MainView.axaml` | `Overlay/OverlayView.axaml` |

Full token/style tables with hex values: [reference/tokens.md](reference/tokens.md). Recipes:
[hearthpulse-overlay-panel](../hearthpulse-overlay-panel/SKILL.md), [hearthpulse-main-page](../hearthpulse-main-page/SKILL.md);
PNG checks: [hearthpulse-visual-check](../hearthpulse-visual-check/SKILL.md).

UI text is localized in English and Russian: keys live in `src/Hearthpulse.Core/Localization/Strings/{en,ru}/*.json`,
used through `{i:Loc Key}` in XAML and `Loc.T/F/P` in code (`docs/localization.md`). Use sentence case, not hardcoded
English. Card, hero and deck names follow the card locale, so layouts must survive long Cyrillic names and live
language switching.

Custom Avalonia button templates must forward `ContentTemplate` and content alignment to their `ContentPresenter`.
Without this, a `Button.bare` history row renders the record's `ToString()` instead of the game-row template.
Regression: `LocBindingTests.Bare_history_button_renders_the_game_row_template_instead_of_record_text`.

Display state/records are maintained in `src/Hearthpulse.Presentation`, compiled into both original UI assemblies.
Views, controls, resources and framework-specific values stay local to App/UI. Change common labels/row selection
once in the shared source and visual bindings in both views; do not recreate duplicate VM implementations. WPF
theme/focus and Avalonia compact differences remain intentional. See `src/Hearthpulse.Presentation/README.md`.

## Rule 1: never hardcode colours in views - use tokens

WPF themes work by **rewriting hex literals inside Theme.xaml only**:

- `src/Hearthpulse.Core/ThemePalette.cs`: `ThemeSpec(Name, AccentHue, BaseHue, BaseTint, SecondaryHue, AccentLift,
  SurfaceLift, Motif, Hero, Depth)`. Presets: `Tavern` (default: gold 42 + patina teal 168 on wood 28, tint 1.0), `Frost`, `Fel`,
  `Arcane`, `Ember`, `Tide`, `Shadow`, `Grove`, `Void`, `Bloodsteel`, `Sands`, `Midnight` (OLED black), `Mech`, each with its
  own accent, second accent, surface lightness, backdrop motif and hero (card id: Settings backdrop, gallery tile);
  `Depth` sinks only tones darker than 0.2 (Midnight, Void) so `Faint` keeps 3:1. `ThemePalette.Accents` are curated
  accent swatches (`AppSettings.ThemeAccent`, `WithAccent`/`FromSettings`); `ThemeContrastTests` runs every preset and
  every preset+swatch pair. A real light theme is not possible with `Map` alone: the meaning colours are tuned for dark
  surfaces and must not change;
  anything else resolves to `Custom` (`ThemePalette.Resolve`: the second accent keeps Tavern's spacing, the motif is the
  nearest preset's). `Map(argb, theme)` returns the colour unchanged for the default theme and for low saturation
  (s < 0.08). Teals at 150-186 deg (chroma >= 0.15) are the second accent and turn to `SecondaryHue`; other hues
  outside 15-60 deg stay. Inside 15-60, saturated mid tones (chroma >= 0.3) are gold accents, shifted to `AccentHue`
  and lightened by `AccentLift`; dull/dark/light tones are wood and parchment, shifted to `BaseHue` with saturation
  scaled by `BaseTint` and dark tones lightened (or darkened) by `SurfaceLift`. `ThemeContrastTests` keeps every
  preset at WCAG AA for text on its surfaces.
- `src/Hearthpulse.App/Infrastructure/ThemeEngine.cs`: loads the embedded `Hearthpulse.Theme.xaml` (the csproj embeds
  `Themes\Theme.xaml` with that LogicalName), runs every `#RRGGBB`/`#AARRGGBB` through `Map` line by line, and parses
  the result. Lines whose `x:Key` starts with `Positive|Negative|Info|Rarity|Tier|ManaGem|PoolStat|Keyword|Tribe` are never recoloured.
  Uses of `{StaticResource MotifTavern(Alt)}` are pointed at the theme's `Motif<Name>`, and every brush, geometry and
  drawing of the dictionary is frozen (`ThemeEngine.Freeze`).
  Windows resolve brushes when created, so the host (`App.Theme.cs` `ApplyTheme`) recreates windows after a change.
- Settings: `AppSettings.Theme` (default `"Tavern"`), `ThemeAccentHue`, `ThemeBaseHue`, `ThemeBaseTint`, `ThemeAccent`,
  `PageHeroes` + `BackgroundHero` + `BackgroundIntensity` (the hero in each page's banner: by page / one hero / off,
  strength up to the banner's built-in opacity), `CornerStyle`, `Density`, `InterfaceScale`. Picker UI: Settings → Appearance
  (`MainViewModel.Theme.cs`, `MainViewModel.Appearance.cs`; `ThemeChoice` previews use `ThemeEngine.Brush`).
  Corners/density (`Core/ThemeLook.cs`): WPF `ThemeEngine.Source(theme, look)` rewrites `Radius*`/`CardPadding` and plain
  template radii; Avalonia puts classes `sharp`/`dense` on windows (`ThemeEngine.ApplyLook`/`Dress`, styles at the end of
  Theme.axaml). Interface size is a layout transform on the main window's root, bound to `InterfaceScale`.

Consequences:

- A hex literal in `MainWindow.xaml`, `OverlayWindow.xaml` or C# is **not** recoloured and breaks non-default themes.
  Use `{StaticResource Key}` (WPF) / `{StaticResource Key}` or `ThemeBrushes.Get("Key")` (Avalonia,
  `Infrastructure/Converters.cs`); in WPF code `FindResource("Key")` / `TryFindResource`. Existing exceptions are
  deliberate: the hue-slider rainbow (`HueStrip` in `Main/MainPages.xaml`) and transparent stops.
- New colour token: add it to **both** theme files with the same key. If its colour carries meaning (win/loss, tier,
  rarity) give it a key starting with one of the fixed prefixes, or it will turn purple/blue under Arcane/Frost.
- Gold-ish hue (15-60) means "will be themed", and so does patina teal (150-186, the second accent); pick other
  hues only for semantic colours.
- Map tokens to meaning, not to looks: `Positive`/`Negative` for results (`SignBrush` converter), `Tier*` via
  `KeyBrush`, `Rarity*`, the `ManaCost` control for cost gems, `Accent` for the one thing that matters, `Muted` for
  secondary text the player reads (AA on every surface and preset). `Faint` is below AA: only separators, glyphs
  and disabled things (an empty box's hint is `Muted`: `TextBox.Tag` in WPF, `PlaceholderText` in Avalonia). `ReadableTextTests` fails on a bound or localized text painted `Faint`,
  directly or through its style (outside `Themes/`).
- Avalonia has its own engine, `src/Hearthpulse.UI/Infrastructure/ThemeEngine.cs`: it rewrites the brushes of
  Theme.axaml in place through the same `ThemePalette.Map` and fixed prefixes, picked in Settings like WPF
  (`MainView.Settings.cs` `ApplyTheme`). A hex outside Theme.axaml is not recoloured there either. Both renderers
  honour `HEARTHPULSE_THEME`.

Core tokens (details in reference): `Bg`, `Surface`, `Surface2`-`Surface4`, `Border`, `Outline`, `Text`, `Muted`,
`Faint`, `Accent`, `AccentDeep`, `AccentSoft`, `AccentLine`, `AccentContainer`, `OnAccent`, `OnAccentContainer`,
`SecondaryContainer`, `OnSecondaryContainer`, `Positive(Soft)`, `Negative(Soft)`, `Info`, `Hover`, `Pressed`, `Decor`,
`DecorStrong`, `Row`, `GoldTrim`, `OverlayPanel`, `OverlayBorder`, `SelectedFill`, `SelectedEdge`, `PrimaryFill`;
theme character: `Accent2` (+`Soft`/`Line`), `Glow`, `Accent2Glow`, `EdgeLight`, `MotifBrush`, `ContentFill` (backdrop
with the motif), `Motif<Name>` geometries.

## Type and icons

- Fonts: `UiFont` (text), `DisplayFont` = Rubik Medium/SemiBold (headings, numbers), `IconFont` = Material Design
  Icons. Glyphs are written as entities `&#xF0xxx;` (e.g. `&#xF02DC;` home). Use the `Icon` style / `icon` class;
  do not add other icon fonts or image icons for UI chrome.
- Ramp (WPF style / Avalonia class): `Display` / `display` 32 page titles; `H1` 32 (WPF only); `H2` / `h2` 16
  section titles; `Label` / `label` 12 SemiBold Muted; `Caption` / `caption` 12 Muted; `Stat` / `stat` 28 big
  numbers; `number` 16 (Avalonia); base text 13.
- **Scale (D1).** Sizes come from tokens defined with the same values in both theme files: `FontSizeMicro` 10,
  `Small` 11, `Label` 12, `Body` 13, `Lead` 14, `Title` 16, `Icon` 18, `Subhead` 20, `Headline` 24, `Stat` 28,
  `Display` 32, `Hero` 64 (the Recap page's one number) (`FontSize="{StaticResource FontSizeBody}"`); radii `RadiusSmall` 4 (`Pill`), `RadiusMedium` 8
  (`OverlayCard`), `RadiusLarge` 12 (`Card`), `RadiusPill` 999 (switch track; a pill or circle may also use half its
  size); `CardPadding` 24; spacing `Space4`, `Space8`, `Space12`, `Space16`, `Space24`, `Space32` (`Thickness`, the same
  on all four sides: `Padding="{StaticResource Space8}"`). Other Margin/Padding literals stay on 0/1/2/4/8/12/16/24/32
  (multiples of 4 from 40 are layout offsets). `DesignTokenTests` counts literal font sizes and off-scale radii (`CornerRadius`, `RoundClip.Radius`) and
  spacing per UI, outside control templates, and fails when a count grows; `python -I tools/design/migrate_tokens.py
  <files>` moves a file onto the scale with the same rules (ties go down, templates untouched, circles kept).
- **WPF text formatting is `Ideal`** in every window, the overlay included (the `AppWindow` style; owner,
  2026-12-21). Never set `TextOptions.TextFormattingMode="Display"`: it fits Manrope and Rubik to whole pixels (reads
  as unsmoothed text, breaks letters under the overlay's scale), and a 64 px `TextBlock` filled with a gradient brush
  (the Recap hero number, `FontSizeHero`) is not drawn in it at all. `SmoothTextTests` and `WrappedContractTests` pin it.
- Section headings use the `Ornament` control (gold icon in a scallop cookie + title, no rule after it), e.g.
  `<c:Ornament Text="Rating" Icon="&#xF012A;" Size="13" />`. Mixed-case text is kept; ALL CAPS is sentence-cased.
- The logo (flame with a pulse) is the brand mark: `{StaticResource HearthpulseLogo}`, a `DrawingImage` from
  `Main/Logo.xaml` / `Main/Logo.axaml`, fixed colours that no theme recolours (keep it out of `Theme.*`). Icons,
  installer pictures and the SVG come from `tools/logo/` (README there); never edit the generated files by hand.

## Styles and classes

| Purpose | WPF `Style="{StaticResource X}"` | Avalonia `Classes="x"` |
|---|---|---|
| Framed panel | `Card` (`RadiusLarge`, `CardPadding`) | `card` |
| Overlay panel | `OverlayCard` (r8) | `overlayCard` |
| Small tag | `Pill` (r4, 8,2) | `pill` |
| Secondary button | `GhostButton` | `ghost` |
| Primary (one per area) | `PrimaryButton` | `ghost primary` |
| Round icon button | `IconButton` (32x32) | `icon` |
| Sidebar item | `NavItem` (h40, glyph in `Tag`; the page list scrolls above the foot when the window is short) | `nav` |
| Segmented choices (a groove track, muted text; the chosen one gold on a raised `SelectedFill` plate (r5 in the bar's r8), no frame, line or check; focus a parchment ring, never gold) | `Segment` / `Tab` inside `SegmentBar` | `segment` inside `segmentBar` |
| Page tabs | `Tab` (the same look as Segment) | `segment` (no tab class) |
| Toggle | `Switch` (CheckBox) | `switch` |
| List row | `RowBorder` (`Main/MainLook.xaml`) | `row` |

Buttons are rounded rectangles (r8), never stretched ovals; icon buttons stay circles.

## Custom controls

`Controls/` in both UIs (namespace prefix `c:`):

- `Scallop` - Material 3 "cookie" (`Fill`, `Lobes` 9 cookie/4 clover/12 sunny, `Depth`, `Angle`), behind icons and as
  decoration.
- `Ornament` - section heading (`Text`, `Size`, `Centered`, `Icon`).
- `PageBanner` - the first block of Settings; every other page opens with its stage (`docs/home-table.md`) or its filters (History) (`Title`, `Subtitle`, `Actions`, `Glyph`, `Content`): a card
  with the title on the left and the page's hero in a box on the right that fades in from the left, the page colour
  rising from its bottom. The hero and its strength come from the attached `PageBanner.Hero` /
  `HeroStrength`, set once by the window on its content grid (`PageHero`, `BackgroundIntensity`), which each banner finds when loaded and follows (a shared source, not inheritance: an inherited value walked the whole tree on every slider step); each banner swaps its
  hero through its own `HeroSwap`. The code keeps the text column 8 clear of the art box (no text over art), and under
  640 of its own width the banner is narrow (WPF `IsNarrow`, Avalonia `:tight`). The KPI row under it goes into
  `BannerOverlap` / `bannerOverlap` (tiles `KpiTile` / `kpiTile`), segments in its actions into `BannerSegmentBar` /
  `segmentBar banner` (the same groove as any segment bar). Look and tokens: [reference/tokens.md](reference/tokens.md).
- `ManaCost` - every card cost badge: Hearthstone's mana gem `Assets/mana-gem.png` (`Resource` in App,
  `AvaloniaResource` in UI) with `Text` as a white digit in a thick dark outline, as in the game; empty `Text` = the gem alone (Match page
  mana pill). Set only `Width`/`Height` (gem fills the smaller side, digit scales with it); no Border, CornerRadius or
  FontSize around it. The overlay's `CardRow` draws it itself; other overlay rows size it with `c|ManaCost.cost` (Avalonia). The chart axis
  tokens in `CardPoolPanel` (cost/attack/health in the stat's colour) are chart markers, not cost badges, and stay
  `Path`s. The PNG is Blizzard's gem, cut from the HearthstoneJSON render of Wisp (cost 0) by
  `tools/mana/extract_mana_gem.py` (colour mask + convex hull, the "0" inpainted; it writes both copies). The game
  files hold no flat gem (on cards it is a lit 3D mesh, `GenFX_Gem_Mana_D` is only its dark diffuse). Shipping
  Blizzard art is a Blocker in `reference/reviews/LEGAL-Hearthpulse-claude-mana-assets.md`; the owner accepted that risk
  on 2026-10-27. Do not put the gem behind the paywall.
- `GradeMedal` / `ValueToken` (`Overlay/` of both UIs, shared numbers in `MedalLayout`) - every grade over the game's cards
  (hero, trinket, Discover, Arena pick, mulligan): a letter over its number and nothing else; filled = take it, dark with an
  arc = not the advice. Draw themselves, no per-panel badge markup; hang them on slots of `PickRowLayout`.
- `Wave` - gold rule: diamond + fading hairline (`Stroke` defaults to `GoldTrim`), 9 px high; `Ornament` draws it
  only when centered (the share pictures).
- `RatingChart` - rating curve (`Points`), solid grid lines on round values (1/2/5 x 10^n, 3-5 lines, `ChartGeometry.GridValues`), latest value tag.
- `StatsLineChart` - line of `IChartValue` points with a hover card (`HoverTemplate`, `HoverIndex`); `Axis` picks the
  value axis: `Number` (MMR: grid on round values) or `Percent` (deck win rate: the same, at least 10 points wide inside
  0..100), unset keeps the dashed min/max guides (the Standard rank chart); `Sparkline` (You vs
  a dashed comparison), `MiniBars` (shares with comparison ticks, marker, 1..N labels). Used by the My Stats views in
  `Main/Stats/` (`BattlegroundsStatsView`, `ConstructedStatsView`, `ArenaStatsView` + `StatsResources`) of both UIs.
- `ResultBars` - wins/losses stacked per group with "W–L" and labels (deck page "Results by length",
  `Main/Decks/DeckDetailsView` of both UIs; WPF rows that click use the `RowButton` style, Avalonia `Button.bare` + `row`).
- The charts' numbers (insets, padding, ticks, tags, bar slots), the `CardPreview` placement and the match
  `MatchTimeline` geometry are shared: `src/Hearthpulse.Presentation/Controls/ChartGeometry.cs`, `CardPreviewLayout.cs`,
  `Main/Match/MatchTimelineLayout.cs`. Change them there once; each UI's control only measures text and draws.
- `RoundClip` (WPF only, attached `RoundClip.Radius`) - clips art to rounded corners; WPF `ClipToBounds` ignores
  CornerRadius.
- `CardPreview` - attached `CardPreview.CardId` / `Caption` / `Placement` shows a full card render on hover through
  the window's `CardPreviewHost` (one preview per window, swapped in place). Inside the overlay the element also
  needs `OverlayHit.Hover`. `CardPreview.Rise="True"` (only the match page's Battlegrounds tokens) makes the card
  rise out of its element (`CardPreviewLayout.RiseFrom`, `Motion.Enter`) and leave toward it on a second layer while
  the next one rises (`Motion.Fast`); without `Motion.On` it swaps at once. A render that calls `ShowFirst` on such an
  element waits out `Motion.Enter` before taking the frame, or it catches the card transparent.

## Page layout

- WPF pages: `ScrollViewer x:Name="Page<Name>"` > `StackPanel Margin="40,0,40,120"`; History is a `Grid`
  (`Grid.historyPage`), 40 / 24 / 16 at the sides by `PageWidth`, 0 at the bottom: its list scrolls inside to the window's edge. Avalonia: `ScrollViewer Classes="page"` (padding `40,0,40,120`; compact `16,0,16,120`).
- No bottom bar: the game's status is a card under the logo, the overlay switch and panel buttons a card at the sidebar's foot.
- Settings content: `MaxWidth="780"` `HorizontalAlignment="Left"`.
- Header: the page's stage on its light (`docs/home-table.md`), quiet choices above it, sections with `H2` heads and rows with no
  frames below. Settings alone opens with a `PageBanner` over cards 24 apart under Ornament headings.
- Avalonia compact mode: `MainView` gets class `compact` below 900 px (`CompactWidth` in `MainView.axaml.cs`):
  icon-only nav, `.wide` elements hidden, choice rows stack. What must change in a narrow card at any window width
  (one of two cards side by side at 1040 is as narrow as compact) goes by its own width: `i:Tight.Below="<px>"`
  (`Infrastructure/Tight.cs`) gives the element the class `tight` while it is narrower (recent games, deck rows, group
  rows, the `Grid.statsPair` pairs of cards).
- The smallest window is 1040x660 with the interface at up to 120 % (a page 530 wide): `NarrowWindowTests` and
  `NarrowWindowAvaloniaTests` walk every page but Home there and fail on a cut word of ours. WPF pairs of cards stack by
  `i:StackBelow.Width="<px>"` (`Infrastructure/StackBelow.cs`), Avalonia's by `i:Tight.Below`.
- Overlay: laid out on a 1080-unit-high reference surface and scaled to the game client (`ReferenceHeight = 1080` in
  `OverlayWindow.xaml.cs` and `OverlayView.axaml.cs`).

## Motion

One token set for both UIs: `Motion` (Presentation `Infrastructure/Motion.cs`) — `Fast` 120 ms (hover in, press),
`Settle` 180 ms (hover out, release, switch knob, tab underline, nav pill), `Enter` 220 ms (page reveal, 10 DIP
rise), ease-out only (cubic for state, quintic for travel), opacity and render transforms only. The themes repeat them
as `MotionFast` / `MotionSettle` / `MotionEnter`, and `ThemeFileTests` refuses a literal timing. Animate only when
`Motion.On` (Windows' animation setting and the app's "reduce motion", `AppSettings.ReduceMotion`): WPF `ThemeEngine`
zeroes the tokens, Avalonia `Motion.Apply` switches the theme's transitions off. Code-started motion goes through
`Motion.Reveal` / `Motion.Glide`; main-window pages switch through `PageSwitch` in both UIs (a cross-fade: the old page
fades out over `Fast` without taking clicks, the new one fades in with its rise over `Enter`, both started after the new
page's first layout so a slow first opening eats none of it). Inside a page the same rules hold: views of a tab bar that
share one cell cross-fade through their own `PageSwitch` (`Motion.TabRise` 8 DIP); a view
stacked with others (a Settings tab, the match and deck tabs, "More" and "Advanced", the
content that replaces "Loading", the settings search results) takes `Motion.RevealOnShow`: it reveals itself when its
own visibility turns on (held unseen until laid out, then `Enter` with the `TabRise` rise), the one it replaces goes at
once, and nothing plays on the window's first show, under a parent shown or held unseen, or with motion off
(`Infrastructure/Motion.Reveal.cs` of each UI).

## Adding a page, panel or setting

Follow the recipes, they carry the parity and render steps:
[hearthpulse-main-page](../hearthpulse-main-page/SKILL.md) (sidebar pages, tabs, settings cards),
[hearthpulse-overlay-panel](../hearthpulse-overlay-panel/SKILL.md) (overlay panels). Design-side rules for both:
no hex literals outside the theme files, new tokens in both theme files, animations behind
`SystemParameters.ClientAreaAnimation`, and a look at both UIs plus one non-default theme with
[hearthpulse-visual-check](../hearthpulse-visual-check/SKILL.md) (`--render-ui` on a copy of the data folder,
`HEARTHPULSE_THEME=<preset>`).

## Known UI gaps (checked on main 97e10a8e, Nov 2026)

- WPF only: the nav pill glides between items (`PlacePill`; Avalonia fades the raised plate in place), and the overlay
  tribe focus (`CompFocus`, handed to the session only by the WPF host, `App.xaml.cs`).
- Avalonia only: compact layout below 900 px.
- Not visible, but it changes where code goes: WPF builds most pages on first use (`MainWindow.Pages.cs`; Settings is
  `Pages/SettingsPage`, its shown tab first and the rest in the background), Avalonia keeps them in `MainView.axaml`
  ([hearthpulse-main-page](../hearthpulse-main-page/SKILL.md)).
- Both UIs have the page banner with its hero, the overlay switch in the sidebar foot and in Settings → Overlay, and one game
  status dot.
