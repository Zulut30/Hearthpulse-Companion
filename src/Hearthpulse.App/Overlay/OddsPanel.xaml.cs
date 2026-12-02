using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>Combat odds: the overlay's "odds" panel and the OBS window "Hearthpulse — Combat odds" (bound to <see cref="OverlayViewModel"/>).</summary>
public partial class OddsPanel : UserControl
{
    /// <summary>
    /// Bound to <see cref="OverlayViewModel.OddsFight"/> on the bar's shares: when a new fight's odds arrive the shares grow
    /// in from the left (scale 0 to 1) over <see cref="Motion.Enter"/>, eased out; the fight's refinements change them in
    /// place, and with motion off the bar is whole at once.
    /// </summary>
    public static readonly DependencyProperty FightProperty = DependencyProperty.RegisterAttached(
        "Fight", typeof(int), typeof(OddsPanel), new PropertyMetadata(0, (d, _) => GrowIn(d)));

    public OddsPanel() => InitializeComponent();

    public static int GetFight(DependencyObject d) => (int)d.GetValue(FightProperty);

    public static void SetFight(DependencyObject d, int value) => d.SetValue(FightProperty, value);

    private static void GrowIn(DependencyObject d)
    {
        if (d is not UIElement { RenderTransform: ScaleTransform { IsFrozen: false } scale })
        {
            return;
        }

        if (!Motion.On)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.ScaleX = 1;
            return;
        }

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, Motion.Enter) { EasingFunction = Motion.Ease });
    }
}
