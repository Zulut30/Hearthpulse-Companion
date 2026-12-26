using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Decks;
using Hearthpulse.UI.Main.Feedback;
using Hearthpulse.UI.Main.Report;
using Hearthpulse.UI.Main.Share;

namespace Hearthpulse.Tests;

/// <summary>
/// The dialogs of the Avalonia app under the keyboard: the focus starts on the first thing to do, Tab reads the window in
/// order (<see cref="KeyboardWalk"/>), Esc closes it and the window under it keeps its own focus. The WPF twin is
/// <c>DialogKeyboardTests</c> in Hearthpulse.Presentation.Tests.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class DialogKeyboardAvaloniaTests
{
    [Theory]
    [InlineData("feedback", "MessageInput")]
    [InlineData("report", "SaveButton")]
    [InlineData("deck", "CopyButton")]
    [InlineData("recap", "CopyButton")]
    [InlineData("year", "ShareButton")]
    public void A_dialog_starts_inside_reads_in_order_and_closes_on_escape(string dialog, string first) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            foreach (var language in new[] { Loc.Russian, Loc.English })
            {
                Loc.Instance.SetLanguage(language);
                var opener = new Button { Content = "Opener" };
                var owner = new Window { Width = 300, Height = 200, Content = opener };
                owner.Show();
                Assert.True(opener.Focus(NavigationMethod.Tab));
                var window = Open(dialog, owner);
                Assert.Equal(first, (window.FocusManager!.GetFocusedElement() as Control)?.Name);
                var closed = false;
                window.Closed += (_, _) => closed = true;
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                owner.Activate(); // Windows does it for the owner of a closed window, the headless platform does not
                PageRowsPanelAvaloniaTests.Settle(owner);
                Assert.True(closed);
                Assert.Same(opener, owner.FocusManager!.GetFocusedElement());

                window = Open(dialog, owner);
                window.FocusManager!.Focus(null);
                var stops = KeyboardOrderAvaloniaTests.Walk(window);
                Assert.NotEmpty(stops);
                Assert.Empty(KeyboardWalk.Problems(stops));
                window.Close();
                owner.Close();
            }
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>A dialog is a window of its own, so it does not inherit the main view's font: it asked for none and showed Inter.</summary>
    [Theory]
    [InlineData("feedback")]
    [InlineData("report")]
    [InlineData("deck")]
    [InlineData("year")]
    public void A_dialog_is_set_in_the_app_font(string dialog) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var window = Dialog(dialog);
            window.Resources["UiFont"] = new FontFamily("App font");
            Assert.Equal("App font", window.FontFamily.Name);
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
        }
    });

    private static Window Open(string dialog, Window owner)
    {
        var window = Dialog(dialog);
        window.Resources["UiFont"] = FontFamily.Default;
        window.Show(owner);
        PageRowsPanelAvaloniaTests.Settle(window);
        return window;
    }

    private static Window Dialog(string dialog)
    {
        var settings = new AppSettings();
        switch (dialog)
        {
            case "feedback":
                return new FeedbackWindow(new FeedbackViewModel(Directory.CreateTempSubdirectory("hp-dialog-").FullName, "0.16.0", _ => throw new InvalidOperationException("nothing is sent"))
                { Background = BackgroundWork.Inline, Page = "Overview" }, () => { });
            case "report":
                var data = Directory.CreateTempSubdirectory("hp-dialog-").FullName;
                File.WriteAllText(Path.Combine(data, "hearthpulse.log"), "INFO Started\n");
                var report = new ReportProblemWindow(new ReportProblemViewModel(data, null, "0.16.0") { FindGameLogs = _ => GameLogsLookup.NotFound, Background = BackgroundWork.Inline });
                Assert.True(report.LoadAsync().IsCompletedSuccessfully);
                return report;
            case "deck":
                var row = new DeckListRow("CARD", "Card", 1, "LEGENDARY", "★");
                return new ShareWindow(new ShareViewModel(ShareKind.Deck, new DeckPictureCard("Deck", "Mage", "HERO_08", "30 cards", "CODE", [row], [row], [], [new ManaCurveBar("1", 1, 1)]), "Deck image", "file", settings, null));
            case "recap":
                var recap = new SessionRecapCard("November 6", [new RecapSection("Ranked · Standard", "HERO_04", [new ShareStat("Games", "6", "83%", 1)], [])], "empty");
                return new ShareWindow(new ShareViewModel(ShareKind.SessionRecap, recap, "Session recap", "file", settings, "Streamer#1"));
            default:
                var year = new YearCard("Hearthpulse 2026 in review", "sub", "2026", "Year in review", new ShareStat("Games this year", "73"), [new ShareStat("Time played", "12 h")], [], "empty");
                return new YearReviewWindow(new ShareViewModel(ShareKind.Year, year, "Year", "file", settings, null));
        }
    }
}
