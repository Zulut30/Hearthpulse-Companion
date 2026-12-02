using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>Combat odds: the overlay's "odds" panel and the OBS window "Hearthpulse — Combat odds" (bound to <see cref="OverlayViewModel"/>).</summary>
public partial class OddsPanel : UserControl
{
    /// <summary>
    /// Bound to <see cref="OverlayViewModel.OddsFight"/> on the bar's shares: when a new fight's odds arrive the shares grow
    /// in from the left (scale 0 to 1) over <see cref="Motion.Enter"/>, eased out; the fight's refinements change them in
    /// place, and with motion off the bar is whole at once.
    /// </summary>
    public static readonly AttachedProperty<int> FightProperty = AvaloniaProperty.RegisterAttached<OddsPanel, Control, int>("Fight");

    /// <summary>The grow-in running on the shares, so the next fight's can stop it.</summary>
    private static readonly AttachedProperty<CancellationTokenSource?> GrowProperty =
        AvaloniaProperty.RegisterAttached<OddsPanel, Control, CancellationTokenSource?>("Grow");

    static OddsPanel() => FightProperty.Changed.AddClassHandler<Control>((shares, _) => GrowIn(shares));

    public OddsPanel() => InitializeComponent();

    public static int GetFight(Control c) => c.GetValue(FightProperty);

    public static void SetFight(Control c, int value) => c.SetValue(FightProperty, value);

    private static void GrowIn(Control shares)
    {
        if (shares.GetValue(GrowProperty) is { } running)
        {
            shares.ClearValue(GrowProperty);
            running.Cancel();
        }

        if (!Motion.On || shares.RenderTransform is not ScaleTransform)
        {
            return;
        }

        var cancel = new CancellationTokenSource();
        shares.SetValue(GrowProperty, cancel);
        GrowAsync(shares, cancel).Forget("Odds bar");
    }

    /// <summary>The shares' scale from 0 to 1, run on the control that holds the transform (Avalonia animates it there).</summary>
    private static async Task GrowAsync(Control shares, CancellationTokenSource cancel)
    {
        try
        {
            await new Animation
            {
                Duration = Motion.Enter,
                Easing = new CubicEaseOut(),
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(ScaleTransform.ScaleXProperty, 0d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(ScaleTransform.ScaleXProperty, 1d) } },
                },
            }.RunAsync(shares, cancel.Token);
        }
        finally
        {
            if (ReferenceEquals(shares.GetValue(GrowProperty), cancel))
            {
                shares.ClearValue(GrowProperty);
            }

            cancel.Dispose();
        }
    }
}

/// <summary>
/// A share (0..1) to a star column, so the odds bar splits whatever width the card has, as the WPF bar's star columns
/// (WPF binds <see cref="GridLength"/> shares straight away; the Avalonia view model keeps plain numbers).
/// </summary>
public sealed class StarShare : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new GridLength(value is double share && share > 0 ? share : 0, GridUnitType.Star);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
