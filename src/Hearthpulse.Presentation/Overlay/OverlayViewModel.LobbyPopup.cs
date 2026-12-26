using System.Globalization;
using System.Runtime.CompilerServices;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The opponent the mouse is on in the leaderboard, shown in the "lobby-popup" panel at the top centre (where the odds
/// sit; they hide meanwhile, see <see cref="Lobby"/>). Only what the player saw: the leaderboard's place and health,
/// and the player's own fights with them - the last one, the board last seen with how long ago, its main tribe and each
/// minion's keywords as they were when it was seen.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>A board seen this many turns ago or earlier is old news: its tribe medallion and its tokens fade.</summary>
    public const int StaleBoardTurns = 3;

    /// <summary>Every opponent's popup, built when the leaderboard changes, with the inputs it was built from.</summary>
    private readonly Dictionary<int, (string Key, LobbyPopup Popup)> _lobbyPopups = [];

    /// <summary>The leaderboard <see cref="_lobbyPopups"/> was last checked against: a hover on it only looks the popup up.</summary>
    private BattlegroundsView? _lobbyPopupsOf;

    /// <summary>The card data <see cref="_lobbyPopups"/> were built with: data that comes in later builds them again.</summary>
    private CardDb? _lobbyPopupsCards;

    private LobbyPopup? _lobbyContent;

    /// <summary>The "lobby-popup" panel shows: the mouse is on an opponent's tile.</summary>
    public bool ShowLobbyPopup => Lobby is not null;

    /// <summary>
    /// What the panel draws: the popup under the mouse, and the last one while the panel is hidden, so the panel keeps its
    /// tree between hovers and the next hover only rebinds it. Before the first hover it is the popup with the largest
    /// board, built ahead (<see cref="PrepareLobbyPopups"/>).
    /// </summary>
    public LobbyPopup? LobbyContent { get => _lobbyContent; private set => Set(ref _lobbyContent, value); }

    /// <summary>Updates the popup for leaderboard place <paramref name="slot"/> (1..8), or clears it for 0.</summary>
    public void HoverLeaderboard(int slot)
    {
        FadeWhileHovered(slot > 0);
        HideBgBadgesWhileHovered(slot > 0);
        OpenLobbyPopup(slot > 0 ? _bg?.Opponents.FirstOrDefault(o => o.Place == slot) : null);
    }

    /// <summary>
    /// Updates the popup for the hero the game reports under the mouse (null clears it); <paramref name="slot"/> is the
    /// tile under the mouse by the calibration, 0 for none.
    /// </summary>
    public void HoverLeaderboardHero(string? heroCardId, int slot)
    {
        BgOpponent? opponent = null;
        if (!string.IsNullOrEmpty(heroCardId) && _bg is { } bg)
        {
            opponent = bg.Opponents.FirstOrDefault(o => o.HeroCardId == heroCardId)
                       ?? bg.Opponents.FirstOrDefault(o => BaseHero(o.HeroCardId) == BaseHero(heroCardId));
        }

        var hovered = slot > 0 || !string.IsNullOrEmpty(heroCardId);
        FadeWhileHovered(hovered);
        HideBgBadgesWhileHovered(hovered);
        OpenLobbyPopup(opponent);
    }

    private double _hoverFade = 1;

    /// <summary>
    /// The opacity of the panels round the board (the buttons, the counters, the odds): faint while the mouse is on the
    /// leaderboard, where the game shows that opponent's last board under them.
    /// </summary>
    public double HoverFade { get => _hoverFade; private set => Set(ref _hoverFade, value); }

    private void FadeWhileHovered(bool hovered) => HoverFade = hovered ? 0.3 : 1;

    /// <summary>Hero id without a skin suffix, so a skinned portrait still matches its hero.</summary>
    private static string BaseHero(string cardId)
    {
        var skin = cardId.IndexOf("_SKIN", StringComparison.OrdinalIgnoreCase);
        return skin > 0 ? cardId[..skin] : cardId;
    }

    private void OpenLobbyPopup(BgOpponent? opponent)
    {
        if (opponent is null || _bg is not { } bg)
        {
            Lobby = null;
            return;
        }

        var popup = PopupFor(opponent, bg);
        Lobby = popup;
        LobbyContent = popup;
    }

    /// <summary>
    /// Builds every opponent's popup when the leaderboard changes, not on the hover, and starts loading the portraits they
    /// draw into the art cache, so a hover finds both ready. Off with <see cref="AppSettings.ShowOpponentBoards"/>.
    /// </summary>
    private void PrepareLobbyPopups(BattlegroundsView? bg, AppSettings settings)
    {
        if (bg is null || !settings.ShowOpponentBoards)
        {
            _lobbyPopups.Clear();
            _lobbyPopupsOf = null;
            if (bg is null)
            {
                LobbyContent = null;
            }

            return;
        }

        if (ReferenceEquals(bg, _lobbyPopupsOf) && ReferenceEquals(_cards, _lobbyPopupsCards))
        {
            return;
        }

        LobbyPopup? largest = null;
        foreach (var opponent in bg.Opponents)
        {
            var popup = PopupFor(opponent, bg);
            if (largest is null || popup.Board.Count > largest.Board.Count)
            {
                largest = popup;
            }
        }

        foreach (var gone in _lobbyPopups.Keys.Where(id => !bg.Opponents.Any(o => o.PlayerId == id)).ToList())
        {
            _lobbyPopups.Remove(gone);
        }

        _lobbyPopupsOf = bg;
        _lobbyPopupsCards = _cards;
        if (Lobby is null && largest is not null && (LobbyContent is null || LobbyContent.Board.Count < largest.Board.Count))
        {
            LobbyContent = largest;
        }
    }

    /// <summary>
    /// The opponent's popup, rebuilt only when what it shows changes: the interface language too (its texts are words), and
    /// the card data (the tokens' base stats and Deathrattle come from it).
    /// </summary>
    private LobbyPopup PopupFor(BgOpponent opponent, BattlegroundsView bg)
    {
        // The overlay asks 30 times a second while the mouse rests on a tile: on the leaderboard already prepared it is a lookup.
        if (ReferenceEquals(bg, _lobbyPopupsOf) && ReferenceEquals(_cards, _lobbyPopupsCards) && _lobbyPopups.TryGetValue(opponent.PlayerId, out var prepared))
        {
            return prepared.Popup;
        }

        var fights = FightsWith(opponent);
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{opponent.HeroCardId}|{opponent.Place}|{opponent.Health}|{opponent.Armor}|{opponent.TechLevel}|{opponent.Dead}|{opponent.IsNextOpponent}|{opponent.LastResult}|{opponent.LastDamage}|{opponent.LastBoardTurn}|{opponent.LastBoard.Count}|{bg.Turn}|{fights.Count}|{Loc.Instance.Language}|{RuntimeHelpers.GetHashCode(_cards)}");
        if (_lobbyPopups.TryGetValue(opponent.PlayerId, out var cached) && cached.Key == key)
        {
            return cached.Popup;
        }

        var popup = BuildLobbyPopup(opponent, bg, fights);
        _lobbyPopups[opponent.PlayerId] = (key, popup);
        PrefetchArt(popup);
        return popup;
    }

    /// <summary>Starts decoding the hero's and every minion's portrait off the UI thread; art already in memory costs nothing.</summary>
    private static void PrefetchArt(LobbyPopup popup)
    {
        foreach (var cardId in popup.Board.Select(m => m.CardId).Prepend(popup.HeroCardId).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal))
        {
            CardArt.GetAsync(ArtKind.Portrait, cardId).Forget("Lobby popup art");
        }
    }

    private LobbyPopup BuildLobbyPopup(BgOpponent opponent, BattlegroundsView bg, List<CombatRecord> fights)
    {
        var health = opponent.Armor > 0 ? Loc.F("Overlay.LobbyPopup.HpArmor", opponent.Health, opponent.Armor) : Loc.F("Overlay.LobbyPopup.HpShort", opponent.Health);
        var summary = opponent.Place > 0 ? $"{Loc.F("Overlay.LobbyPopup.Place", opponent.Place)} · {health}" : health;
        // The board is known once a fight showed it (it may have been empty).
        var seen = opponent.LastBoardTurn > 0;
        var turnsAgo = bg.Turn - opponent.LastBoardTurn;
        // The tribe most of the board shares, from one minion on, as on the leaderboard badge and the lobby panels.
        (TribeIcon Tribe, int Count)? main = MainTribe(opponent.LastBoard, bg.Races);
        var tribe = main is { } shared
            ? Loc.F("Overlay.LeaderboardBadge.TribeCount", shared.Tribe.Plural, shared.Count, opponent.LastBoard.Count)
            : string.Empty;
        return new LobbyPopup(
            opponent.HeroCardId,
            opponent.HeroName,
            summary,
            opponent.IsNextOpponent && !opponent.Dead,
            opponent.Dead,
            opponent.LastBoard.Select(ToLobbyMinion).ToList())
        {
            Place = opponent.Place,
            Tier = opponent.TechLevel,
            OutText = !opponent.Dead ? string.Empty : opponent.Place > 0 ? Loc.F("Overlay.LobbyPopup.OutPlace", opponent.Place) : Loc.T("Overlay.LobbyPopup.Out"),
            Health = opponent.Health,
            Armor = opponent.Armor,
            TribeKey = main?.Tribe.Key ?? string.Empty,
            Stale = seen && turnsAgo >= StaleBoardTurns,
            LastResult = opponent.LastResult switch
            {
                "Win" => Loc.F("Overlay.LobbyPopup.Won", opponent.LastDamage),
                "Loss" => Loc.F("Overlay.LobbyPopup.Lost", opponent.LastDamage),
                "Tie" => Loc.T("Overlay.LobbyPopup.Tie"),
                _ => string.Empty,
            },
            ResultKey = opponent.LastResult ?? string.Empty,
            History = fights.Count >= 2 ? fights.TakeLast(8).Select(c => new CombatDot(c.Result)).ToList() : [],
            LastSeen = !seen ? string.Empty : turnsAgo <= 0 ? Loc.T("Overlay.LobbyPopup.BoardThisTurn") : Loc.P("Overlay.LobbyPopup.BoardAgo", turnsAgo),
            Tribe = tribe,
            BoardNote = !seen ? Loc.T("Overlay.LobbyPopup.BoardNotSeen") : opponent.LastBoard.Count == 0 ? Loc.T("Overlay.LobbyPopup.EmptyBoard") : string.Empty,
        };
    }

    /// <summary>
    /// A minion of the board last seen with exactly the keywords it had then (the tracker reads them when the fight shows
    /// the board), those the token draws an effect for; its base stats and printed Deathrattle from the open card data.
    /// Never damaged: the board is taken as the fight starts.
    /// </summary>
    private LobbyMinion ToLobbyMinion(BgMinion minion)
    {
        var keywords = minion.Keywords.Where(k => BgIconSet.Keyword(k) is not null).Distinct(StringComparer.Ordinal).ToList();
        return new(minion.CardId, minion.Name, minion.Attack, minion.Health, minion.Golden, minion.TechLevel)
        {
            Keywords = keywords,
            Face = MinionFaces.Build(_cards, minion.CardId, minion.Attack, minion.Health, minion.Golden, MinionFaces.MarksOf(minion.Keywords), tier: minion.TechLevel),
        };
    }

    /// <summary>The fights with this opponent so far this game, oldest first.</summary>
    private List<CombatRecord> FightsWith(BgOpponent opponent) =>
        _bg?.Combats.Where(c => c.OpponentPlayerId == opponent.PlayerId).ToList() ?? [];
}
