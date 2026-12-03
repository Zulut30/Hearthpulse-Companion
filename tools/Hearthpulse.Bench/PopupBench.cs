using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Bench.Measure;

namespace Hearthpulse.Bench;

/// <summary>
/// The leaderboard's opponent popup ("lobby-popup") in both UIs: from the hover to the drawn frame, and to the moment every
/// portrait is filled. A made-up lobby of seven opponents (boards of 7, 6, 2, 7 huge, a player out with 5, 7 and one never
/// seen), each minion its own card so the first hover of each is cold (art on disk, not in memory). Scenarios: the first
/// hover of each opponent, the same seven again after leaving (warm, popup hidden in between) and moving straight from one
/// tile to the next (warm, no leave). WPF on the real <c>OverlayWindow</c> off-screen; Avalonia on the headless Skia
/// platform the renderer uses, on its own thread.
/// </summary>
internal static class PopupBench
{
    private const int Slots = 7;

    public static void Run(Options options)
    {
        using var http = Http();
        var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
        var snapshot = Lobby(cards);
        var ui = Environment.GetEnvironmentVariable("HP_BENCH_UI") ?? "both";
        if (ui is "both" or "wpf")
        {
            Wpf(cards, snapshot, http);
        }

        if (ui is "both" or "ava")
        {
            var thread = new Thread(() => Avalonia(cards, snapshot, http)) { IsBackground = false };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
    }

    private static void Wpf(CardDb cards, LiveSnapshot snapshot, System.Net.Http.HttpClient http)
    {
        var (app, settings) = WpfBench.NewApplication();
        settings.ShowOpponentBoards = true;
        Hearthpulse.App.Infrastructure.CardArt.Http = http;
        var vm = new Hearthpulse.App.Overlay.OverlayViewModel();
        vm.Update(snapshot, cards, settings, null);
        var window = new Hearthpulse.App.Overlay.OverlayWindow(vm, settings)
        {
            Offscreen = true,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -22000,
            Top = -20000,
            Width = 1920,
            Height = 1080,
        };
        window.Show();
        var type = typeof(Hearthpulse.App.Overlay.OverlayWindow);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        ((Grid)type.GetField("Root", flags)!.GetValue(window)!).Visibility = Visibility.Visible;
        window.LayOutFor(1920, 1080);
        WpfBench.Pump();
        // The panel's content is built at its first show.
        Hearthpulse.App.Overlay.LobbyPopupPanel? popup = null;

        Scenarios("WPF", slot =>
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            vm.HoverLeaderboard(slot);
            // Below Render: layout and the render pass of the change have run when this returns.
            WpfBench.Pump(DispatcherPriority.Loaded);
            var frame = clock.Elapsed.TotalMilliseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            popup ??= Find<Hearthpulse.App.Overlay.LobbyPopupPanel>(window);
            var art = slot == 0 || popup is null ? 0 : WaitWpfArt(popup, clock);
            return (frame, art, bytes);
        });
        window.Close();
        GC.KeepAlive(app);
    }

    private static double WaitWpfArt(Hearthpulse.App.Overlay.LobbyPopupPanel popup, Stopwatch clock)
    {
        while (clock.ElapsedMilliseconds < 3000)
        {
            var portraits = Descendants(popup).OfType<Border>()
                .Where(b => b.IsVisible && !string.IsNullOrEmpty(Hearthpulse.App.Infrastructure.CardArt.GetPortrait(b))).ToList();
            if (portraits.Count > 0 && portraits.All(b => b.Background is ImageBrush))
            {
                return clock.Elapsed.TotalMilliseconds;
            }

            WpfBench.Pump(DispatcherPriority.Background);
            Thread.Sleep(1);
        }

        var empty = Descendants(popup).OfType<Border>()
            .Where(b => b.IsVisible && !string.IsNullOrEmpty(Hearthpulse.App.Infrastructure.CardArt.GetPortrait(b)) && b.Background is not ImageBrush)
            .Select(b => Hearthpulse.App.Infrastructure.CardArt.GetPortrait(b));
        Console.WriteLine($"[popup] WPF art not filled in 3 s: {string.Join(' ', empty)}");
        return double.NaN;
    }

