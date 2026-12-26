using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
static class P
{
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint h, uint key, byte a, uint f);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint h, ref M m);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(PT p);
    [DllImport("user32.dll")] static extern nint GetDC(nint h);
    [DllImport("gdi32.dll")] static extern uint GetPixel(nint dc, int x, int y);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint h, nint dc);
    struct M { public int l, r, t, b; }
    struct PT { public int x, y; }

    [STAThread]
    static void Main(string[] a)
    {
        var mode = a[0];               // none | layered | layeredsw | dwm
        var check = a.Length > 1;      // small window over our own backdrop: pixels and hit test
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Window? back = null;
        nint backH = 0;
        var (w, h) = check ? (300d, 200d) : (SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        // The app has a main window of its own, so the Direct3D device is there in every mode.
        back = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = check, Left = 0, Top = 0, Width = 300, Height = 200, Background = new SolidColorBrush(Color.FromRgb(0, 128, 0)) };
        if (!check) { back.Left = -5000; }
        back.Show(); backH = new WindowInteropHelper(back).Handle;
        Run(1500);
        Mem("before");
        if (mode == "none") return;
        var win = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = 0, Top = 0, Width = w, Height = h, Background = Brushes.Transparent, AllowsTransparency = mode.StartsWith("layered") };
        var grid = new Grid { Opacity = check ? 1 : 0.02 };
        var half = new Border { Background = new SolidColorBrush(Color.FromArgb(128, 255, 0, 0)), Width = 100, Height = 100, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var solid = new Border { Background = new SolidColorBrush(Color.FromRgb(0, 0, 255)), Width = 100, Height = 100, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        var text = new TextBlock { FontSize = 20, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, Text = "0" };
        grid.Children.Add(half); grid.Children.Add(solid); grid.Children.Add(text);
        win.Content = grid;
        nint hwnd = 0;
        win.SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(win).Handle;
            var src = HwndSource.FromHwnd(hwnd)!;
            if (mode == "layeredsw") src.CompositionTarget!.RenderMode = RenderMode.SoftwareOnly;
            var ex = GetWindowLongPtrW(hwnd, -20);
            if (mode == "dwm")
            {
                src.CompositionTarget!.BackgroundColor = Colors.Transparent;
                var m = new M { l = -1, r = -1, t = -1, b = -1 };
                Console.WriteLine("dwm extend hr=" + DwmExtendFrameIntoClientArea(hwnd, ref m));
                SetWindowLongPtrW(hwnd, -20, ex | 0x80 | 0x08000000 | 0x20 | 0x80000);
                Console.WriteLine("layered attr " + SetLayeredWindowAttributes(hwnd, 0, 255, 2));
            }
            else SetWindowLongPtrW(hwnd, -20, ex | 0x80 | 0x08000000 | 0x20);
            Console.WriteLine($"exstyle {GetWindowLongPtrW(hwnd, -20):X}");
        };
        win.Show();
        Run(2500);
        if (check)
        {
            var dc = GetDC(0);
            string Px(int x, int y) { var c = GetPixel(dc, x, y); return $"{c & 255},{(c >> 8) & 255},{(c >> 16) & 255}"; }
            Console.WriteLine($"half {Px(50, 50)} (want 128,64,0)  clear {Px(150, 50)} (want 0,128,0)  solid {Px(250, 50)} (want 0,0,255)");
            ReleaseDC(0, dc);
            var under = WindowFromPoint(new PT { x = 250, y = 50 });
            Console.WriteLine($"through: hit={(under == backH ? "backdrop" : under == hwnd ? "overlay" : "other")}");
            SetWindowLongPtrW(hwnd, -20, GetWindowLongPtrW(hwnd, -20) & ~0x20);
            Run(200);
            foreach (var x in new[] { 250, 150 })
            {
                under = WindowFromPoint(new PT { x = x, y = 50 });
                Console.WriteLine($"catching at {x}: hit={(under == backH ? "backdrop" : under == hwnd ? "overlay" : "other")}");
            }
            return;
        }
        Mem("shown");
        Cpu("idle", null, text);
        Cpu("change 30/s", 33, text);
        Mem("after changes");
        win.Close(); Run(1500);
        Mem("closed");
    }

    static void Cpu(string what, int? ms, TextBlock text)
    {
        using var p = Process.GetCurrentProcess(); var c = p.TotalProcessorTime.TotalMilliseconds; var n = 0;
        DispatcherTimer? t = ms is { } i ? new DispatcherTimer(TimeSpan.FromMilliseconds(i), DispatcherPriority.Background, (_, _) => text.Text = (n++).ToString(), Dispatcher.CurrentDispatcher) : null;
        Run(4000); t?.Stop(); p.Refresh();
        Console.WriteLine($"cpu {what}: {(p.TotalProcessorTime.TotalMilliseconds - c) / 4:N1} ms/s ({n} changes)");
    }
    static void Mem(string what)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using var p = Process.GetCurrentProcess();
        var g = Gpu(p.Id);
        Console.WriteLine($"{what,-14} WS {p.WorkingSet64 / 1048576.0,6:N1}  private {p.PrivateMemorySize64 / 1048576.0,6:N1}  gpu dedicated/shared {g}");
    }
    static string Gpu(int id)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell", $"-NoProfile -Command \"Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory | ? Name -like 'pid_{id}_*' | % {{ '{{0:N1}}/{{1:N1}}' -f ($_.DedicatedUsage/1MB),($_.SharedUsage/1MB) }}\"") { RedirectStandardOutput = true };
            using var q = Process.Start(psi)!; var s = q.StandardOutput.ReadToEnd(); q.WaitForExit(); return s.Trim().Replace("\r\n", " ");
        }
        catch (Exception e) { return e.GetType().Name; }
    }
    static void Run(int ms)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Normal, (_, _) => f.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(f); t.Stop();
    }
}
