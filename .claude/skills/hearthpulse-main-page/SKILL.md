---
name: hearthpulse-main-page
description: Use when adding or changing a page, tab, section or settings card in the Hearthpulse main window - WPF MainWindow.xaml(.cs) and Avalonia MainView.axaml(.cs) - including sidebar navigation (NavItem/ShowPage), MainViewModel.Feature.cs partials, My Stats views in Main/Stats, the account card, WPF/Avalonia parity, compact mode, and the page's render scene. Triggers - "новая страница/вкладка", "add a tab", "settings section", "My Stats", "History page", "Arena page", "main window".
---

# Adding or changing a main-window page or tab

Main window = sidebar (Home, Modes: Battlegrounds / Standard / Wild / Arena, Library: History, Collection, Achievements, Recap; Settings at the bottom; the library pages after History have no Ctrl+digit, `NavDigitPages`) +
one visible page; the sidebar also holds the game's status card and the overlay card. UI text is **English and Russian**: every string is a key in
`src/Hearthpulse.Core/Localization/Strings/{en,ru}/*.json`, used as `{i:Loc Key}` in XAML and `Loc.T/F/P` in view
models, and the language switches live (Settings -> General). Recipe, conventions and glossary:
`docs/localization.md`. The data source is named "Hearthpulse data", never HSReplay/HSGuru.

Look and tokens: [hearthpulse-design](../hearthpulse-design/SKILL.md). PNG proof:
[hearthpulse-visual-check](../hearthpulse-visual-check/SKILL.md). Overlay panels are a different recipe:
[hearthpulse-overlay-panel](../hearthpulse-overlay-panel/SKILL.md).

## Files

| Role | WPF `src/Hearthpulse.App/Main/` | Avalonia `src/Hearthpulse.UI/Main/` |
|---|---|---|
| Sidebar + pages | `MainWindow.xaml` (Window 1260x840, min 1040x660) | `MainView.axaml` (UserControl; window in `src/Hearthpulse.Desktop/MainWindow.axaml`) |
| Page and tab controls | `Pages/{Overview,Battlegrounds,History}Page`, `Pages/ConstructedPageView`, `SettingsTabs/<Tab>Settings` | same names, `.axaml` |
| Shared keys of pages | `MainPages.xaml` (merges `MainLook.xaml`) | `MainPages.axaml` |
| Navigation code | `MainWindow.xaml.cs`: `ShowPage`, `CurrentPage`, `OnNavigate`, `PageToShow`, `PlacePill`, `Reveal`; `MainWindow.Pages.cs`: pages built on first use; `MainWindow.Settings.cs`: Settings tabs and switches | `MainView.axaml.cs`: `ShowPage`, `UpdatePages`, `PageToShow`, `ApplyWidth` (compact); `MainView.Settings.cs`: Settings tabs, `ApplyChoice`; `MainView.PanelsMenu.cs` |
| Platform VM partials | Small `MainViewModel*.cs` adapters; `.Theme` is WPF-only | Small `MainViewModel*.cs` adapters for framework/established platform differences |
| My Stats views | `Stats/BattlegroundsStatsView`, `ConstructedStatsView`, `ArenaStatsView`, `StatsResources.xaml` | same names, `.axaml` |
| Composition | `src/Hearthpulse.App/App.xaml.cs` (+ a partial per concern: `App.CardPool.cs`, `App.MainWindow.cs`, `App.Shell.cs`...) | `src/Hearthpulse.UI/AppHost.cs` (+ `AppHost.Arena.cs`, `AppHost.Brawl.cs`) |
| Logic | `src/Hearthpulse.Core` (e.g. `Stats/BattlegroundsStats.cs`, `ConstructedStats.cs`, `ArenaStats.cs`) | same |

Element names match between the UIs (`NavArena`/`PageArena`, `BgStats`...): WPF `x:Name`, Avalonia `Name`.

