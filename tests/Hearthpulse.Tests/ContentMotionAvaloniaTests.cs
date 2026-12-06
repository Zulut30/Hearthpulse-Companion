using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Tests;

/// <summary>
/// Calm content changes in the Avalonia build (<see cref="ContentMotion"/>, the twin of the WPF ContentMotionTests): the end
/// states each change leaves (the headless platform turns motion off, so they come at once).
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class ContentMotionAvaloniaTests
{
    [Fact]
    public void Without_motion_every_change_takes_its_end_state_at_once() => LocBindingTests.Headless.Run(() =>
    {
        Assert.False(Motion.On);

        // Waiting content dims and comes back.
        var rows = new Border();
        ContentMotion.SetDim(rows, true);
        Assert.Equal(ContentMotion.DimOpacity, rows.Opacity);
        ContentMotion.SetDim(rows, false);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, rows.Opacity);

        // A cue keeps its room: shown and hidden by opacity alone.
        var cue = new Border();
        ContentMotion.SetLit(cue, false);
        Assert.Equal((0d, true), (cue.Opacity, cue.IsVisible));
        ContentMotion.SetLit(cue, true);
        Assert.Equal((1d, true), (cue.Opacity, cue.IsVisible));

        // A part shown in place of a visibility binding: whole and in place.
        var part = new Border { RenderTransform = new TranslateTransform(0, 6) };
        ContentMotion.SetShown(part, false);
        Assert.False(part.IsVisible);
        ContentMotion.SetShown(part, true);
        Assert.Equal((true, 1d, 0d), (part.IsVisible, part.Opacity, ((TranslateTransform)part.RenderTransform!).Y));

        // A loading section keeps its reserve, dimmed, and lets it go once loaded.
        var section = new Border();
        ContentMotion.SetReserve(section, 120);
        ContentMotion.SetPending(section, true);
        Assert.Equal((120d, ContentMotion.DimOpacity), (section.MinHeight, section.Opacity));
        ContentMotion.SetPending(section, false);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((0d, 1d), (section.MinHeight, section.Opacity));

        // A replaced content and a revealed tab: nothing to hold without motion.
        var content = new Border();
        ContentMotion.SetRefresh(content, "a");
        ContentMotion.SetRefresh(content, "b");
        Assert.Equal(1, content.Opacity);
        var tab = new Border { Opacity = 0.2 };
        ContentMotion.Reveal(tab, 8);
        Assert.Equal(1, tab.Opacity);
    });
}
