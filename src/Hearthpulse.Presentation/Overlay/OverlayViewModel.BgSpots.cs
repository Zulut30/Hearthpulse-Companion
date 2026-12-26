using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>How the Battlegrounds panels round the leaderboard give way to it and to the odds on a narrow screen or a large overlay.</summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The spots of "bg-counters" and "bg-turn" on a 16:9 screen (their left margins), and the counters' distance from the bottom.</summary>
    private const double CountersLeft = 312, CountersBottom = 52, TurnLeft = 316;

    /// <summary>The turn with five tribes beside it, half the odds at their widest, and the space kept between panels.</summary>
    private const double TurnWidth = 350, OddsHalf = 210, Apart = 8;

    private double _bgCountersClear = double.PositiveInfinity, _bgCountersIndent;
    private bool _tribesUnder;

    /// <summary>
    /// How high the Battlegrounds counters may reach under the leaderboard, and where the rows over that start, clear of
    /// its tiles and their labels, in the tokens' own units (<see cref="CounterFlow.Place"/>).
    /// </summary>
    public double BgCountersClear { get => _bgCountersClear; private set => Set(ref _bgCountersClear, value); }

    /// <inheritdoc cref="BgCountersClear"/>
    public double BgCountersIndent { get => _bgCountersIndent; private set => Set(ref _bgCountersIndent, value); }

    /// <summary>The lobby's tribes stand under the turn: beside it they would reach the odds.</summary>
    public bool TribesUnder { get => _tribesUnder; private set => Set(ref _tribesUnder, value); }

    private void ArrangeBgSpots(AppSettings settings)
    {
        if (_surfaceHeight <= 0 || _surfaceWidth <= 0)
        {
            return;
        }

        var scale = 1080 / _surfaceHeight;
        var zoom = MedalLayout.Zoom(scale);
        // A panel the player moved stands where the leaderboard is not: its rows stay straight.
        var moved = settings.Panels.ContainsKey("bg-counters");
        var (top, height) = LeaderboardGeometry.Tile(7, _surfaceHeight, settings, IsDuos);
        BgCountersClear = moved ? double.PositiveInfinity : Math.Floor((_surfaceHeight - (CountersBottom / scale) - top - height) / zoom);
        BgCountersIndent = moved ? 0 : Math.Ceiling(Math.Max(0, LeaderboardGeometry.Beside(_surfaceWidth, _surfaceHeight, settings) + BgBadgeLabelWidth + Apart
            - PanelLayout.CornerLeft(CountersLeft, _surfaceWidth, scale)) / zoom);
        TribesUnder = PanelLayout.TableLeft(TurnLeft, _surfaceWidth, scale) + (TurnWidth * zoom) + Apart > (_surfaceWidth / 2) - OddsHalf;
    }
}
