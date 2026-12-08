using System.Windows.Controls;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The history: the filter bar and the replay library (Recent, Saved, Imported) (its data: <see cref="MainViewModel"/>). The window keeps the state that
/// outlives it (the tab shown) and reaches the named parts it switches through this control.
/// </summary>
public partial class HistoryPage : UserControl
{
    /// <summary>Lower than this the banner is only as tall as its text: the full one and the filters left about two games in view.</summary>
    internal const double LowBannerBelow = 720;

    public HistoryPage()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Banner.IsLow = e.NewSize.Height < LowBannerBelow;
    }
}