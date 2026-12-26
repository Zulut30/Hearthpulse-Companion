using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>What every card list under an element shares: its look, its width, the side it stands at, the height it has. Same as the Avalonia CardList.</summary>
public static class CardList
{
    /// <summary>The look the player chose (<see cref="AppSettings.DeckStyle"/>).</summary>
    public static readonly DependencyProperty LookProperty = DependencyProperty.RegisterAttached("Look", typeof(DeckStyle), typeof(CardList),
        new FrameworkPropertyMetadata(DeckStyle.List, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The list is at the screen's left edge, so its capsules are round on the right.</summary>
    public static readonly DependencyProperty LeftProperty = DependencyProperty.RegisterAttached("Left", typeof(bool), typeof(CardList),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The height the rows under a <see cref="RowScroll"/> have to stand in.</summary>
    internal static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(double), typeof(CardList),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The width of a list at the screen's edge (<see cref="CardRowLayout.WidthAt"/>).</summary>
    public static readonly DependencyProperty AcrossProperty = DependencyProperty.RegisterAttached("Across", typeof(double), typeof(CardList),
        new FrameworkPropertyMetadata(CardRowLayout.Width, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The margin of a sheet under its token: aside of what stands under it, while the token stays (the Graveyard).</summary>
    public static readonly DependencyProperty AsideProperty = DependencyProperty.RegisterAttached("Aside", typeof(Thickness), typeof(CardList),
        new FrameworkPropertyMetadata(new Thickness(0, 8, 0, 0), FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The list is too narrow for a portrait beside its name (<see cref="CardRowLayout.IsNarrow"/>).</summary>
    public static readonly DependencyProperty NarrowProperty = DependencyProperty.RegisterAttached("Narrow", typeof(bool), typeof(CardList),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The strip End Turn takes from the rows under a <see cref="RowScroll"/>.</summary>
    internal static readonly DependencyProperty HoleProperty = DependencyProperty.RegisterAttached("Hole", typeof(RowHole), typeof(CardList),
        new FrameworkPropertyMetadata(default(RowHole), FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>How far the rows under a <see cref="RowScroll"/> are scrolled.</summary>
    internal static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(CardList),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.Inherits));

    public static double GetAcross(DependencyObject d) => (double)d.GetValue(AcrossProperty);

    public static void SetAcross(DependencyObject d, double value)
    {
        d.SetValue(AcrossProperty, value);
        d.SetValue(NarrowProperty, CardRowLayout.IsNarrow(value));
    }

    public static Thickness GetAside(DependencyObject d) => (Thickness)d.GetValue(AsideProperty);

    public static void SetAside(DependencyObject d, Thickness value) => d.SetValue(AsideProperty, value);

    public static bool GetNarrow(DependencyObject d) => (bool)d.GetValue(NarrowProperty);

    public static void SetNarrow(DependencyObject d, bool value) => d.SetValue(NarrowProperty, value);

    public static DeckStyle GetLook(DependencyObject d) => (DeckStyle)d.GetValue(LookProperty);

    public static void SetLook(DependencyObject d, DeckStyle value) => d.SetValue(LookProperty, value);

    public static bool GetLeft(DependencyObject d) => (bool)d.GetValue(LeftProperty);

    public static void SetLeft(DependencyObject d, bool value) => d.SetValue(LeftProperty, value);
}

/// <summary>
/// The scroll box of a card list: tells the rows how much height they have before they ask for more, and how far the
/// player scrolled. It takes the mouse only while it has something to scroll. Same as the Avalonia RowScroll.
/// </summary>
public sealed class RowScroll : ScrollViewer
{
    /// <summary>The rows inside, once they are made.</summary>
    internal RowStack? Stack => field ??= Find(this);

    private static RowStack? Find(DependencyObject from)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if ((child as RowStack ?? Find(child)) is { } stack)
            {
                return stack;
            }
        }

        return null;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        SetValue(CardList.RoomProperty, constraint.Height);
        return base.MeasureOverride(constraint);
    }

    protected override void OnScrollChanged(ScrollChangedEventArgs e)
    {
        base.OnScrollChanged(e);
        SetValue(CardList.OffsetProperty, VerticalOffset);
        OverlayHit.SetInteractive(this, ScrollableHeight > 0.5);
    }
}

/// <summary>
/// The rows of a card list one under another, all of one height: the look's own, or less when a long deck would not fit,
/// and round End Turn when it is in the way (<see cref="CardRowLayout.Around"/>). Same as the Avalonia RowStack.
/// </summary>
public sealed class RowStack : Panel
{
    private RowSpread _spread;

    /// <summary>The height of the rows as last laid out.</summary>
    internal double RowHeight => _spread.Row;

    /// <inheritdoc cref="RowSpread.AboveEnd"/>
    internal double? AboveEnd => _spread.AboveEnd;

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CardList.LookProperty || e.Property == CardList.RoomProperty || e.Property == CardList.HoleProperty || e.Property == MovablePanel.CompactProperty)
        {
            InvalidateMeasure();
        }
        else if (e.Property == CardList.OffsetProperty && _spread.Places < _spread.Count)
        {
            InvalidateArrange();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _spread = CardRowLayout.Around(CardList.GetLook(this), MovablePanel.GetCompact(this), InternalChildren.Count, (double)GetValue(CardList.RoomProperty),
            (RowHole)GetValue(CardList.HoleProperty));
        var width = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, _spread.Row));
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, _spread.Total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var offset = (double)GetValue(CardList.OffsetProperty);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var top = _spread.Top(i, offset);
            InternalChildren[i].Arrange(new Rect(0, top ?? 0, finalSize.Width, top is null ? 0 : _spread.Row));
        }

        return finalSize;
    }
}
