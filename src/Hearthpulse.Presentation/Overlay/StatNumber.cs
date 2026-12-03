using System.Globalization;
using Hearthpulse.Core.Localization;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// A minion's attack or health short enough for a token's stat badge: the whole number up to 9999 (no digit groups), then
/// thousands, millions and billions with a short suffix of the language ("12K", "1.2M", ru "12К", "1,2М"), one decimal only
/// while the whole part is a single digit, so a badge is never more than four signs and two fit a token side by side.
/// Rounded down: a badge never shows more than the minion has. The decimal sign is the number culture's, as in the rest
/// of the UI; the whole number stays in the token's accessible name.
/// </summary>
public static class StatNumber
{
    private const long WholeUpTo = 9_999;

    private static readonly (long Unit, string Key)[] Units =
    [
        (1_000_000_000, "Overlay.Stat.Billions"),
        (1_000_000, "Overlay.Stat.Millions"),
        (1_000, "Overlay.Stat.Thousands"),
    ];

    public static string Short(long value)
    {
        if (value < 0)
        {
            // Not a game value; written rather than thrown, and long.MinValue has no positive twin.
            return value == long.MinValue ? value.ToString(CultureInfo.CurrentCulture) : "-" + Short(-value);
        }

        if (value <= WholeUpTo)
        {
            return value.ToString(CultureInfo.CurrentCulture);
        }

        var (unit, key) = Units.First(u => value >= u.Unit);
        var tenths = value / (unit / 10);
        var number = tenths >= 100
            ? (tenths / 10).ToString(CultureInfo.CurrentCulture)
            : (tenths / 10m).ToString("0.#", CultureInfo.CurrentCulture);
        return Loc.F(key, number);
    }
}
