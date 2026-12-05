using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>Content of the Battlegrounds hub's "Strategies" tab: the strategy tier list of this lobby, with pins, or one strategy's page.</summary>
public partial class BgStrategiesPanel : UserControl
{
    private string? _pageShown;

    public BgStrategiesPanel()
    {
        InitializeComponent();
        // Another strategy's page opens at its top; the same page rebuilt (a pin) keeps where the player scrolled.
        StrategyPageScroll.DataContextChanged += (_, e) =>
        {
            var id = (e.NewValue as StrategyPage)?.Row.Id;
            if (id is not null && id != _pageShown)
            {
                StrategyPageScroll.ScrollToHome();
            }

            _pageShown = id;
        };
    }
}
