using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// One line of the lobby panel's "Leaderboard ratings" (docs/bg-opponent-mmr.md): the player's name as the client shows it, else
/// the hero's, and the rating from Blizzard's public leaderboard as text ("8,412", "&lt;8,000", "…", or empty without one).
/// </summary>
/// <param name="Named">The name is the player's; false when it is the hero's (drawn muted).</param>
/// <param name="Tip">Why the value reads "…" or "&lt;8,000"; empty otherwise.</param>
/// <param name="You">The local player's own line (their own rating, not the leaderboard's).</param>
public sealed record LobbyRating(int Place, string Name, bool Named, string Value, string Tip, bool Dead, bool You) : IImmutableView
{
    public bool HasTip => Tip.Length > 0;

    /// <summary>Every second line of the table carries the zebra shade.</summary>
    public bool Shaded { get; init; }
}

/// <summary>A tribe of the lobby panel's "Minion types": in the lobby (<see cref="Guessed"/> while only the tavern showed it) or missing.</summary>
public sealed record LobbyTribe(string Key, string Name, bool Missing, bool Guessed) : IImmutableView;

/// <summary>One of the player's latest Battlegrounds games in the lobby panel: hero, place ("4th") and the rating's change ("+28").</summary>
/// <param name="Top">A top-half place (top 4 in Solo, top 2 in Duos).</param>
/// <param name="DeltaValue">The change behind <paramref name="Delta"/>, for its colour (0 without one).</param>
public sealed record LobbyGame(string HeroCardId, string HeroName, int Placement, string Place, bool Top, string Delta, int DeltaValue) : IImmutableView
{
    /// <summary>Every second line of the table carries the zebra shade.</summary>
    public bool Shaded { get; init; }

    /// <summary>The table has an MMR column: some listed game knows its change (<c>OverlayViewModel.LobbyGamesHaveMmr</c>).</summary>
    public bool ShowsMmr { get; init; }

    /// <summary>The place's colour as a sign: a top-half place is positive.</summary>
    public int PlaceSign => Top ? 1 : -1;
}
