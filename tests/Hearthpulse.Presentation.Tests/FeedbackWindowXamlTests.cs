using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
using WpfFeedback = Hearthpulse.App.Main.Feedback.FeedbackViewModel;
using WpfFeedbackWindow = Hearthpulse.App.Main.Feedback.FeedbackWindow;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The feedback dialog in the WPF app, built off screen with a non-default theme (docs/report-a-problem.md, "Feedback"):
/// the form's bindings, then what the window shows while a message is on its way, after a failed send and after a
/// sent one. The Avalonia twin is <c>LocBindingTests.Feedback_dialog_shows_the_form_and_every_state_of_a_send</c>.
/// </summary>
public sealed class FeedbackWindowXamlTests
{
    private const string Typed = "У колоды паладина показан винрейт 0 % при 12 играх";

    [Fact]
    public void The_window_shows_the_form_and_every_state_of_a_send() => OnSta(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Frost", 0, 0, 1)));
        var data = Directory.CreateTempSubdirectory("hp-feedback-wpf-").FullName;
        var answer = new TaskCompletionSource<FeedbackOutcome>();
        var sent = new List<FeedbackMessage>();
        var model = new WpfFeedback(data, "0.16.0", message =>
        {
            sent.Add(message);
            return answer.Task;
        })
        { Background = BackgroundWork.Inline, Page = "Overview" };
        var archives = 0;
        using var errors = new StringWriter();
        using var listener = new TextWriterTraceListener(errors);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        var window = new WpfFeedbackWindow(model, () => archives++);
        try
        {
            var content = (FrameworkElement)window.Content;
            Layout(content);

            // The empty form: nothing to send yet, and the button says why.
            Assert.Equal(Loc.T("Feedback.Title"), window.Title);
            var message = (TextBox)window.FindName("MessageInput");
            var hint = (TextBlock)message.Template.FindName("Hint", message);
            var send = (Button)window.FindName("SendButton");
            var status = (TextBlock)window.FindName("StatusLine");
            var form = (Grid)window.FindName("Form");
            var openForm = (Button)window.FindName("OpenFormButton");
            var another = (Button)window.FindName("AnotherButton");
            Assert.True(((RadioButton)window.FindName("KindBug")).IsChecked);
            Assert.Equal(Loc.T("Feedback.Hint.Bug"), hint.Text);
            Assert.Equal(Visibility.Visible, hint.Visibility);
            Assert.Equal(FeedbackMessage.MaxMessage, message.MaxLength);
            Assert.Equal(FeedbackMessage.MaxContact, ((TextBox)window.FindName("ContactInput")).MaxLength);
            Assert.True(((CheckBox)window.FindName("AttachSwitch")).IsChecked);
            Assert.Equal(Loc.T("Feedback.Sends"), ((TextBlock)window.FindName("SendsLine")).Text);
            Assert.False(send.IsEnabled);
            Assert.Equal(Loc.T("Feedback.SendEmptyTip"), send.ToolTip);
            Assert.True(ToolTipService.GetShowOnDisabled(send));
            // Enter in the box adds a line: only the button sends.
            Assert.False(send.IsDefault);
            Assert.Equal(string.Empty, status.Text);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
            Assert.Equal(Visibility.Visible, ((Button)window.FindName("ArchiveButton")).Visibility);
            Assert.Equal(Visibility.Collapsed, openForm.Visibility);
            Assert.Equal(Visibility.Collapsed, another.Visibility);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)window.FindName("SentMark")).Visibility);

            // The hints start where typed text does: the theme's box draws its Tag there.
            var caret = message.GetRectFromCharacterIndex(0);
            var hintAt = hint.TranslatePoint(default, message);
            Assert.InRange(hintAt.X - caret.X, -1, 1);
            Assert.InRange(hintAt.Y - caret.Y, -1, 1);
            var contact = (TextBox)window.FindName("ContactInput");
            var contactHint = (TextBlock)contact.Template.FindName("Hint", contact);
            Assert.InRange(contactHint.TranslatePoint(default, contact).X - contact.GetRectFromCharacterIndex(0).X, -1, 1);

            // The count of characters left shows near the site's limit only.
            var remaining = (TextBlock)window.FindName("RemainingLine");
            Assert.Equal(string.Empty, remaining.Text);
            message.Text = new string('я', FeedbackMessage.MaxMessage - 100);
            Assert.Equal(Loc.P("Feedback.Remaining", 100), remaining.Text);

            ((RadioButton)window.FindName("KindIdea")).IsChecked = true;
            Assert.Equal(Loc.T("Feedback.Hint.Idea"), hint.Text);
            ((RadioButton)window.FindName("KindData")).IsChecked = true;
            message.Text = Typed;
            Layout(content);
            Assert.True(model.IsData);
            Assert.Equal(Loc.T("Feedback.Hint.Data"), hint.Text);
            Assert.Equal(Visibility.Collapsed, hint.Visibility);
            Assert.True(send.IsEnabled);
            Assert.Null(send.ToolTip);

            // On its way: the form holds still.
            send.Command.Execute(null);
            Layout(content);
            Assert.Single(sent);
            Assert.Equal(Loc.T("Feedback.Sending"), status.Text);
            Assert.False(message.IsEnabled);
            Assert.False(send.IsEnabled);

            // Failed: the text stays, the line says what to do in the error colour, GitHub's form is offered.
            answer.SetResult(FeedbackOutcome.Offline);
            Layout(content);
            Assert.Equal(Loc.T("Feedback.Failed.Offline"), status.Text);
            Assert.Same(window.FindResource("Negative"), status.Foreground);
            Assert.Equal(Typed, message.Text);
            Assert.True(message.IsEnabled);
            Assert.True(send.IsEnabled);
            Assert.Equal(Visibility.Visible, openForm.Visibility);

            // Sent: the thanks take the form's place.
            answer = new TaskCompletionSource<FeedbackOutcome>();
            answer.SetResult(FeedbackOutcome.Sent);
            send.Command.Execute(null);
            Layout(content);
            Assert.Equal(2, sent.Count);
            Assert.Equal(sent[0].Id, sent[1].Id);
            Assert.Equal(Visibility.Collapsed, form.Visibility);
            Assert.Equal(Visibility.Collapsed, ((TextBlock)window.FindName("IntroLine")).Visibility);
            Assert.Equal(Visibility.Visible, ((TextBlock)window.FindName("SentMark")).Visibility);
            Assert.Equal(Loc.T("Feedback.Sent"), status.Text);
            Assert.Same(window.FindResource("Text"), status.Foreground);
            Assert.Equal(Visibility.Collapsed, send.Visibility);
            Assert.Equal(Visibility.Collapsed, ((WrapPanel)window.FindName("OtherWays")).Visibility);
            Assert.Equal(Visibility.Visible, another.Visibility);

            another.Command.Execute(null);
            Layout(content);
            Assert.Equal(Visibility.Visible, form.Visibility);
            Assert.Equal(string.Empty, message.Text);
            Assert.True(((RadioButton)window.FindName("KindData")).IsChecked);
            Assert.Equal(string.Empty, status.Text);

            ((Button)window.FindName("ArchiveButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(1, archives);

            // No binding failed on the way (a null tip is no text for a screen reader, not an error).
            listener.Flush();
            Assert.DoesNotContain("FeedbackViewModel", errors.ToString());
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            window.Close();
            model.Detach();
            // The tests after this one expect the language the run starts in.
            Loc.Instance.SetLanguage(Loc.English);
            Directory.Delete(data, recursive: true);
        }
    });

    private static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(560, 720));
        root.Arrange(new Rect(0, 0, 560, 720));
        // One pass of the dispatcher: the continuation of a finished send and the templates the layout queued.
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        root.UpdateLayout();
    }

    private static void OnSta(Action check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                check();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("Feedback dialog check failed", failure);
        }
    }
}
