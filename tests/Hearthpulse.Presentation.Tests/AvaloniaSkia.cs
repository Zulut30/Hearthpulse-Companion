using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Headless;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// One Avalonia headless platform that really draws and measures text (Skia, the app's fonts, as <c>--render-ui</c>), on
/// its own thread for the whole run: Avalonia can be set up once per process, so every test that needs it queues here.
/// Hearthpulse.Tests' headless platform measures each character as wide as the font size and draws nothing.
/// </summary>
internal static class AvaloniaSkia
{
    private static readonly BlockingCollection<Action> Work = new();
    private static readonly Lazy<Thread> UiThread = new(Start);

    /// <summary>Why the platform did not start; every test that asks for it fails with it, the test host keeps running.</summary>
    private static ExceptionDispatchInfo? _setupFailure;

    public static void Run(Action body)
    {
        _ = UiThread.Value;
        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try
            {
                _setupFailure?.Throw();
                body();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        failure?.Throw();
    }

    private static Thread Start()
    {
        var thread = new Thread(() =>
        {
            try
            {
                AppBuilder.Configure<Hearthpulse.UI.HearthpulseApp>()
                    .UseSkia()
                    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                    .WithInterFont()
                    .SetupWithoutStarting();
            }
            catch (Exception ex)
            {
                _setupFailure = ExceptionDispatchInfo.Capture(ex);
            }

            foreach (var job in Work.GetConsumingEnumerable())
            {
                job();
            }
        })
        {
            IsBackground = true,
            Name = "Avalonia Skia",
        };
        thread.Start();
        return thread;
    }
}
