using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// One card of an overlay list drawn by one control: cost, name over the art, copies, rarity, in the look around it
/// (<see cref="CardList.LookProperty"/>, geometry in <see cref="CardRowLayout"/>). The name is always whole. A row whose
/// copies moved lights once when motion is on; at rest nothing runs. Same as the WPF CardRow.
/// </summary>
public sealed class CardRow : Control
{
    public static readonly StyledProperty<ICardRow?> RowProperty = AvaloniaProperty.Register<CardRow, ICardRow?>(nameof(Row));

    /// <summary>The room of the sign before the name of a card made during the game.</summary>
    private const double CreatedMark = 14;

    private readonly TokenArt _art;
    private Border? _flash;
    private CancellationTokenSource? _fade;

    static CardRow()
    {
        AffectsRender<CardRow>(RowProperty, CardList.LookProperty, CardList.LeftProperty, CardList.CompactProperty);
        IsPointerOverProperty.Changed.AddClassHandler<CardRow>((row, _) => row.Lit = row.IsPointerOver);
        RowProperty.Changed.AddClassHandler<CardRow>((row, _) => row.OnRow(row.Row));
    }

    public CardRow()
    {
        _art = new(this, cardId => Row?.CardId == cardId, ArtKind.Tile);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        OverlayHit.SetHover(this, true);
        ClipToBounds = true;
    }

    public ICardRow? Row { get => GetValue(RowProperty); set => SetValue(RowProperty, value); }

    /// <summary>The row is under the mouse: it gets an edge.</summary>
    internal bool Lit
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>The name as last drawn: its lines and size.</summary>
    internal (string First, string Second, double Size) DrawnName { get; private set; }

    private void OnRow(ICardRow? row)
    {
        CardPreview.SetCardId(this, row?.CardId);
        CardPreview.SetCaption(this, row?.Tip);
        PutOutFlash();
        if (row is { Changed: true } && Motion.On)
        {
            FlashAsync().Forget("Card row flash");
        }
    }

    /// <summary>A wash over the row that fades by itself, so the row is not drawn again while it does.</summary>
    private async Task FlashAsync()
    {
        var flash = new Border { Background = MedalPainter.Brush(this, "AccentSoft"), BorderBrush = MedalPainter.Brush(this, "AccentLine"), BorderThickness = new Thickness(1), IsHitTestVisible = false };
        _flash = flash;
        _fade = new CancellationTokenSource();
        VisualChildren.Add(flash);
        InvalidateMeasure();
        await Motion.FadeAsync(flash, 1, 0, CardRowLayout.Flash, _fade.Token);
        if (_flash == flash)
        {
            PutOutFlash();
        }
    }

