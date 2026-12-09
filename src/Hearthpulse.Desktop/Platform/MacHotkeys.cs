using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Threading;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop.Platform;

/// <summary>
/// The overlay's global shortcuts on macOS: Carbon hot keys on the application event target, which need no
/// accessibility or input monitoring permission. Registered and delivered on the main (UI) thread.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacHotkeys : IGlobalHotkeys
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const uint Signature = 0x48504C53; // 'HPLS'
    private const uint KeyboardClass = 0x6B657962; // kEventClassKeyboard 'keyb'
    private const uint HotKeyPressed = 5; // kEventHotKeyPressed
    private const uint DirectObject = 0x2D2D2D2D; // kEventParamDirectObject '----'
    private const uint HotKeyIdType = 0x686B6964; // typeEventHotKeyID 'hkid'
    private const int EventNotHandled = -9874; // eventNotHandledErr

    private readonly IReadOnlyList<GlobalShortcut> _shortcuts;
    private readonly HotKeyHandler _handler;
    private readonly IntPtr _handlerRef;
    private readonly List<IntPtr> _registered = [];
    private readonly List<string> _taken = [];

    public MacHotkeys(IReadOnlyList<GlobalShortcut> shortcuts)
    {
        _shortcuts = shortcuts;
        // Kept in a field: the native side holds only the function pointer.
        _handler = OnHotKey;
        var target = GetApplicationEventTarget();
        var spec = new EventTypeSpec { EventClass = KeyboardClass, EventKind = HotKeyPressed };
        var status = InstallEventHandler(target, Marshal.GetFunctionPointerForDelegate(_handler), 1, ref spec, IntPtr.Zero, out _handlerRef);
        if (status != 0)
        {
            throw new InvalidOperationException($"InstallEventHandler failed ({status}).");
        }

        for (var i = 0; i < shortcuts.Count; i++)
        {
            var id = new EventHotKeyId { Signature = Signature, Id = (uint)i };
            status = RegisterEventHotKey(shortcuts[i].MacKeyCode, GlobalShortcut.MacModifiers, id, target, 0, out var hotKey);
            if (status == 0)
            {
                _registered.Add(hotKey);
            }
            else
            {
                // eventHotKeyExistsErr (-9878) or a combination the system reserves.
                Core.Diag.Info($"RegisterEventHotKey {shortcuts[i].Keys}: {status}");
                _taken.Add(shortcuts[i].Id);
            }
        }
    }

    private delegate int HotKeyHandler(IntPtr callRef, IntPtr eventRef, IntPtr userData);

    public IReadOnlyCollection<string> Taken => _taken;

    public void Dispose()
    {
        foreach (var hotKey in _registered)
        {
            UnregisterEventHotKey(hotKey);
        }

        _registered.Clear();
        RemoveEventHandler(_handlerRef);
    }

    private int OnHotKey(IntPtr callRef, IntPtr eventRef, IntPtr userData)
    {
        if (GetEventParameter(eventRef, DirectObject, HotKeyIdType, IntPtr.Zero, (nuint)Marshal.SizeOf<EventHotKeyId>(), IntPtr.Zero, out var id) != 0
            || id.Signature != Signature || id.Id >= _shortcuts.Count)
        {
            return EventNotHandled;
        }

        // Never let an exception unwind into Carbon: the action runs as a separate dispatcher item.
        Dispatcher.UIThread.Post(_shortcuts[(int)id.Id].Pressed);
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyId
    {
        public uint Signature;
        public uint Id;
    }

    [DllImport(Carbon)] private static extern IntPtr GetApplicationEventTarget();

    [DllImport(Carbon)]
    private static extern int InstallEventHandler(IntPtr target, IntPtr handler, nuint typeCount, ref EventTypeSpec types, IntPtr userData, out IntPtr handlerRef);

    [DllImport(Carbon)] private static extern int RemoveEventHandler(IntPtr handlerRef);

    [DllImport(Carbon)]
    private static extern int RegisterEventHotKey(uint keyCode, uint modifiers, EventHotKeyId id, IntPtr target, uint options, out IntPtr hotKeyRef);

    [DllImport(Carbon)] private static extern int UnregisterEventHotKey(IntPtr hotKeyRef);

    [DllImport(Carbon)]
    private static extern int GetEventParameter(IntPtr eventRef, uint name, uint desiredType, IntPtr actualType, nuint bufferSize, IntPtr actualSize,
        out EventHotKeyId data);
}
