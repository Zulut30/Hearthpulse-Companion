using System.Globalization;
using System.Windows.Data;
using Hearthpulse.App.Overlay;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// A tavern tier to the shield a minion token draws it on (<see cref="TokenEffects.Tier"/>), none at 0: a spell in Bob's
/// offer has no token and shows its tier with the same picture over its round portrait.
/// </summary>
public sealed class TierShield : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int tier and > 0 ? TokenEffects.Tier(tier) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
