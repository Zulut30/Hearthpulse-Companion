using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using Scene = Hearthpulse.App.Overlay.BgStrategiesScene;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The strategy tier list of the Battlegrounds hub and its marks in the tavern, in both compiled overlays: groups by tier
/// with the pinned strategies on top, comps the lobby cannot build left out (a pinned one kept with the reason), the pin
/// button writing the settings, a strategy's page in place of the list (task 2026-12-05, AC14-AC17), and the pinned
/// strategy's minions marked with a pin and a ring of their own next to the triple's gold ring.
/// </summary>
public sealed class BgStrategiesPanelTests
{
    private static readonly IReadOnlyList<BgStrategy> Strategies =
    [
        Strategy("elementals", "S", ["BG_SHOP_1", "BG_SHOP_3"]),
        Strategy("beasts", "S", ["BG_SHOP_0"]),
        Strategy("demons", "A", ["BG_OTHER"]),
        Strategy("undead", "A", ["BG_UNDEAD"], BgStrategyBlock.Tribes),
        Strategy("rotated", "B", ["BG_GONE"], BgStrategyBlock.Pool),
    ];

    private static BgStrategy Strategy(string id, string tier, string[] core, BgStrategyBlock blocked = BgStrategyBlock.None) =>
        new(id, id, tier, "medium", ["ELEMENTAL"], core, [], null, "Turn 6", "Buy elementals", blocked);

    private static LiveSnapshot Game(params ShopPick[] advice) => LiveSnapshot.Empty with
    {
        InGame = true,
        HearthstoneRunning = true,
        Battlegrounds = new BattlegroundsView(6, 3, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [], null, 0, [.. Enumerable.Range(0, 5).Select(i => new BgMinion($"BG_SHOP_{i}", $"Minion {i}", 2, 2, false, 2, []))], [])
        {
            Strategies = Strategies,
            ShopAdvice = advice,
        },
    };

    private static ShopPick Pick(int slot, string reason, int score = 50, bool best = false) => new($"BG_SHOP_{slot}", $"Minion {slot}", 2, score, reason, best, slot);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_list_groups_by_tier_and_keeps_pinned_strategies_on_top(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.Update(Game(), CardDb.Empty, settings, null);

        var groups = ((IEnumerable<dynamic>)model.StrategyGroups).ToList();
        Assert.Equal(["S", "A"], groups.Select(g => (string)g.Letter));
        Assert.Equal(["elementals", "beasts"], ((IEnumerable<dynamic>)groups[0].Rows).Select(r => (string)r.Id));
        Assert.Equal("Tier S", (string)groups[0].Title);
        Assert.Equal("2 strategies hidden: this lobby cannot build them", (string)model.StrategiesNote);
        Assert.True((bool)model.HasStrategies);

        // The pin writes the settings and tells the host; an undead pin this lobby cannot build stays on top, dimmed.
        var told = 0;
        if (wpf)
        {
            ((WpfOverlay)model).StrategyPinChanged += () => told++;
        }
        else
        {
            ((AvaOverlay)model).StrategyPinChanged += () => told++;
        }

        model.ToggleStrategyPin.Execute("elementals");
        model.ToggleStrategyPin.Execute("undead");
        Assert.Equal(["elementals", "undead"], settings.PinnedBgStrategies);
        Assert.Equal(2, told);
        groups = ((IEnumerable<dynamic>)model.StrategyGroups).ToList();
        Assert.True((bool)groups[0].Pinned);
        var pinned = ((IEnumerable<dynamic>)groups[0].Rows).ToList();
        Assert.Equal(["elementals", "undead"], pinned.Select(r => (string)r.Id));
        Assert.Equal("S", (string)pinned[0].Letter);
        Assert.Equal("Cannot be built in this lobby: its tribe is out", (string)pinned[1].Blocked);
        Assert.Equal("Unpin strategy “elementals”", (string)pinned[0].PinTip);
        Assert.Equal(["beasts"], ((IEnumerable<dynamic>)groups[1].Rows).Select(r => (string)r.Id));
        Assert.Equal("1 strategy hidden: this lobby cannot build it", (string)model.StrategiesNote);

        // A third pin lets the oldest go; pressing a pin again unpins.
        model.ToggleStrategyPin.Execute("beasts");
        Assert.Equal(["undead", "beasts"], settings.PinnedBgStrategies);
        model.ToggleStrategyPin.Execute("undead");
        Assert.Equal(["beasts"], settings.PinnedBgStrategies);
    }