**Page and tab controls (since Nov 2026).** Overview, Battlegrounds, Constructed, History, Collection, Achievements,
Recap and every settings tab are `UserControl`s with the same tree in both UIs (WPF also wraps the Settings tabs in
`Pages/SettingsPage`). The Avalonia window holds one tag per control, and that tag keeps the name and visibility
(`<pg:OverviewPage Name="PageOverview" />`, `<st:TrackerSettings Name="SettingsTracker" ... />`). The WPF window
holds only Overview that way: the other pages are built on first use into an empty slot or frame
(`SlotBattlegrounds`, `SlotConstructed`, `PageSettings`...; `MainWindow.Pages.cs` names them), so the start-up window
builds only the page it shows.
- Converters, row templates and panels the pages use live in `Main/MainPages.xaml(.axaml)`. The window and each
  control merge it: a control is built before it joins the window, so a `StaticResource` from the window's
  resources is not found there.
- Names inside a control are in its own namescope. Window code reaches them through the control
  (`PageBattlegrounds.BgStats`, `SettingsOverlay.OverlaySetting`): WPF `x:Name` fields are internal. Test helpers
  and tools search the logical tree instead: WPF `LogicalTreeHelper.FindLogicalNode`, Avalonia logical descendants.
- Buttons in a control raise events the window handles (`HistoryRequested`, `TabChanged`, `ReimportClicked`). The
  event carries only the args: forwarding a foreign `sender` trips MA0091.
- An Avalonia window style `Type#Name` matches only the window's own names. A page styles itself by a class
  (`Grid.historyPage`); `MainWindowLookTests` checks this.
- The Arena, Brawl, Deck, Card, Match and Settings pages are `ScrollViewer`s in the window. WPF fills several of them
  on first use, not with the window (`MainWindow.Pages.cs`): Arena and Brawl from the `ArenaPageContent` /
  `BrawlPageContent` templates on the first visit (`Filled`), and Settings is the `Pages/SettingsPage` control built by
  `BuildSettings` on the first visit, a tab asked for or a render (`SettingsView`, `SettingsGeneral`...
  `SettingsAbout` build it when code reaches them): the shown tab first, the others in the background, stopped when
  the window closes (`_closed`); the setup wizard is built when it is opened. Window code that touches Settings goes
  through those properties, never the frame's `Content`. Avalonia still writes these pages, Settings tabs included,
  inline in `MainView.axaml`. The card page (`PageCard`,
  `Main/Cards/CardPageView`, `docs/card-page.md`) stands over the Constructed and deck pages while `MainViewModel.CardOpen`;
  a card row opens it as a button (WPF `CardRowButton`, Avalonia `bare`) with `c:CardLink.CardId="{Binding CardId}"` and
  `c:CardLink.CardName="{Binding Name}"`.
The common view model lives once in `src/Hearthpulse.Presentation/Main/MainViewModel*.cs`; deck and match models
are in its `Main/Decks` and `Main/Match` subdirectories. Its `.projitems` compiles those sources into each existing
UI assembly with the original namespaces, so XAML type names stay unchanged. See
`src/Hearthpulse.Presentation/README.md`; local partials are adapters, not a second implementation to update.

## Recipe: a new sidebar page "Foo"

Navigation is hand-written lists, not data binding - a new page must be added to **every** list.

**WPF** (`MainWindow.xaml` / `.xaml.cs`):

1. Sidebar item next to its group, an MDI glyph in `Tag`:
   `<RadioButton x:Name="NavFoo" Style="{StaticResource NavItem}" Content="Foo" Tag="&#xF0xxx;" GroupName="Nav" Checked="OnNavigate" ToolTip="..." />`
