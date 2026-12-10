using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Updates;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Desktop;

/// <summary>Render-check scenes of the Settings tabs (<c>main-settings-general.png</c>...), in the interface language of the data copy.</summary>
internal static partial class OffscreenRenderer
{
    /// <summary>Release notes shaped like Core's plain text (English, as on GitHub), for the About scenes.</summary>
    private const string SampleReleaseNotes =
        "Updates you can trust\n" +
        "- Hearthpulse installs only files signed with the project's key.\n" +
        "- A failed install is rolled back, tried once more, and explained on the next start.\n" +
        "- \"Check now\" and \"What's new\" in Settings, About.\n" +
        "Fixes\n" +
        "- The update check respects GitHub's limit and keeps looking after the first new version.";

    private static readonly string[] SettingsTabs = ["General", "Appearance", "Overlay", "Tracker", "Stream", "Account", "Data", "About"];

    private static async Task RenderSettingsTabsAsync(Window main, MainView view, string folder)
    {
        view.ShowPage("Settings");
        foreach (var tab in SettingsTabs)
        {
            try
            {
                view.ShowSettingsTab(tab);
                Dispatcher.UIThread.RunJobs();
                await Save(main, Path.Combine(folder, $"main-settings-{tab.ToLowerInvariant()}.png"));
            }
            catch (IOException ex)
            {
                Diag.Error($"Render of the {tab} settings tab failed", ex);
            }
        }

        // The deck tracker's switches sit on the Overlay tab, below the look block (G-1).
        try
        {
            await SaveOverlayTabAtAsync(main, view, "TrackerPanelSwitches", Path.Combine(folder, "main-settings-overlay-tracker.png"));
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Overlay tab's deck tracker group failed", ex);
        }

        view.ShowSettingsTab("General");
    }

    /// <summary>Settings, Overlay scrolled to the control named <paramref name="name"/>; nothing when the tab has none.</summary>
    private static async Task SaveOverlayTabAtAsync(Window main, MainView view, string name, string path)
    {
        view.ShowPage("Settings");
        view.ShowSettingsTab("Overlay");
        await Task.Delay(250);
        Dispatcher.UIThread.RunJobs();
        // In the Overlay settings tab (Main/SettingsTabs): a name in the tab's own scope.
        if (view.GetLogicalDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name) is not { } target)
        {
            return;
        }

        target.BringIntoView(new Rect(0, 0, target.Bounds.Width, 640));
        await Save(main, path);
        // The page keeps its scroll on another tab: the scenes after this one start at the top again.
        view.PageSettings.ScrollToHome();
    }

    /// <summary>Each Settings tab whole, below the fold included, in a tall frame (<c>main-settings-&lt;tab&gt;-full.png</c>).</summary>
    private static async Task RenderSettingsTabsFullAsync(Window main, MainView view, string folder)
    {
        var height = main.Height;
        main.Height = 3200;
        view.ShowPage("Settings");
        foreach (var tab in SettingsTabs)
        {
            view.ShowSettingsTab(tab);
            Dispatcher.UIThread.RunJobs();
            await Save(main, Path.Combine(folder, $"main-settings-{tab.ToLowerInvariant()}-full.png"));
        }

        main.Height = height;
    }

    /// <summary>
    /// HEARTHPULSE_RENDER_ONLY=settings: every tab (<c>main-settings-general.png</c>...), the Appearance tab (gallery,
    /// accent, background, shape) and the search with "size" typed in the interface language
    /// (<c>main-settings-appearance.png</c>, <c>main-settings-search.png</c>), at HEARTHPULSE_RENDER_WIDTH when set
    /// (420: compact).
    /// </summary>
    private static async Task RenderSettingsToolsAsync(Window main, MainView view, string folder)
    {
        if (view.DataContext is not MainViewModel model)
        {
            return;
        }

        if (RenderWidth is { } width)
        {
            main.Width = width;
        }

        await RenderSettingsTabsAsync(main, view, folder);
        await RenderSettingsTabsFullAsync(main, view, folder);
        view.ShowPage("Settings");
        view.ShowSettingsTab("Appearance");
        await Task.Delay(2500);
        Dispatcher.UIThread.RunJobs();
        await Save(main, Path.Combine(folder, "main-settings-appearance.png"));
        model.SettingsQuery = Core.Localization.Loc.T("Settings.Overlay.Size");
        Dispatcher.UIThread.RunJobs();
        await Save(main, Path.Combine(folder, "main-settings-search.png"));
        model.SettingsQuery = string.Empty;
        await RenderAboutUpdatesAsync(main, view, model, folder);
        view.ShowSettingsTab("General");
    }

    /// <summary>
    /// Settings → About, updates (TASK-2026-11-09-update-delivery): checking, up to date, a version to download by
    /// hand, a downloaded update with "What's new" folded and unfolded, a failed install (<c>main-settings-about-*.png</c>).
    /// </summary>
    private static async Task RenderAboutUpdatesAsync(Window main, MainView view, MainViewModel model, string folder)
    {
        view.ShowSettingsTab("About");
        static void Asked()
        {
        }

        model.UpdateCheckRequested += Asked;
        model.CheckUpdatesNow.Execute(null);
        model.UpdateCheckRequested -= Asked;
        await SaveAboutAsync(main, folder, "checking");
        model.UpdateCheckFinished(() => Core.Localization.Loc.F("Core.Update.UpToDate", UpdateService.CurrentVersion));
        await SaveAboutAsync(main, folder, "latest");
        model.SetUpdateStatus(() => Core.Localization.Loc.F("Core.Update.Unsigned", "0.15.0"));
        model.SetUpdateDownload("0.15.0", new Uri("https://github.com/Zulut30/Hearthpulse-Companion/releases/tag/v0.15.0"));
        await SaveAboutAsync(main, folder, "download");
        model.SetUpdateReady("0.15.0", () => Core.Localization.Loc.F("Core.Update.ReadyAtExit", "0.15.0"));
        model.SetReleaseNotes("0.15.0", SampleReleaseNotes, new Uri("https://github.com/Zulut30/Hearthpulse-Companion/releases/tag/v0.15.0"));
        await SaveAboutAsync(main, folder, "notes");
        model.ToggleReleaseNotes.Execute(null);
        await SaveAboutAsync(main, folder, "notes-open");
        var failed = new InstallReport("0.15.0", Succeeded: false, ExitCode: 2, FailedAttempts: 1, RolledBack: true);
        model.SetInstallFailed(failed.Version, failed.Message);
        await SaveAboutAsync(main, folder, "install-failed");
    }

    private static async Task SaveAboutAsync(Window main, string folder, string state)
    {
        Dispatcher.UIThread.RunJobs();
        await Save(main, Path.Combine(folder, $"main-settings-about-{state}.png"));
    }
}
