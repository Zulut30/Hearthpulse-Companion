namespace Hearthpulse.Core.Tracking;

/// <summary>The settings that steer the live session, the same for both apps.</summary>
public sealed partial class GameSession
{
    /// <summary>
    /// Applies the settings the session follows: at start and after every settings change, on the UI thread.
    /// </summary>
    public void ApplySettings(AppSettings settings)
    {
        SetGameMemoryEnabled(settings.ReadGameMemory);
        // The first pinned strategy of the overlay's tier list is the game plan; none pinned, the advisor plans around
        // none (a comp saved by the removed game plan panel is no longer read from the settings).
        SetCompMode(CompMode.Manual, settings.PinnedBgStrategies.FirstOrDefault());
        SetCardPoolEnabled(settings.ShowCardPool);
        SetCardPoolModes(settings.CardPoolHover, settings.CardPoolOnDiscover);
        SetArenaDraftEnabled(settings.ShowArenaDraft);
        SetBgOpponentMmrEnabled(settings.ShowBgOpponentMmr);
        SetLadderBreak(TimeSpan.FromHours(Math.Clamp(settings.LadderSessionBreakHours, 1, 12)));
        SetStreamSession(settings.StreamSessionWindow, settings.StreamSessionStart);
    }

    /// <summary>What <see cref="ApplySettings"/> set, for tests.</summary>
    internal (bool CardPool, bool ArenaDraft, bool BgOpponentMmr, TimeSpan LadderBreak) Steering =>
        (_cardPoolEnabled, _arenaDraftEnabled, _bgMmrEnabled, _ladderBreak);

    /// <summary>The card pool's hover mode and Discover switch <see cref="ApplySettings"/> set, for tests.</summary>
    internal (CardPoolHover Hover, bool OnDiscover) CardPoolSteering => (_cardPoolHover, _cardPool.OnDiscover);
}
