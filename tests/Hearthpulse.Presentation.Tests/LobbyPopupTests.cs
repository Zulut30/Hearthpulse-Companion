using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The opponent under the mouse on the leaderboard ("lobby-popup", top centre) and the panels next to it in the same
/// task: what the popup says in words, that the odds give it their spot, and the "session" panel's MMR line, in both
/// compiled overlays.
/// </summary>
public sealed class LobbyPopupTests
{
    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_ELEM","dbfId":21,"name":"Elemental","type":"MINION","races":["ELEMENTAL"]},
          {"id":"BG_BEAST","dbfId":22,"name":"Beast","type":"MINION","races":["BEAST"]},
          {"id":"BG_NEUTRAL","dbfId":25,"name":"Neutral","type":"MINION"},
          {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
        ]
        """)));

    private static BgMinion M(string cardId, int tier = 2, bool golden = false) => new(cardId, cardId, 3, 5, golden, tier, ["TAUNT"]);

    /// <summary>Fourth, 32 health, the board seen two turns ago: six minions, two of them elementals; the player won by 6.</summary>
    private static readonly BgOpponent Bob = new(5, "HERO_BOB", "Bob", 32, 0, 4, 4, false, 1,
        [M("BG_ELEM", 3), M("BG_ELEM"), M("BG_BEAST"), M("BG_NEUTRAL", golden: true), M("BG_NEUTRAL"), M("BG_NEUTRAL", 0)], 7, "Win", 6, IsNextOpponent: true);

    private static readonly BgOpponent Unseen = new(6, "HERO_CID", "Cid", 40, 5, 2, 6, false, 0, [], 0, null, 0, false);

    private static BattlegroundsView View(IReadOnlyList<BgOpponent> opponents, bool combat = false, bool duos = false) =>
        new(9, 4, 6, "HERO_ME", 20, 0, 2, duos, combat, false, [], ["ELEMENTAL", "BEAST"], true, opponents,
            [new CombatRecord(7, 5, "HERO_BOB", "Win", 0, 6)], [], [], null, 0, [], [])
        {
            CombatOdds = combat ? new CombatOdds(0.5, 0.2, 0.3, 0) { Runs = 1000 } : null,
        };

    private static LiveSnapshot Live(BattlegroundsView view) => LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_popup_names_place_health_the_players_own_last_fight_and_the_board_in_words(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
            model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);
            Assert.False((bool)model.ShowLobbyPopup);

            model.HoverLeaderboard(4);
            Assert.True((bool)model.ShowLobbyPopup);
            var popup = model.Lobby;
            Assert.Equal(("HERO_BOB", "Bob"), ((string)popup.HeroCardId, (string)popup.HeroName));
            Assert.Equal("4-е место · 32 ОЗ", (string)popup.Summary);
            Assert.True((bool)popup.NextOpponent);
            Assert.False((bool)popup.Dead);
            // The player's own fight, from the player's side (design.md §1): "Your last fight: won, dealt 6".
            Assert.True((bool)popup.HasFight);
            Assert.Equal(("победа, нанесли 6", "Win"), ((string)popup.LastResult, (string)popup.ResultKey));
            Assert.Equal("Стол виден 2 хода назад", (string)popup.LastSeen);
            Assert.Equal("Элементали: 2 из 6", (string)popup.Tribe);
            Assert.Equal(string.Empty, (string)popup.BoardNote);
            // One fight with him so far: no dots yet.
            Assert.Empty((IEnumerable<dynamic>)popup.History);

            // Six tokens with attack, health, gold, the card's tier and the keyword each had; no card text.
            var board = ((IEnumerable<dynamic>)popup.Board).ToList();
            Assert.Equal(6, board.Count);
            Assert.Equal([3, 2, 2, 2, 2, 0], board.Select(m => (int)m.Tier));
            Assert.Equal([true, true, true, true, true, false], board.Select(m => (bool)m.HasTier));
            Assert.Equal([false, false, false, true, false, false], board.Select(m => (bool)m.Golden));
            Assert.All(board, m => Assert.Equal((3, 5), ((int)m.Attack, (int)m.Health)));
            Assert.All(board, m => Assert.Equal(["TAUNT"], (IEnumerable<string>)m.Keywords));
            Assert.All(board, m => Assert.True((bool)m.Taunt));

            // The header as numbers (design section 8): place 4 on the portrait, 32 health, no armor, the elemental icon.
            Assert.Equal((4, 32, 0), ((int)popup.Place, (int)popup.Health, (int)popup.Armor));
            Assert.Equal((true, false, false, false), ((bool)popup.HasPlace, (bool)popup.FirstPlace, (bool)popup.HasArmor, (bool)popup.LowHealth));
            Assert.Equal(("ELEMENTAL", false), ((string)popup.TribeKey, (bool)popup.Stale));

            // Armor in words, and the language follows the interface.
            model.HoverLeaderboard(6);
            Assert.Equal("6-е место · 40 ОЗ + 5 брони", (string)model.Lobby.Summary);
            Loc.Instance.SetLanguage(Loc.English);
            model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);
            model.HoverLeaderboard(4);
            Assert.Equal(("Place 4 · 32 HP", "won, dealt 6", "Board seen 2 turns ago", "Elementals: 2 of 6"),
                ((string)model.Lobby.Summary, (string)model.Lobby.LastResult, (string)model.Lobby.LastSeen, (string)model.Lobby.Tribe));

            // The language switches while the mouse rests on the same tile: the words follow on the next hover.
            Loc.Instance.SetLanguage(Loc.Russian);
            model.HoverLeaderboard(4);
            Assert.Equal(("4-е место · 32 ОЗ", "победа, нанесли 6"), ((string)model.Lobby.Summary, (string)model.Lobby.LastResult));
            Loc.Instance.SetLanguage(Loc.English);
            model.HoverLeaderboard(4);
            Assert.Equal("Place 4 · 32 HP", (string)model.Lobby.Summary);

            // The mouse leaves: no popup.
            model.HoverLeaderboard(0);
            Assert.Null((object?)model.Lobby);
            Assert.False((bool)model.ShowLobbyPopup);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_opponent_not_fought_yet_has_no_fight_line_and_says_the_board_was_not_seen(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);

        model.HoverLeaderboard(6);
        var popup = model.Lobby;
        Assert.False((bool)popup.HasFight);
        Assert.Equal(string.Empty, (string)popup.LastResult);
        Assert.Equal(string.Empty, (string)popup.LastSeen);
        Assert.Equal(string.Empty, (string)popup.Tribe);
        Assert.Equal("Board not seen yet", (string)popup.BoardNote);
        Assert.Empty((IEnumerable<dynamic>)popup.Board);
        Assert.False((bool)popup.NextOpponent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_opponent_who_is_out_keeps_the_last_board_and_loses_the_next_plate(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var dead = Bob with { Dead = true, Health = 0, Place = 7 };
        // A board seen empty, this very turn.
        var empty = Unseen with { LastBoard = [], LastBoardTurn = 9, LastResult = "Tie", PlayerId = 7, HeroCardId = "HERO_DEE", Place = 3 };
        model.Update(Live(View([dead, empty])), Cards, new AppSettings(), null);

        model.HoverLeaderboard(7);
        Assert.True((bool)model.Lobby.Dead);
        Assert.False((bool)model.Lobby.NextOpponent);
        Assert.Equal(6, ((IEnumerable<dynamic>)model.Lobby.Board).Count());

        model.HoverLeaderboard(3);
        Assert.Equal(("tie", "Tie"), ((string)model.Lobby.LastResult, (string)model.Lobby.ResultKey));
        Assert.Equal("Board seen this turn", (string)model.Lobby.LastSeen);
        Assert.Equal("No minions on the board", (string)model.Lobby.BoardNote);
    }

    /// <summary>
    /// AC8: each minion carries exactly the keywords it had when the board was seen, Mega-Windfury too (made up here: the
    /// tracker reads it once the C2 package is in), and draws one effect per keyword: Mega-Windfury's two gusts a side replace
    /// Windfury's one, Poisonous's vial replaces Venomous's, a minion without keywords draws none.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_minion_keeps_exactly_its_keywords_mega_windfury_too(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var seen = Bob with { LastBoard = KeywordBoard() };
        model.Update(Live(View([seen])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        var board = ((IEnumerable<dynamic>)model.Lobby.Board).ToList();

        Assert.Equal(KeywordBoard().Select(m => m.Keywords.Where(k => k != "SPELLBURST")), board.Select(m => (IEnumerable<string>)m.Keywords));
        string[] flags = ["Taunt", "DivineShield", "Windfury", "MegaWindfury", "Reborn", "Poisonous", "Venomous", "Stealth"];
        string[] Drawn(dynamic m) => flags.Where(f => (bool)((object)m).GetType().GetProperty(f)!.GetValue((object)m)!).ToArray();
        Assert.Equal(
            [
                [], ["Taunt"], ["DivineShield"], ["Windfury"], ["MegaWindfury"], ["MegaWindfury"], ["Reborn"], ["Poisonous"], ["Venomous"], ["Poisonous"],
                ["Stealth"], ["Taunt", "DivineShield", "Reborn"],
            ],
            board.Select(Drawn));

        // What the token draws for the minion's face: Taunt's shield, the gold frame for a golden minion, one effect per
        // keyword, Mega-Windfury over Windfury, Poisonous over Venomous, an unknown keyword none.
        string[] Effects(object m) =>
        [
            .. (wpf
                ? Hearthpulse.App.Overlay.TokenGeometry.PartsOf(((Hearthpulse.App.Overlay.LobbyMinion)m).Face).Select(p => p.ToString())
                : Hearthpulse.UI.Overlay.TokenGeometry.PartsOf(((Hearthpulse.UI.Overlay.LobbyMinion)m).Face).Select(p => p.ToString()))
            .Except(Always),
        ];
        Assert.Equal(
            [
                [], ["TauntShield"], ["ShieldBubble"], ["WindGusts"], ["MegaGusts"], ["MegaGusts"], ["RebornRing"], ["PoisonVial"], ["VenomVial"], ["PoisonVial"],
                ["StealthMist"], ["TauntShield", "GoldenFrame", "RebornRing", "ShieldBubble"],
            ],
            board.Select(m => Effects((object)m)));

        // In words for UI Automation: name, attack/health, the golden word and every keyword.
        Assert.Equal("Golden G, 3/5, Taunt, Divine Shield, Reborn", (string)board[^1].Spoken);
        Assert.Equal("MW, 3/5, Windfury, Mega-Windfury", (string)board[5].Spoken);
    }

    /// <summary>
    /// AC7: a token's face comes from the open card data: a stat above the card's base is green (plain for a card the data
    /// lacks), the card's printed Deathrattle marks it and is said last, and the popup's board is never damaged.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_token_face_takes_base_stats_and_deathrattle_from_the_card_data(bool wpf)
    {
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [
              {"id":"BG_DR","dbfId":31,"name":"Rattler","attack":2,"health":3,"type":"MINION","mechanics":["DEATHRATTLE"]},
              {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
            ]
            """)));
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var seen = Bob with { LastBoard = [new BgMinion("BG_DR", "Rattler", 5, 3, false, 2, ["TAUNT"]), new BgMinion("BG_NEW", "New", 9, 9, false, 0, [])] };
        model.Update(Live(View([seen])), cards, new AppSettings(), null);
        model.HoverLeaderboard(4);

        var board = model.Lobby.Board;
        Hearthpulse.Core.Battlegrounds.MinionFace face = board[0].Face;
        Assert.Equal(("BG_DR", 5, 3, 2, 3), (face.CardId, face.Attack, face.Health, face.BaseAttack, face.BaseHealth));
        Assert.Equal((Hearthpulse.Core.Battlegrounds.StatTone.Buffed, Hearthpulse.Core.Battlegrounds.StatTone.Plain, false), (face.AttackTone, face.HealthTone, face.Damaged));
        Assert.Equal(Hearthpulse.Core.Battlegrounds.FaceMarks.Taunt | Hearthpulse.Core.Battlegrounds.FaceMarks.Deathrattle, face.Marks);
        Assert.Equal(2, face.Tier);
        Assert.Equal("Rattler, 5/3, Taunt, Deathrattle", (string)board[0].Spoken);

        Hearthpulse.Core.Battlegrounds.MinionFace unknown = board[1].Face;
        Assert.Equal((-1, Hearthpulse.Core.Battlegrounds.StatTone.Plain, Hearthpulse.Core.Battlegrounds.StatTone.Plain, Hearthpulse.Core.Battlegrounds.FaceMarks.None),
            (unknown.BaseAttack, unknown.AttackTone, unknown.HealthTone, unknown.Marks));
        Assert.Equal("New, 9/9", (string)board[1].Spoken);
    }

    /// <summary>
    /// Q3: card data that comes in after the popup was built on the same turn rebuilds it: the tokens' base stats and
    /// printed Deathrattle come from the data, so the popup's cache knows which data it was built from.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_popup_built_before_the_card_data_takes_it_when_it_arrives(bool wpf)
    {
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [{"id":"BG_DR","dbfId":31,"name":"Rattler","attack":2,"health":3,"type":"MINION","mechanics":["DEATHRATTLE"]}]
            """)));
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var snapshot = Live(View([Bob with { LastBoard = [new BgMinion("BG_DR", "Rattler", 5, 3, false, 2, [])] }]));
        model.Update(snapshot, CardDb.Empty, new AppSettings(), null);
        model.HoverLeaderboard(4);
        MinionFace before = model.Lobby.Board[0].Face;
        Assert.Equal((-1, FaceMarks.None), (before.BaseAttack, before.Marks));

        model.Update(snapshot, cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        MinionFace after = model.Lobby.Board[0].Face;
        Assert.Equal((2, FaceMarks.Deathrattle, StatTone.Buffed), (after.BaseAttack, after.Marks, after.AttackTone));
    }

    /// <summary>Twelve made-up minions, the first two elementals: none, each keyword alone, Windfury with Mega-Windfury, both poisons, three at once (golden), one unknown keyword.</summary>
    private static List<BgMinion> KeywordBoard() =>
    [
        new("BG_ELEM", "Plain", 3, 5, false, 1, []),
        new("BG_ELEM", "T", 3, 5, false, 1, ["TAUNT"]),
        new("BG_NEUTRAL", "DS", 3, 5, false, 1, ["DIVINE_SHIELD"]),
        new("BG_NEUTRAL", "W", 3, 5, false, 1, ["WINDFURY"]),
        new("BG_NEUTRAL", "M", 3, 5, false, 1, ["MEGA_WINDFURY"]),
        new("BG_NEUTRAL", "MW", 3, 5, false, 1, ["WINDFURY", "MEGA_WINDFURY"]),
        new("BG_NEUTRAL", "R", 3, 5, false, 1, ["REBORN", "SPELLBURST"]),
        new("BG_NEUTRAL", "P", 3, 5, false, 1, ["POISONOUS"]),
        new("BG_NEUTRAL", "V", 3, 5, false, 1, ["VENOMOUS"]),
        new("BG_NEUTRAL", "PV", 3, 5, false, 1, ["POISONOUS", "VENOMOUS"]),
        new("BG_NEUTRAL", "S", 3, 5, false, 1, ["STEALTH"]),
        new("BG_NEUTRAL", "G", 3, 5, true, 1, ["TAUNT", "DIVINE_SHIELD", "REBORN"]),
    ];

    /// <summary>The board grows old three turns after it was seen: its tokens fade; armor and low health show as numbers.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_old_board_fades_and_the_header_counts_armor_and_low_health(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        // Seen on turn 7: turn 9 is two turns later, turn 10 three.
        model.Update(Live(View([Bob with { Health = 8, Armor = 3, Place = 1 }]) with { Turn = 9 }), Cards, new AppSettings(), null);
        model.HoverLeaderboard(1);
        Assert.Equal((false, true, true, true, 8, 3), ((bool)model.Lobby.Stale, (bool)model.Lobby.LowHealth, (bool)model.Lobby.HasArmor, (bool)model.Lobby.FirstPlace,
            (int)model.Lobby.Health, (int)model.Lobby.Armor));
        Assert.Equal("Place 1 · 8 HP + 3 armor", (string)model.Lobby.Summary);

        model.Update(Live(View([Bob with { Health = 8, Armor = 3, Place = 1 }]) with { Turn = 10 }), Cards, new AppSettings(), null);
        model.HoverLeaderboard(1);
        Assert.True((bool)model.Lobby.Stale);

        // Out: no danger colour for the health of a player who is gone.
        model.Update(Live(View([Bob with { Health = 0, Dead = true, Place = 1 }]) with { Turn = 10 }), Cards, new AppSettings(), null);
        model.HoverLeaderboard(1);
        Assert.False((bool)model.Lobby.LowHealth);
    }

    /// <summary>What every token draws whatever its keywords (a golden one its gold frame instead).</summary>
    private static readonly string[] Always = ["Portrait", "Frame", "TierShield", "AttackGem", "HealthDrop"];

    /// <summary>
    /// The WPF popup as drawn (AC8): the header's numbers and plate, the fight dots 10 across, the tribe icon, and on the
    /// plate one token 88 x 120 per minion, 2 apart, each the game's minion: one MinionToken bound to the minion's face draws
    /// Taunt's shield, the portrait in the frame's slot, the frame, exactly the effects of its keywords, the tier shield and
    /// the stats, nothing under it.
    /// Both rows of the made-up board are drawn, so an effect bound to another keyword's flag fails. Then a late-game board:
    /// every token keeps one geometry with every effect and stats up to int.MaxValue.
    /// </summary>
    [Fact]
    public void Wpf_popup_draws_each_token_with_exactly_its_keyword_effects() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var seen = Bob with { LastBoard = KeywordBoard().Take(7).ToList(), Armor = 4 };
        var view = View([seen]) with { Combats = [new CombatRecord(5, 5, "HERO_BOB", "Loss", 4, 0), new CombatRecord(7, 5, "HERO_BOB", "Win", 0, 6)] };
        model.Update(Live(view), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);

        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        List<System.Windows.Controls.Grid> Lay()
        {
            // Twice: the second pass arranges the parentless panel at the size the first one found once every change was in.
            for (var pass = 0; pass < 2; pass++)
            {
                panel.Measure(new System.Windows.Size(1920, 1080));
                panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                panel.UpdateLayout();
            }

            return Descendants<System.Windows.Controls.Grid>(panel).Where(g => g.Name == "Token" && Shown(g, panel)).ToList();
        }

        var tokens = Lay();
        Assert.Equal(672, panel.ActualWidth, 6);
        Assert.Equal(7, tokens.Count);
        Assert.All(tokens, t => Assert.Equal((88.0, 120.0), (t.ActualWidth, t.ActualHeight)));
        T Part<T>(System.Windows.FrameworkElement token, string name) where T : System.Windows.FrameworkElement => Descendants<T>(token).Single(e => e.Name == name);
        Hearthpulse.App.Overlay.MinionToken Art(System.Windows.FrameworkElement token) => Part<Hearthpulse.App.Overlay.MinionToken>(token, "Art");
        string[] Effects(System.Windows.FrameworkElement token) => [.. Hearthpulse.App.Overlay.TokenGeometry.PartsOf(Art(token).Face!).Select(p => p.ToString()).Except(Always)];
        Assert.Equal([[], ["TauntShield"], ["ShieldBubble"], ["WindGusts"], ["MegaGusts"], ["MegaGusts"], ["RebornRing"]], tokens.Select(Effects));
        // Every token draws its frame, the tier shield and both stats; nothing under it names a keyword (the game draws no chips).
        Assert.All(tokens, t => Assert.Equal(Always, Hearthpulse.App.Overlay.TokenGeometry.PartsOf(Art(t).Face!).Select(p => p.ToString()).Intersect(Always)));
        Assert.All(tokens, t => Assert.DoesNotContain(Descendants<Hearthpulse.App.Overlay.BgIcon>(t), i => Shown(i, t)));
        Assert.All(tokens, t => Assert.Equal(1, Art(t).Face!.Tier));
        Assert.All(tokens, t => Assert.Same(((Hearthpulse.App.Overlay.LobbyMinion)t.DataContext).Face, Art(t).Face));

        // Seven tokens fill the plate's 628 with 2 between them.
        double Left(System.Windows.FrameworkElement e) => e.TranslatePoint(default, panel).X;
        Assert.All(tokens.Zip(tokens.Skip(1)), pair => Assert.Equal(90, Left(pair.Second) - Left(pair.First), 3));
        Assert.True(Left(tokens[0]) >= 0 && Left(tokens[^1]) + 88 <= panel.ActualWidth);

        // Taunt's shield is the game's picture (Assets/BgKeywords, cut at 3 pixels a unit) filling the cell, decoded once and
        // shared by every token; the drawing paints the frame round the portrait (its slot Surface4 while the art is not in
        // memory), the attack gem and nothing past them.
        var picture = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(Hearthpulse.App.Overlay.TokenEffects.Taunt);
        Assert.Equal((264, 360), (picture.PixelWidth, picture.PixelHeight));
        var drawn = new System.Windows.Media.Imaging.RenderTargetBitmap(88, 120, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        drawn.Render(Art(tokens[0]));
        byte Alpha(int x, int y)
        {
            var pixel = new byte[4];
            drawn.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        }

        // The frame's ring left of the portrait, the attack gem; not the portrait it frames, not the cell's corner.
        Assert.True(Alpha(13, 62) >= 200);
        Assert.Equal(255, Alpha((int)Hearthpulse.App.Overlay.TokenGeometry.AttackNumber.X, (int)Hearthpulse.App.Overlay.TokenGeometry.AttackNumber.Y));
        Assert.Equal(255, Alpha(44, 62));
        Assert.Equal(0, Alpha(1, 1));
        Assert.Equal(0, Alpha(13, 20));
        Assert.Equal("MW, 3/5, Windfury, Mega-Windfury", System.Windows.Automation.AutomationProperties.GetName(tokens[5]));

        // The header: place 4 on the portrait, 32 health and 4 armor as numbers, the words kept for UI Automation.
        var texts = Descendants<System.Windows.Controls.TextBlock>(panel).Where(t => Shown(t, panel)).Select(t => t.Text).ToList();
        Assert.Contains("4", texts);
        Assert.Contains("32", texts);
        Assert.DoesNotContain(texts, t => t.Contains("HP", StringComparison.Ordinal));
        var health = Descendants<System.Windows.FrameworkElement>(panel).Single(e => e.Name == "Health");
        Assert.Equal("Place 4 · 32 HP + 4 armor", System.Windows.Automation.AutomationProperties.GetName(health));
        Assert.Contains(Loc.T("Overlay.LobbyPopup.Next"), texts);
        // The fights as dots 10 across, the main tribe as its icon beside its words.
        var dots = Descendants<System.Windows.Controls.Border>(panel).Where(b => b.Name == "Dot").ToList();
        Assert.Equal(2, dots.Count);
        Assert.All(dots, d => Assert.Equal((10.0, 10.0), (d.ActualWidth, d.ActualHeight)));
        Assert.Contains(Descendants<Hearthpulse.App.Overlay.BgIcon>(panel), i => i.Tribe == "ELEMENTAL" && Shown(i, panel));
        Assert.Contains("Elementals: 2 of 7", texts);

        // The rest of the board: Poisonous's vial, Venomous's, Poisonous's over both poisons, the mist, a golden minion
        // with three effects in its gold frame. The same seven token trees, rebound: a hover never builds them again.
        var built = tokens.ToList();
        model.Update(Live(View([Bob with { LastBoard = KeywordBoard().Skip(7).ToList() }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        tokens = Lay();
        Assert.Equal(built.Take(5), tokens);
        // Five tokens: the card hugs them (no empty plate round a short board), the header keeps its width.
        Assert.InRange(panel.ActualWidth, 360, 672 - (2 * 90) + 0.5);
        Assert.Equal([["PoisonVial"], ["VenomVial"], ["PoisonVial"], ["StealthMist"], ["TauntShield", "GoldenFrame", "RebornRing", "ShieldBubble"]], tokens.Select(Effects));

        // Late game, every effect on every token, stats to int.MaxValue: the portrait and the drawing keep their place in the
        // cell, the numbers ("2.1B") shrink to stay in their gems.
        model.Update(Live(View([Bob with { LastBoard = HugeBoard() }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        tokens = Lay();
        System.Windows.Rect Box(System.Windows.FrameworkElement token, string name)
        {
            var part = Part<System.Windows.FrameworkElement>(token, name);
            return part.TransformToAncestor(token).TransformBounds(new System.Windows.Rect(part.RenderSize));
        }

        Assert.Equal(7, tokens.Count);
        Assert.All(tokens, token =>
        {
            Assert.Equal((88.0, 120.0), (token.ActualWidth, token.ActualHeight));
            Assert.Equal(new System.Windows.Rect(0, 0, 88, 120), Box(token, "Art"));
            Assert.Equal(["TauntShield", "StealthMist", "GoldenFrame", "RebornRing", "ShieldBubble", "WindGusts", "PoisonVial"], Effects(token));
        });
        Assert.Equal((1_234_567, int.MaxValue, true), (Art(tokens[0]).Face!.Attack, Art(tokens[0]).Face!.Health, Art(tokens[0]).Face!.Golden));
        Assert.Equal("Golden Huge, 1234567/2147483647, Taunt, Divine Shield, Windfury, Reborn, Poisonous, Stealth", System.Windows.Automation.AutomationProperties.GetName(tokens[0]));
    });

    /// <summary>
    /// Speed (P5 of TASK-2026-12-03): the popups are built when the leaderboard changes, a hover only picks one, and the panel
    /// keeps the last one while hidden, so leaving and coming back or moving to the next tile rebinds the same tree.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Popups_are_built_with_the_leaderboard_and_kept_while_the_panel_is_hidden(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);
        // Before any hover the panel already holds the largest board's popup, its tree built while hidden.
        Assert.Null((object?)model.Lobby);
        var ahead = (object)model.LobbyContent;
        Assert.Equal("HERO_BOB", (string)model.LobbyContent.HeroCardId);

        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);
        model.HoverLeaderboard(6);
        var cid = (object)model.Lobby;
        model.HoverLeaderboard(0);
        Assert.Null((object?)model.Lobby);
        Assert.Same(cid, (object)model.LobbyContent);
        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);

        // Seven slots whatever the board: the minions, then empty ones that draw nothing.
        var slots = ((IEnumerable<dynamic>)model.Lobby.Slots).ToList();
        Assert.Equal(7, slots.Count);
        Assert.Equal([true, true, true, true, true, true, false], slots.Select(m => (bool)m.Shown));
        Assert.Equal(((IEnumerable<dynamic>)model.Lobby.Board).Select(m => (object)m), slots.Take(6).Select(m => (object)m));

        // A new leaderboard rebuilds only the popups whose content changed; the game's end lets the last one go.
        model.Update(Live(View([Bob, Unseen with { Health = 30 }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);
        model.HoverLeaderboard(6);
        Assert.NotSame(cid, (object)model.Lobby);
        model.Update(LiveSnapshot.Empty, Cards, new AppSettings(), null);
        Assert.Null((object?)model.LobbyContent);
    }

    /// <summary>
    /// A player who is out: the place in words beside "Out" instead of a 0 health, the portrait faded under a skull, the last
    /// board faded more than an old one; the tavern tier beside the health of a player still in.
    /// </summary>
    [Fact]
    public void Wpf_popup_marks_a_player_who_is_out_and_shows_the_tier() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var dead = Bob with { Dead = true, Health = 0, Place = 7, IsNextOpponent = false, PlayerId = 8 };
        model.Update(Live(View([Bob, dead])), Cards, new AppSettings(), null);
        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        void Lay()
        {
            panel.Measure(new System.Windows.Size(1920, 1080));
            panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
            panel.UpdateLayout();
        }

        T Part<T>(string name) where T : System.Windows.FrameworkElement => Descendants<T>(panel).Single(e => e.Name == name);

        model.HoverLeaderboard(4);
        Lay();
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Health"), panel));
        var tier = Part<Hearthpulse.App.Overlay.BgIcon>("Tier");
        Assert.Equal(4, tier.Tier);
        Assert.True(Shown(tier, panel));
        Assert.False(Shown(Part<System.Windows.FrameworkElement>("Skull"), panel));
        Assert.Equal(1.0, Part<System.Windows.Controls.StackPanel>("Board").Opacity);

        model.HoverLeaderboard(7);
        Lay();
        Assert.Equal("Out · place 7", (string)model.Lobby!.OutText);
        Assert.False(Shown(Part<System.Windows.FrameworkElement>("Health"), panel));
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Skull"), panel));
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Out"), panel));
        Assert.Contains("Out · place 7", Descendants<System.Windows.Controls.TextBlock>(Part<System.Windows.FrameworkElement>("Out")).Select(t => t.Text));
        Assert.Equal(0.4, Part<System.Windows.Controls.Border>("Hero").Opacity);
        Assert.Equal(0.45, Part<System.Windows.Controls.StackPanel>("Board").Opacity);
    });

    /// <summary>
    /// The WPF board row stands in the middle of its plate for any number of minions, golden or not: as far from the left edge
    /// as from the right, and 2 below the plate's padding (a token keeps 14 under its frame for the vial and Taunt's point).
    /// </summary>
    [Fact]
    public void Wpf_popup_lines_the_board_up_in_the_middle_of_its_plate() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        for (var count = 1; count <= 7; count++)
        {
            var board = Enumerable.Range(0, count).Select(i => M("BG_NEUTRAL", tier: 1 + (i % 7), golden: i % 2 == 1)).ToList();
            model.Update(Live(View([Bob with { LastBoard = board }])), Cards, new AppSettings(), null);
            model.HoverLeaderboard(4);
            panel.Measure(new System.Windows.Size(1920, 1080));
            panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
            panel.UpdateLayout();

            var row = Descendants<System.Windows.Controls.StackPanel>(panel).Single(e => e.Name == "Board");
            var plate = (System.Windows.Controls.Border)System.Windows.Media.VisualTreeHelper.GetParent(System.Windows.Media.VisualTreeHelper.GetParent(row));
            var tokens = Descendants<System.Windows.Controls.Grid>(row).Where(g => g.Name == "Token" && Shown(g, row)).ToList();
            Assert.Equal(count, tokens.Count);
            var first = tokens[0].TranslatePoint(default, plate);
            var right = plate.ActualWidth - tokens[^1].TranslatePoint(new System.Windows.Point(88, 0), plate).X;
            Assert.Equal(first.X, right, 0.5);
            Assert.All(tokens, t => Assert.Equal(plate.BorderThickness.Top + plate.Padding.Top + 2, t.TranslatePoint(default, plate).Y, 0.5));
            Assert.Equal(plate.BorderThickness.Top + plate.Padding.Top + 120 + plate.Padding.Bottom + plate.BorderThickness.Bottom, plate.ActualHeight, 0.5);
        }
    });

    /// <summary>Seven golden minions with every effect, the busiest token, and the widest badges: "9999", "999K", "2.1B".</summary>
    private static List<BgMinion> HugeBoard() =>
        new (int Attack, int Health)[] { (1_234_567, int.MaxValue), (9_999, 9_999), (99_999, 999_999), (int.MaxValue, 1_000_000), (9_999, 999_999), (1, 1), (99, 99) }
            .Select(s => new BgMinion("BG_NEUTRAL", "Huge", s.Attack, s.Health, true, 6, ["TAUNT", "DIVINE_SHIELD", "WINDFURY", "REBORN", "POISONOUS", "STEALTH"]))
            .ToList();

    /// <summary>Shown in <paramref name="root"/> as laid out: neither the element nor a parent up to it is collapsed (IsVisible needs a window).</summary>
    private static bool Shown(System.Windows.DependencyObject element, System.Windows.DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = System.Windows.Media.VisualTreeHelper.GetParent(e))
        {
            if (e is System.Windows.UIElement { Visibility: not System.Windows.Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<T> Descendants<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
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

    /// <summary>The odds and the popup share the top centre, as in HDT: the popup wins while the mouse is on the leaderboard.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_odds_hide_while_the_popup_shows_and_come_back_after(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings { ShowCombatOdds = true };
        model.Update(Live(View([Bob], combat: true)), Cards, settings, null);
        Assert.True((bool)model.ShowOdds);

        model.HoverLeaderboard(4);
        Assert.False((bool)model.ShowOdds);
        // A snapshot while the popup is up keeps the odds hidden.
        model.Update(Live(View([Bob], combat: true)), Cards, settings, null);
        Assert.False((bool)model.ShowOdds);

        model.HoverLeaderboard(0);
        Assert.True((bool)model.ShowOdds);

        // Out of combat the popup leaving brings nothing back.
        model.Update(Live(View([Bob])), Cards, settings, null);
        model.HoverLeaderboard(4);
        model.HoverLeaderboard(0);
        Assert.False((bool)model.ShowOdds);
    }

    /// <summary>
    /// The popup drops from the top centre over the tavern row: the row's capsules and rings wait under it instead of
    /// sticking out from under its edges, through snapshots too, and come back when the mouse leaves the leaderboard.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tavern_hints_hide_while_the_popup_shows_and_come_back_after(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var recruit = Live(View([Bob]) with
        {
            Shop = [new BgMinion("BG_ELEM", "Elemental", 2, 2, false, 1, [])],
            ShopAdvice = [new ShopPick("BG_ELEM", "Elemental", 1, 60, "Pair", false, 0)],
        });
        model.Update(recruit, Cards, new AppSettings(), null);
        Assert.True((bool)model.ShowShop);

        model.HoverLeaderboard(4);
        Assert.False((bool)model.ShowShop);
        model.Update(recruit, Cards, new AppSettings(), null);
        Assert.False((bool)model.ShowShop);

        model.HoverLeaderboard(0);
        Assert.True((bool)model.ShowShop);
    }

    /// <summary>The popup is rebuilt only when what it shows changes: the mouse resting on a tile does not rebuild it 10 times a second.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_same_tile_again_keeps_the_same_popup(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        var first = (object)model.Lobby;
        model.HoverLeaderboard(4);
        model.HoverLeaderboardHero("HERO_BOB", 4);
        Assert.Same(first, (object)model.Lobby);

        model.Update(Live(View([Bob with { Health = 20 }, Unseen])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        Assert.NotSame(first, (object)model.Lobby);
        Assert.Equal("Place 4 · 20 HP", (string)model.Lobby.Summary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_session_shows_the_mmr_from_its_start_to_the_bar_rating_and_the_change(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        // The session's own "now" lags behind (4.png): the bar's rating is the one shown. The panel is up while the
        // player picks a hero (O-20).
        var snapshot = Live(View([Bob]) with { IsHeroSelection = true }) with
        {
            Rating = new BattlegroundsRating(6779, 5000),
            Session = new SessionSummary(6751, 6751, 3, [1, 4, 6], 0, 0),
        };
        model.Update(snapshot, Cards, settings, null);
        Assert.True((bool)model.ShowSession);
        Assert.Equal($"{6751:N0} → {6779:N0}", (string)model.SessionRating);
        Assert.Equal(("+28", 28), ((string)model.SessionDelta, (int)model.SessionDeltaValue));
        Assert.Equal([true, true, false], ((IEnumerable<dynamic>)model.SessionPlaces).Select(p => (bool)p.Top));

        // At the start: the rating alone, no arrow and no change.
        model.Update(snapshot with { Rating = new BattlegroundsRating(6751, 5000) }, Cards, settings, null);
        Assert.Equal($"{6751:N0}", (string)model.SessionRating);
        Assert.Equal(string.Empty, (string)model.SessionDelta);

        // A loss shows with a minus sign.
        model.Update(snapshot with { Rating = new BattlegroundsRating(6700, 5000) }, Cards, settings, null);
        Assert.Equal(("−51", -51), ((string)model.SessionDelta, (int)model.SessionDeltaValue));

        // Duos: its own rating, no change (the session start is the solo rating).
        model.Update(Live(View([Bob], duos: true)) with { Rating = new BattlegroundsRating(6779, 5000), Session = snapshot.Session }, Cards, settings, null);
        Assert.Equal($"{5000:N0}", (string)model.SessionRating);
        Assert.Equal(string.Empty, (string)model.SessionDelta);

        // Nothing read yet.
        model.Update(Live(View([Bob])), Cards, settings, null);
        Assert.Equal("—", (string)model.SessionRating);
        Assert.Empty((IEnumerable<dynamic>)model.SessionPlaces);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_session_panel_shows_only_at_the_hero_pick_and_only_with_a_rating(bool wpf)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        var rated = Live(View([Bob]) with { IsHeroSelection = true }) with
        {
            Rating = new BattlegroundsRating(6779, 5000),
            Session = new SessionSummary(6751, 6751, 3, [1, 4, 6], 0, 0),
        };
        model.Update(rated, Cards, settings, null);
        Assert.True((bool)model.ShowSession);

        // In the game: the rating and the places change no decision there.
        model.Update(rated with { Battlegrounds = View([Bob]) }, Cards, settings, null);
        Assert.False((bool)model.ShowSession);

        // At the pick without a rating: no "MMR —" (O-20).
        model.Update(Live(View([Bob]) with { IsHeroSelection = true }), Cards, settings, null);
        Assert.False((bool)model.ShowSession);

        // The setting still turns it off.
        model.Update(rated, Cards, new AppSettings { ShowSessionPanel = false }, null);
        Assert.False((bool)model.ShowSession);

        // Reading the client off: no rating will come, so the panel stays at the pick with the reason in place of "MMR —",
        // as the main window's rating blocks do (P5); a rating still known shows.
        var off = new AppSettings { ReadGameMemory = false };
        model.Update(Live(View([Bob]) with { IsHeroSelection = true }), Cards, off, null);
        Assert.True((bool)model.ShowSession);
        Assert.Equal(Loc.T("Overlay.Session.ReadingOff"), (string)model.SessionOffReason);
        model.Update(rated, Cards, off, null);
        Assert.True((bool)model.ShowSession);
        Assert.Equal(string.Empty, (string)model.SessionOffReason);
        model.Update(Live(View([Bob]) with { IsHeroSelection = true }), Cards, settings, null);
        Assert.Equal(string.Empty, (string)model.SessionOffReason);
    }
}
