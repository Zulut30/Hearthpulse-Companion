# UI behaviors library

Keyboard, focus, selection and popup behavior that both UIs share, ported from the design of
[UI SDK](https://github.com/vercel-labs/ui) (`vercel-labs/ui`, `packages/core`, revision `af0321f`, Apache-2.0,
Copyright 2026 Vercel, Inc.; attribution in `THIRD-PARTY-NOTICES.txt`). UI SDK keeps each behavior in a
framework-neutral core and maps it onto React, Vue, Svelte, Solid and Web Components with thin adapters. Hearthpulse
does the same for WPF and Avalonia: the rules are plain C# with no framework type, and each UI has a small adapter that
reads its own keys, finds its own controls and moves its own focus. It is a port of the design and of the rule code,
not a dependency: no npm package, no WebView.

The code was taken from the public repository at revision `af0321f` under its Apache-2.0 licence only; no other
Vercel terms (such as the UI SDK beta agreement) apply to this port, and none of UI SDK's docs, assets or marks are
used.

## Where it lives

| Part | Path | What it holds |
|---|---|---|
| Core (shared source) | `src/Hearthpulse.Presentation/Behaviors/` | The rules, compiled into both UI assemblies as `Hearthpulse.App.Behaviors` / `Hearthpulse.UI.Behaviors`; no WPF or Avalonia type |
| WPF adapters | `src/Hearthpulse.App/Behaviors/` | `RovingFocus` (keys, focus, scroll, PositionInSet), `RadioKeys` (attached `b:RadioKeys.Arrows`), `PopupFocus` (a `Popup` made in code) |
| Avalonia adapters | `src/Hearthpulse.UI/Behaviors/` | `RovingFocus`, `RadioKeys`, `PopupFocus` (attached property `b:PopupFocus.ReturnFocus` on a `Flyout`) |
| Tests | `tests/Hearthpulse.Tests/UiBehaviorsTests.cs`, `UiBehaviorsHeadlessTests.cs`, `RadioKeysTests.cs`, `KeyboardOrderAvaloniaTests.cs`; Windows: `RadioKeysWpfTests`, `KeyboardOrderTests`, `CardPageContractTests`, `CollectionPopupTests`, `MainNavigationContractTests` | Every core through its interface; the Avalonia adapters headless; the WPF adapters in the Windows suite |

The core sits in Presentation, not in Core: it is interface behavior (keys, focus, popups), not game or data logic, and
Presentation already holds the other framework-neutral control logic (`Controls/ChartGeometry.cs`,
`Controls/CardPreviewLayout.cs`). It compiles into each UI, so the adapters call it without a new assembly, and
`tests/Hearthpulse.Tests` reaches it through `Hearthpulse.UI`.

## Behaviors

| Core | UI SDK source | Interface | What it decides |
|---|---|---|---|
| `ListNavigation` | `focus/collection.ts`, `focus/roving-focus.ts` | `Target(current, key, count, options, usable)` | The item an arrow, Home/End or Page key moves the focus to in a one-Tab-stop group: vertical, horizontal or both axes (radios), loop or stop at the ends, right to left, skipping items that cannot take the focus. -1 = not this list's key |
| `RadioStops` | none (WAI-ARIA radio group) | `StopOf(count, usable, focused, chosen)`, `Keys`, `RadioArrows` | The one Tab stop of a radio group: the button with the focus, else the chosen one, else the first. `Pick`: an arrow picks (segments, tabs); `Walk`: an arrow moves the focus, Enter or Space picks (sidebar, settings sections) |
| `Typeahead` | `text/typeahead.ts` | `Search(text, labels, current)`, `Active`, `Reset()` | Type-to-find (WAI-ARIA): a query that lives 500 ms after the last character, the next label that starts with it, a repeated letter steps through the items with that letter; case and accents fold by the culture (`е` finds `Ё`) |
| `SelectionModel<TKey>` | `selection/selection-model.ts`, `selection/listbox-range.ts` | `Choose`, `Toggle`, `Extend`, `ToggleAll`, `SetAnchor`, `Reset`; `Changing` (cancellable), `Changed` | Single and multiple selection: Ctrl toggles, Shift ranges from the anchor (a new range replaces the last, like a file manager), Ctrl+A twice selects all then none, unselectable keys |
| `Dismissal` | `popups/dismissal.ts` | `Dismissible`, `Allows(reason)`, `Attempted` | Whether Escape, an outside press, focus or the window leaving may close a layer; its close control and code always can; a refused try on purpose raises `Attempted` ("Discard changes?") |
| `PopupState<TElement>` | `popups/popup.ts`, `popups/create-popup.ts` | `Open(trigger, opener)` -> initial focus, `Close(reason, focusInside, pressReachedFocusable)` -> closed + focus target | Where the focus goes as a popup opens (into the content; not on hover or from the start; the popup itself on touch) and whether it returns to the trigger as it closes (after Escape, a close key, a press on nothing focusable, or code closing it with the focus inside: yes; after a press on another control or the focus leaving: no). A closed popup keeps no element |
| `FocusRecovery<TElement>` | `focus/focus-recovery.ts`, the return chain of `popups/popup.ts` | `Remember(element, collection)`, `Take()`, `Resolve(origin, fallback)`; the adapter answers `IFocusTree<TElement>` | Keeps a keyboard user's place when the element that held the focus leaves: the same element while usable, else the item with its key in the same collection (a rebuilt row of the same card), else the first item or the one now at its place, else the caller's fallback |