2. Page in the content grid (Row 1), collapsed:
   `<ScrollViewer x:Name="PageFoo" Grid.Row="1" VerticalScrollBarVisibility="Auto" Visibility="Collapsed">`
   -> `<StackPanel Margin="40,0,40,120">` -> first block the banner (since Dec 2026, `docs/design-identity.md`):
   `<c:PageBanner Title="{i:Loc ...}" Subtitle="{i:Loc Banner.Foo.Subtitle}" Margin="0,0,0,24" />` (same tag in
   Avalonia; subtitle keys in `Strings/{en,ru}/banner.json`). The banner draws the page's hero (the shared
   `PageBanner.Hero` from the window), the title as the level 1 heading, and takes a mode switch or buttons in
   `<c:PageBanner.Actions>` on `BannerSegmentBar` / `Border.segmentBar.banner`. No title `TextBlock`, glyph or gold
   rule of the page's own (`PageBannerPagesTests`). A page with headline numbers puts them under the banner: a `Grid`
   of two `Auto` rows, the banner in row 0, `Border Style="{StaticResource BannerOverlap}"` (`Classes="bannerOverlap"`)
   in row 1 around the tiles' `ItemsControl` (`Margin="0,0,-12,-12"`), the grid's `Margin="0,0,0,24"`. Then `Border Style="{StaticResource Card}"` sections with
   `c:Ornament` headings, `Margin="0,0,0,24"` between cards. `Main/MainLook.xaml(.axaml)` also has `TileCard`/`tile`
   and the `EmptyState`/`emptyState` glyph + line. (History is the exception: a `Grid` with a virtualizing list.) A long list of equal-height rows inside such a page takes `ItemsPanel="{StaticResource PageRows}"`
   (`Controls/PageRowsPanel`: builds only the rows near the page's viewport; a plain or virtualizing StackPanel there
   builds every row). Rows of different heights (wrapping text, hidden lines) stay on a StackPanel.
3. Code-behind: add `"Foo"` to the `ShowPage` switch and to `CurrentPage`; add `NavFoo` -> `PageFoo` to `PageToShow`
   and `PageFoo` to the pages array `OnNavigate` hands to `_pages.Show`; add `NavFoo` to the `PlacePill` array. Unknown
   names fall back to Home silently - test `ShowPage("Foo")`. Never set a page's `Visibility` or `Opacity` yourself:
   `PageSwitch` (`Infrastructure/PageSwitch.cs`) cross-fades the pages of the cell and owns both.
4. Animations exist only behind `Motion.On` (Windows' setting and the app's reduce motion; already handled by
   `PageSwitch`, `Reveal` and `PlacePill`). They start after the new page's first layout (`Motion.AfterLayout`): a
   first opening can lay out for hundreds of ms, which would otherwise eat the motion.

**Avalonia** (`MainView.axaml` / `.axaml.cs`):

1. `<RadioButton Name="NavFoo" Classes="nav" Content="Foo" Tag="&#xF0xxx;" GroupName="Nav" ... />`.
2. `<ScrollViewer Name="PageFoo" Grid.Row="1" Classes="page" VerticalScrollBarVisibility="Auto" IsVisible="False">`
   (the `page` class gives the 40/120 padding, 16 in compact).
