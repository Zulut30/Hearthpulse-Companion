using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Draws the parts of <see cref="TokenGeometry.PartsOf"/> over a token's portrait, one element per token. The numbers use the
/// display font, not the game's licensed one. Same as the Avalonia MinionToken.
/// </summary>
public sealed class MinionToken : FrameworkElement
{
    public static readonly DependencyProperty MinionProperty = DependencyProperty.Register(
        nameof(Minion), typeof(LobbyMinion), typeof(MinionToken),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Geometry Gust = Frozen(Geometry.Parse(TokenGeometry.WindGust));
    private static readonly Geometry Streak = Frozen(Geometry.Parse(TokenGeometry.WindStreak));
    private static readonly Brush Outline = Frozen(new SolidColorBrush(Color.FromRgb(0x05, 0x05, 0x08)));
    private static readonly Pen NumberPen = Frozen(new Pen(Outline, TokenGeometry.NumberOutline) { LineJoin = PenLineJoin.Round });

    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry> Numbers = [];

    public MinionToken()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        IsHitTestVisible = false;
    }

    public LobbyMinion? Minion { get => (LobbyMinion?)GetValue(MinionProperty); set => SetValue(MinionProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(TokenGeometry.Width, TokenGeometry.Height);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Minion is not { Shown: true } minion)
        {
            return;
        }

        foreach (var part in TokenGeometry.PartsOf(minion))
        {
            switch (part)
            {
                case TokenPart.StealthMist:
                    Draw(drawingContext, TokenEffects.Stealth, TokenGeometry.Cell);
                    break;
                case TokenPart.Frame:
                    Draw(drawingContext, TokenEffects.Frame, TokenGeometry.Cell);
                    break;
                case TokenPart.GoldenFrame:
                    Draw(drawingContext, TokenEffects.GoldenFrame, TokenGeometry.Cell);
                    break;
                case TokenPart.RebornRing:
                    Draw(drawingContext, TokenEffects.Reborn, TokenGeometry.Cell);
                    break;
                case TokenPart.ShieldBubble:
                    Draw(drawingContext, TokenEffects.DivineShield, TokenGeometry.Cell);
                    break;
                case TokenPart.WindGusts:
                    DrawWind(drawingContext, Gust);
                    break;
                case TokenPart.MegaGusts:
                    DrawWind(drawingContext, Gust);
                    DrawWind(drawingContext, Streak);
                    break;
                case TokenPart.TierShield:
                    Draw(drawingContext, TokenEffects.Tier(minion.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(drawingContext, TokenEffects.Attack, TokenGeometry.Attack);
                    DrawNumber(drawingContext, minion.AttackText, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(drawingContext, TokenEffects.Health, TokenGeometry.Health);
                    DrawNumber(drawingContext, minion.HealthText, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(drawingContext, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }
    }

    private static void Draw(DrawingContext dc, ImageSource picture, TokenBox box) =>
        dc.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));

    /// <summary>A gust on a faint halo of its own colour, with an Ink edge, so it reads over any portrait.</summary>
    private void DrawWind(DrawingContext dc, Geometry wind)
    {
        var air = TryFindResource("KeywordWindfury") as Brush ?? Brushes.White;
        var edge = TryFindResource("Ink") as Brush ?? Outline;
        dc.PushOpacity(0.35);
        dc.DrawGeometry(null, new Pen(air, 3.2) { LineJoin = PenLineJoin.Round }, wind);
        dc.Pop();
        // Air, not a blade: a little of the portrait shows through, the edge thin.
        dc.PushOpacity(0.8);
        dc.DrawGeometry(air, new Pen(edge, 0.8) { LineJoin = PenLineJoin.Round }, wind);
        dc.Pop();
    }

    /// <summary>
    /// Builds the numbers of <paramref name="board"/> ahead of the first hover (the panel calls it while hidden): the first
    /// drawn number also loads the font face, a few milliseconds of the first hover otherwise.
    /// </summary>
    public static void Prepare(FrameworkElement owner, IEnumerable<LobbyMinion> board)
    {
        foreach (var minion in board)
        {
            NumberOf(owner, minion.AttackText);
            NumberOf(owner, minion.HealthText);
        }
    }

    private static Geometry NumberOf(FrameworkElement owner, string text)
    {
        var family = owner.TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family;
        if (!Numbers.TryGetValue((family, text), out var glyphs))
        {
            if (Numbers.Count >= 512)
            {
                Numbers.Clear();
            }

            glyphs = Numbers[(family, text)] = Number(family, text, VisualTreeHelper.GetDpi(owner).PixelsPerDip);
        }

        return glyphs;
    }

    private void DrawNumber(DrawingContext dc, string text, (double X, double Y) centre)
    {
        var glyphs = NumberOf(this, text);
        dc.PushTransform(new TranslateTransform(centre.X, centre.Y));
        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        dc.DrawGeometry(null, NumberPen, glyphs);
        dc.DrawGeometry(Brushes.White, null, glyphs);
        dc.Pop();
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry Number(FontFamily family, string text, double pixelsPerDip)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.ExtraBold, FontStretches.Normal), TokenGeometry.NumberSize(text), Brushes.White, pixelsPerDip);
        var glyphs = number.BuildGeometry(default);
        var bounds = glyphs.Bounds;
        if (!bounds.IsEmpty)
        {
            var scale = Math.Min(1, TokenGeometry.NumberMaxWidth / bounds.Width);
            var place = new TransformGroup();
            place.Children.Add(new TranslateTransform(-(bounds.Left + (bounds.Width / 2)), -(bounds.Top + (bounds.Height / 2))));
            place.Children.Add(new ScaleTransform(scale, scale));
            glyphs.Transform = place;
        }

        return Frozen(glyphs);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
