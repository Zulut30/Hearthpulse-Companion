namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// One of the overlay's global Ctrl+Shift+letter shortcuts, which work while the game has the keyboard. The desktop host
/// registers a list of them with the OS (Win32 hot keys, an X11 grab on the root window, a Carbon hot key on macOS);
/// Ctrl is the Control key on a Mac as well, as Cmd+Shift combinations belong to the apps in front.
/// </summary>
internal sealed record GlobalShortcut(string Id, char Letter, Action Pressed)
{
    /// <summary>X11 Shift, Control, Lock (Caps Lock) and Mod2 (Num Lock on the usual keymap).</summary>
    public const uint X11Shift = 1, X11Lock = 2, X11Control = 4, X11Mod2 = 16;

    /// <summary>Carbon <c>shiftKey</c> and <c>controlKey</c>.</summary>
    public const uint MacModifiers = 0x0200 | 0x1000;

    // kVK_ANSI_A..kVK_ANSI_Z (Carbon Events.h): positions on the US layout, not in alphabetical order.
    private static readonly byte[] MacLetterCodes =
        [0x00, 0x0B, 0x08, 0x02, 0x0E, 0x03, 0x05, 0x04, 0x22, 0x26, 0x28, 0x25, 0x2E, 0x2D, 0x1F, 0x23, 0x0C, 0x0F, 0x01, 0x11, 0x20, 0x09, 0x0D, 0x07, 0x10, 0x06];

    public char Letter { get; } = char.IsAsciiLetter(Letter) ? char.ToUpperInvariant(Letter) : throw new ArgumentOutOfRangeException(nameof(Letter));

    /// <summary>The keys as the Settings rows and the log name them.</summary>
    public string Keys => "Ctrl+Shift+" + Letter;

    /// <summary>VK_A..VK_Z are the upper-case letters.</summary>
    public uint WindowsVirtualKey => Letter;

    /// <summary>XK_a..XK_z are the lower-case letters.</summary>
    public nuint X11KeySym => char.ToLowerInvariant(Letter);

    public uint MacKeyCode => MacLetterCodes[Letter - 'A'];

    /// <summary>
    /// An X11 grab matches the modifier state exactly, so Ctrl+Shift is grabbed again with Caps Lock and Num Lock on;
    /// otherwise the shortcut would stop working whenever one of them is lit.
    /// </summary>
    public static IReadOnlyList<uint> X11GrabModifiers { get; } =
        [X11Control | X11Shift, X11Control | X11Shift | X11Lock, X11Control | X11Shift | X11Mod2, X11Control | X11Shift | X11Lock | X11Mod2];

    /// <summary>The state of an X11 key event is Ctrl+Shift and nothing else that counts (Caps and Num Lock do not; nor do mouse buttons).</summary>
    public static bool X11Matches(uint state) => (state & 0xFF & ~(X11Lock | X11Mod2)) == (X11Control | X11Shift);
}

/// <summary>
/// Turns a held key's repeats into one press. X11 repeats a held key as more presses (with detectable auto-repeat, the
/// release comes only at the end); a press counts when the key was up, or when it has been quiet so long that a lost
/// release must not keep the shortcut dead.
/// </summary>
internal sealed class KeyRepeatFilter
{
    /// <summary>Longer than any keyboard's repeat interval, shorter than a deliberate second press after a pause.</summary>
    public const ulong QuietMs = 600;

    private readonly Dictionary<uint, ulong> _held = [];

    /// <summary>A press of <paramref name="key"/> at <paramref name="timeMs"/> (the X server's clock): true if it is a new press.</summary>
    public bool Press(uint key, ulong timeMs)
    {
        var fresh = !_held.TryGetValue(key, out var last) || timeMs - last > QuietMs || timeMs < last;
        _held[key] = timeMs;
        return fresh;
    }

    public void Release(uint key) => _held.Remove(key);
}

/// <summary>
/// Which global shortcuts the desktop host registered, and which of them another app holds: Settings lists only these,
/// and says when one is taken. Empty where the desktop has none (no host, a Wayland session without X).
/// Written and read on the UI thread.
/// </summary>
internal static class GlobalShortcuts
{
    private static Dictionary<string, bool> _taken = [];

    /// <summary>Raised after <see cref="Report"/>.</summary>
    public static event Action? Changed;

    public static bool IsRegistered(string id) => _taken.ContainsKey(id);

    /// <summary>Registered, but another app had the keys first.</summary>
    public static bool IsTaken(string id) => _taken.GetValueOrDefault(id);

    /// <summary>Registered and not taken: pressing it works.</summary>
    public static bool Works(string id) => _taken.TryGetValue(id, out var taken) && !taken;

    public static void Report(IEnumerable<(string Id, bool Taken)> shortcuts)
    {
        _taken = shortcuts.ToDictionary(s => s.Id, s => s.Taken);
        Changed?.Invoke();
    }
}