3. Code-behind: add `NavFoo` to the nav array in the `MainView()` constructor (it subscribes `IsCheckedChanged`), add
   `"Foo"` -> `PageFoo` to `PageToShow` and `PageFoo` to the pages array of `UpdatePages`, add `"Foo"` to `ShowPage`.
   `PageSwitch` (`Infrastructure/PageSwitch.cs`, the WPF one's twin) sets `IsVisible` and `Opacity` of the pages.
4. Compact (< 900 px, class `compact` on `MainView`): nav shows icons only, `.wide` hides, `.narrow` shows,
   `UniformGrid` tiles drop to 2 columns unless `fixed`. Check that the page stacks instead of clipping
   (render `main-compact` style scenes).

**View model**: one partial `src/Hearthpulse.Presentation/Main/MainViewModel.Foo.cs` (properties with `Set(ref ...)`,
the host's `RelayCommand` for actions/filters, data loaded off the UI thread). Follow the shared namespace/import
conditional pattern; place framework dispatch/clipboard work in a small local partial when needed. Heavy work
(history scans, chart series) goes to `Task.Run` with
a generation counter so a stale result never overwrites a newer one (my-stats review fix); errors go to `Diag`, not
swallowed in a fire-and-forget task. Computation itself belongs in Core so it can be tested.

## Standard and Wild

`NavStandard` and `NavWild` open one page, `PageConstructed` (or `PageDeck` while a deck is open), for one format: the
window calls `MainViewModel.ShowConstructedFormat("FT_STANDARD"|"FT_WILD")` and My stats, Your decks, merge
suggestions and matchups follow it; there is no format picker on the page. Standard also lists
Twist/Classic decks (no page of their own); My stats count the page's format only. A deck opens on its format's page
(the window follows `ConstructedFormat`). Page names and the old `"Constructed"` -> Standard migration:
`Core/Stats/ConstructedPage.cs`.

The page shows the player's own decks and stats only (owner's decision, 2026-12-06: the community tier lists, top
decks and matchups are on hearthpulse.net; the Battlegrounds page likewise shows My stats alone). Both pages have no
tab row: the period bar stands on the right under the banner's tiles. Community stats still reach the main window
where they explain the player's own games: the deck page's comparison, the card page and My stats' notes (the
"Your decks" rows have no "archetype · N % in the meta" line, owner 2026-12-07). They are kept per format, never one shared slice: the VM asks for the page's format
(`ConstructedMetaRequested`), the game session for the game's (`GameSession.ConstructedMetaNeeded`), and the host
(`ConstructedMetaLoader`, created in `App.xaml.cs` / `AppHost.cs`) downloads each once and hands it to both. Navigation
never writes `Settings.MetaFormat` (it only names the format loaded at start).

## Recipe: a tab inside a page

- Tabs are `RadioButton`s with a shared `GroupName`: WPF `Style="{StaticResource Tab}"`, Avalonia
  `Classes="segment"`, and window code that shows the chosen view (the Settings tabs: `MainWindow.Settings.cs`,
  `MainView.Settings.cs`).
- Motion: never set a tab view's `Opacity` or render transform yourself. Views in one cell cross-fade through a
  `PageSwitch`; views stacked in a panel, and any section a toggle shows in place, take
  `i:Motion.RevealOnShow="True"` (or `Motion.Reveal` from code), in both UIs. Its turn per view keeps fast clicks from
  leaving a view hidden or half-faded; tests: `RevealTests` in both suites.
- Existing: the Settings tabs, the deck page's and the match page's tabs, the Collection page's tabs. Battlegrounds,
  Standard and Wild have none (own stats only; `MainWindowLookTests`, `MainNavigationContractTests` and
  `LocBindingTests.MainViewLifetime` hold that no community tab comes back). A one-tab page has no tab bar.
- Shared resources of data-built choice bars (`MetaChoice` + `MetaSegment`, `ChoiceWrap`, `PageRows`) are in
  `Main/Meta/MetaResources.xaml(.axaml)`, merged by the Collection and Achievements pages.
- Filters are segment bars bound to VM commands (`SetBgPeriod`, `SetCtPeriod`, `SetHistoryFilter`...), placed top
  right of the page header.

## Recipe: a settings card

The Settings page has tabs (a `SegmentBar` of `Tab` radios in WPF, `segment` radios in Avalonia; the shown tab is kept in
`AppSettings.SettingsTab`, `ShowSettingsTab(tag)` on `MainWindow`/`MainView`): **General** (App with the language
first, Shortcuts), **Appearance** (Theme, Interface), **Overlay** (In-game overlay: the deck tracker's switches, then
Battlegrounds, the rest under "More panels"; Panel layout + Leaderboard hover), **Tracker** (labelled Counters: Counters
and mulligan, with the overlay mulligan's rank `MulliganRanks`, each counter's mode under a disclosure), **Stream**,
**Account**, **Data** (Your data, Game client, Data status, Settings file, moving over from other trackers), **About**. Each tab is a control `Main/SettingsTabs/<Tag>Settings`
whose tag in the window is named `Settings<Tag>`; a new card goes into the tab that fits. Content `MaxWidth="780"`, left aligned. Renders: `main-settings-<tab>.png`.

