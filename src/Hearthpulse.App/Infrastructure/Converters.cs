using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Hearthpulse.App.Main.Match;

namespace Hearthpulse.App.Infrastructure;

/// <summary>Visible when the value is truthy: true, non-zero, non-empty, non-null. Parameter "!" inverts.</summary>
public sealed class VisibleWhen : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = DisplayRules.Truthy(value) ^ (parameter as string == "!");
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Maps keys (tier letters, rarities, results) to theme brushes (<see cref="DisplayRules.BrushKey"/>).</summary>
public sealed class KeyBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current.TryFindResource(DisplayRules.BrushKey(value?.ToString(), parameter)) as Brush ?? Brushes.Gray;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Placement (1-8) or signed number to positive/negative/muted brush (<see cref="DisplayRules.SignKey"/>).</summary>
public sealed class SignBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current.TryFindResource(DisplayRules.SignKey(value, parameter)) as Brush ?? Brushes.Gray;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A number to a uniform scale, for overlay marks scaled on top of their row (the tavern's marks); none at 1.</summary>
public sealed class ZoomTransform : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double zoom and > 0 && Math.Abs(zoom - 1) > 0.0005 ? new ScaleTransform(zoom, zoom) : Transform.Identity;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>0..1 fraction to a width; parameter is the full width.</summary>
public sealed class FractionWidth : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => DisplayRules.FractionWidth(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A History card's final board for the width of its room: [room width, <see cref="LibrarySummary"/>] to the
/// <see cref="LibraryBoardView"/> of whole minions and "+N" (<see cref="LibrarySummary.BoardAt"/>).
/// A room of 0 is one not laid out yet: the whole board, so a new row of the virtualizing list is measured at its final
/// height (a "+7" pill there made it 28 px shorter until arranged, and the list never reached its last game).
/// </summary>
public sealed class BoardFit : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length == 2 && values[1] is LibrarySummary summary ? summary.BoardAt(values[0] is double width and > 0 ? width : double.NaN) : null;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
