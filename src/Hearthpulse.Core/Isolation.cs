namespace Hearthpulse.Core;

/// <summary>
/// <c>HEARTHPULSE_ISOLATED=1</c>: the run sees nothing outside its data folder. No request leaves the machine (each
/// fails as a lost network would), no Hearthstone install is found unless the settings name one, the text font is
/// one every system has, and the day is always the same (<see cref="Now"/>). The visual baselines (tools/visual) render
/// this way, so a frame never depends on the servers, the PC's game, its logs, its fonts or its clock.
/// </summary>
public static class Isolation
{
    /// <summary>
    /// The day of an isolated run: after the visual baselines' made-up games of January 2026, so none of them is today
    /// or yesterday, and outside December and January, when Home shows the year in review.
    /// </summary>
    private static readonly DateTime Day = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Local);

    public static bool On => Forced.Value ?? Environment.GetEnvironmentVariable("HEARTHPULSE_ISOLATED") == "1";

    /// <summary>
    /// Now for what a page shows by the date (Home's year in review banner): the PC's clock, or noon of 15 June 2026
    /// in an isolated run, whatever the clock says.
    /// </summary>
    public static DateTime Now => On ? Day : Clock.Value ?? DateTime.Now;

    /// <summary>A test's own setting, for its async flow only: tests run side by side.</summary>
    internal static AsyncLocal<bool?> Forced { get; } = new();

    /// <summary>A test's own PC clock for <see cref="Now"/>, for its async flow only.</summary>
    internal static AsyncLocal<DateTime?> Clock { get; } = new();
}
