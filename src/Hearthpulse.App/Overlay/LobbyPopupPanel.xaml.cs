using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Hearthpulse.App.Overlay;

/// <summary>The overlay's "lobby-popup" panel: the opponent under the mouse on the leaderboard (bound to <see cref="OverlayViewModel.LobbyContent"/>).</summary>
public partial class LobbyPopupPanel : UserControl
{
    private OverlayViewModel? _model;
    private bool _built;

    public LobbyPopupPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch(DataContext as OverlayViewModel);
    }

    /// <summary>
    /// A weak subscription: the view model lives with the app, and a closed overlay window (a theme change builds a new
    /// one) keeps its DataContext, so a plain one would keep the old window alive.
    /// </summary>
    private void Watch(OverlayViewModel? model)
    {
        if (_model is not null)
        {
            PropertyChangedEventManager.RemoveHandler(_model, OnModelChanged, nameof(OverlayViewModel.LobbyContent));
        }

        _model = model;
        if (model is not null)
        {
            PropertyChangedEventManager.AddHandler(model, OnModelChanged, nameof(OverlayViewModel.LobbyContent));
            BuildAhead();
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverlayViewModel.LobbyContent))
        {
            BuildAhead();
        }
    }

    /// <summary>
    /// The first popup of a game arrives while the panel is hidden, where layout skips it: measuring it once in idle time
    /// builds the header and the seven token trees then, not on the first hover. A game's end lets them go.
    /// </summary>
    private void BuildAhead()
    {
        if (_model?.LobbyContent is null)
        {
            _built = false;
            return;
        }

        if (_built || IsVisible)
        {
            return;
        }

        _built = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (_model?.LobbyContent is { } content)
            {
                MinionToken.Prepare(this, content.Board.Select(m => m.Face));
            }
        });
    }
}
