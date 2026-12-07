using System.Windows;
using System.Windows.Controls;

namespace Hearthpulse.App.Main.SettingsTabs;

/// <summary>Settings, Stream: streamer mode and the OBS windows (its data: <see cref="MainViewModel"/>).</summary>
public partial class StreamSettings : UserControl
{
    public StreamSettings() => InitializeComponent();

    /// <summary>Opening the OBS help is not a setting: the page's OnSettingChanged must not see it.</summary>
    private void OnDisclosure(object sender, RoutedEventArgs e) => e.Handled = true;
}