Left out as DOM- or web-only (WPF and Avalonia do these themselves or have no such input): `definePrimitive` and
slots/parts (each UI has its controls and XAML), SSR tab-stop claims and hydration, `tabbable` scanning, `inert` and
scroll lock, shadow-DOM focus, top-layer and `::backdrop`, Android back, sheet swipe and snap, hover-card delays,
virtualizer and `MutationObserver` re-ordering, `aria-*` attributes (replaced by UI Automation, below). Drag and drop was
not ported: the overlay's `MovablePanel` drag already shares its geometry (`PanelLayout`, `PanelSnap`), and moving its
press/capture state machine into the library would touch overlay arming for little gain.

## Accessibility in place of ARIA

UI SDK writes `role`, `aria-*` and `tabindex`. Here the role comes from the control (a `Button` is a button, a
`RadioButton` a radio), the one Tab stop from `KeyboardNavigation.TabNavigation="Once"`, and the adapters set UI
Automation properties: `RovingFocus.Announce` sets `AutomationProperties.PositionInSet` / `SizeOfSet` on the focused
item ("3 of 30", ARIA's `aria-posinset` / `aria-setsize`). Names stay `AutomationProperties.Name` in the views
(`better-accessibility`).

## Used in both UIs

| Place | Behaviors | WPF | Avalonia |
|---|---|---|---|
| Card rows (deck page) | `ListNavigation` (Up/Down, focus stays at the ends, Home/End left to the page), `Typeahead` (type a card's first letters), PositionInSet/SizeOfSet | `Controls/CardLink.cs` | `Controls/CardLink.cs` |
| Segments, tabs, sidebar pages, settings sections: one Tab stop each, set by their styles | `RadioStops`, `ListNavigation` | `Themes/Theme.xaml`, `Main/Meta/MetaResources.xaml`, `Main/SettingsTabs/SettingsLook.xaml` | `Themes/Theme.axaml`, `Main/SettingsTabs/SettingsStyles.axaml` |
| Card page focus (back to the row it was opened from, else the same card's row, else the list's first row, else the sidebar button) | `FocusRecovery` | `Main/MainWindow.CardFocus.cs` | `Main/MainView.CardFocus.cs` |
| Deck page, match page, setup wizard: the focus goes to Back (Skip) and returns to the row or button that opened it, else the sidebar button | `FocusRecovery` | `Main/MainWindow.PageFocus.cs` | `Main/MainView.PageFocus.cs` |
| History (replay library) list: Up/Down between games, Right/Left along a game's table and its buttons | `ListNavigation` | `Main/Match/ReplayLibraryView.xaml.cs` | `Main/Match/ReplayLibraryView.axaml.cs` |

`SelectionModel` has no user yet: no list in either UI selects more than one item. It is ready, with tests, for the
first multi-select list. `PopupState` + `Dismissal` and the adapters `Behaviors/PopupFocus` have had no user since the
main window's community tabs went (2026-12-06; their one popup was the missing cards of a top deck's build label):
ready, with tests, for the next popup or flyout.

## Using it in a new control

1. Keep the rule in the core. If the control needs a behavior that is not here, add it to
   `src/Hearthpulse.Presentation/Behaviors/` as plain C# (no `System.Windows`, no `Avalonia`), with the conditional
   namespace the other files use, and unit tests in `tests/Hearthpulse.Tests/UiBehaviorsTests.cs`. A port from UI SDK
   keeps the header: source file, revision, "Copyright 2026 Vercel, Inc. Licensed under the Apache License, Version
   2.0" and a NOTICE line saying what Hearthpulse changed.
2. Map it in both adapters. A list that moves the focus by arrows: call `RovingFocus.Move(current, items, key,
   options)` from the item's tunnelling key handler (`PreviewKeyDown` in WPF, `AddHandler(KeyDownEvent, ...,
   RoutingStrategies.Tunnel)` in Avalonia) and set `e.Handled` from its answer; set the container's
   `KeyboardNavigation.TabNavigation` to `Once`; call `RovingFocus.Announce(item, items)` when an item gets the focus.
   Type-to-find: keep one `RovingFocus.NewTypeahead()` per list and call `RovingFocus.Search` from `TextInput`.
3. A popup: in Avalonia set `b:PopupFocus.ReturnFocus="True"` on its `Flyout`; in WPF keep a `PopupFocus` per popup,
   call `Opened(trigger, content)` after `IsOpen = true`, `RequestClose(reason, focusInside)` before closing it from a
   key or code (`PopupFocus.ReasonFor(key, activateCloses)` maps the keys) and `Closed()` from its `Closed` event.
4. Focus that must survive a rebuilt list: a `FocusRecovery<T>` with an `IFocusTree<T>` that says when an element is
   usable, what a collection's items are and what key an item has (`CardLink.FocusTree` in each UI is the example).
5. Check both UIs: a headless test of the Avalonia adapter, a test in `tests/Hearthpulse.Presentation.Tests` for WPF,
   both hosts at 0 warnings.

## Оверлей в игре: как в Hearthstone Deck Tracker

Решение владельца (25.12.2026): поведение и расположение панелей в игре как в Hearthstone Deck Tracker (HDT), вид
«Жетоны» остаётся. Изучено поведение клона HDT (коммит `4725382`); код, ресурсы и картинки не копировались. Пути HDT
даны от папки `Hearthstone Deck Tracker/`; `Update`, `MouseOver`, `Window` и `Xaml` это
`Windows/OverlayWindow.Update.cs`, `Windows/OverlayWindow.MouseOverDetection.cs`, `Windows/OverlayWindow.xaml.cs` и
`Windows/OverlayWindow.xaml`. «Было» это main на `118c1c59`.

### Мышь: две зоны

| Зона | HDT | Было у нас | Что делаем |
|---|---|---|---|
| Щелчок | `IsOverlayHitTestVisible` (`Utility/Extensions/OverlayExtensions.cs:8`): окно ловит мышь, только пока курсор на таком элементе (`MouseOver:491`) | `OverlayHit.Interactive`, один признак на всё | `Interactive` остаётся только там, где есть что нажать или прокрутить |
| Наведение | `IsOverlayHoverVisible` (`OverlayExtensions.cs:52`): окно сквозное, щелчок уходит в игру, подсказку трекер показывает сам, опрашивая курсор (`MouseOver:500-560`) | не было: строка колоды, счётчик, таймер забирали щелчок | новый `OverlayHit.Hover`: окно сквозное, карту и подсказку показывает `OverlayHover` на тике оверлея |
| Всё остальное | сквозное (`Window:655-672`) | сквозное | без изменений |
| Перемещение | только в режиме разблокировки (`Windows/OverlayWindow.Input.cs`) | режим расстановки, Ctrl над панелью или снятый замок | без изменений; без Ctrl щелчок ловит одна ручка перемещения рядом со счётчиками Полей |

### Когда оверлей прячется

| Случай | HDT | Было у нас | Что делаем |
|---|---|---|---|
| Игра не на переднем плане, чужое окно | окно уходит за игру, щелчки сквозные (`Update:339-377`, `Config.cs:394`) | оверлей скрыт | без изменений |
| Меню | колоды и таймеры скрыты (`Config.cs:400`, `Update:196`, `Update:214`) | скрыты; в меню стоит только сессия ладдера | без изменений |
| Конец игры | зоны наведения снимаются (`MouseOver:70-165`) | панели партии скрыты вместе с партией | без изменений |
| Наведение на таблицу лидеров Полей | вкладки, счётчики и шансы гаснут до 0,3 (`Update:480-488`) | не гасли | гаснут до 0,3 |
| Большая карта игры, список друзей, меню игры | маски прозрачности по памяти клиента (`Window:730-960`) | нет | не делаем: клиент этих данных нам не отдаёт |

### Панели

| Панель | HDT | Было у нас | Что делаем |
|---|---|---|---|
| Колода игрока | правый край, сверху 2 %, высота 88 % (`Config.cs:680-686`); строки по наведению; не помещается: строки сжимаются (`Utility/CardListHelper.cs`), прокрутки нет | правый край, сверху 76; строки и список забирали щелчок; ниже 20 единиц строка не сжималась, дальше прокрутка | строки по наведению; сжатие до 14 единиц, прокрутка (и мышь) только если и так не поместилось, тогда строки по 20; у «Закончить ход» подложка кончается под последней строкой |
| Карты соперника | левый край, сверху 12,5 %, высота 72 % (`Config.cs:617-623`); строки по наведению | левый край, сверху 76; строки забирали щелчок | то же, что у колоды; на 4:3 с крупным оверлеем список уже, чтобы между списками поместились счётчики и раскрытые листы |
| Таймеры | выключены (`Config.cs:505`); слева от «Закончить ход», 72 % ширины и 44,5 % высоты, соперник выше, игрок ниже (`Config.cs:1133-1142`, `Update:624-629`); текст без зоны мыши (`Xaml:227-231`) | выключены; над кнопкой и под ней, края заходили на кнопку, щелчок забирали | слева от кнопки, соперник выше, игрок ниже, при любом масштабе не заходят на кнопку; щелчок уходит в игру, подсказка осталась |
| Счётчики | видны только в партии (`Update:293-320`), справа от героев, 67,7 % ширины (`Config.cs:1196-1205`); карты по наведению через 600 мс (`Controls/Overlay/CountersOverlay.xaml:9-25`) | в углу стола; карты по щелчку | место по макету; карты по наведению через 600 мс, щелчок уходит в игру; крестик и щелчок остаются с Ctrl |
| Много счётчиков | ряд с переносом (`CountersOverlay.xaml`) | от пяти третий ряд заходил на таблицу лидеров, у соперника столбец доходил до существ | на Полях ряды выше низа таблицы лидеров начинаются правее неё; у соперника не больше двух в столбце, лишние встают левее; раскрытый лист архетипа занимает их место, пока открыт |
| Метки руки соперника | наведение (`Controls/CardMarker.xaml:18`) | забирали щелчок | наведение |
| Секреты | сверху 5 %, слева 15 % (`Config.cs:758-767`); щелчок исключает секрет (`Controls/AnimatedCardList.xaml:11`) | у стола соперника, щелчок исключает секрет; вероятная колода и лист кладбища ложились на них | место по макету; вероятная колода сужается рядом с ними, а где для списка нет места (4:3, крупный оверлей), прячется, пока секреты показаны; лист кладбища, открытый щелчком, там ложится поверх секретов |
| Архетип, кладбище | отдельных панелей нет; ближайшее: вкладки гайдов, щелчок, открыта одна (`Controls/Overlay/Battlegrounds/Guides/GuidesTabs.xaml:77`) | жетон, лист по щелчку; лист кладбища закрывал вероятную колоду, таймеры и число карт | лист по щелчку; кончается над «Закончить ход» и таймерами, стоит левее числа карт |
| Вероятная колода | отдельной панели нет, связанные карты в стопке соперника | справа под жетоном кладбища, закрывала число карт в «Капсулах» | левее числа карт; уступает место открытому листу кладбища, как шансы и прошлый стол соперника в HDT (`Update:460-478`); перенесённые игроком панели видны обе |
| Сессия, ладдер | сверху 15 %, слева 0 (`Config.cs:892-901`); наведение только на строки с итоговым столом (`Controls/Overlay/Battlegrounds/Session/BattlegroundsGameView.xaml:18`) | справа вверху; забирали щелчок ради подсказки | наведение |
| Шансы боя | сверху по центру, показаны в бою (`Config.cs:868-874`); щелчок только по нижней полосе (`Controls/Overlay/BobsBuddyPanel.xaml:164`) | сверху по центру; отметки забирали щелчок | наведение |
| Ход и расы | часть полосы справа вверху, без щелчка (`Config.cs:832-847`) | слева у стола; на 4:3 при 1,6 расы заходили под шансы | место по макету; расы по наведению, при нехватке места встают под ход; жетон хода открывает лобби щелчком |
| Библиотека Полей | справа вверху, щелчок; список до 95 % высоты с колёсиком (`Controls/Overlay/Battlegrounds/Minions/BattlegroundsMinions.xaml:285-291`); карта по наведению; фильтр по таверне и щелчком по расе | то же: колёсико над всем листом, карта сбоку, таверны и расы | поведение совпадает; закреплено тестом |
| Подборы героев, аксессуаров, раскопок | подсказки на плашках ловят мышь (`Controls/Overlay/Battlegrounds/HeroPicking/BattlegroundsHeroHeader.xaml:100`) | ловили мышь | наведение: выбор карты игрой не перехватывается |
| Муллиган | кнопка и плашки ловят мышь (`Controls/Overlay/Constructed/Mulligan/ConstructedMulliganGuide.xaml:48`) | плашки щелчком, сводка ловила мышь | плашки щелчком, сводка по наведению |
| Арена | оценки по наведению (`Controls/Overlay/Arena/ArenaPickHelper.xaml:180-346`) | лист по щелчку, строки ловили мышь | строки по наведению |

### Где утверждённый вид важнее HDT

- Счётчики игрока в левом нижнем углу стола, соперника слева от его героя (HDT: справа от героев).
- Ход и расы слева у стола, библиотека отдельной кнопкой (HDT: одна полоса справа).
- Библиотека показывает целые карты по две в ряд (HDT: строки).
- Кладбище, вероятная колода и архетип отдельными панелями (в HDT их нет).
- Название колоды в шапке показано (HDT: выключено, `Config.cs:952`).
