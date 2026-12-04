using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// Draws the parts of <see cref="TokenGeometry.PartsOf"/> over a token's portrait, one element per token. The numbers use the
/// display font, not the game's licensed one. Same as the WPF MinionToken.
/// </summary>
public sealed class MinionToken : Control
{
    public static readonly StyledProperty<LobbyMinion?> MinionProperty = AvaloniaProperty.Register<MinionToken, LobbyMinion?>(nameof(Minion));

    private static readonly Geometry Gust = Geometry.Parse(TokenGeometry.WindGust);
    private static readonly Geometry Streak = Geometry.Parse(TokenGeometry.WindStreak);
    private static readonly ImmutableSolidColorBrush Outline = new(Color.FromRgb(0x05, 0x05, 0x08));
    private static readonly IPen NumberPen = new ImmutablePen(Outline, TokenGeometry.NumberOutline, lineJoin: PenLineJoin.Round);

    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry?> Numbers = [];

    static MinionToken()
    {
        AffectsRender<MinionToken>(MinionProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<MinionToken>(false);
    }

    public MinionToken() => RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);

    public LobbyMinion? Minion { get => GetValue(MinionProperty); set => SetValue(MinionProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(TokenGeometry.Width, TokenGeometry.Height);

    public override void Render(DrawingContext context)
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
                    Draw(context, TokenEffects.Stealth, TokenGeometry.Cell);
                    break;
                case TokenPart.Frame:
                    Draw(context, TokenEffects.Frame, TokenGeometry.Cell);
                    break;
                case TokenPart.GoldenFrame:
                    Draw(context, TokenEffects.GoldenFrame, TokenGeometry.Cell);
                    break;
                case TokenPart.RebornRing:
                    Draw(context, TokenEffects.Reborn, TokenGeometry.Cell);
                    break;
                case TokenPart.ShieldBubble:
                    Draw(context, TokenEffects.DivineShield, TokenGeometry.Cell);
                    break;
                case TokenPart.WindGusts:
                    DrawWind(context, Gust);
                    break;
                case TokenPart.MegaGusts:
                    DrawWind(context, Gust);
                    DrawWind(context, Streak);
                    break;
                case TokenPart.TierShield:
                    Draw(context, TokenEffects.Tier(minion.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(context, TokenEffects.Attack, TokenGeometry.Attack);
                    DrawNumber(context, minion.AttackText, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(context, TokenEffects.Health, TokenGeometry.Health);
                    DrawNumber(context, minion.HealthText, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(context, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }
    }

    private static void Draw(DrawingContext context, IImage picture, TokenBox box) =>
        context.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));

    private T? Find<T>(string key)
        where T : class =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as T : null;

    /// <summary>A gust on a faint halo of its own colour, with an Ink edge, so it reads over any portrait.</summary>
    private void DrawWind(DrawingContext context, Geometry wind)
    {
        var air = Find<IBrush>("KeywordWindfury") ?? Brushes.White;
        var edge = Find<IBrush>("Ink") ?? Outline;
        using (context.PushOpacity(0.35))
        {
            context.DrawGeometry(null, new Pen(air, 3.2, lineJoin: PenLineJoin.Round), wind);
        }

        // Air, not a blade: a little of the portrait shows through, the edge thin.
        using (context.PushOpacity(0.8))
        {
            context.DrawGeometry(air, new Pen(edge, 0.8, lineJoin: PenLineJoin.Round), wind);
        }
    }

    private void DrawNumber(DrawingContext context, string text, (double X, double Y) centre)
    {
        var family = Find<FontFamily>("DisplayFont") ?? FontFamily.Default;
        if (!Numbers.TryGetValue((family, text), out var glyphs))
        {
            if (Numbers.Count >= 512)
            {
                Numbers.Clear();
            }

            glyphs = Numbers[(family, text)] = Number(family, text);
        }

        if (glyphs is null)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateTranslation(centre.X, centre.Y)))
        {
            // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
            context.DrawGeometry(null, NumberPen, glyphs);
            context.DrawGeometry(Brushes.White, null, glyphs);
        }
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry? Number(FontFamily family, string text)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, FontWeight.ExtraBold), TokenGeometry.NumberSize(text), Brushes.White);
        if (number.BuildGeometry(default) is not { Bounds.Width: > 0 } glyphs)
        {
            return null;
        }

        var bounds = glyphs.Bounds;
        var scale = Math.Min(1, TokenGeometry.NumberMaxWidth / bounds.Width);
        glyphs.Transform = new MatrixTransform(Matrix.CreateTranslation(-bounds.Center.X, -bounds.Center.Y) * Matrix.CreateScale(scale, scale));
        return glyphs;
    }
}
