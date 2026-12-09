using System.Runtime.InteropServices;

namespace Hearthpulse.UI.Overlay;

/// <summary>The overlay's animation setting, read from Windows (the WPF app reads the same).</summary>
internal static class PoolInput
{
    /// <summary>
    /// The AppContext switch that turns the overlay's animations off whatever Windows says. Only the headless tests set
    /// it: a fade runs on the wall clock, so a test could read a panel mid-rise.
    /// </summary>
    public const string NoAnimationsSwitch = "Hearthpulse.Overlay.NoAnimations";

    /// <summary>Windows animation setting ("Animate controls and elements inside windows"); false elsewhere.</summary>
    public static bool AnimationsOn() =>
        !(AppContext.TryGetSwitch(NoAnimationsSwitch, out var off) && off)
        && OperatingSystem.IsWindows() && SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out var on, 0) && on;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
}
