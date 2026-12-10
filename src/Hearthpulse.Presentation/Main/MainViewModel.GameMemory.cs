using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The "Read data from the game client" switch (Settings → Data, <see cref="AppSettings.ReadGameMemory"/>,
/// docs/adr/0006-client-read-only.md) and what follows from it on the pages that show values read from the client: with
/// reading off, the collection, the achievements, the Battlegrounds rating and the Constructed rank say so and where to
/// turn it back on, instead of waiting for a read that will not come.
/// <para>
/// A rating or rank block keeps one reason line while reading is off: <see cref="RatingOffReason"/> and
/// <see cref="RankOffReason"/> (the coordinator's rule for blocks hidden for having no rating: with reading off they stay,
/// with this line alone).
/// </para>
/// </summary>
public sealed partial class MainViewModel
{
    private bool _gameMemorySupported = HearthstoneMemory.IsSupported;

    /// <summary>The switch, on by default; the host applies a change (<see cref="GameMemoryChanged"/>).</summary>
    public bool ReadGameMemory
    {
        get => Settings.ReadGameMemory;
        set
        {
            if (Settings.ReadGameMemory == value)
            {
                return;
            }

            Settings.ReadGameMemory = value;
            Raise();
            Raise(nameof(GameMemoryOff));
            RaiseCollectionStatus();
            RaiseAchievementsStatus();
            RaiseClientReadStatus();
            GameMemoryChanged?.Invoke();
        }
    }

    /// <summary>
    /// Whether this system can read the game client at all (Windows and Linux, <see cref="HearthstoneMemory.IsSupported"/>). The host
    /// leaves the default; a test or a render scene sets it to see another system. It sets
    /// <see cref="CollectionReadable"/> and <see cref="AchievementsReadable"/> with it.
    /// </summary>
    public bool GameMemorySupported
    {
        get => _gameMemorySupported;
        set
        {
            if (!Set(ref _gameMemorySupported, value))
            {
                return;
            }

            Raise(nameof(GameMemoryUnsupported));
            CollectionReadable = value;
            AchievementsReadable = value;
            RaiseClientReadStatus();
        }
    }

    /// <summary>This system cannot read the client: Settings → Data and the Arena switch say what it does not get.</summary>
    public bool GameMemoryUnsupported => !_gameMemorySupported;

    /// <summary>Reading the client is turned off: the pages that need it say so.</summary>
    public bool GameMemoryOff => !Settings.ReadGameMemory;

    /// <summary>No value from the client will come: this system cannot read it, or reading is turned off.</summary>
    private bool ClientNotRead => !_gameMemorySupported || GameMemoryOff;

    /// <summary>The short note a rating or rank tile shows when <see cref="ClientNotRead"/>; empty otherwise.</summary>
    private string ClientNotReadNote => !_gameMemorySupported ? Loc.T("Main.Tile.Unsupported") : GameMemoryOff ? Loc.T("Main.Tile.ReadingOff") : string.Empty;

    /// <summary>
    /// The switch is offered where the client can be read at all (Windows and Linux), and anywhere it is off, so that it can be
    /// turned back on where the pages send the player.
    /// </summary>
    public bool GameMemorySwitchShown => _gameMemorySupported || GameMemoryOff;

    /// <summary>The switch changed: the host tells the session at once and saves the settings.</summary>
    public event Action? GameMemoryChanged;

    /// <summary>
    /// Why a Battlegrounds rating block has no new rating: a system that cannot read the client (macOS), or reading
    /// turned off with the way back; empty while the client is read.
    /// </summary>
    public string RatingOffReason => !_gameMemorySupported ? Loc.T("Stats.Bg.RatingUnsupported") : GameMemoryOff ? Loc.T("Stats.Bg.RatingOff") : string.Empty;

    /// <summary>Why a Constructed rank block has no new rank, as <see cref="RatingOffReason"/>; empty while the client is read.</summary>
    public string RankOffReason => !_gameMemorySupported ? Loc.T("Stats.Ct.RankUnsupported") : GameMemoryOff ? Loc.T("Stats.Ct.RankOff") : string.Empty;

    /// <summary>The empty rating charts (home, My stats): play rated games, or with no client read <see cref="RatingOffReason"/>.</summary>
    public string BgRatingEmpty => ClientNotRead ? RatingOffReason : Loc.T("Stats.Bg.RatingEmpty");

    /// <summary>My stats' MMR chart has earlier games' points while the client is not read: <see cref="RatingOffReason"/> stands over them.</summary>
    public bool BgRatingOffShown => ClientNotRead && _bgRatingChart.Count > 0;

    /// <summary>Home's rating chart draws earlier games while the client is not read (two points or more): the reason stands over it.</summary>
    public bool HomeRatingOffShown => ClientNotRead && _ratingPoints.Count >= 2;

    /// <summary>The empty rank chart: play ranked games, or with no client read <see cref="RankOffReason"/>.</summary>
    public string CtRankEmpty => ClientNotRead ? RankOffReason : Loc.T("Stats.Ct.RankEmpty");

    /// <summary>The rank chart has earlier games' points while the client is not read: <see cref="RankOffReason"/> stands over them.</summary>
    public bool CtRankOffShown => ClientNotRead && _ctRankChart.Count > 0;

    /// <summary>Home's solo rating tile: the session's change, or with no client read why no rating comes.</summary>
    private StatTile SoloRatingTile() => ClientNotRead
        ? new StatTile(Loc.T("Main.Tile.SoloRating"), SoloRating, ClientNotReadNote)
        : new StatTile(Loc.T("Main.Tile.SoloRating"), SoloRating, SessionDelta, SessionDeltaValue);

    /// <summary>
    /// Home's solo rating tile when it shows: with no client read, to say why no rating comes; with the client read, only
    /// for a rating read (a "—" tile is a number nobody reads, release cleanup G-4).
    /// </summary>
    private StatTile[] SoloRatingTiles() => ClientNotRead || SoloRating != "—" ? [SoloRatingTile()] : [];

    /// <summary>Whether the client is read changed (the switch or the system): the rating and rank blocks follow.</summary>
    private void RaiseClientReadStatus()
    {
        Raise(nameof(GameMemorySwitchShown));
        Raise(nameof(RatingOffReason));
        Raise(nameof(RankOffReason));
        Raise(nameof(BgRatingEmpty));
        Raise(nameof(BgRatingOffShown));
        Raise(nameof(BgRatingShown));
        Raise(nameof(HomeRatingOffShown));
        Raise(nameof(CtRankEmpty));
        Raise(nameof(CtRankOffShown));
        RebuildBattlegroundsStats();
        RebuildConstructedStats();
        ShowSoloRatingTile();
    }

    /// <summary>The switch moved: home's solo tile follows in place, without reading the history again.</summary>
    private void ShowSoloRatingTile()
    {
        if (OverviewTiles.Count > 0)
        {
            OverviewTiles = [.. SoloRatingTiles(), .. _overviewOtherTiles];
        }
    }
}
