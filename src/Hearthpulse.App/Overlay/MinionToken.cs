using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A Battlegrounds minion as the game draws it on the board: every part of <see cref="TokenGeometry.PartsOf"/>, Taunt's
/// shield and the portrait included, in units of the 88 x 120 cell scaled to the element's height (any size of that
/// aspect). The portrait comes composed from <see cref="TokenPortraits"/>; until CardArt has the art the slot is
/// <c>Surface4</c>, and the token draws again when it arrives. The numbers use the display font, not the game's licensed
/// one, in the <c>KeywordStat*</c> colours of their <see cref="StatTone"/>. Not hit-test visible: the cell that holds it
/// carries the tooltip, the card preview and the accessible name. Same as the Avalonia MinionToken.
/// </summary>
public sealed class MinionToken : FrameworkElement
{
    public static readonly DependencyProperty FaceProperty = DependencyProperty.Register(
        nameof(Face), typeof(MinionFace), typeof(MinionToken),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Geometry Gust = Frozen(Geometry.Parse(TokenGeometry.WindGust));
    private static readonly Geometry Streak = Frozen(Geometry.Parse(TokenGeometry.WindStreak));

    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry> Numbers = [];

    /// <summary>The card whose art this token waits for, so a redraw meanwhile does not ask again.</summary>
    private string? _awaiting;

    /// <summary>The art CardArt holds in memory for a card; a test may stand in for it.</summary>
    internal static Func<string, ImageSource?> ArtInMemory { get; set; } = static cardId => CardArt.TryGetCached(ArtKind.Portrait, cardId, out var art) ? art : null;

    /// <summary>The card's art once CardArt has loaded it; a test may stand in for it.</summary>
    internal static Func<string, Task<ImageSource?>> ArtArrival { get; set; } = static cardId => CardArt.GetAsync(ArtKind.Portrait, cardId);

    public MinionToken()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        IsHitTestVisible = false;
    }

    public MinionFace? Face { get => (MinionFace?)GetValue(FaceProperty); set => SetValue(FaceProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = !double.IsNaN(Height) ? Height
            : !double.IsNaN(Width) ? Width * TokenGeometry.Height / TokenGeometry.Width
            : TokenGeometry.Height;
        return new(height * TokenGeometry.Width / TokenGeometry.Height, height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Face is not { Shown: true } face || ActualHeight <= 0)
        {
            return;
        }

        var scale = ActualHeight / TokenGeometry.Height;
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - (TokenGeometry.Width * scale)) / 2, 0));
        var outline = new Pen(Brush(TokenGeometry.OutlineKey), TokenGeometry.NumberOutlineAt(scale)) { LineJoin = PenLineJoin.Round };
        outline.Freeze();
        foreach (var part in TokenGeometry.PartsOf(face))
        {
            switch (part)
            {
                case TokenPart.TauntShield:
                    Draw(drawingContext, TokenEffects.Taunt, TokenGeometry.Cell);
                    break;
                case TokenPart.Portrait:
                    DrawPortrait(drawingContext, face);
                    break;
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
                case TokenPart.DeathrattleMark:
                    Draw(drawingContext, TokenEffects.Deathrattle, TokenGeometry.Deathrattle);
                    break;
                case TokenPart.TierShield:
                    Draw(drawingContext, TokenEffects.Tier(face.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(drawingContext, TokenEffects.Attack, TokenGeometry.Attack);
                    DrawNumber(drawingContext, StatNumber.Short(face.Attack), face.AttackTone, outline, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(drawingContext, TokenEffects.Health, TokenGeometry.Health);
                    DrawNumber(drawingContext, StatNumber.Short(face.Health), face.HealthTone, outline, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(drawingContext, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }

        drawingContext.Pop();
    }

    private static void Draw(DrawingContext dc, ImageSource picture, TokenBox box) =>
        dc.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Transparent;

    /// <summary>The composed portrait; while CardArt has no art for the card, the slot in <c>Surface4</c>, and the art asked for.</summary>
    private void DrawPortrait(DrawingContext dc, MinionFace face)
    {
        if (!TokenPortraits.TryGet(face.CardId, face.Golden, out var portrait) && ArtInMemory(face.CardId) is { } art)
        {
            portrait = TokenPortraits.For(face.CardId, face.Golden, art);
        }

        if (portrait is not null)
        {
            dc.DrawDrawing(portrait);
            return;
        }

        var box = TokenGeometry.PortraitBox(face.Golden);
        dc.PushOpacityMask(TokenPortraits.MaskOf(face.Golden));
        dc.DrawRectangle(Brush("Surface4"), null, new Rect(box.X, box.Y, box.Width, box.Height));
        dc.Pop();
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
            _ = Dispatcher.InvokeAsync(InvalidateVisual, DispatcherPriority.Background);
        }
    }

    /// <summary>A gust on a faint halo of its own colour, with an Ink edge, so it reads over any portrait.</summary>
    private void DrawWind(DrawingContext dc, Geometry wind)
    {
        var air = Brush("KeywordWindfury");
        var edge = Brush("Ink");
        dc.PushOpacity(0.35);
        dc.DrawGeometry(null, new Pen(air, 3.2) { LineJoin = PenLineJoin.Round }, wind);
        dc.Pop();
        // Air, not a blade: a little of the portrait shows through, the edge thin.
        dc.PushOpacity(0.8);
        dc.DrawGeometry(air, new Pen(edge, 0.8) { LineJoin = PenLineJoin.Round }, wind);
        dc.Pop();
    }

    /// <summary>
    /// Builds the numbers of <paramref name="faces"/> ahead of the first draw (a hidden panel calls it): the first drawn
    /// number also loads the font face, a few milliseconds of the first hover otherwise.
    /// </summary>
    public static void Prepare(FrameworkElement owner, IEnumerable<MinionFace> faces)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(faces);
        foreach (var face in faces)
        {
            NumberOf(owner, StatNumber.Short(face.Attack));
            NumberOf(owner, StatNumber.Short(face.Health));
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

    private void DrawNumber(DrawingContext dc, string text, StatTone tone, Pen outline, (double X, double Y) centre)
    {
        var glyphs = NumberOf(this, text);
        dc.PushTransform(new TranslateTransform(centre.X, centre.Y));
        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        dc.DrawGeometry(null, outline, glyphs);
        dc.DrawGeometry(Brush(TokenGeometry.BrushKey(tone)), null, glyphs);
        dc.Pop();
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry Number(FontFamily family, string text, double pixelsPerDip)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.ExtraBold, FontStretches.Normal), TokenGeometry.NumberSize(text), Brushes.Black, pixelsPerDip);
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
