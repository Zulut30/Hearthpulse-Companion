using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Hearthpulse.Desktop.Platform;

/// <summary>The running NSApplication, for the smoke test: it quits the way Cmd+Q and the Dock's Quit do.</summary>
[SupportedOSPlatform("macos")]
internal static class MacApplication
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>[NSApp terminate:nil]: macOS asks the app to quit (applicationShouldTerminate:), as its Quit menu does.</summary>
    public static void Terminate()
    {
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        SendWithObject(app, sel_registerName("terminate:"), IntPtr.Zero);
    }

    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SendWithObject(IntPtr receiver, IntPtr selector, IntPtr value);
}