    private void PutOutFlash()
    {
        _fade?.Cancel();
        _fade = null;
        if (_flash is { } flash)
        {
            VisualChildren.Remove(flash);
            _flash = null;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        PutOutFlash();
        base.OnDetachedFromVisualTree(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() =>
        new MedalPainter.NamedPeer(this, () => Row is not { } row ? string.Empty : CardRowLayout.CountText(row, DeckStyle.List) is { Length: > 0 } count ? $"{row.Name}, {count}" : row.Name);

    protected override Size MeasureOverride(Size availableSize)
    {
        _flash?.Measure(availableSize);
        return new(double.IsInfinity(availableSize.Width) ? CardRowLayout.Width : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? CardRowLayout.Height(CardList.GetLook(this), CardList.GetCompact(this)) : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _flash?.Arrange(new Rect(finalSize));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var dc = context;
        if (Row is not { } row || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var look = CardList.GetLook(this);
        var left = CardList.GetLeft(this);
        var countText = CardRowLayout.CountText(row, look);
        var ink = MedalPainter.Brush(this, CardRowLayout.InkKey(row, look));
        var plan = CardRowLayout.Plan(look, left, Bounds.Width, Bounds.Height, TextWidth(countText, 15), TextWidth(row.Note, 12), CardRowLayout.HasGem(row, look));
        var nameEnd = SetName(row, plan, ink);
        if (look == DeckStyle.List)
        {
            plan = plan.ArtAfter(nameEnd);
        }

        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);

        var capsule = look == DeckStyle.Capsules;
        var shape = capsule ? Capsule(bounds, left) : bounds;
        var radius = capsule ? shape.Height / 2 : 0;
        var bare = look == DeckStyle.Tiles;
        if (bare)
        {
            // Nothing behind a tile but the game; a wash no eye sees keeps its whole width under the mouse, at the overlay's least opacity too
            using (dc.PushOpacity(0.015))
            {
                dc.DrawRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, bounds);
            }
        }

        using (dc.PushOpacity(bare && row.Gone ? CardRowLayout.GoneTile : 1))
        {
            using (dc.PushClip(new RoundedRect(shape, radius)))
            {
                if (!bare)
                {
                    dc.DrawRectangle(MedalPainter.Brush(this, "Row"), null, bounds);
                }

                DrawArt(dc, row, plan, bare);
            }

            DrawParts(dc, row, look, plan, ink, countText);
        }

        DrawEdge(dc, row, look, shape, radius);
    }

    private void DrawParts(DrawingContext dc, ICardRow row, DeckStyle look, in CardRowPlan plan, IBrush ink, string countText)
    {
        var bare = look == DeckStyle.Tiles;

        if (look == DeckStyle.List)
        {
            dc.DrawRectangle(MedalPainter.Brush(this, "Surface3"), null, new Rect(plan.Count.X, plan.Count.Y, plan.Count.Width, plan.Count.Height));
        }

        using (dc.PushOpacity(row.Gone && !bare ? 0.4 : 1))
        {
            if (plan.Bar > 0)
            {
                dc.DrawRectangle(MedalPainter.Brush(this, CardRowLayout.RarityKey(row)), null, new Rect(0, 0, plan.Bar, Bounds.Height));
            }

            ManaCost.Draw(dc, this, row.Cost.ToString(CultureInfo.CurrentCulture), plan.CostX, (Bounds.Height - plan.CostSize) / 2, plan.CostSize);
            DrawGem(dc, row, plan);
        }

        DrawName(dc, row, plan, ink, bare);
        if (countText.Length > 0)
        {
            var box = new Rect(plan.Count.X, plan.Count.Y, plan.Count.Width, plan.Count.Height);
            if (look != DeckStyle.List)
            {
                dc.DrawRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, box, 4, 4);
            }

            MedalPainter.DrawText(this, dc, countText, countText.Length > 2 ? plan.CountSize * 0.75 : plan.CountSize, ink, new Point(box.X + (box.Width / 2), Bounds.Height / 2));
        }

        if (row.Note.Length > 0)
        {
            var note = MedalPainter.Text(this, row.Note, 12, MedalPainter.Brush(this, row.NoteKey));
            if (look != DeckStyle.List)
            {
                var high = Math.Max(note.Height, plan.Count.Height);
                var plate = new Rect(plan.NoteRight - note.Width - CardRowLayout.NotePad, (Bounds.Height - high) / 2, note.Width + (2 * CardRowLayout.NotePad), high);
                dc.DrawRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, plate, 4, 4);
            }

            dc.DrawText(note, new Point(plan.NoteRight - note.Width, (Bounds.Height - note.Height) / 2));
        }
    }

    /// <summary>The capsule runs off the screen's edge: only its inner end is round.</summary>
    private static Rect Capsule(Rect bounds, bool left)
    {
        var edge = CardRowLayout.CapsuleEdge;
        return new Rect(left ? -bounds.Height : edge, edge, bounds.Width + bounds.Height - edge, Math.Max(0, bounds.Height - (2 * edge)));
    }

    private double TextWidth(string text, double size) =>
        text.Length == 0 ? 0 : MedalPainter.Text(this, text, size, Brushes.Transparent).WidthIncludingTrailingWhitespace;

    private void DrawArt(DrawingContext dc, ICardRow row, in CardRowPlan plan, bool bare)
    {
        if (CardList.GetCompact(this) || plan.ArtWidth <= 0 || _art.Of(row.CardId) is not { } art)
        {
            return;
        }

        var box = new Rect(plan.ArtX, 0, plan.ArtWidth, Bounds.Height);
        // The middle of the art, as much of it as the box has the shape for
        var share = Math.Min(1, box.Width / box.Height * art.Size.Height / art.Size.Width);
        var tall = Math.Min(1, box.Height / box.Width * art.Size.Width / art.Size.Height);
        var part = new Rect(art.Size.Width * (1 - share) / 2, art.Size.Height * (1 - tall) / 2, art.Size.Width * share, art.Size.Height * tall);
        if (bare)
        {
            using (dc.PushOpacity(row.Gone ? 0.5 : row.Guess ? CardRowLayout.GuessArt : 1))
            using (dc.PushOpacityMask(ArtMask, box))
            {
                dc.DrawImage(art, part, box);
            }

            return;
        }

        using (dc.PushOpacity(row.Gone ? 0.22 : row.Guess ? CardRowLayout.GuessArt : 1))
        {
            dc.DrawImage(art, part, box);
        }

        // A hair wider than the art, so no line of it shows at its left edge
        dc.DrawRectangle(MedalPainter.Brush(this, "TileArtFade"), null, new Rect(box.X - 1, 0, box.Width + 1, box.Height));
    }

    /// <summary>A tile's art comes out of nothing at its left edge.</summary>
    private static readonly IBrush ArtMask = new LinearGradientBrush
    {
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.55), new GradientStop(Colors.Black, 1) },
    }.ToImmutable();

    private void DrawGem(DrawingContext dc, ICardRow row, in CardRowPlan plan)
    {
        if (plan.Gem <= 0)
        {
            return;
        }

        var side = plan.Gem;
        using var turned = dc.PushTransform(Matrix.CreateTranslation(-plan.GemX, -Bounds.Height / 2) * Matrix.CreateRotation(Math.PI / 4) * Matrix.CreateTranslation(plan.GemX, Bounds.Height / 2));
        dc.DrawRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, new Rect(plan.GemX - (side / 2) - 2, (Bounds.Height - side) / 2 - 2, side + 4, side + 4));
        dc.DrawRectangle(MedalPainter.Brush(this, CardRowLayout.RarityKey(row)), null, new Rect(plan.GemX - (side / 2), (Bounds.Height - side) / 2, side, side));
    }

    private static double NameStart(ICardRow row, in CardRowPlan plan) => plan.NameX + (row.Created ? CreatedMark : 0);

    /// <summary>Sets the name in its lines and size; returns where its longest line ends.</summary>
    private double SetName(ICardRow row, in CardRowPlan plan, IBrush ink)
    {
        var (start, size) = (NameStart(row, plan), plan.NameSize);
        DrawnName = CardRowLayout.SetName(row.Name, plan.NameX + plan.NameWidth - start, Bounds.Height, size, Measure);
        return start + (Math.Max(Measure(DrawnName.First), Measure(DrawnName.Second)) * DrawnName.Size / size);

        double Measure(string text) => text.Length == 0 ? 0 : NameText(text, size, ink).WidthIncludingTrailingWhitespace;
    }

    private void DrawName(DrawingContext dc, ICardRow row, in CardRowPlan plan, IBrush ink, bool bare)
    {
        var start = NameStart(row, plan);
        var (first, second, set) = DrawnName;
        var middle = Bounds.Height / 2;
        var half = second.Length > 0 ? set * CardRowLayout.LineHeight / 2 : 0;
        Line(first, middle - half);
        if (second.Length > 0)
        {
            Line(second, middle + half);
        }

        if (row.Created)
        {
            var mark = new FormattedText("\U000F0674", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(this.TryFindResource("IconFont", ActualThemeVariant, out var icons) && icons is FontFamily font ? font : TextElement.GetFontFamily(this)), 11,
                MedalPainter.Brush(this, "Accent"));
            var at = new Point(plan.NameX, middle - (mark.Height / 2));
            if (bare)
            {
                MedalPainter.DrawOutlined(this, dc, mark, MedalPainter.Brush(this, "Accent"), at);
            }
            else
            {
                dc.DrawText(mark, at);
            }
        }

        void Line(string text, double centre)
        {
            var laid = NameText(text, set, ink);
            var at = new Point(start, centre - (laid.Height / 2));
            if (bare)
            {
                MedalPainter.DrawOutlined(this, dc, laid, ink, at);
                return;
            }

            if (!row.Gone)
            {
                var shade = NameText(text, set, MedalPainter.Brush(this, "TileNameShadow"));
                foreach (var (x, y) in Around)
                {
                    dc.DrawText(shade, new Point(at.X + x, at.Y + y));
                }
            }

            dc.DrawText(laid, at);
        }
    }

    private static readonly (double X, double Y)[] Around = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

    private FormattedText NameText(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), size, brush);

    private void DrawEdge(DrawingContext dc, ICardRow row, DeckStyle look, Rect shape, double radius)
    {
        if (look != DeckStyle.Capsules)
        {
            if (Lit)
            {
                dc.DrawRectangle(null, Line("Accent", 2), shape.Deflate(1));
            }

            return;
        }

        var key = Lit ? "Text" : !row.Gone && row.Rarity is ("RARE" or "EPIC" or "LEGENDARY") ? CardRowLayout.RarityKey(row) : MedalLayout.PlateKey;
        var around = shape.Inflate(CardRowLayout.CapsuleEdge / 2);
        dc.DrawRectangle(null, Line(key, CardRowLayout.CapsuleEdge), around, radius + 1, radius + 1);
    }

    private Pen Line(string key, double thickness) => new(MedalPainter.Brush(this, key), thickness);
}
