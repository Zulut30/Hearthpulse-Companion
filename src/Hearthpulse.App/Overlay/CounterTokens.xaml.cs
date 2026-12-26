using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The counters as tokens: the round art of what is counted and the number in a capsule. The name is on hover, what was
/// counted on a card a click opens. The player's, the opponent's (<see cref="Rival"/>) and the Battlegrounds counters
/// are the same tokens with their own list and commands. Same as the Avalonia CounterTokens.
/// </summary>
public partial class CounterTokens : UserControl
{
    public static readonly DependencyProperty ChipsProperty = DependencyProperty.Register(nameof(Chips), typeof(IReadOnlyList<CounterChip>), typeof(CounterTokens));

    public static readonly DependencyProperty OpenProperty = DependencyProperty.Register(nameof(Open), typeof(CounterChip), typeof(CounterTokens));

    public static readonly DependencyProperty ToggleProperty = DependencyProperty.Register(nameof(Toggle), typeof(ICommand), typeof(CounterTokens));

    public static readonly DependencyProperty HideProperty = DependencyProperty.Register(nameof(Hide), typeof(ICommand), typeof(CounterTokens));

    public static readonly DependencyProperty RivalProperty = DependencyProperty.Register(nameof(Rival), typeof(bool), typeof(CounterTokens));

    public static readonly DependencyProperty ClearProperty = DependencyProperty.Register(nameof(Clear), typeof(double), typeof(CounterTokens), new PropertyMetadata(double.PositiveInfinity));

    public static readonly DependencyProperty IndentProperty = DependencyProperty.Register(nameof(Indent), typeof(double), typeof(CounterTokens), new PropertyMetadata(0.0));

    public CounterTokens() => InitializeComponent();

    public IReadOnlyList<CounterChip>? Chips { get => (IReadOnlyList<CounterChip>?)GetValue(ChipsProperty); set => SetValue(ChipsProperty, value); }

    /// <summary>The counter whose card is open, or null.</summary>
    public CounterChip? Open { get => (CounterChip?)GetValue(OpenProperty); set => SetValue(OpenProperty, value); }

    public ICommand? Toggle { get => (ICommand?)GetValue(ToggleProperty); set => SetValue(ToggleProperty, value); }

    public ICommand? Hide { get => (ICommand?)GetValue(HideProperty); set => SetValue(HideProperty, value); }

    /// <summary>The opponent's: a red ring, one under another, the opened card under them.</summary>
    public bool Rival { get => (bool)GetValue(RivalProperty); set => SetValue(RivalProperty, value); }

    /// <summary>How high the player's rows may reach at the left edge, and where the ones over it start (<see cref="CounterFlow.Place"/>).</summary>
    public double Clear { get => (double)GetValue(ClearProperty); set => SetValue(ClearProperty, value); }

    /// <inheritdoc cref="Clear"/>
    public double Indent { get => (double)GetValue(IndentProperty); set => SetValue(IndentProperty, value); }
}

/// <summary>Lays the tokens out by <see cref="CounterFlow"/>.</summary>
public sealed class CounterWrap : Panel
{
    public static readonly DependencyProperty RivalProperty = DependencyProperty.Register(nameof(Rival), typeof(bool), typeof(CounterWrap),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ClearProperty = DependencyProperty.Register(nameof(Clear), typeof(double), typeof(CounterWrap),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty IndentProperty = DependencyProperty.Register(nameof(Indent), typeof(double), typeof(CounterWrap),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public bool Rival { get => (bool)GetValue(RivalProperty); set => SetValue(RivalProperty, value); }

    /// <inheritdoc cref="CounterTokens.Clear"/>
    public double Clear { get => (double)GetValue(ClearProperty); set => SetValue(ClearProperty, value); }

    /// <inheritdoc cref="Clear"/>
    public double Indent { get => (double)GetValue(IndentProperty); set => SetValue(IndentProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        var (_, width, height) = Flow();
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (spots, _, _) = Flow();
        for (var i = 0; i < spots.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(new Point(spots[i].X, spots[i].Y), InternalChildren[i].DesiredSize));
        }

        return finalSize;
    }

    private (IReadOnlyList<(double X, double Y)> Spots, double Width, double Height) Flow() =>
        CounterFlow.Place(InternalChildren.Cast<UIElement>().Select(c => (c.DesiredSize.Width, c.DesiredSize.Height)).ToList(), Rival, Clear, Indent);
}
