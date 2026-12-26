using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed class HoverTrackTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);

    [Fact]
    public void An_element_is_due_once_after_the_mouse_rested_on_it_and_left_when_the_mouse_moves_on()
    {
        var track = new HoverTrack<string>();
        var start = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal((null, null), track.Tick("row", Delay, start));
        Assert.Equal((null, null), track.Tick("row", Delay, start + (Delay / 2)));
        Assert.Equal((null, "row"), track.Tick("row", Delay, start + Delay));
        Assert.Equal((null, null), track.Tick("row", Delay, start + (Delay * 2)));

        // The next one waits from the moment the mouse came to it.
        Assert.Equal(("row", null), track.Tick("token", Delay, start + (Delay * 3)));
        Assert.Equal((null, "token"), track.Tick("token", Delay, start + (Delay * 4)));
        Assert.Equal(("token", null), track.Tick(null, Delay, start + (Delay * 5)));
        Assert.Equal((null, null), track.Tick(null, Delay, start + (Delay * 9)));
    }

    [Fact]
    public void Without_a_delay_an_element_is_due_at_once() =>
        Assert.Equal((null, "row"), new HoverTrack<string>().Tick("row", TimeSpan.Zero, DateTime.UtcNow));
}
