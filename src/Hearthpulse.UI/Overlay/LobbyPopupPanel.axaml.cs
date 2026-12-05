using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Hearthpulse.UI.Overlay;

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

    private void Watch(OverlayViewModel? model)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = model;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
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

        if (_built || IsEffectivelyVisible)
        {
            return;
        }

        _built = true;
        Dispatcher.UIThread.Post(() =>
        {
            Measure(Size.Infinity);
            if (_model?.LobbyContent is { } content)
            {
                MinionToken.Prepare(this, content.Board.Select(m => m.Face));
            }
        }, DispatcherPriority.Background);
    }
}