    /// <summary>
    /// The card data of the page tests: names and tavern tiers; <c>C4</c> is unknown to it (its tier then too).
    /// </summary>
    private static CardDb PageCards() => CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"C1","dbfId":1,"name":"Alpha","type":"MINION","techLevel":2},
          {"id":"C2","dbfId":2,"name":"Bravo","type":"MINION","techLevel":4},
          {"id":"C3","dbfId":3,"name":"Charlie","type":"MINION","techLevel":2},
          {"id":"C5","dbfId":5,"name":"Echo","type":"MINION","techLevel":3},
          {"id":"A1","dbfId":6,"name":"Able","type":"MINION","techLevel":2}
        ]
        """)));

    private static LiveSnapshot PageGame(params BgStrategy[] strategies)
    {
        var game = Game();
        return game with { Battlegrounds = game.Battlegrounds! with { Strategies = strategies } };
    }

    private static readonly BgStrategy Apm =
        new("apm", "Pirates - APM gold", "S", "easy", ["PIRATE"], ["C1", "C2", "C3", "C4", "C5"], ["A1"], 4.12, "Turn 6", "Buy pirates", BgStrategyBlock.None);

    private static readonly BgStrategy Menagerie = new("menagerie", "Menagerie", "A", string.Empty, [], ["C1"], [], null, null, null, BgStrategyBlock.None);

    private static readonly BgStrategy Bare = new("bare", "Bare", "B", string.Empty, [], [], [], null, null, null, BgStrategyBlock.None);

    private static readonly BgStrategy Undead = new("undead", "Undead", "A", "easy", ["UNDEAD"], ["C1"], [], null, null, null, BgStrategyBlock.Tribes);

    /// <summary>
    /// AC14: a row is the medal, the tribe emblems, the name, the chevron and the pin, named "Open strategy “…”" with the whole
    /// name; the key card portraits and the long tooltip are gone from both compiled models.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_row_is_medal_emblems_name_and_pin_without_cards_or_tooltip(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(PageGame(Apm, Menagerie), PageCards(), new AppSettings(), null);

        var rows = ((IEnumerable<dynamic>)model.StrategyGroups).SelectMany(g => (IEnumerable<dynamic>)g.Rows).ToList();
        var apm = rows.Single(r => (string)r.Id == "apm");
        Assert.Equal("Open strategy “Pirates — APM gold”", (string)apm.OpenName);
        Assert.Equal("Pin strategy “Pirates — APM gold”", (string)apm.PinTip);
        Assert.Equal(["PIRATE"], (IEnumerable<string>)apm.Tribes);
        Assert.Equal(["MIXED"], (IEnumerable<string>)rows.Single(r => (string)r.Id == "menagerie").Tribes);
        var row = ((object)apm).GetType();
        Assert.All(new[] { "Cards", "Tip", "Expanded", "Summary", "CoreCards" }, name => Assert.Null(row.GetProperty(name)));
        Assert.Null((object?)model.StrategyPage);
        Assert.True((bool)model.StrategyListShown);
    }

    /// <summary>
    /// AC15, AC16: a press opens the strategy's page in place of the list (the note about the list steps aside): the facts,
    /// the description, when to commit without a prefix, the cards by tavern tier, lowest first and the unknown tier last,
    /// core before support with their labels, the abbreviations. The pin on the page pins and the list shows it; "All
    /// strategies" brings the list back.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_press_opens_the_strategys_page_in_place_of_the_list(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.Update(PageGame(Apm, Menagerie, Undead), PageCards(), settings, null);
        Assert.True((bool)model.StrategiesNoteShown);

        // The page hides the list without rebuilding it, on the next snapshots too: it comes back as it was, scrolled
        // where it was.
        object groups = model.StrategyGroups;
        model.OpenStrategy.Execute("apm");
        model.Update(PageGame(Apm, Menagerie, Undead), PageCards(), settings, null);
        Assert.Same(groups, (object)model.StrategyGroups);
        model.CloseStrategy.Execute(null);
        model.Update(PageGame(Apm, Menagerie, Undead), PageCards(), settings, null);
        Assert.Same(groups, (object)model.StrategyGroups);

        model.OpenStrategy.Execute("apm");
        var page = model.StrategyPage;
        Assert.False((bool)model.StrategyListShown);
        Assert.False((bool)model.StrategiesNoteShown);
        Assert.Equal("apm", (string)page.Row.Id);
        Assert.Equal("Pirates — APM gold", (string)page.Row.Name);
        Assert.StartsWith("Easy · place 4", (string)page.Facts, StringComparison.Ordinal);
        Assert.Equal("Buy pirates", (string)page.Description);
        Assert.Equal("Turn 6", (string)page.When);
        Assert.StartsWith("APM (actions per minute)", ((IEnumerable<string>)page.Terms).Single(), StringComparison.Ordinal);
        Assert.False((bool)page.NoDetails);

        var tiers = ((IEnumerable<dynamic>)page.CardTiers).ToList();
        Assert.Equal([2, 3, 4, 0], tiers.Select(t => (int)t.Tier));
        Assert.Equal(["Tier 2", "Tier 3", "Tier 4", "Unknown tier"], tiers.Select(t => (string)t.Title));
        Assert.Equal([true, false, false, false], tiers.Select(t => (bool)t.First));
        Assert.False((bool)tiers[3].HasShield);
        var two = ((IEnumerable<dynamic>)tiers[0].Cards).ToList();
        Assert.Equal(["Alpha", "Charlie", "Able"], two.Select(c => (string)c.Name));
        Assert.Equal(["Core", "Core", "Support"], two.Select(c => (string)c.Tag));
        Assert.Equal("Supports the strategy", (string)two[2].Caption);
        Assert.Equal(["C4"], ((IEnumerable<dynamic>)tiers[3].Cards).Select(c => (string)c.CardId));

        // The pin on the page: pinned there and on top of the list, the page stays open.
        model.ToggleStrategyPin.Execute("apm");
        Assert.Equal(["apm"], settings.PinnedBgStrategies);
        Assert.True((bool)model.StrategyPage.Row.Pinned);
        Assert.Equal("Unpin strategy “Pirates — APM gold”", (string)model.StrategyPage.Row.PinTip);
        var pinnedGroup = ((IEnumerable<dynamic>)model.StrategyGroups).First();
        Assert.True((bool)pinnedGroup.Pinned);
        Assert.Equal(["apm"], ((IEnumerable<dynamic>)pinnedGroup.Rows).Select(r => (string)r.Id));

        model.CloseStrategy.Execute(null);
        Assert.Null((object?)model.StrategyPage);
        Assert.True((bool)model.StrategyListShown);
        Assert.True((bool)model.StrategiesNoteShown);
    }

    /// <summary>
    /// AC15: a section without data is not on the page. Core cards only: no role labels; no difficulty, place, description
    /// or moment: no facts and only the cards; nothing at all: the page says there are no details.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_leaves_out_the_sections_it_has_no_data_for(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(PageGame(Apm, Menagerie, Bare), PageCards(), new AppSettings(), null);

        model.OpenStrategy.Execute("menagerie");
        var page = model.StrategyPage;
        Assert.False((bool)page.HasFacts);
        Assert.False((bool)page.HasDescription);
        Assert.False((bool)page.HasWhen);
        Assert.True((bool)page.HasCards);
        Assert.False((bool)page.NoDetails);
        Assert.Empty((IEnumerable<string>)page.Terms);
        var card = ((IEnumerable<dynamic>)((IEnumerable<dynamic>)page.CardTiers).Single().Cards).Single();
        Assert.False((bool)card.HasTag);

        model.OpenStrategy.Execute("bare");
        Assert.Equal("bare", (string)model.StrategyPage.Row.Id);
        Assert.False((bool)model.StrategyPage.HasCards);
        Assert.True((bool)model.StrategyPage.NoDetails);
    }

    /// <summary>
    /// AC15 "each card once": a card in both the core and the support is one core card, and with one role on the page it
    /// has no label. Its name follows the card data: new data in another language renames it on the open page.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_card_in_core_and_support_shows_once_and_follows_the_card_datas_language(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var twice = new BgStrategy("twice", "Twice", "A", string.Empty, [], ["C1"], ["C1"], null, null, null, BgStrategyBlock.None);
        var settings = new AppSettings();
        model.Update(PageGame(twice), PageCards(), settings, null);

        model.OpenStrategy.Execute("twice");
        dynamic Card() => ((IEnumerable<dynamic>)((IEnumerable<dynamic>)model.StrategyPage.CardTiers).Single().Cards).Single();
        Assert.Equal("C1", (string)Card().CardId);
        Assert.True((bool)Card().Core);
        Assert.False((bool)Card().HasTag);
        Assert.Equal("Alpha", (string)Card().Name);

        var russian = CardDb.Parse("ruRU", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [{"id":"C1","dbfId":1,"name":"Альфа","type":"MINION","techLevel":2}]
            """)));
        model.Update(PageGame(twice), russian, settings, null);
        Assert.Equal("Альфа", (string)Card().Name);
    }

    /// <summary>
    /// AC16: the page closes, and the tab shows the list, when the tab folds or another tab opens, and when the strategy
    /// leaves the list: gone from new data, or a lobby that cannot build it (unless pinned: then it stays with the reason).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_page_closes_when_the_tab_folds_or_the_strategy_leaves_the_list(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings { BgHubTab = WpfOverlay.HubStrategies };
        var cards = PageCards();
        model.Update(PageGame(Apm, Menagerie), cards, settings, null);
        Assert.True((bool)model.HubOnStrategies);

        model.OpenStrategy.Execute("apm");
        model.HubOnStrategies = false;
        Assert.Null((object?)model.StrategyPage);
        model.HubOnStrategies = true;
        Assert.True((bool)model.StrategyListShown);

        model.OpenStrategy.Execute("apm");
        model.HubOnLibrary = true;
        Assert.Null((object?)model.StrategyPage);
        model.HubOnStrategies = true;

        model.OpenStrategy.Execute("apm");
        model.Update(PageGame(Menagerie), cards, settings, null);
        Assert.Null((object?)model.StrategyPage);
        Assert.True((bool)model.StrategyListShown);

        // Blocked in a new lobby: off the list, the page closes; pinned, it stays on the list and its page stays open.
        model.OpenStrategy.Execute("menagerie");
        model.Update(PageGame(Menagerie with { Blocked = BgStrategyBlock.Tribes }, Apm), cards, settings, null);
        Assert.Null((object?)model.StrategyPage);
        settings.PinnedBgStrategies = ["menagerie"];
        model.Update(PageGame(Menagerie with { Blocked = BgStrategyBlock.Tribes }, Apm), cards, settings, null);
        model.OpenStrategy.Execute("menagerie");
        Assert.Equal("Cannot be built in this lobby: its tribe is out", (string)model.StrategyPage.Row.Blocked);
        model.Update(PageGame(Menagerie with { Blocked = BgStrategyBlock.Tribes }, Apm), cards, settings, null);
        Assert.NotNull((object?)model.StrategyPage);
    }

    /// <summary>
    /// AC15 on the render scene's data: the elemental strategy has every section and both roles labelled, by tier; an
    /// external strategy with core cards only has the cards section alone, without labels.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_scenes_elemental_page_has_every_section_and_an_external_one_only_its_cards(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var cards = SceneCards();
        model.Update(LiveSnapshot.Empty with { InGame = true, HearthstoneRunning = true, Battlegrounds = Scene.Game(cards) }, cards, new AppSettings(), null);

        model.OpenStrategy.Execute(Scene.Elementals);
        var page = model.StrategyPage;
        Assert.True((bool)page.HasDescription && (bool)page.HasWhen && (bool)page.HasCards);
        Assert.Equal("Medium", (string)page.Facts);
        var tiers = ((IEnumerable<dynamic>)page.CardTiers).Select(t => (int)t.Tier).ToList();
        Assert.Equal(tiers.Order(), tiers);
        var all = ((IEnumerable<dynamic>)page.CardTiers).SelectMany(t => (IEnumerable<dynamic>)t.Cards).ToList();
        Assert.Equal(6, all.Count);
        Assert.Equal(4, all.Count(c => (string)c.Tag == "Core"));
        Assert.Equal(2, all.Count(c => (string)c.Tag == "Support"));

        model.OpenStrategy.Execute("hsreplay-76");
        page = model.StrategyPage;
        Assert.False((bool)page.HasDescription || (bool)page.HasWhen);
        Assert.True((bool)page.HasCards);
        Assert.All(((IEnumerable<dynamic>)page.CardTiers).SelectMany(t => (IEnumerable<dynamic>)t.Cards), c => Assert.False((bool)c.HasTag));
    }

    /// <summary>
    /// AC14, AC17 in WPF: in the tab's 246 a row holds the medal, emblem, name in at most two lines, chevron and a 28 pin,
    /// no card and no tooltip; a long strategy's page (420 letters, 12 cards) stays within 536, scrolls under the rule, and
    /// "All strategies" and the name stay on top while it scrolls.
    /// </summary>
    [Fact]
    public void Wpf_rows_fit_246_and_a_long_page_scrolls_under_its_head() => WpfThread.RunThemed(() =>
    {
        var model = new WpfOverlay();
        var (snapshot, cards) = LongGame();
        model.Update(snapshot, cards, new AppSettings(), null);
        var panel = new Hearthpulse.App.Overlay.BgStrategiesPanel { DataContext = model };
        Settle(panel);

        Assert.True(panel.ActualHeight <= 536.5, $"list {panel.ActualHeight}");
        var heads = Descendants<Button>(panel).Where(b => b.Name == "Head" && Visible(b, panel)).ToList();
        Assert.NotEmpty(heads);
        foreach (var head in heads)
        {
            Assert.Null(head.ToolTip);
            Assert.StartsWith("Open strategy “", System.Windows.Automation.AutomationProperties.GetName(head), StringComparison.Ordinal);
            Assert.DoesNotContain(Descendants<FrameworkElement>(head), e => Hearthpulse.App.Controls.CardPreview.GetCardId(e) is not null);
            Assert.True(head.TranslatePoint(new Point(head.ActualWidth, 0), panel).X <= 246 - 32 + 0.5);
            var name = Descendants<TextBlock>(head).Single(t => t.Name == "Name");
            Assert.True(name.ActualHeight <= 32.5, $"name {name.ActualHeight}");
        }

        var pins = Descendants<Button>(panel).Where(b => b.Style == panel.FindResource("StrategyPin") && Visible(b, panel)).ToList();
        Assert.All(pins, p => Assert.Equal(28, p.ActualWidth));
        Assert.All(pins, p => Assert.True(p.TranslatePoint(new Point(p.ActualWidth, 0), panel).X <= 246.5));

        model.OpenStrategy.Execute("long");
        Settle(panel);
        Assert.True(panel.ActualHeight <= 536.5, $"page {panel.ActualHeight}");
        var scroll = Descendants<ScrollViewer>(panel).Single(s => s.Name == "StrategyPageScroll");
        Assert.True(scroll.ExtentHeight > scroll.ViewportHeight, $"{scroll.ExtentHeight} in {scroll.ViewportHeight}");
        var back = Descendants<Button>(panel).Single(b => b.Name == "StrategyBack");
        Assert.Equal("All strategies", System.Windows.Automation.AutomationProperties.GetName(back));
        var pageName = Descendants<TextBlock>(panel).Single(t => t.Name == "PageName");
        Assert.DoesNotContain(back, Descendants<Button>(scroll));
        var top = (back.TranslatePoint(default, panel).Y, pageName.TranslatePoint(default, panel).Y);
        scroll.ScrollToEnd();
        Settle(panel);
        Assert.Equal(top, (back.TranslatePoint(default, panel).Y, pageName.TranslatePoint(default, panel).Y));
        Assert.True(Descendants<FrameworkElement>(scroll).All(e => e.ActualWidth <= 246.5));

        // Another strategy's page opens at its top; the same page rebuilt by its pin stays where it was scrolled.
        Assert.True(scroll.VerticalOffset > 0);
        model.OpenStrategy.Execute("long2");
        Settle(panel);
        Assert.Equal("long2", model.StrategyPage!.Row.Id);
        Assert.Equal(0.0, scroll.VerticalOffset);
        // Mid-page, not at the end: at the end WPF keeps the bottom in view when the pinned line shortens the viewport.
        scroll.ScrollToVerticalOffset(40);
        Settle(panel);
        var scrolled = scroll.VerticalOffset;
        Assert.Equal(40.0, scrolled);
        var pin = Descendants<Button>(panel).Single(b => b.Name == "PagePin");
        pin.Command.Execute(pin.CommandParameter);
        Settle(panel);
        Assert.True(model.StrategyPage!.Row.Pinned);
        Assert.Equal(scrolled, scroll.VerticalOffset);

        back.Command.Execute(null);
        Settle(panel);
        Assert.False(Visible(scroll, panel));
        Assert.True(Visible(Descendants<ScrollViewer>(panel).Single(s => s.Name == "StrategyListScroll"), panel));
    });

    /// <summary>
    /// The long strategy of the measuring tests (AC17): a name of three lines, a description of 420 letters, a moment, 12
    /// cards on six tiers; a second long one, to open after it; and eight short ones.
    /// </summary>
    internal static (LiveSnapshot Snapshot, CardDb Cards) LongGame()
    {
        var ids = Enumerable.Range(1, 12).Select(i => $"L{i}").ToList();
        var json = "[" + string.Join(',', ids.Select((id, i) =>
            $$"""{ "id": "{{id}}", "dbfId": {{i + 1}}, "name": "Very long minion name number {{i + 1}}", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": {{1 + (i % 6)}} }""")) + "]";
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        var description = string.Concat(Enumerable.Repeat("Buy elementals early and play them as they grow. ", 9)).Trim();
        BgStrategy[] strategies =
        [
            new("long", "Elementals - Living azerite, the slowest of all the APM comps in the game", "S", "medium", ["ELEMENTAL", "DEMON"], [.. ids.Take(8)], [.. ids.Skip(8)], 4.12,
                "Turn 6, when the tavern offers two tier 4 elementals and your board is still weak", description, BgStrategyBlock.None),
            new("long2", "Elementals - Living azerite again, the second slow comp of the game", "A", "medium", ["ELEMENTAL"], [.. ids.Skip(4)], [], null,
                null, description, BgStrategyBlock.None),
            .. Enumerable.Range(0, 8).Select(i => new BgStrategy($"short{i}", $"Murlocs - Keywords {i}", i < 4 ? "A" : "B", "easy", ["MURLOC"], [ids[0]], [], null, null, null, BgStrategyBlock.None)),
        ];
        var game = Game();
        return (game with { Battlegrounds = game.Battlegrounds! with { Strategies = strategies } }, cards);
    }

    private static CardDb SceneCards()
    {
        string[] tribes = ["UNDEAD", "ELEMENTAL", "QUILBOAR", "MURLOC", "BEAST", "MECHANICAL", "DEMON", "PIRATE", "DRAGON", "ABERRATION"];
        var json = "[" + string.Join(',', tribes.SelectMany((tribe, t) => Enumerable.Range(0, 6).Select(i =>
            $$"""{ "id": "BG99_{{tribe}}_{{i}}", "dbfId": {{(t * 10) + i + 1}}, "name": "{{tribe}} {{i}}", "type": "MINION", "races": ["{{tribe}}"], "techLevel": {{3 + (i % 4)}}, "isBattlegroundsPoolMinion": true }"""))) + "]";
        return CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>Lays the panel out in the tab's width with the height it asks for, after the bindings attached.</summary>
    private static void Settle(FrameworkElement panel)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            panel.Measure(new Size(246, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 246, panel.DesiredSize.Height));
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            panel.UpdateLayout();
        }
    }

    private static bool Visible(DependencyObject element, DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_list_says_why_in_one_line(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        var game = Game();
        LiveSnapshot With(bool duos, string? source) => game with { Battlegrounds = game.Battlegrounds! with { IsDuos = duos, MetaSource = source, Strategies = [] } };

        // No source line: the meta has not loaded, in either mode.
        model.Update(With(duos: false, source: null), CardDb.Empty, settings, null);
        Assert.False((bool)model.HasStrategies);
        Assert.Equal("Strategies didn't load: check your internet connection and restart Hearthpulse", (string)model.StrategiesNote);
        model.Update(With(duos: true, source: null), CardDb.Empty, settings, null);
        Assert.StartsWith("Strategies didn't load", (string)model.StrategiesNote, StringComparison.Ordinal);

        // Loaded and still empty: Duos has none; in Solo the list itself did not load.
        model.Update(With(duos: true, source: "Hearthpulse data"), CardDb.Empty, settings, null);
        Assert.Equal("Strategies are for Solo games only", (string)model.StrategiesNote);
        model.Update(With(duos: false, source: "Hearthpulse data"), CardDb.Empty, settings, null);
        Assert.StartsWith("Strategies didn't load", (string)model.StrategiesNote, StringComparison.Ordinal);

        // A list again: the note counts the strategies this lobby cannot build.
        model.Update(game, CardDb.Empty, settings, null);
        Assert.True((bool)model.HasStrategies);
        Assert.Equal("2 strategies hidden: this lobby cannot build them", (string)model.StrategiesNote);
    }

    [Fact]
    public void The_render_scene_takes_its_cards_from_the_loaded_pool_so_a_new_patch_keeps_its_list()
    {
        string[] tribes = ["UNDEAD", "ELEMENTAL", "QUILBOAR", "MURLOC", "BEAST", "MECHANICAL", "DEMON", "PIRATE", "DRAGON", "ABERRATION"];
        var json = "[" + string.Join(',', tribes.SelectMany((tribe, t) => Enumerable.Range(0, 6).Select(i =>
            $$"""{ "id": "BG99_{{tribe}}_{{i}}", "dbfId": {{(t * 10) + i + 1}}, "name": "{{tribe}} {{i}}", "type": "MINION", "races": ["{{tribe}}"], "techLevel": {{3 + (i % 4)}}, "isBattlegroundsPoolMinion": true }"""))) + "]";
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));

        var view = Scene.Game(cards);
        var open = view.Strategies.Where(s => s.Blocked == BgStrategyBlock.None).Select(s => s.Tribes[0]).Distinct().Order();
        Assert.Equal(["BEAST", "DEMON", "ELEMENTAL", "MURLOC", "QUILBOAR"], open);
        Assert.All(view.Strategies.Where(s => s.Blocked != BgStrategyBlock.None), s => Assert.Equal(BgStrategyBlock.Tribes, s.Blocked));
        Assert.All(view.Strategies, s => Assert.Equal(4, s.CoreCardIds.Count));
        Assert.Equal(7, view.Shop.Count);
        Assert.Contains(view.Shop, m => view.Strategies.Single(s => s.Id == Scene.Elementals).CoreCardIds.Contains(m.CardId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tavern_marks_the_pinned_strategys_minions_beside_the_triple_ring(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings { PickHints = PickHints.Highlight, PinnedBgStrategies = ["elementals"] };
        // Slot 1 a weak buy of the strategy (in "Mark the best" it would get no capsule), 3 a triple of the strategy,
        // 0 a triple of another, 2 the best buy.
        model.Update(Game(Pick(0, "Triple", 80), Pick(1, string.Empty, 5), Pick(2, "Best stats available", 90, best: true), Pick(3, "Triple", 70), Pick(4, string.Empty, 4)),
            CardDb.Empty, settings, null);

        var badges = ((IEnumerable<dynamic>)model.ShopBadges).ToList();
        var marked = badges.Where(b => (bool)b.Strategy).ToList();
        Assert.Equal(2, marked.Count);
        Assert.Contains(badges, b => (bool)b.Strategy && !(bool)b.Triple && ((string)b.Label).Contains("Strategy", StringComparison.Ordinal));
        Assert.Contains(badges, b => (bool)b.Strategy && (bool)b.Triple);
        Assert.Contains("Part of a pinned strategy", (string)marked[0].Tip, StringComparison.Ordinal);

        var rings = ((IEnumerable<dynamic>)model.ShopGlows).Select(g => ((bool)g.Triple, (bool)g.Strategy)).ToList();
        Assert.Equal([(true, false), (false, true), (true, true)], rings);

        // Unpinned: the marks go, the triple rings stay.
        settings.PinnedBgStrategies = [];
        model.Update(Game(Pick(0, "Triple", 80), Pick(1, string.Empty, 5), Pick(2, "Best stats available", 90, best: true), Pick(3, "Triple", 70), Pick(4, string.Empty, 4)),
            CardDb.Empty, settings, null);
        Assert.DoesNotContain((IEnumerable<dynamic>)model.ShopBadges, b => (bool)b.Strategy);
        Assert.Equal([(true, false), (true, false)], ((IEnumerable<dynamic>)model.ShopGlows).Select(g => ((bool)g.Triple, (bool)g.Strategy)));
    }
}
