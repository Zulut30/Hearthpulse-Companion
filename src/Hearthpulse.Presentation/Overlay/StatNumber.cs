using System.Globalization;
using Hearthpulse.Core.Localization;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// A minion's attack or health short enough for a token's stat badge, one rule for the whole app: the whole number up to
/// 999, then thousands, millions and billions with the language's suffix (English "1.4k", "12k", "1.2M"; Russian "1,4к",
/// "12к", "1,2М"),
/// one decimal only while the whole part is a single digit, so a badge is never more than four signs. Rounded to the
/// nearest, halves away from zero, in decimal (1950 is "2k", not the double's "1,9k"); a carry moves up a unit (999 500 is
/// "1M"). The decimal sign is the number culture's; the whole number stays in the token's accessible name and tooltip.
/// </summary>
public static class StatNumber
{
    private static readonly (long Unit, string Key)[] Units =
    [
        (1_000, "Overlay.Stat.Thousands"),
        (1_000_000, "Overlay.Stat.Millions"),
        (1_000_000_000, "Overlay.Stat.Billions"),
    ];

    public static string Short(long value)
    {
        if (value < 0)
        {
            // Not a game value; written rather than thrown, and long.MinValue has no positive twin.
            return value == long.MinValue ? value.ToString(CultureInfo.CurrentCulture) : "-" + Short(-value);
        }

        if (value < Units[0].Unit)
        {
            return value.ToString(CultureInfo.CurrentCulture);
        }

        var step = Array.FindLastIndex(Units, u => value >= u.Unit);
        while (true)
        {
            var (unit, key) = Units[step];
            var exact = (decimal)value / unit;
            var shown = Math.Round(exact, exact < 10 ? 1 : 0, MidpointRounding.AwayFromZero);
            if (shown >= 1000 && step < Units.Length - 1)
            {
                step++;
                continue;
            }

            return shown.ToString("0.#", CultureInfo.CurrentCulture) + Loc.T(key);
        }
    }
}
