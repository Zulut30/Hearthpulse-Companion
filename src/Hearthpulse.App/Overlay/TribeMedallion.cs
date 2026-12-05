using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A tribe's emblem as the lobby shows it (design section 1.1): <see cref="Size"/> 32 in the lobby panel, 28 at the
/// leaderboard; <see cref="Missing"/>: not in the lobby (the emblem faded under a red cross, <see cref="BgIconSet.AbsentCrossReach"/>);
/// <see cref="Guessed"/>: seen in the tavern, not confirmed (dashed rim). Emblem and cross are drawn in one pass around
/// one centre (<see cref="BgIcons.DrawEmblem"/>). An unknown tribe draws nothing. Same as the Avalonia TribeMedallion.
/// </summary>
public sealed class TribeMedallion : FrameworkElement
{
    public static readonly DependencyProperty TribeProperty = Register(nameof(Tribe), typeof(string), null);

    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(double), 24.0);

    public static readonly DependencyProperty MissingProperty = Register(nameof(Missing), typeof(bool), false);

    public static readonly DependencyProperty GuessedProperty = Register(nameof(Guessed), typeof(bool), false);

    private string _ownName = string.Empty;

    public TribeMedallion()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Build();
        BgIcons.FollowLanguage(this, Build);
    }

    public string? Tribe { get => (string?)GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>The emblem's diameter in units.</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>The tribe is not in this lobby.</summary>
    public bool Missing { get => (bool)GetValue(MissingProperty); set => SetValue(MissingProperty, value); }

    /// <summary>The lobby's tribes were guessed from the tavern and are not confirmed yet.</summary>
    public bool Guessed { get => (bool)GetValue(GuessedProperty); set => SetValue(GuessedProperty, value); }

    private bool Shown => BgIconSet.Tribe(Tribe) is not null && Size > 0;

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(TribeMedallion), new FrameworkPropertyMetadata(
            fallback, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((TribeMedallion)d).Build()));

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    private void Build()
    {
        var name = Shown ? BgIconSet.Name("tribe", Tribe!) : string.Empty;
        if (name.Length > 0 && (Missing || Guessed))
        {
            name = Loc.F(Missing ? "Overlay.BgIcon.Missing" : "Overlay.BgIcon.Guessed", name);
        }

        BgIcons.Label(this, ref _ownName, name);
    }

    protected override Size MeasureOverride(Size availableSize) => Shown ? new Size(Size, Size) : default;

    // Drawn around the centre of the box it is given: a cell taller or wider than the emblem (a stretched row) keeps it round.
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (BgIconSet.Tribe(Tribe) is not { } shape || Size <= 0)
        {
            return;
        }

        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        drawingContext.PushOpacity(Missing ? BgIconSet.AbsentOpacity : 1);
        BgIcons.DrawEmblem(this, drawingContext, shape, centre, Size, Guessed);
        drawingContext.Pop();
        if (Missing)
        {
            BgIcons.DrawAbsentCross(this, drawingContext, centre, Size);
        }
    }
}
