using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The counters as tokens: the round art of what is counted and the number in a capsule. The name is on hover, what was
/// counted on a card a click opens. The player's, the opponent's (<see cref="Rival"/>) and the Battlegrounds counters
/// are the same tokens with their own list and commands. Same as the WPF CounterTokens.
/// </summary>
public partial class CounterTokens : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<CounterChip>?> ChipsProperty = AvaloniaProperty.Register<CounterTokens, IReadOnlyList<CounterChip>?>(nameof(Chips));

    public static readonly StyledProperty<CounterChip?> OpenProperty = AvaloniaProperty.Register<CounterTokens, CounterChip?>(nameof(Open));

    public static readonly StyledProperty<ICommand?> ToggleProperty = AvaloniaProperty.Register<CounterTokens, ICommand?>(nameof(Toggle));

    public static readonly StyledProperty<ICommand?> HideProperty = AvaloniaProperty.Register<CounterTokens, ICommand?>(nameof(Hide));

    public static readonly StyledProperty<bool> RivalProperty = AvaloniaProperty.Register<CounterTokens, bool>(nameof(Rival));

    public static readonly StyledProperty<double> ClearProperty = AvaloniaProperty.Register<CounterTokens, double>(nameof(Clear), double.PositiveInfinity);

    public static readonly StyledProperty<double> IndentProperty = AvaloniaProperty.Register<CounterTokens, double>(nameof(Indent));

    public CounterTokens() => InitializeComponent();

    public IReadOnlyList<CounterChip>? Chips { get => GetValue(ChipsProperty); set => SetValue(ChipsProperty, value); }

    /// <summary>The counter whose card is open, or null.</summary>
    public CounterChip? Open { get => GetValue(OpenProperty); set => SetValue(OpenProperty, value); }

    public ICommand? Toggle { get => GetValue(ToggleProperty); set => SetValue(ToggleProperty, value); }

    public ICommand? Hide { get => GetValue(HideProperty); set => SetValue(HideProperty, value); }

    /// <summary>The opponent's: a red ring, one under another, the opened card under them.</summary>
    public bool Rival { get => GetValue(RivalProperty); set => SetValue(RivalProperty, value); }

    /// <summary>How high the player's rows may reach at the left edge, and where the ones over it start (<see cref="CounterFlow.Place"/>).</summary>
    public double Clear { get => GetValue(ClearProperty); set => SetValue(ClearProperty, value); }

    /// <inheritdoc cref="Clear"/>
    public double Indent { get => GetValue(IndentProperty); set => SetValue(IndentProperty, value); }
}

/// <summary>Lays the tokens out by <see cref="CounterFlow"/>.</summary>
public sealed class CounterWrap : Panel
{
    public static readonly StyledProperty<bool> RivalProperty = AvaloniaProperty.Register<CounterWrap, bool>(nameof(Rival));

    public static readonly StyledProperty<double> ClearProperty = AvaloniaProperty.Register<CounterWrap, double>(nameof(Clear), double.PositiveInfinity);

    public static readonly StyledProperty<double> IndentProperty = AvaloniaProperty.Register<CounterWrap, double>(nameof(Indent));

    static CounterWrap() => AffectsMeasure<CounterWrap>(RivalProperty, ClearProperty, IndentProperty);

    public bool Rival { get => GetValue(RivalProperty); set => SetValue(RivalProperty, value); }

    /// <inheritdoc cref="CounterTokens.Clear"/>
    public double Clear { get => GetValue(ClearProperty); set => SetValue(ClearProperty, value); }

    /// <inheritdoc cref="Clear"/>
    public double Indent { get => GetValue(IndentProperty); set => SetValue(IndentProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
        }

        var (_, width, height) = Flow();
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (spots, _, _) = Flow();
        for (var i = 0; i < spots.Count; i++)
        {
            Children[i].Arrange(new Rect(new Point(spots[i].X, spots[i].Y), Children[i].DesiredSize));
        }

        return finalSize;
    }

    private (IReadOnlyList<(double X, double Y)> Spots, double Width, double Height) Flow() =>
        CounterFlow.Place(Children.Select(c => (c.DesiredSize.Width, c.DesiredSize.Height)).ToList(), Rival, Clear, Indent);
}