    private static void Avalonia(CardDb cards, LiveSnapshot snapshot, System.Net.Http.HttpClient http)
    {
        AppBuilder.Configure<Hearthpulse.UI.HearthpulseApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();
        var settings = Core.AppSettings.Load();
        settings.ShowOpponentBoards = true;
        settings.Panels.Clear();
        Hearthpulse.UI.Infrastructure.CardArt.Http = http;
        var vm = new Hearthpulse.UI.Overlay.OverlayViewModel();
        vm.Update(snapshot, cards, settings, null);
        var view = new Hearthpulse.UI.Overlay.OverlayView { DataContext = vm, Settings = settings };
        var window = new global::Avalonia.Controls.Window { Width = 1920, Height = 1080, Content = view };
        window.Show();
        view.Fit(1920, 1080);
        AvaloniaFrame();
        Hearthpulse.UI.Overlay.LobbyPopupPanel? popup = null;

        Scenarios("Avalonia", slot =>
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            vm.HoverLeaderboard(slot);
            AvaloniaFrame();
            var frame = clock.Elapsed.TotalMilliseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            popup ??= view.GetVisualDescendants().OfType<Hearthpulse.UI.Overlay.LobbyPopupPanel>().FirstOrDefault();
            var art = slot == 0 || popup is null ? 0 : WaitAvaloniaArt(popup, clock);
            return (frame, art, bytes);
        });
        window.Close();
    }

    /// <summary>Runs the posted jobs, a layout pass and a composition frame, as a shown window would before the next vsync.</summary>
    private static void AvaloniaFrame()
    {
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static double WaitAvaloniaArt(Hearthpulse.UI.Overlay.LobbyPopupPanel popup, Stopwatch clock)
    {
        while (clock.ElapsedMilliseconds < 3000)
        {
            var portraits = popup.GetVisualDescendants().OfType<global::Avalonia.Controls.Border>()
                .Where(b => b.IsEffectivelyVisible && !string.IsNullOrEmpty(Hearthpulse.UI.Infrastructure.CardArt.GetPortrait(b))).ToList();
            if (portraits.Count > 0 && portraits.All(b => b.Background is global::Avalonia.Media.ImageBrush))
            {
                AvaloniaFrame();
                return clock.Elapsed.TotalMilliseconds;
            }

            AvaloniaFrame();
            Thread.Sleep(1);
        }

        return double.NaN;
    }

    /// <summary>The three scenarios on one UI; <paramref name="hover"/> hovers a slot (0 leaves) and returns the frame and art times and the UI thread's bytes.</summary>
    private static void Scenarios(string ui, Func<int, (double Frame, double Art, long Bytes)> hover)
    {
        void Report(string scenario, List<(double Frame, double Art, long Bytes)> runs)
        {
            var art = runs.Select(r => r.Art).Where(a => !double.IsNaN(a)).ToList();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[popup] {ui,-8} {scenario,-26} frame {Spread(runs.Select(r => r.Frame).ToList())}"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[popup] {ui,-8} {scenario,-26} art   {Spread(art)}{(art.Count < runs.Count ? $" ({runs.Count - art.Count} never filled)" : string.Empty)}"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[popup] {ui,-8} {scenario,-26} bytes {runs.Average(r => r.Bytes) / 1024:N0} KB per hover"));
        }

        var first = new List<(double, double, long)>();
        for (var slot = 1; slot <= Slots; slot++)
        {
            first.Add(hover(slot));
            hover(0);
        }

        Report("first hover of the game", [first[0]]);
        Report("first hover, others cold", first.Skip(1).ToList());

        var reopen = new List<(double, double, long)>();
        var move = new List<(double, double, long)>();
        for (var round = 0; round < 5; round++)
        {
            for (var slot = 1; slot <= Slots; slot++)
            {
                reopen.Add(hover(slot));
                hover(0);
            }

            for (var slot = 1; slot <= Slots; slot++)
            {
                move.Add(hover(slot));
            }

            hover(0);
        }

        Report("again after leaving, warm", reopen);
        Report("tile to tile, warm", move);
    }

    /// <summary>
    /// Turn 9 of a made-up lobby: seven opponents, each board of its own pool minions (distinct cards, so every first hover
    /// loads new art), keywords spread over them; the fifth place's board of huge stats, the seventh out with a board seen.
    /// </summary>
    private static LiveSnapshot Lobby(CardDb cards)
    {
        var pool = cards.BattlegroundsMinions.Where(c => c.IsBattlegroundsPoolMinion).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        var heroes = cards.All.Where(c => c.IsBattlegroundsHero && !c.Id.Contains("SKIN", StringComparison.Ordinal) && c.Id.StartsWith("TB_BaconShop_HERO_", StringComparison.Ordinal))
            .OrderBy(c => c.Id, StringComparer.Ordinal).Take(Slots).ToList();
        string[][] keywords = [[], ["TAUNT"], ["DIVINE_SHIELD"], ["WINDFURY"], ["REBORN"], ["POISONOUS"], ["TAUNT", "DIVINE_SHIELD", "REBORN"], ["STEALTH"], ["VENOMOUS"]];
        var next = 0;
        IReadOnlyList<BgMinion> Board(int count, bool huge = false) => Enumerable.Range(0, count).Select(i =>
        {
            var card = pool[(next++ * 7) % pool.Count];
            var attack = huge ? 9999 * (i + 1) : card.Attack + i;
            return new BgMinion(card.Id, card.Name, attack, huge ? int.MaxValue - i : card.Health + i, i == 3, Math.Max(1, card.TechLevel), keywords[(next + i) % keywords.Length]);
        }).ToList();

        int[] sizes = [7, 6, 2, 7, 5, 7, 0];
        var opponents = Enumerable.Range(0, Slots).Select(i =>
        {
            var place = i + 1;
            var dead = place == 5;
            var board = Board(sizes[i], huge: place == 4);
            var seen = sizes[i] == 0 ? 0 : 9 - (i % 4);
            return new BgOpponent(i + 2, heroes[i].Id, heroes[i].Name, dead ? 0 : 30 - (i * 3), i % 2 == 0 ? 5 : 0, 3 + (i % 4), place, dead, i % 3, board, seen,
                seen > 0 ? (i % 2 == 0 ? "Loss" : "Win") : null, seen > 0 ? 5 + i : 0, IsNextOpponent: place == 1);
        }).ToList();
        var combats = opponents.Where(o => o.LastBoardTurn > 0).Select(o => new CombatRecord(o.LastBoardTurn, o.PlayerId, o.HeroCardId, o.LastResult!, 3, 0)).ToList();
        var view = new BattlegroundsView(9, 4, 6, heroes[0].Id, 24, 3, 8, false, false, false, [], ["MURLOC", "DEMON", "UNDEAD", "BEAST", "MECHANICAL"], true,
            opponents, combats, [], [], null, 0, [], []);
        return LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = view };
    }

    private static T? Find<T>(DependencyObject root)
        where T : DependencyObject => Descendants(root).OfType<T>().FirstOrDefault();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>([root]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                stack.Push(VisualTreeHelper.GetChild(node, i));
            }
        }
    }
}
