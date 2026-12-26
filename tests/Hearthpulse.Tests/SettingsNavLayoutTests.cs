using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>Settings in Avalonia: the sections' tiles over the open section leave their names room in every window width.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class SettingsNavLayoutTests
{
    /// <summary>"Оформление" and "О программе" at 13 px semibold in Manrope: about 84 px (the headless font has other widths).</summary>
    private const double LongestName = 86;

    /// <summary>The tile's own icon column (28) and side padding (12 + 12).</summary>
    private const double Beside = 52;

    [Theory]
    [InlineData(420)]
    [InlineData(560)]
    [InlineData(700)]
    [InlineData(1040)]
    public void Every_section_name_fits_its_tile(double width) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        Loc.Instance.SetLanguage(Loc.Russian);
        var view = new MainView { DataContext = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App) { SaveSettings = _ => { } } };
        var window = new Window { Width = width, Height = 900 };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Content = view;
        window.Show();
        try
        {
            view.ShowPage("Settings");
            PageRowsPanelAvaloniaTests.Settle(window);
            var tiles = view.FindControl<UniformGrid>("SettingsNavList")!.Children.OfType<RadioButton>().ToList();
            Assert.Equal(8, tiles.Count);
            Assert.All(tiles, t => Assert.True(t.Bounds.Width - Beside >= LongestName, $"{t.Content} has {t.Bounds.Width - Beside} px at {width}"));
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    });
}
