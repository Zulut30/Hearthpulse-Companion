using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// The Home page of the main view (its data: <see cref="MainViewModel"/>). Its buttons ask the view for what only the
/// view does: the log import, arranging the overlay, opening History.
/// </summary>
public partial class OverviewPage : UserControl
{
    public OverviewPage() => InitializeComponent();

    /// <summary>"Import" on the getting-started card.</summary>
    public event Action? ImportRequested;

    /// <summary>"Arrange the overlay" on the getting-started card.</summary>
    public event Action? ArrangeRequested;

    /// <summary>"View all" on the recent games card.</summary>
    public event Action? HistoryRequested;

    private void OnImport(object? sender, RoutedEventArgs e) => ImportRequested?.Invoke();

    private void OnArrange(object? sender, RoutedEventArgs e) => ArrangeRequested?.Invoke();

    private void OnViewHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke();

    /// <summary>Your decks: as many banners in a row as keep their name beside the art (<see cref="HomeDeck.ColumnsFor"/>).</summary>
    private void OnHomeDecksSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is ItemsControl { ItemsPanelRoot: UniformGrid grid })
        {
            grid.Columns = HomeDeck.ColumnsFor(e.NewSize.Width);
        }
    }
}
