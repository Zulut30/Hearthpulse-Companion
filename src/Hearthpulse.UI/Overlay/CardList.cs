using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core;

namespace Hearthpulse.UI.Overlay;

/// <summary>What every card list under a control shares: its look, short rows, the side it stands at, the height it has. Same as the WPF CardList.</summary>
public static class CardList
{
    /// <summary>The look the player chose (<see cref="AppSettings.DeckStyle"/>).</summary>
    public static readonly AttachedProperty<DeckStyle> LookProperty = AvaloniaProperty.RegisterAttached<Control, DeckStyle>("Look", typeof(CardList), DeckStyle.List, inherits: true);

    /// <summary>Short rows without art (WPF: <c>MovablePanel.Compact</c>).</summary>
    public static readonly AttachedProperty<bool> CompactProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Compact", typeof(CardList), inherits: true);

    /// <summary>The list is at the screen's left edge, so its capsules are round on the right.</summary>
    public static readonly AttachedProperty<bool> LeftProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Left", typeof(CardList), inherits: true);

    /// <summary>The height the rows under a <see cref="RowScroll"/> have to stand in.</summary>
    internal static readonly AttachedProperty<double> RoomProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("Room", typeof(CardList), double.PositiveInfinity, inherits: true);

    /// <summary>The width of a list at the screen's edge (<see cref="CardRowLayout.WidthAt"/>).</summary>
    public static readonly AttachedProperty<double> AcrossProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("Across", typeof(CardList), CardRowLayout.Width, inherits: true);

    /// <summary>The margin of a sheet under its token: aside of what stands under it, while the token stays (the Graveyard).</summary>
    public static readonly AttachedProperty<Thickness> AsideProperty =
        AvaloniaProperty.RegisterAttached<Control, Thickness>("Aside", typeof(CardList), new Thickness(0, 8, 0, 0), inherits: true);

    /// <summary>The list is too narrow for a portrait beside its name (<see cref="CardRowLayout.IsNarrow"/>).</summary>
    public static readonly AttachedProperty<bool> NarrowProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Narrow", typeof(CardList), inherits: true);

    /// <summary>The strip End Turn takes from the rows under a <see cref="RowScroll"/>.</summary>
    internal static readonly AttachedProperty<RowHole> HoleProperty = AvaloniaProperty.RegisterAttached<Control, RowHole>("Hole", typeof(CardList), inherits: true);

    /// <summary>How far the rows under a <see cref="RowScroll"/> are scrolled.</summary>
    internal static readonly AttachedProperty<double> OffsetProperty = AvaloniaProperty.RegisterAttached<Control, double>("Offset", typeof(CardList), inherits: true);

    public static double GetAcross(Control c) => c.GetValue(AcrossProperty);

    public static void SetAcross(Control c, double value)
    {
        c.SetValue(AcrossProperty, value);
        c.SetValue(NarrowProperty, CardRowLayout.IsNarrow(value));
    }

    public static Thickness GetAside(Control c) => c.GetValue(AsideProperty);

    public static void SetAside(Control c, Thickness value) => c.SetValue(AsideProperty, value);

    public static bool GetNarrow(Control c) => c.GetValue(NarrowProperty);

    public static void SetNarrow(Control c, bool value) => c.SetValue(NarrowProperty, value);

    public static DeckStyle GetLook(Control c) => c.GetValue(LookProperty);

    public static void SetLook(Control c, DeckStyle value) => c.SetValue(LookProperty, value);

    public static bool GetCompact(Control c) => c.GetValue(CompactProperty);

    public static void SetCompact(Control c, bool value) => c.SetValue(CompactProperty, value);

    public static bool GetLeft(Control c) => c.GetValue(LeftProperty);

    public static void SetLeft(Control c, bool value) => c.SetValue(LeftProperty, value);
}

/// <summary>
/// The scroll box of a card list: tells the rows how much height they have before they ask for more, and how far the
/// player scrolled. It takes the mouse only while it has something to scroll. Same as the WPF RowScroll.
/// </summary>
public sealed class RowScroll : ScrollViewer
{
    /// <summary>The rows inside, once they are made.</summary>
    internal RowStack? Stack => field ??= this.GetVisualDescendants().OfType<RowStack>().FirstOrDefault();

    static RowScroll()
    {
        OffsetProperty.Changed.AddClassHandler<RowScroll>((scroll, _) => scroll.SetValue(CardList.OffsetProperty, scroll.Offset.Y));
        ExtentProperty.Changed.AddClassHandler<RowScroll>((scroll, _) => scroll.TakeMouse());
        ViewportProperty.Changed.AddClassHandler<RowScroll>((scroll, _) => scroll.TakeMouse());
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    protected override Size MeasureOverride(Size availableSize)
    {
        SetValue(CardList.RoomProperty, availableSize.Height);
        return base.MeasureOverride(availableSize);
    }

    private void TakeMouse() => OverlayHit.SetInteractive(this, Extent.Height - Viewport.Height > 0.5);
}

/// <summary>
/// The rows of a card list one under another, all of one height: the look's own, or less when a long deck would not fit,
/// and round End Turn when it is in the way (<see cref="CardRowLayout.Around"/>). Same as the WPF RowStack.
/// </summary>
public sealed class RowStack : Panel
{
    private RowSpread _spread;

    static RowStack()
    {
        AffectsMeasure<RowStack>(CardList.LookProperty, CardList.CompactProperty, CardList.RoomProperty, CardList.HoleProperty);
        AffectsArrange<RowStack>(CardList.OffsetProperty);
    }

    /// <summary>The height of the rows as last laid out.</summary>
    internal double RowHeight => _spread.Row;

    /// <inheritdoc cref="RowSpread.AboveEnd"/>
    internal double? AboveEnd => _spread.AboveEnd;

    protected override Size MeasureOverride(Size availableSize)
    {
        _spread = CardRowLayout.Around(CardList.GetLook(this), CardList.GetCompact(this), Children.Count, GetValue(CardList.RoomProperty),
            GetValue(CardList.HoleProperty));
        var width = 0d;
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, _spread.Row));
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, _spread.Total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var offset = GetValue(CardList.OffsetProperty);
        for (var i = 0; i < Children.Count; i++)
        {
            var top = _spread.Top(i, offset);
            Children[i].Arrange(new Rect(0, top ?? 0, finalSize.Width, top is null ? 0 : _spread.Row));
        }

        return finalSize;
    }
}
