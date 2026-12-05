using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A Battlegrounds minion as the game draws it on the board: every part of <see cref="TokenGeometry.PartsOf"/>, Taunt's
/// shield and the portrait included, in units of the 88 x 120 cell scaled to the control's height (any size of that
/// aspect). The portrait comes composed from <see cref="TokenPortraits"/>; until CardArt has the art the slot is
/// <c>Surface4</c>, and the token draws again when it arrives. The numbers use the display font, not the game's licensed
/// one, in the <c>KeywordStat*</c> colours of their <see cref="StatTone"/>. Not hit-test visible: the cell that holds it
/// carries the tooltip, the card preview and the accessible name. Same as the WPF MinionToken.
/// </summary>
public sealed class MinionToken : Control
{
    public static readonly StyledProperty<MinionFace?> FaceProperty = AvaloniaProperty.Register<MinionToken, MinionFace?>(nameof(Face));

    private static readonly Geometry Gust = Geometry.Parse(TokenGeometry.WindGust);
    private static readonly Geometry Streak = Geometry.Parse(TokenGeometry.WindStreak);
    private static readonly RenderOptions Sharp = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry?> Numbers = [];

    /// <summary>The card whose art this token waits for, so a redraw meanwhile does not ask again.</summary>
    private string? _awaiting;

    /// <summary>The art CardArt holds in memory for a card; a test may stand in for it.</summary>
    internal static Func<string, Bitmap?> ArtInMemory { get; set; } = static cardId => CardArt.TryGetCached(ArtKind.Portrait, cardId, out var art) ? art : null;

    /// <summary>The card's art once CardArt has loaded it; a test may stand in for it.</summary>
    internal static Func<string, Task<Bitmap?>> ArtArrival { get; set; } = static cardId => CardArt.GetAsync(ArtKind.Portrait, cardId);

    static MinionToken()
    {
        AffectsRender<MinionToken>(FaceProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<MinionToken>(false);
    }

    public MinionFace? Face { get => GetValue(FaceProperty); set => SetValue(FaceProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = !double.IsNaN(Height) ? Height
            : !double.IsNaN(Width) ? Width * TokenGeometry.Height / TokenGeometry.Width
            : TokenGeometry.Height;
        return new(height * TokenGeometry.Width / TokenGeometry.Height, height);
    }

    public override void Render(DrawingContext context)
    {
        if (Face is not { Shown: true } face || Bounds.Height <= 0)
        {
            return;
        }

        var scale = Bounds.Height / TokenGeometry.Height;
        using var place = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation((Bounds.Width - (TokenGeometry.Width * scale)) / 2, 0));
        var outline = new ImmutablePen(Find<IBrush>(TokenGeometry.OutlineKey)?.ToImmutable() ?? Brushes.Transparent, TokenGeometry.NumberOutlineAt(scale), lineJoin: PenLineJoin.Round);
        foreach (var part in TokenGeometry.PartsOf(face))
        {
            switch (part)
            {
                case TokenPart.TauntShield:
                    Draw(context, TokenEffects.Taunt, TokenGeometry.Cell);
                    break;
                case TokenPart.Portrait:
                    DrawPortrait(context, face);
                    break;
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
                case TokenPart.DeathrattleMark:
                    Draw(context, TokenEffects.Deathrattle, TokenGeometry.Deathrattle);
                    break;
                case TokenPart.TierShield:
                    Draw(context, TokenEffects.Tier(face.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(context, TokenEffects.Attack, TokenGeometry.Attack);
                    DrawNumber(context, StatNumber.Short(face.Attack), face.AttackTone, outline, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(context, TokenEffects.Health, TokenGeometry.Health);
                    DrawNumber(context, StatNumber.Short(face.Health), face.HealthTone, outline, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(context, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }
    }

    /// <summary>The game's pictures with the high-quality filter; the portrait keeps the default one (see DrawPortrait).</summary>
    private static void Draw(DrawingContext context, IImage picture, TokenBox box)
    {
        using (context.PushRenderOptions(Sharp))
        {
            context.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));
        }
    }

    private T? Find<T>(string key)
        where T : class =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as T : null;

    /// <summary>
    /// The composed portrait, with the default filter (the high-quality one softened the art at the overlay's scale 0.7);
    /// while CardArt has no art for the card, the slot in <c>Surface4</c>, and the art asked for.
    /// </summary>
    private void DrawPortrait(DrawingContext context, MinionFace face)
    {
        var box = TokenGeometry.PortraitBox(face.Golden);
        var rect = new Rect(box.X, box.Y, box.Width, box.Height);
        if (!TokenPortraits.TryGet(face.CardId, face.Golden, out var portrait) && ArtInMemory(face.CardId) is { } art)
        {
            portrait = TokenPortraits.For(face.CardId, face.Golden, art);
        }

        if (portrait is not null)
        {
            context.DrawImage(portrait, rect);
            return;
        }

        using (context.PushOpacityMask(TokenPortraits.MaskOf(face.Golden), rect))
        {
            context.FillRectangle(Find<IBrush>("Surface4") ?? Brushes.Transparent, rect);
        }

        if (_awaiting != face.CardId)
        {
            _awaiting = face.CardId;
            AwaitArtAsync(face.CardId).Forget("Token art");
        }
    }

    private async Task AwaitArtAsync(string cardId)
    {
        var art = await ArtArrival(cardId);
        if (_awaiting == cardId)
        {
            _awaiting = null;
        }

        if (art is not null && Face?.CardId == cardId)
        {
            // Posted: art already on disk completes the task at once, inside the render pass that asked for it.
            Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Background);
        }
    }

    /// <summary>A gust on a faint halo of its own colour, with an Ink edge, so it reads over any portrait.</summary>
    private void DrawWind(DrawingContext context, Geometry wind)
    {
        var air = Find<IBrush>("KeywordWindfury") ?? Brushes.Transparent;
        var edge = Find<IBrush>("Ink") ?? Brushes.Transparent;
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

    /// <summary>
    /// Builds the numbers of <paramref name="faces"/> ahead of the first draw (a hidden panel calls it): the first drawn
    /// number also loads the font face, a few milliseconds of the first hover otherwise.
    /// </summary>
    public static void Prepare(Control owner, IEnumerable<MinionFace> faces)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(faces);
        foreach (var face in faces)
        {
            NumberOf(owner, StatNumber.Short(face.Attack));
            NumberOf(owner, StatNumber.Short(face.Health));
        }
    }

    private static Geometry? NumberOf(Control owner, string text)
    {
        var family = owner.TryFindResource("DisplayFont", owner.ActualThemeVariant, out var value) && value is FontFamily font ? font : FontFamily.Default;
        if (!Numbers.TryGetValue((family, text), out var glyphs))
        {
            if (Numbers.Count >= 512)
            {
                Numbers.Clear();
            }

            glyphs = Numbers[(family, text)] = Number(family, text);
        }

        return glyphs;
    }

    private void DrawNumber(DrawingContext context, string text, StatTone tone, IPen outline, (double X, double Y) centre)
    {
        if (NumberOf(this, text) is not { } glyphs)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateTranslation(centre.X, centre.Y)))
        {
            // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
            context.DrawGeometry(null, outline, glyphs);
            context.DrawGeometry(Find<IBrush>(TokenGeometry.BrushKey(tone)) ?? Brushes.Transparent, null, glyphs);
        }
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry? Number(FontFamily family, string text)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, FontWeight.ExtraBold), TokenGeometry.NumberSize(text), Brushes.Black);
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
