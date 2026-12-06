using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Calm content changes in the WPF app (<see cref="ContentMotion"/>, the twin of the Avalonia ContentMotionAvaloniaTests):
/// the end states each change leaves with motion off.
/// </summary>
[Collection(MotionCollection.Name)]
public sealed class ContentMotionTests
{
    [Fact]
    public void Without_motion_every_change_takes_its_end_state_at_once() => WpfThread.RunFresh(() => Still(() =>
    {
        var rows = new Border();
        ContentMotion.SetDim(rows, true);
        Assert.Equal(ContentMotion.DimOpacity, rows.Opacity);
        ContentMotion.SetDim(rows, false);
        Pump();
        Assert.Equal(1, rows.Opacity);

        // A cue keeps its room: hidden, not collapsed, when off.
        var cue = new Border();
        ContentMotion.SetLit(cue, false);
        Assert.Equal((0d, Visibility.Hidden), (cue.Opacity, cue.Visibility));
        ContentMotion.SetLit(cue, true);
        Assert.Equal((1d, Visibility.Visible), (cue.Opacity, cue.Visibility));

        var part = new Border { RenderTransform = new TranslateTransform(0, 6) };
        ContentMotion.SetShown(part, false);
        Assert.Equal(Visibility.Collapsed, part.Visibility);
        ContentMotion.SetShown(part, true);
        Assert.Equal((Visibility.Visible, 1d, 0d), (part.Visibility, part.Opacity, ((TranslateTransform)part.RenderTransform).Y));

        var section = new Border();
        ContentMotion.SetReserve(section, 120);
        ContentMotion.SetPending(section, true);
        Assert.Equal((120d, ContentMotion.DimOpacity), (section.MinHeight, section.Opacity));
        ContentMotion.SetPending(section, false);
        Pump();
        Assert.Equal((0d, 1d), (section.MinHeight, section.Opacity));

        var content = new Border();
        ContentMotion.SetRefresh(content, "a");
        ContentMotion.SetRefresh(content, "b");
        Assert.Equal(1, content.Opacity);
    }));

    /// <summary>Runs <paramref name="body"/> with the app's "reduce motion" on: every change at once.</summary>
    private static void Still(Action body)
    {
        var saved = Motion.Reduced;
        try
        {
            Motion.Reduced = true;
            body();
        }
        finally
        {
            Motion.Reduced = saved;
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
