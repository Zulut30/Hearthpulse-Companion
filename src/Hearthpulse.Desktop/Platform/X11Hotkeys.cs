using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Threading;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop.Platform;

/// <summary>
/// The overlay's global shortcuts on X11 (and XWayland while an X window such as the game has the keyboard): passive
/// key grabs on the root window over a display connection of their own, read on the UI thread by a timer. A grab
/// another client holds comes back as BadAccess and is reported as taken.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class X11Hotkeys : IGlobalHotkeys
{
    private const int KeyPress = 2;
    private const int KeyRelease = 3;
    private const int GrabModeAsync = 1;
    private const byte BadAccess = 10;

    /// <summary>XEvent is a union padded to 24 C longs.</summary>
    private static readonly int EventSize = 24 * IntPtr.Size;

    private readonly IntPtr _display;
    private readonly nuint _root;
    private readonly IntPtr _event = Marshal.AllocHGlobal(EventSize);
    private readonly List<(byte KeyCode, GlobalShortcut Shortcut)> _grabbed = [];
    private readonly List<string> _taken = [];
    private readonly KeyRepeatFilter _repeats = new();
    private readonly DispatcherTimer _poll;

    private X11Hotkeys(IntPtr display, IReadOnlyList<GlobalShortcut> shortcuts)
    {
        X11Errors.Track(display);
        _display = display;
        _root = XDefaultRootWindow(display);
        // A held key then repeats as presses only; KeyRepeatFilter also copes where the server cannot.
        XkbSetDetectableAutoRepeat(display, 1, out _);
        foreach (var shortcut in shortcuts)
        {
            var keyCode = XKeysymToKeycode(display, shortcut.X11KeySym);
            if (keyCode == 0)
            {
                Core.Diag.Info($"{shortcut.Keys}: no key on this keyboard map types {shortcut.Letter}; the {shortcut.Id} shortcut is off.");
                continue;
            }

            if (Grab(keyCode))
            {
                _grabbed.Add((keyCode, shortcut));
            }
            else
            {
                _taken.Add(shortcut.Id);
            }
        }

        _poll = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Input, (_, _) => Drain());
        if (_grabbed.Count > 0)
        {
            _poll.Start();
        }
    }

    public IReadOnlyCollection<string> Taken => _taken;

    public static X11Hotkeys? TryCreate(IReadOnlyList<GlobalShortcut> shortcuts)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return null;
        }

        var display = XOpenDisplay(IntPtr.Zero);
        return display == IntPtr.Zero ? null : new X11Hotkeys(display, shortcuts);
    }

    public void Dispose()
    {
        _poll.Stop();
        foreach (var (keyCode, _) in _grabbed)
        {
            Ungrab(keyCode);
        }

        _grabbed.Clear();
        XCloseDisplay(_display);
        X11Errors.Untrack(_display);
        Marshal.FreeHGlobal(_event);
    }

    /// <summary>Grabs Ctrl+Shift+key with every lock combination; false (and nothing kept) when another client holds it.</summary>
    private bool Grab(byte keyCode)
    {
        X11Errors.Take(_display);
        foreach (var modifiers in GlobalShortcut.X11GrabModifiers)
        {
            XGrabKey(_display, keyCode, modifiers, _root, 0, GrabModeAsync, GrabModeAsync);
        }

        // Errors arrive asynchronously: the round trip collects them.
        XSync(_display, 0);
        if (X11Errors.Take(_display) != BadAccess)
        {
            return true;
        }

        Ungrab(keyCode);
        XSync(_display, 0);
        X11Errors.Take(_display);
        return false;
    }

    private void Ungrab(byte keyCode)
    {
        foreach (var modifiers in GlobalShortcut.X11GrabModifiers)
        {
            XUngrabKey(_display, keyCode, modifiers, _root);
        }
    }

    private void Drain()
    {
        while (XPending(_display) > 0)
        {
            XNextEvent(_display, _event);
            var e = Marshal.PtrToStructure<XKeyEvent>(_event);
            if (e.type == KeyRelease)
            {
                _repeats.Release(e.keycode);
            }
            else if (e.type == KeyPress && _repeats.Press(e.keycode, e.time) && GlobalShortcut.X11Matches(e.state))
            {
                foreach (var (keyCode, shortcut) in _grabbed)
                {
                    if (keyCode == e.keycode)
                    {
                        shortcut.Pressed();
                    }
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XKeyEvent
    {
        public int type;
        public nuint serial;
        public int send_event;
        public IntPtr display;
        public nuint window, root, subwindow;
        public nuint time;
        public int x, y, x_root, y_root;
        public uint state;
        public uint keycode;
        public int same_screen;
    }

    private const string X11 = "libX11.so.6";

    [DllImport(X11)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(X11)] private static extern int XCloseDisplay(IntPtr display);
    [DllImport(X11)] private static extern nuint XDefaultRootWindow(IntPtr display);
    [DllImport(X11)] private static extern byte XKeysymToKeycode(IntPtr display, nuint keysym);
    [DllImport(X11)] private static extern int XGrabKey(IntPtr display, int keyCode, uint modifiers, nuint grabWindow, int ownerEvents, int pointerMode, int keyboardMode);
    [DllImport(X11)] private static extern int XUngrabKey(IntPtr display, int keyCode, uint modifiers, nuint grabWindow);
    [DllImport(X11)] private static extern int XSync(IntPtr display, int discard);
    [DllImport(X11)] private static extern int XPending(IntPtr display);
    [DllImport(X11)] private static extern int XNextEvent(IntPtr display, IntPtr eventReturn);
    [DllImport(X11)] private static extern int XkbSetDetectableAutoRepeat(IntPtr display, int detectable, out int supported);
}

/// <summary>
/// Xlib's error handler is one per process and its default prints the error and exits. Errors on the display
/// connections of this app's platform code (a window id gone stale, a grab another client holds) are kept here for the
/// caller to read; errors on any other connection (Avalonia's) go to the handler that was there before.
/// </summary>
[SupportedOSPlatform("linux")]
internal static class X11Errors
{
    private static readonly ConcurrentDictionary<IntPtr, byte> LastError = new();
    private static readonly XErrorHandler Handler = OnError;
    private static readonly Lock Gate = new();
    // The handler before ours (Avalonia's) as the native pointer XSetErrorHandler gave: it can be the thunk of a managed
    // delegate of another type, which GetDelegateForFunctionPointer hands back as that delegate (an InvalidCastException
    // at start-up), so it is called through the pointer.
    private static IntPtr _previous;
    private static bool _installed;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int XErrorHandler(IntPtr display, IntPtr error);

    public static void Track(IntPtr display)
    {
        lock (Gate)
        {
            if (!_installed)
            {
                _installed = true;
                _previous = XSetErrorHandler(Handler);
            }
        }

        LastError[display] = 0;
    }

    public static void Untrack(IntPtr display) => LastError.TryRemove(display, out _);

    /// <summary>The last error code on <paramref name="display"/> since the previous call (0 = none), and clears it.</summary>
    public static byte Take(IntPtr display) => LastError.TryGetValue(display, out var code) && LastError.TryUpdate(display, 0, code) ? code : (byte)0;

    private static int OnError(IntPtr display, IntPtr error)
    {
        if (LastError.ContainsKey(display))
        {
            LastError[display] = Marshal.PtrToStructure<XErrorEvent>(error).error_code;
            return 0;
        }

        return CallPrevious(_previous, display, error);
    }

    private static unsafe int CallPrevious(IntPtr previous, IntPtr display, IntPtr error) =>
        previous == IntPtr.Zero ? 0 : ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)previous)(display, error);

    [StructLayout(LayoutKind.Sequential)]
    private struct XErrorEvent
    {
        public int type;
        public IntPtr display;
        public nuint resourceid;
        public nuint serial;
        public byte error_code;
        public byte request_code;
        public byte minor_code;
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XSetErrorHandler(XErrorHandler handler);
}
