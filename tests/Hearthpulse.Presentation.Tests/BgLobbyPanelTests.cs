using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using Scenes = Hearthpulse.UI.Overlay.BgHubScenes;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds lobby panel left of the leaderboard ("bg-lobby", task 2026-12-04) in both compiled overlays: the
/// leaderboard ratings only under the opponents' MMR setting (docs/bg-opponent-mmr.md), the lobby's and the missing
/// tribes, the session's MMR, the latest games of the mode in play and its fold; and the main tribe of every board last
/// seen, which the leaderboard badges and the popup show.
/// </summary>
public sealed class BgLobbyPanelTests : IDisposable
{
    public BgLobbyPanelTests() => Loc.Instance.SetLanguage(Loc.English);

    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    /// <summary>
    /// A season's pool: five minions of each of ten tribes, two Naga (a tribe the pool keeps two of is not in the
    /// rotation), one amalgam and one neutral minion.
    /// </summary>
    internal static CardDb SeasonCards()
    {
        string[] tribes = ["BEAST", "DEMON", "DRAGON", "ELEMENTAL", "MECHANICAL", "MURLOC", "PIRATE", "QUILBOAR", "UNDEAD", "ABERRATION"];
        var cards = new List<string>();
        var dbf = 1000;
        foreach (var tribe in tribes)
        {
            for (var i = 0; i < 5; i++)
            {
                cards.Add(Minion($"BG_{tribe}_{i}", $"{tribe} {i}", tribe, (i % 3) + 1, ++dbf));
            }
        }

        cards.Add(Minion("BG_NAGA_0", "Naga 0", "NAGA", 2, ++dbf));
        cards.Add(Minion("BG_NAGA_1", "Naga 1", "NAGA", 3, ++dbf));
        cards.Add(Minion("BG_AMALGAM", "Amalgam", "ALL", 1, ++dbf));
        cards.Add(Json(new { id = "BG_NEUTRAL", dbfId = ++dbf, name = "Neutral", type = "MINION", techLevel = 1, isBattlegroundsPoolMinion = true }));
        return CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("[" + string.Join(',', cards) + "]")));

        static string Minion(string id, string name, string tribe, int tier, int dbf) =>
            Json(new { id, dbfId = dbf, name, type = "MINION", races = new[] { tribe }, techLevel = tier, attack = tier + 1, health = tier + 2, isBattlegroundsPoolMinion = true });

        static string Json(object card) => System.Text.Json.JsonSerializer.Serialize(card);
    }

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_MURLOC","dbfId":21,"name":"Murloc","type":"MINION","races":["MURLOC"]},
          {"id":"BG_BEAST","dbfId":22,"name":"Beast","type":"MINION","races":["BEAST"]},
          {"id":"BG_DRAGON","dbfId":23,"name":"Dragon","type":"MINION","races":["DRAGON"]},
          {"id":"BG_AMALGAM","dbfId":24,"name":"Amalgam","type":"MINION","races":["ALL"]},
          {"id":"BG_NEUTRAL","dbfId":25,"name":"Neutral","type":"MINION"},
          {"id":"BG_DUAL","dbfId":27,"name":"Dual","type":"MINION","races":["MURLOC","BEAST"]},
          {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
        ]
        """)));

    private static BgMinion M(string cardId) => new(cardId, cardId, 2, 2, Golden: false, TechLevel: 1, Keywords: []);

    private static BattlegroundsView Lobby(IReadOnlyList<string> races, bool confirmed, IReadOnlyList<BgOpponent> opponents, IReadOnlyList<BgMinion> board) =>
        new(7, 3, 6, "HERO_ME", 20, 0, 2, false, false, false, [], races, confirmed, opponents, [], [], board, null, 0, [], []);

    private static LiveSnapshot Live(BattlegroundsView view) => LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true };

    private static AppSettings On() => new() { ShowBgLobbyPanel = true };

    private static void Show(dynamic model, LiveSnapshot snapshot, AppSettings settings) => model.Update(snapshot, SeasonCards(), settings, null);

    private static string N(int value) => value.ToString("N0", CultureInfo.CurrentCulture);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_players_main_tribe_counts_amalgams_and_follows_the_language(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var murlocs = new BgOpponent(2, "HERO_A", "Alice", 20, 0, 4, 1, false, 0,
            [M("BG_MURLOC"), M("BG_MURLOC"), M("BG_MURLOC"), M("BG_AMALGAM"), M("BG_BEAST"), M("BG_BEAST")], 6, "Win", 3, false);
        var tie = new BgOpponent(3, "HERO_B", "Bob", 15, 0, 3, 3, false, 0, [M("BG_BEAST"), M("BG_DRAGON"), M("BG_NEUTRAL")], 5, "Loss", 2, false);
        var unseen = new BgOpponent(4, "HERO_C", "Cid", 30, 0, 2, 4, false, 0, [], 0, null, 0, false);
        var dead = new BgOpponent(5, "HERO_D", "Dee", 0, 0, 5, 8, true, 0, [M("BG_DRAGON"), M("BG_DRAGON")], 4, "Win", 9, false);
        var view = Lobby(["DRAGON", "BEAST", "MURLOC"], confirmed: true, [murlocs, tie, unseen, dead], [M("BG_BEAST")]);
        model.Update(Live(view), Cards, On(), null);

        Assert.True((bool)model.ShowBgLobby);
        Assert.Equal(["DRAGON", "BEAST", "MURLOC"], ((IEnumerable<dynamic>)model.LobbyTribes).Select(t => (string)t.Key));

        var rows = ((IEnumerable<dynamic>)model.LobbyRows).ToList();
        Assert.Equal(["HERO_A", "HERO_ME", "HERO_B", "HERO_C", "HERO_D"], rows.Select(r => (string)r.HeroCardId));
        Assert.Equal([4, 3, 3, 2, 5], rows.Select(r => (int)r.Tier));
        // The amalgam adds one to each tribe on the board: three murlocs and the amalgam.
        Assert.Equal(("MURLOC", 4), ((string)rows[0].Tribe.Key, (int)rows[0].TribeCount));
        Assert.Equal("Murlocs", (string)rows[0].Tribe.Plural);
        // The player's own row, from their own board.
        Assert.True((bool)rows[1].You);
        Assert.Equal(("BEAST", 1), ((string)rows[1].Tribe.Key, (int)rows[1].TribeCount));
        // A tie goes to the tribe listed first in the lobby (Dragon before Beast here), not to the alphabet.
        Assert.Equal(("DRAGON", 1), ((string)rows[2].Tribe.Key, (int)rows[2].TribeCount));
        // Never fought: nothing about the board.
        Assert.Null((object?)rows[3].Tribe);
        Assert.Equal(0, (int)rows[3].TribeCount);
        Assert.True((bool)rows[4].Dead);
        Assert.Equal(("DRAGON", 2), ((string)rows[4].Tribe.Key, (int)rows[4].TribeCount));

        // The leaderboard popup counts the same way, from one minion of a tribe on, as the leaderboard badge does.
        model.HoverLeaderboard(1);
        Assert.Equal("Murlocs: 4 of 6", (string)model.Lobby.Tribe);
        model.HoverLeaderboard(3);
        Assert.Equal("Dragons: 1 of 3", (string)model.Lobby.Tribe);

        // A language switch renames the tribes on the next snapshot.
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            model.Update(Live(view), Cards, On(), null);
            Assert.Equal(["Драконы", "Звери", "Мурлоки"], ((IEnumerable<dynamic>)model.LobbyTribes).Select(t => (string)t.Name));
            Assert.Equal("Мурлок", (string)((IEnumerable<dynamic>)model.LobbyRows).First().Tribe.Name);
            Assert.Equal("Мурлоки", (string)((IEnumerable<dynamic>)model.LobbyRows).First().Tribe.Plural);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Amalgams_add_only_to_tribes_on_the_board_and_a_two_tribe_minion_counts_for_both(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        static BgOpponent Opponent(int place, params string[] board) =>
            new(place + 10, "HERO_" + place, "P" + place, 20, 0, 3, place, false, 0, board.Select(M).ToList(), 5, "Win", 1, false);
        var view = Lobby(["DRAGON", "BEAST", "MURLOC"], confirmed: true,
        [
            Opponent(1, "BG_AMALGAM", "BG_NEUTRAL", "BG_NEUTRAL", "BG_NEUTRAL"),
            Opponent(3, "BG_AMALGAM", "BG_AMALGAM", "BG_NEUTRAL"),
            Opponent(4, "BG_DUAL", "BG_BEAST", "BG_AMALGAM"),
            Opponent(5, "BG_DUAL", "BG_MURLOC"),
        ], []);
        model.Update(Live(view), Cards, On(), null);

        var rows = ((IEnumerable<dynamic>)model.LobbyRows).Where(r => !(bool)r.You).ToList();
        // Amalgams and neutrals only: no main tribe (not the lobby's first tribe, which is not on the board).
        Assert.Null((object?)rows[0].Tribe);
        Assert.Null((object?)rows[1].Tribe);
        // A murloc-beast counts for both: Beast 2 + the amalgam = 3 against Murloc 1 + 1.
        Assert.Equal(("BEAST", 3), ((string)rows[2].Tribe.Key, (int)rows[2].TribeCount));
        Assert.Equal(("MURLOC", 2), ((string)rows[3].Tribe.Key, (int)rows[3].TribeCount));

        // The popup has nothing to say about two amalgams either.
        model.HoverLeaderboard(3);
        Assert.Equal(string.Empty, (string)model.Lobby.Tribe);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shows_past_the_hero_pick_by_default_and_marks_tribes_seen_only_in_the_tavern(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var shop = Lobby(["BEAST", "MURLOC"], confirmed: false, [], []);

        // On by default (task 2026-12-04: it replaces the hub's lobby tab).
        var settings = new AppSettings();
        model.Update(Live(shop), Cards, settings, null);
        Assert.True((bool)model.ShowBgLobby);
        Assert.True((bool)model.LobbyTribesGuessed);
        Assert.Equal(["BEAST", "MURLOC"], ((IEnumerable<dynamic>)model.LobbyTribes).Select(t => (string)t.Key));
        Assert.All((IEnumerable<dynamic>)model.LobbyTribes, t => Assert.True((bool)t.Guessed));
        // Seen in the tavern only: nothing ruled out yet.
        Assert.Empty((IEnumerable<dynamic>)model.LobbyMissingTribes);

        model.Update(Live(shop with { IsHeroSelection = true }), Cards, settings, null);
        Assert.False((bool)model.ShowBgLobby);
        model.Update(LiveSnapshot.Empty with { InGame = true, HearthstoneRunning = true }, Cards, settings, null);
        Assert.False((bool)model.ShowBgLobby);

        // Nothing read yet: no tribes and no note (the panel says it is reading the lobby).
        model.Update(Live(Lobby([], confirmed: false, [], [])), Cards, settings, null);
        Assert.True((bool)model.ShowBgLobby);
        Assert.Empty((IEnumerable<dynamic>)model.LobbyTribes);
        Assert.False((bool)model.LobbyTribesGuessed);
        Assert.Equal("Reading the lobby…", (string)model.LobbyWaitText);

        settings.ShowBgLobbyPanel = false;
        model.Update(Live(shop), Cards, settings, null);
        Assert.False((bool)model.ShowBgLobby);
    }

    /// <summary>
    /// The lobby list's rows ("lobby", AC6): the player's own last fight with each opponent in words with a sign, in the
    /// colour of the player's result; health of ten or less marked; the "You" and "Next" plates on the right rows.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lobby_rows_say_the_last_fight_in_words_and_mark_low_health_you_and_next(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var won = new BgOpponent(2, "HERO_A", "Alice", 30, 0, 4, 1, false, 0, [M("BG_MURLOC")], 6, "Win", 6, IsNextOpponent: true);
        var lost = new BgOpponent(3, "HERO_B", "Bob", 10, 0, 3, 3, false, 0, [M("BG_BEAST")], 5, "Loss", 10, false);
        var tie = new BgOpponent(4, "HERO_C", "Cid", 8, 3, 2, 4, false, 0, [M("BG_DRAGON")], 4, "Tie", 0, false);
        var unseen = new BgOpponent(5, "HERO_D", "Dee", 11, 0, 2, 5, false, 0, [], 0, null, 0, false);
        var dead = new BgOpponent(6, "HERO_E", "Eve", 0, 0, 5, 8, true, 0, [], 0, null, 0, false);
        var view = Lobby(["MURLOC", "BEAST", "DRAGON"], confirmed: true, [won, lost, tie, unseen, dead], []);

        foreach (var (language, texts) in new[]
                 {
                     (Loc.English, new[] { "Won, +6", "Lost, −10", "Tie" }),
                     (Loc.Russian, new[] { "Победа, +6", "Поражение, −10", "Ничья" }),
                 })
        {
            Loc.Instance.SetLanguage(language);
            try
            {
                model.Update(Live(view), Cards, On(), null);
                var rows = ((IEnumerable<dynamic>)model.LobbyRows).ToDictionary(r => (string)r.HeroCardId);
                Assert.Equal(texts, new[] { "HERO_A", "HERO_B", "HERO_C" }.Select(h => (string)rows[h].Last));
                Assert.Equal(["Win", "Loss", "Tie"], new[] { "HERO_A", "HERO_B", "HERO_C" }.Select(h => (string)rows[h].LastKey));
                // Never fought, and the player's own row: no fight to tell.
                Assert.Equal((string.Empty, string.Empty), ((string)rows["HERO_D"].Last, (string)rows["HERO_ME"].Last));

                // Health with armor; ten or less is low, but not for a player who is out.
                Assert.Equal([30, 10, 11, 11, 0], new[] { "HERO_A", "HERO_B", "HERO_C", "HERO_D", "HERO_E" }.Select(h => (int)rows[h].Health));
                Assert.Equal([false, true, false, false, false], new[] { "HERO_A", "HERO_B", "HERO_C", "HERO_D", "HERO_E" }.Select(h => (bool)rows[h].LowHealth));
                Assert.True((bool)rows["HERO_E"].Dead);

                // One "You" (the player) and one "Next" (the next opponent).
                Assert.Equal(["HERO_ME"], rows.Values.Where(r => (bool)r.You).Select(r => (string)r.HeroCardId));
                Assert.Equal(["HERO_A"], rows.Values.Where(r => (bool)r.Next).Select(r => (string)r.HeroCardId));
            }
            finally
            {
                Loc.Instance.SetLanguage(Loc.English);
            }
        }
    }

    /// <summary>The WPF lobby list with data: the plates stand on the player's and the next opponent's rows, low health in the danger colour, "Out" for the dead.</summary>
    [Fact]
    public void Wpf_lobby_rows_show_the_plates_low_health_and_out() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var next = new BgOpponent(2, "HERO_A", "Alice", 30, 0, 4, 1, false, 0, [], 0, null, 0, IsNextOpponent: true);
        var low = new BgOpponent(3, "HERO_B", "Bob", 9, 0, 3, 3, false, 0, [M("BG_BEAST")], 5, "Loss", 10, false);
        var dead = new BgOpponent(4, "HERO_C", "Cid", 0, 0, 2, 8, true, 0, [], 0, null, 0, false);
        model.Update(Live(Lobby(["MURLOC"], confirmed: true, [next, low, dead], [])), Cards, new AppSettings(), null);

        var panel = new Hearthpulse.App.Overlay.LobbyPanel { DataContext = model };
        panel.Measure(new Size(600, 800));
        panel.Arrange(new Rect(0, 0, 600, 800));
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        panel.UpdateLayout();

        // Texts on screen; an empty fight cell is not text.
        string[] Shown(DependencyObject root) => Descendants<TextBlock>(root).Where(t => Visible(t, root) && t.Text.Length > 0).Select(t => t.Text).ToArray();
        var rows = Descendants<Grid>(panel).Where(g => g.Name == "RowRoot").ToList();
        Assert.Equal(4, rows.Count);
        Assert.Equal(["1", "Alice", "Next", "4", "30"], Shown(rows[0]));
        // The player (second place): "You", no fight of their own.
        Assert.Equal(["2", "Me", "You", "3", "20"], Shown(rows[1]));
        Assert.Equal(["3", "Bob", "3", "9", "Lost, −10"], Shown(rows[2]));
        Assert.Same(Application.Current.FindResource("Negative"), Descendants<TextBlock>(rows[2]).Single(t => t.Name == "Health").Foreground);
        Assert.Same(Application.Current.FindResource("Text"), Descendants<TextBlock>(rows[0]).Single(t => t.Name == "Health").Foreground);
        // Out: "Out" in place of the health, the name muted rather than faded.
        Assert.Equal(["8", "Cid", "2", "Out"], Shown(rows[3]));
        Assert.Same(Application.Current.FindResource("Muted"), Descendants<TextBlock>(rows[3]).Single(t => t.Name == "Name").Foreground);
        Assert.Equal(1.0, rows[3].Opacity, 3);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ratings_show_only_with_the_opponents_mmr_setting_on_and_word_every_status(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        // Off: the session gives no names or ratings, and the block hides even if a stale view carried some. In its place
        // the panel says the setting is off (owner, 2026-12-05: "the other players' ratings are not shown"), and its button
        // turns the setting on; the default stays off.
        Show(model, Scenes.Lobby(SeasonCards(), mmr: true), settings);
        Assert.False((bool)model.ShowLobbyRatings);
        Assert.Empty((IEnumerable<dynamic>)model.LobbyRatings);
        Assert.True((bool)model.ShowLobbyRatingsOff);
        Assert.False(new AppSettings().ShowBgOpponentMmr);
        model.TurnOnLobbyRatings.Execute(null);
        Assert.True(settings.ShowBgOpponentMmr);

        Show(model, Scenes.Lobby(SeasonCards(), mmr: true), settings);
        Assert.True((bool)model.ShowLobbyRatings);
        Assert.False((bool)model.ShowLobbyRatingsOff);
        var rows = ((IEnumerable<dynamic>)model.LobbyRatings).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], rows.Select(r => (int)r.Place));
        Assert.Equal(["Kelthorn", "Аметистовый_Странник", "You", "Bramble", "Zarya", "Mossweaver", "Ignis"], rows.Take(7).Select(r => (string)r.Name));
        // Two marks only: "<8,000" off the public table, "…" for a rating not known (a shared name, the table loading);
        // nothing at all without a name or a table.
        Assert.Equal([N(12480), N(9031), N(6779), "<" + N(8000), "…", "…", "", ""], rows.Select(r => (string)r.Value));
        Assert.True((bool)rows[2].You);
        Assert.Equal([false, true, false, true, false, true, false, true], rows.Select(r => (bool)r.Shaded));
        // No name read: the hero's name, drawn muted; the dead players dimmed.
        Assert.False((bool)rows[7].Named);
        Assert.True((bool)rows[7].Dead);
        Assert.Equal("Several players have this name: no rating is picked", (string)rows[4].Tip);
        Assert.Equal("The leaderboard is still loading", (string)rows[5].Tip);
        Assert.Equal(string.Empty, (string)rows[0].Tip);

        settings.ShowBgOpponentMmr = false;
        Show(model, Scenes.Lobby(SeasonCards(), mmr: false), settings);
        Assert.False((bool)model.ShowLobbyRatings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Latest_games_are_the_newest_five_of_the_mode_in_play_with_place_and_mmr_change(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        Show(model, Scenes.Lobby(SeasonCards(), mmr: false), settings);
        Assert.Empty((IEnumerable<dynamic>)model.LobbyGames);

        model.SetRecentBattlegrounds(Scenes.Games());
        var games = ((IEnumerable<dynamic>)model.LobbyGames).ToList();
        Assert.Equal(["6th", "1st", "4th", "8th", "2nd"], games.Select(g => (string)g.Place));
        Assert.Equal(["−28", "+77", "+12", "−64", "+52"], games.Select(g => (string)g.Delta));
        Assert.Equal([false, true, true, false, true], games.Select(g => (bool)g.Top));
        Assert.Equal([false, true, false, true, false], games.Select(g => (bool)g.Shaded));
        Assert.Equal("TB_BaconShop_HERO_72", (string)games[0].HeroCardId);
        Assert.True((bool)model.LobbyGamesHaveMmr);
        Assert.All(games, g => Assert.True((bool)g.ShowsMmr));

        // A Duos game lists the Duos games only, with a top-2 cut and no rating change of its own.
        var duos = Scenes.Lobby(SeasonCards(), mmr: false);
        Show(model, duos with { Battlegrounds = duos.Battlegrounds! with { IsDuos = true } }, settings);
        var duo = Assert.Single((IEnumerable<dynamic>)model.LobbyGames);
        Assert.Equal(("1st", true, "—"), ((string)duo.Place, (bool)duo.Top, (string)duo.Delta));
        // No listed game knows its rating change: the MMR column is left out rather than a column of dashes.
        Assert.False((bool)model.LobbyGamesHaveMmr);
        Assert.False((bool)duo.ShowsMmr);
        Assert.False((bool)model.LobbyHasStart);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_panel_names_the_lobbys_tribes_the_missing_ones_and_the_sessions_mmr(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        Show(model, Scenes.Lobby(SeasonCards(), mmr: false), settings);
        Assert.Equal(["QUILBOAR", "MURLOC", "UNDEAD", "DEMON", "ELEMENTAL"], ((IEnumerable<dynamic>)model.LobbyTribes).Select(t => (string)t.Key));
        Assert.Equal("Murlocs", (string)((IEnumerable<dynamic>)model.LobbyTribes).ElementAt(1).Name);
        // The season's tribes (five minions or more in the pool) the lobby lacks; Naga has two, so it is no season tribe.
        Assert.Equal(["ABERRATION", "BEAST", "DRAGON", "MECHANICAL", "PIRATE"], ((IEnumerable<dynamic>)model.LobbyMissingTribes).Select(t => (string)t.Key));
        Assert.All((IEnumerable<dynamic>)model.LobbyMissingTribes, t => Assert.True((bool)t.Missing));
        Assert.False((bool)model.LobbyTribesGuessed);
        Assert.Equal((N(6751), N(6779), "+28", true), ((string)model.LobbyMmrStart, (string)model.LobbyMmrNow, (string)model.LobbyMmrDelta, (bool)model.LobbyHasStart));
    }

    /// <summary>
    /// Until the player folds or opens it, the panel starts folded where its open card at the default spot would lie on
    /// the leaderboard (the game draws it at the left edge of its centred 4:3 area) or reach the counters under it: open on
    /// 16:9 and 21:9 at the usual overlay scales, folded on 4:3, on 16:10 and at a large scale; it follows a resize. The
    /// player's choice then holds.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_panel_folds_by_default_where_the_screen_has_no_room_left_of_the_leaderboard(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        var lobby = Scenes.Lobby(SeasonCards(), mmr: false);
        foreach (var (width, scale, folds) in new[]
                 {
                     (1920.0, 0.7, false), (1920.0, 1.0, false), (1920.0, 1.6, true), (2520.0, 1.0, false), (2520.0, 1.6, true),
                     (1728.0, 0.7, true), (1728.0, 1.0, true), (1440.0, 0.7, true), (1440.0, 1.0, true),
                 })
        {
            // The surface in overlay units: 1080 / scale high, its width following the screen.
            var (surfaceWidth, surfaceHeight) = (width / scale, 1080 / scale);
            model.ArrangeLeaderboard(surfaceWidth, surfaceHeight, settings);
            Show(model, lobby, settings);
            Assert.Equal(folds, (bool)model.LobbyCollapsed);
            Assert.Equal(folds, AvaOverlay.LobbyFoldsByDefault(surfaceWidth, surfaceHeight));
            // Open, the card ends left of the leaderboard and above the counters' row.
            var right = (AvaOverlay.LobbySpotLeft * surfaceHeight / 1080) + AvaOverlay.LobbyWidth;
            var bottom = (AvaOverlay.LobbySpotTop * surfaceHeight / 1080) + AvaOverlay.LobbyOpenHeight;
            Assert.Equal(folds, right > Hearthpulse.UI.Overlay.LeaderboardGeometry.Left(surfaceWidth, surfaceHeight) || bottom > surfaceHeight - AvaOverlay.LobbyBottomRoom);
        }

        Assert.Null(settings.BgLobbyCollapsed);
        model.ToggleLobby.Execute(null);
        Assert.Equal(false, settings.BgLobbyCollapsed);
        model.ArrangeLeaderboard(1440.0, 1080.0, settings);
        Show(model, lobby, settings);
        Assert.False((bool)model.LobbyCollapsed);
        Assert.Equal("Fold the lobby", (string)model.LobbyToggleTip);

        model.ToggleLobby.Execute(null);
        Assert.Equal(true, settings.BgLobbyCollapsed);
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        Assert.True((bool)model.LobbyCollapsed);
        Assert.Equal("Open the lobby", (string)model.LobbyToggleTip);
    }

    /// <summary>
    /// The WPF panel with data: its title (the fold button, named by what it does), the four title bands with the ratings
    /// only under the MMR setting, the tribes as medallions named in their tooltips; folded, only the title.
    /// </summary>
    [Fact]
    public void Wpf_panel_shows_its_bands_and_folds_to_its_title() => WpfThread.RunThemed(() =>
    {
        var model = new WpfOverlay();
        var settings = new AppSettings { ShowBgOpponentMmr = true, BgLobbyCollapsed = false };
        model.SetRecentBattlegrounds(Scenes.Games());
        Show(model, Scenes.Lobby(SeasonCards(), mmr: true), settings);

        var panel = new Hearthpulse.App.Overlay.BgLobbyPanel { DataContext = model };
        Settle(panel);
        string[] Shown(DependencyObject root) => Descendants<TextBlock>(root).Where(t => Visible(t, root) && t.Text.Length > 0).Select(t => t.Text).ToArray();
        var bands = Descendants<ContentControl>(panel).Where(c => Visible(c, panel) && c.Content is string).Select(c => (string)c.Content).ToList();
        Assert.Equal(["Leaderboard ratings", "Minion types", "MMR", "Latest games"], bands);
        Assert.Equal("Lobby", Shown(panel)[1]);
        Assert.Equal("Fold the lobby", System.Windows.Automation.AutomationProperties.GetName(Descendants<Button>(panel).Single(b => b.Name == "LobbyToggle")));
        Assert.Equal(10, Descendants<Hearthpulse.App.Overlay.TribeMedallion>(panel).Count(m => Visible(m, panel)));

        settings.ShowBgOpponentMmr = false;
        Show(model, Scenes.Lobby(SeasonCards(), mmr: false), settings);
        Settle(panel);
        Assert.DoesNotContain("Kelthorn", Shown(panel));
        Assert.Contains(Loc.T("Overlay.BgHub.RatingsOff"), Shown(panel));
        Assert.True(Visible(Descendants<Button>(panel).Single(b => b.Name == "TurnOnRatings"), panel));

        model.ToggleLobby.Execute(null);
        Settle(panel);
        Assert.Equal(["\U000F0140", "Lobby"], Shown(panel));
    });

    /// <summary>Lets the bindings attach (DataBind priority) and lays the panel out again.</summary>
    private static void Settle(FrameworkElement panel)
    {
        panel.Measure(new Size(400, 1200));
        panel.Arrange(new Rect(0, 0, 400, 1200));
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        panel.UpdateLayout();
    }

    /// <summary>Visible in the panel: neither the element nor any parent up to <paramref name="root"/> is collapsed.</summary>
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
}
