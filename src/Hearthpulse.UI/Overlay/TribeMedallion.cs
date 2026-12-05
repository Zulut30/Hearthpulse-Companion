using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A tribe's emblem as the lobby shows it (design section 1.1): <see cref="Size"/> 32 in the lobby panel, 28 at the
/// leaderboard; <see cref="Missing"/>: not in the lobby (the emblem faded under a red cross, <see cref="BgIconSet.AbsentCrossReach"/>);
/// <see cref="Guessed"/>: seen in the tavern, not confirmed (dashed rim). Emblem and cross are drawn in one pass around
/// one centre (<see cref="BgIcons.DrawEmblem"/>). An unknown tribe draws nothing. Same as the WPF TribeMedallion.
/// </summary>
public sealed class TribeMedallion : Control
{
    public static readonly StyledProperty<string?> TribeProperty = AvaloniaProperty.Register<TribeMedallion, string?>(nameof(Tribe));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<TribeMedallion, double>(nameof(Size), 24);

    public static readonly StyledProperty<bool> MissingProperty = AvaloniaProperty.Register<TribeMedallion, bool>(nameof(Missing));

    public static readonly StyledProperty<bool> GuessedProperty = AvaloniaProperty.Register<TribeMedallion, bool>(nameof(Guessed));

    private string _ownName = string.Empty;

    static TribeMedallion()
    {
        AffectsMeasure<TribeMedallion>(TribeProperty, SizeProperty);
        AffectsRender<TribeMedallion>(TribeProperty, SizeProperty, MissingProperty, GuessedProperty);
    }

    public TribeMedallion()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        Build();
    }

    public string? Tribe { get => GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>The emblem's diameter in units.</summary>
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>The tribe is not in this lobby.</summary>
    public bool Missing { get => GetValue(MissingProperty); set => SetValue(MissingProperty, value); }

    /// <summary>The lobby's tribes were guessed from the tavern and are not confirmed yet.</summary>
    public bool Guessed { get => GetValue(GuessedProperty); set => SetValue(GuessedProperty, value); }

    private bool Shown => BgIconSet.Tribe(Tribe) is not null && Size > 0;

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Loc.Instance.LanguageChanged += Build;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Loc.Instance.LanguageChanged -= Build;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TribeProperty || change.Property == SizeProperty || change.Property == MissingProperty || change.Property == GuessedProperty)
        {
            Build();
        }
    }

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
    public override void Render(DrawingContext context)
    {
        if (BgIconSet.Tribe(Tribe) is not { } shape || Size <= 0)
        {
            return;
        }

        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        using (context.PushOpacity(Missing ? BgIconSet.AbsentOpacity : 1))
        {
            BgIcons.DrawEmblem(context, shape, centre, Size, Guessed);
        }

        if (Missing)
        {
            BgIcons.DrawAbsentCross(context, centre, Size);
        }
    }
}
