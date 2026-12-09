using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop.Platform;

/// <summary>Win32: finds Hearthstone's window and makes the overlay a layered, click-through tool window.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsOverlayPlatform : IOverlayPlatform
{
    private const int GWL_EXSTYLE = -20;
    private const uint WS_EX_TRANSPARENT = 0x20;
    private const uint WS_EX_TOOLWINDOW = 0x80;
    private const uint WS_EX_LAYERED = 0x80000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint LWA_ALPHA = 0x2;

    private IntPtr _overlay;
    private IntPtr _game;
    private DateTime _nextLookup;
    private bool _clickThrough = true;

    public bool Supported => true;

    public IntPtr Handle => _overlay;

    public void Attach(Window overlay)
    {
        // Keep our extended styles whenever Avalonia recomputes the window's styles.
        Win32Properties.AddWindowStylesCallback(overlay, (style, exStyle) =>
            (style, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | (_clickThrough ? WS_EX_TRANSPARENT : 0)));
        _overlay = overlay.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_overlay != IntPtr.Zero)
        {
            SetExStyle(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT, 0);
            // A layered window stays invisible until its attributes are set; 255 = fully opaque content.
            SetLayeredWindowAttributes(_overlay, 0, 255, LWA_ALPHA);
        }
    }

    public PixelRect? FindGameClientArea()
    {
        var now = DateTime.UtcNow;
        // Look again every 1.5 s, or at once when the window that was found closed (before, every overlay tick while
        // Hearthstone was not running). While the game runs this is a window enumeration, not a process snapshot.
        if (now >= _nextLookup || (_game != IntPtr.Zero && !IsWindow(_game)))
        {
            _nextLookup = now.AddSeconds(1.5);
            _game = FindHearthstoneWindow();
        }

        if (_game == IntPtr.Zero || !IsWindow(_game) || IsIconic(_game) || !GetClientRect(_game, out var client))
        {
            return null;
        }

        var origin = new POINT();
        if (!ClientToScreen(_game, ref origin) || client.Right < 200 || client.Bottom < 200)
        {
            return null;
        }

        return new PixelRect(origin.X, origin.Y, client.Right, client.Bottom);
    }

    public bool IsGameForeground()
    {
        var foreground = GetForegroundWindow();
        return foreground != IntPtr.Zero && (foreground == _game || foreground == _overlay);
    }

    public PixelPoint? PointerPosition() => GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : null;

    /// <summary>
    /// The left button down now; the right one down now or pressed since the last read (0x0001), so a right-click shorter
    /// than one overlay tick still reaches the pool panel (as the WPF panel's <c>PoolInput.WasPressed</c>).
    /// </summary>
    public (bool Left, bool Right) MouseButtons() => ((GetAsyncKeyState(0x01) & 0x8000) != 0, (GetAsyncKeyState(0x02) & 0x8001) != 0);

    public bool ControlDown() => (GetAsyncKeyState(0x11 /* VK_CONTROL */) & 0x8000) != 0;

    public bool IsKeyDown(OverlayKey key) => key switch
    {
        OverlayKey.Escape => (GetAsyncKeyState(0x1B /* VK_ESCAPE */) & 0x8000) != 0,
        _ => false,
    };

    public void SetClickThrough(bool clickThrough)
    {
        if (clickThrough == _clickThrough || _overlay == IntPtr.Zero)
        {
            return;
        }

        _clickThrough = clickThrough;
        if (clickThrough)
        {
            SetExStyle(WS_EX_TRANSPARENT, 0);
        }
        else
        {
            SetExStyle(0, WS_EX_TRANSPARENT);
        }
    }

    public void Dispose()
    {
    }

    private void SetExStyle(uint add, uint remove)
    {
        var style = (uint)(long)GetWindowLongPtr(_overlay, GWL_EXSTYLE);
        var updated = (style | add) & ~remove;
        if (updated != style)
        {
            SetWindowLongPtr(_overlay, GWL_EXSTYLE, (IntPtr)updated);
        }
    }

    private static IntPtr FindHearthstoneWindow() => GameProcess.MainWindow();

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(IntPtr hWnd, out RECT rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(IntPtr hWnd, ref POINT point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(IntPtr hWnd);
}

/// <summary>The overlay's global shortcuts on Windows: Win32 hot keys on the overlay window, without auto-repeat.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsHotkeys : IGlobalHotkeys
{
    private const uint WM_HOTKEY = 0x0312;
    private const uint MOD_CONTROL = 0x2;
    private const uint MOD_SHIFT = 0x4;
    private const uint MOD_NOREPEAT = 0x4000;

    /// <summary>The first hot key id; the shortcuts take the ids from here on, in list order.</summary>
    private const int FirstId = 0x484C;

    private readonly IntPtr _hwnd;
    private readonly List<int> _registered = [];
    private readonly List<string> _taken = [];

    public WindowsHotkeys(Window window, IReadOnlyList<GlobalShortcut> shortcuts)
    {
        _hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("The overlay window has no handle for hot keys.");
        }

        Win32Properties.AddWndProcHookCallback(window, (IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            var index = wParam.ToInt32() - FirstId;
            if (msg == WM_HOTKEY && index >= 0 && index < shortcuts.Count)
            {
                shortcuts[index].Pressed();
                handled = true;
            }

            return IntPtr.Zero;
        });

        for (var i = 0; i < shortcuts.Count; i++)
        {
            if (RegisterHotKey(_hwnd, FirstId + i, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, shortcuts[i].WindowsVirtualKey))
            {
                _registered.Add(FirstId + i);
            }
            else
            {
                _taken.Add(shortcuts[i].Id);
            }
        }
    }

    public IReadOnlyCollection<string> Taken => _taken;

    public void Dispose()
    {
        foreach (var id in _registered)
        {
            UnregisterHotKey(_hwnd, id);
        }

        _registered.Clear();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr hWnd, int id);
}
