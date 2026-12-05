using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>The big card's rise out of its control and the old card's leave toward its own (<see cref="CardPreview.RiseProperty"/>).</summary>
public sealed partial class CardPreviewHost
{
    /// <summary>The rise of the card on screen, the leave of the leaving one (null: the card came without a rise, no card leaves).</summary>
    internal RiseRun? LastRise { get; private set; }

    /// <inheritdoc cref="LastRise"/>
    internal RiseRun? LastLeave { get; private set; }

    /// <summary>How many rises have started.</summary>
    internal int Rises { get; private set; }

    /// <summary>True while the big card rises.</summary>
    internal bool Rising => _rise is not null;

    /// <summary>The leaving card's art while it leaves (null when no card leaves).</summary>
    internal IImage? CardLeaving => _leaving.IsVisible ? _leaving.Source : null;

    /// <summary>
    /// The placed card rises: from <see cref="CardPreviewLayout.RiseFrom"/> toward its control (scale 0.86, shifted,
    /// transparent) to its place over <see cref="Motion.Enter"/>, eased out like every entrance.
    /// </summary>
    private void Rise()
    {
        Rest();
        var size = _frame.DesiredSize;
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, new PreviewRect(GetLeft(_frame), GetTop(_frame), size.Width, size.Height));
        var run = new RiseRun(new RisePose(x, y, scale, 0), RisePose.Rest, Motion.Enter);
        LastRise = run;
        Rises++;
        var cancel = _rise = new CancellationTokenSource();
        EndRunAsync(
            Animate(_frame, run, new QuinticEaseOut(), cancel.Token),
            cancel,
            () => _rise = null).Forget("Card preview rise");
    }

    /// <summary>
    /// The card on screen leaves from where its motion stands now toward its own control (scale 0.86, transparent) over
    /// <see cref="Motion.Fast"/>, on the layer under the big card. A card still leaving gives the layer up at once, so no
    /// more than two cards are ever on screen.
    /// </summary>
    private void Leave()
    {
        var image = _bgImage.IsVisible ? _bgImage : _image;
        if (CardShown is not { } art)
        {
            return;
        }

        // From where it stands, the whole preview's fade included (it may be fading out from a control without a rise).
        var start = new RisePose(_frameShift.X, _frameShift.Y, _frameScale.ScaleX, _frame.Opacity * Opacity);
        StopLeaving();
        var top = GetTop(_frame) + (_captionPlate.IsVisible ? _captionPlate.Bounds.Height : 0);
        var box = new PreviewRect(GetLeft(_frame), top, image.Width, image.Height);
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, box);
        var run = new RiseRun(start, new RisePose(x, y, scale, 0), Motion.Fast);
        LastLeave = run;
        _leaving.Source = art;
        _leaving.Width = box.Width;
        _leaving.Height = box.Height;
        SetLeft(_leaving, box.X);
        SetTop(_leaving, box.Y);
        _leaving.IsVisible = true;
        var cancel = _leave = new CancellationTokenSource();
        EndRunAsync(
            Animate(_leaving, run, new CubicEaseOut(), cancel.Token),
            cancel,
            StopLeaving).Forget("Card preview leave");
    }

    /// <summary>
    /// Moves <paramref name="layer"/> (opacity, and the scale and shift of its render transform) as <paramref name="run"/>
    /// says; the end values are set under the motion, so they stay once it is over or cancelled.
    /// </summary>
    private static Task Animate(Visual layer, RiseRun run, Easing easing, CancellationToken cancel)
    {
        var (from, to) = (run.From, run.To);
        var group = (TransformGroup)layer.RenderTransform!;
        var (scale, shift) = ((ScaleTransform)group.Children[0], (TranslateTransform)group.Children[1]);
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (to.Scale, to.Scale, to.X, to.Y, to.Opacity);
        return new Animation
        {
            Duration = run.Duration,
            Easing = easing,
            Children =
            {
                Frame(0, from),
                Frame(1, to),
            },
        }.RunAsync(layer, cancel);

        static KeyFrame Frame(double cue, RisePose at) => new()
        {
            Cue = new Cue(cue),
            Setters =
            {
                new Setter(ScaleTransform.ScaleXProperty, at.Scale),
                new Setter(ScaleTransform.ScaleYProperty, at.Scale),
                new Setter(TranslateTransform.XProperty, at.X),
                new Setter(TranslateTransform.YProperty, at.Y),
                new Setter(Visual.OpacityProperty, at.Opacity),
            },
        };
    }

    /// <summary>A rise or a leave ended or was cut short (tests wait for it).</summary>
    internal event EventHandler? MotionEnded;

    private async Task EndRunAsync(Task run, CancellationTokenSource cancel, Action done)
    {
        await run;
        if (!cancel.IsCancellationRequested)
        {
            done();
        }

        cancel.Dispose();
        MotionEnded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The big card at rest: no rise on it, whole, in its place.</summary>
    private void Rest()
    {
        Cancel(ref _rise);
        Still(_frame, _frameScale, _frameShift, 1);
        LastRise = null;
    }

    /// <summary>The leaving card gone.</summary>
    private void StopLeaving()
    {
        Cancel(ref _leave);
        Still(_leaving, _leavingScale, _leavingShift, 0);
        _leaving.IsVisible = false;
        _leaving.Source = null;
        LastLeave = null;
    }

    private static void Cancel(ref CancellationTokenSource? run)
    {
        run?.Cancel();
        run = null;
    }

    private static void Still(Visual layer, ScaleTransform scale, TranslateTransform shift, double opacity) =>
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (1, 1, 0, 0, opacity);
}
