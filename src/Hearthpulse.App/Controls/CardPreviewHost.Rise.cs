using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.App.Controls;

/// <summary>The big card's rise out of its control and the old card's leave toward its own (<see cref="CardPreview.RiseProperty"/>).</summary>
public sealed partial class CardPreviewHost
{
    /// <summary>The rise of the card on screen, the leave of the leaving one (null: the card came without a rise, no card leaves).</summary>
    internal RiseRun? LastRise { get; private set; }

    /// <inheritdoc cref="LastRise"/>
    internal RiseRun? LastLeave { get; private set; }

    /// <summary>How many rises have started.</summary>
    internal int Rises { get; private set; }

    /// <summary>The leaving card's art while it leaves (null when no card leaves).</summary>
    internal ImageSource? CardLeaving => _leaving.Visibility == Visibility.Visible ? _leaving.Source : null;

    /// <summary>
    /// The placed card rises: from <see cref="CardPreviewLayout.RiseFrom"/> toward its element (scale 0.86, shifted,
    /// transparent) to its place over <see cref="Motion.Enter"/>, eased out like every entrance.
    /// </summary>
    private void Rise()
    {
        var size = _frame.DesiredSize;
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, new PreviewRect(GetLeft(_frame), GetTop(_frame), size.Width, size.Height));
        var run = new RiseRun(new RisePose(x, y, scale, 0), RisePose.Rest, Motion.Enter);
        LastRise = run;
        Rises++;
        var turn = ++_riseTurn;
        Animate(_frame, _frameScale, _frameShift, run, Motion.Travel, () =>
        {
            if (turn == _riseTurn)
            {
                Still(_frame, _frameScale, _frameShift, 1);
            }
        });
    }

    /// <summary>
    /// The card on screen leaves from where its motion stands now toward its own element (scale 0.86, transparent) over
    /// <see cref="Motion.Fast"/>, on the layer under the big card. A card still leaving gives the layer up at once, so no
    /// more than two cards are ever on screen.
    /// </summary>
    private void Leave()
    {
        var image = _bgImage.Visibility == Visibility.Visible ? _bgImage : _image;
        if (CardShown is not { } art)
        {
            return;
        }

        var turn = ++_leaveTurn;
        var top = GetTop(_frame) + (_captionPlate.Visibility == Visibility.Visible ? _captionPlate.ActualHeight : 0);
        var box = new PreviewRect(GetLeft(_frame), top, image.Width, image.Height);
        // From where it stands, the whole preview's fade included (it may be fading out from an element without a rise).
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, box);
        var run = new RiseRun(
            new RisePose(_frameShift.X, _frameShift.Y, _frameScale.ScaleX, _frame.Opacity * Opacity), new RisePose(x, y, scale, 0), Motion.Fast);
        LastLeave = run;
        _leaving.Source = art;
        _leaving.Width = box.Width;
        _leaving.Height = box.Height;
        SetLeft(_leaving, box.X);
        SetTop(_leaving, box.Y);
        _leaving.Visibility = Visibility.Visible;
        Animate(_leaving, _leavingScale, _leavingShift, run, Motion.Ease, () =>
        {
            if (turn == _leaveTurn)
            {
                StopLeaving();
            }
        });
    }

    /// <summary>
    /// Moves <paramref name="layer"/> (shift, scale, opacity) as <paramref name="run"/> says; the end values are set under
    /// the motion, so they stay once it is over. <paramref name="done"/> runs at its end.
    /// </summary>
    private static void Animate(UIElement layer, ScaleTransform scale, TranslateTransform shift, RiseRun run, IEasingFunction ease, Action done)
    {
        var (from, to) = (run.From, run.To);
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (to.Scale, to.Scale, to.X, to.Y, to.Opacity);
        DoubleAnimation Run(double a, double b) => new(a, b, run.Duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var fade = Run(from.Opacity, to.Opacity);
        fade.Completed += (_, _) => done();
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Run(from.Scale, to.Scale));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Run(from.Scale, to.Scale));
        shift.BeginAnimation(TranslateTransform.XProperty, Run(from.X, to.X));
        shift.BeginAnimation(TranslateTransform.YProperty, Run(from.Y, to.Y));
        layer.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>The big card at rest: no rise on it, whole, in its place.</summary>
    private void Rest()
    {
        _riseTurn++;
        Still(_frame, _frameScale, _frameShift, 1);
        LastRise = null;
    }

    /// <summary>The leaving card gone.</summary>
    private void StopLeaving()
    {
        _leaveTurn++;
        Still(_leaving, _leavingScale, _leavingShift, 0);
        _leaving.Visibility = Visibility.Collapsed;
        _leaving.Source = null;
        LastLeave = null;
    }

    private static void Still(UIElement layer, ScaleTransform scale, TranslateTransform shift, double opacity)
    {
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.BeginAnimation(TranslateTransform.YProperty, null);
        layer.BeginAnimation(OpacityProperty, null);
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (1, 1, 0, 0, opacity);
    }
}
