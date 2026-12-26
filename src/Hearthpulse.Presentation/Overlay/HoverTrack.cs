#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>What the mouse meets at a point of the overlay.</summary>
public enum MouseZone
{
    /// <summary>Nothing of the overlay's: the mouse is the game's.</summary>
    None,

    /// <summary>
    /// Something to read (<c>OverlayHit.Hover</c>): the card or tool tip shows, but the overlay stays click-through and
    /// the click goes to the game.
    /// </summary>
    Hover,

    /// <summary>Something to press or scroll (<c>OverlayHit.Interactive</c>): the overlay takes the mouse.</summary>
    Click,
}

/// <summary>
/// The element under the mouse while the overlay is click-through and gets no mouse events, and how long the mouse has
/// rested on it: the clock of a tool tip the overlay opens itself.
/// </summary>
public sealed class HoverTrack<T>
    where T : class
{
    private T? _over;
    private DateTime _since;
    private bool _due;

    /// <summary>One tick with the element under the mouse now.</summary>
    /// <param name="delay">How long the mouse rests on an element before its tool tip opens.</param>
    /// <returns>The element the mouse has just left, and the one that has just waited out its delay.</returns>
    public (T? Left, T? Due) Tick(T? over, TimeSpan delay, DateTime now)
    {
        T? left = null;
        if (!ReferenceEquals(over, _over))
        {
            (left, _over, _since, _due) = (_over, over, now, false);
        }

        if (_over is null || _due || now - _since < delay)
        {
            return (left, null);
        }

        _due = true;
        return (left, _over);
    }
}