- New setting: property + default + `/// <summary>` in `src/Hearthpulse.Core/AppSettings.cs`; bind in both UIs
  (WPF `Style="{StaticResource Switch}"`, Avalonia `Classes="switch"`). Toggles are picked up automatically (WPF
  `ToggleButton.Checked/Unchecked="OnSettingChanged"` on the settings StackPanel; Avalonia hooks every CheckBox), and
  the host saves settings.
- Choice rows: WPF segment buttons bound to commands; Avalonia radios with `Tag="PickHints.X"` applied in
  `ApplyChoice`.
- Most used rows first; rarely changed ones and long notices go under a disclosure (WPF `AdvancedToggle` with
  `Checked/Unchecked="OnDisclosure"`, Avalonia `ToggleButton.advanced`) whose text names what it opens and is unique in
  the view. Its panel carries `Tag` = the toggle, so the settings search opens it on a jump. A one-line hint stays
  beside a sending switch. `SettingsTabsCoverageTests` lists what each tab binds: a regrouping keeps every entry.
- Account card: shared `Presentation/Main/MainViewModel.Account.cs` (`Account*`, `SignIn`/`SignOut`) with local
  account partials for dispatch and clipboard behavior (WPF `CopyAccountCode`, Avalonia `AccountCodeCopied`);
  states signed out / waiting for code / signed in / session ending soon. Contract:
  [hearthpulse-data-sources](../hearthpulse-data-sources/SKILL.md).

## Parity

Every user-facing page goes into both UIs. Known accepted gaps (check before "fixing" them, and do not add new
ones silently - list them in [hearthpulse-design](../hearthpulse-design/SKILL.md)):

- WPF only: the gliding nav pill, overlay tribe focus. (The page cross-fade, the tabs' motion and the page hero are in
  both.)
- Avalonia only: compact layout.

## Render scene

- Pages in the render loop: Overview, Battlegrounds, Standard, Wild, History, Settings (`DevRender.cs`,
  `OffscreenRenderer.cs`); My Stats full/hover/compact in `DevRender.MyStats.cs` / `OffscreenRenderer.MyStats.cs`.
  **Arena is not in the loop** (only `main-arena-full` and the scenes of
  `DevRender.Arena.cs` / `OffscreenRenderer.Arena.cs`).
- A new page: add its name to both page loops (the PNG becomes `main-foo.png`); a tab or scrolled section: a public
  helper on `MainWindow`/`MainView` (like `ShowSettingsTab`, `HoverBattlegroundsGame`) called from your own
  render partial. If the baseline loop changes, update `REQUIRED_SCENES` in the visual-check wrapper and its focused
  tests as well; mandatory scenes must not become silently optional. See [hearthpulse-visual-check](../hearthpulse-visual-check/SKILL.md).

## Checklist

- [ ] Nav + page + every code-behind list in both UIs; `ShowPage("Foo")` works in both.
- [ ] Common VM partial in Presentation; domain logic in Core; only actual platform differences in local partials.
  Build both hosts and run the Windows presentation contract suite as well as the cross-platform tests. Use
  Headless for Avalonia bindings and the nonparallel `GlobalLanguage` collection in the existing suite for tests
  that change the process-wide language.
- [ ] Layout: 40/120 page margins, `PageBanner` first with a `banner.json` subtitle (ru + en), cards 24 apart,
  Ornament headings, empty state text, compact mode (Avalonia).
- [ ] Tokens only; WPF rendered with one non-default theme.
- [ ] Render scene added; PNGs of both UIs inspected side by side.
