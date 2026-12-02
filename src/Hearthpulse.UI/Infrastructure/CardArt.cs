using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// Card images from HearthstoneJSON, cached on disk and in memory so list refreshes never flicker. Set through the
/// attached properties on an <see cref="Image"/> (source) or a <see cref="Border"/> (background); loads asynchronously.
/// Art the memory cache holds is drawn at once and art that arrives later fades in (<see cref="ArtMotion"/>).
/// </summary>
public static partial class CardArt
{
    /// <summary>
    /// Decoded pixels kept in memory. Without a limit every card a long session shows stays loaded and a small PC starts
    /// swapping; by size it holds about 150 portraits or 400 deck tiles. The least recently used images are dropped first.
    /// </summary>
    private const long MaxCachedBytes = 24L * 1024 * 1024;

    /// <summary>
    /// The hover preview's 512 px Battlegrounds renders (about 1.5 MB decoded each) are kept apart, the last few only: in
    /// <see cref="Memory"/> a dozen hovers would push out the hundred list pictures of the minion pool.
    /// </summary>
    private const long MaxCachedZoomBytes = 8L * 1024 * 1024;

    /// <summary>How long art with no file is not asked for again, and how many such cards are remembered.</summary>
    private const long AbsentRetryMs = 10_000;

    private const int MaxAbsent = 4096;

    private static readonly SizedCache<Bitmap> Memory = new(MaxCachedBytes, PixelBytes);
    private static readonly SizedCache<Bitmap> Zooms = new(MaxCachedZoomBytes, PixelBytes);
    private static readonly ConcurrentDictionary<string, Task<Bitmap?>> Pending = new();
    private static readonly ConcurrentDictionary<string, bool> Unreadable = new();
    private static readonly CardImageFiles Files = new(downloads: 6);

    /// <summary>
    /// How many images are decoded at the same time. A burst (the comp panel asks for dozens of cards at once) must not
    /// take every core; same limit as the Windows app.
    /// </summary>
    private static readonly SemaphoreSlim Decodes = new(4);

    /// <summary>
    /// Art with no file and no download (offline, no client yet, a failed fetch, a 404): for <see cref="AbsentRetryMs"/>
    /// it is answered "none" at once, so the preview without its 512 px render does not ask the network (and log the
    /// failure) on every hover. A key leaves when its art loads; all leave when a download client is set.
    /// </summary>
    internal static ArtMisses Absent { get; } = new(AbsentRetryMs, MaxAbsent, static () => Environment.TickCount64);

    /// <summary>The download client; setting it lets art that was missing without one be fetched at once.</summary>
    public static HttpClient? Http
    {
        get;
        set
        {
            field = value;
            Absent.Clear();
        }
    }

    public static string Locale { get; set; } = "enUS";

    /// <summary>
    /// Optional fallback URL provider for art HearthstoneJSON does not have (e.g. hsbg.cards), given the card id.
    /// Wired by the host after card data loads; null keeps HearthstoneJSON as the only source.
    /// </summary>
    public static Func<string, string?>? FallbackUrl { get; set; }

    public static readonly AttachedProperty<string?> TileProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Tile", typeof(CardArt));

    public static readonly AttachedProperty<string?> PortraitProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Portrait", typeof(CardArt));

    public static readonly AttachedProperty<string?> BattlegroundsCardProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("BattlegroundsCard", typeof(CardArt));

    public static readonly AttachedProperty<string?> CardProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Card", typeof(CardArt));

    /// <summary>A Battlegrounds card's 512 px render for the hover preview, or its 256 px one where there is none (404, offline).</summary>
    public static readonly AttachedProperty<string?> BattlegroundsZoomProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("BattlegroundsZoom", typeof(CardArt));

    /// <summary>Full-size art (512 px): the hero behind a main-window page.</summary>
    public static readonly AttachedProperty<string?> SplashProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Splash", typeof(CardArt));

    /// <summary>
    /// A border's background in the hero's colours: a small patch of its splash art magnified across the border, which
    /// smooths into a soft wash (the page backdrop's coloured light; no blur effect).
    /// </summary>
    public static readonly AttachedProperty<string?> GlowProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Glow", typeof(CardArt));

    /// <summary>The patch of the art the glow magnifies: round the middle, where a hero's face and colours sit.</summary>
    private static readonly RelativeRect GlowPatch = new(0.36, 0.22, 0.12, 0.12, RelativeUnit.Relative);

    static CardArt()
    {
        GlowProperty.Changed.AddClassHandler<Control>((c, e) => ApplyGlowAsync(c, e.NewValue as string).Forget("Card art glow"));
        TileProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.Tile, e.NewValue as string));
        PortraitProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.Portrait, e.NewValue as string));
        BattlegroundsCardProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.BattlegroundsCard, e.NewValue as string));
        CardProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.Card, e.NewValue as string));
        BattlegroundsZoomProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.BattlegroundsZoom, e.NewValue as string));
        SplashProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, ArtKind.Splash, e.NewValue as string));
    }

    public static string? GetTile(Control c) => c.GetValue(TileProperty);
    public static void SetTile(Control c, string? value) => c.SetValue(TileProperty, value);
    public static string? GetPortrait(Control c) => c.GetValue(PortraitProperty);
    public static void SetPortrait(Control c, string? value) => c.SetValue(PortraitProperty, value);
    public static string? GetBattlegroundsCard(Control c) => c.GetValue(BattlegroundsCardProperty);
    public static void SetBattlegroundsCard(Control c, string? value) => c.SetValue(BattlegroundsCardProperty, value);
    public static string? GetCard(Control c) => c.GetValue(CardProperty);
    public static void SetCard(Control c, string? value) => c.SetValue(CardProperty, value);
    public static string? GetBattlegroundsZoom(Control c) => c.GetValue(BattlegroundsZoomProperty);
    public static void SetBattlegroundsZoom(Control c, string? value) => c.SetValue(BattlegroundsZoomProperty, value);
    public static string? GetGlow(Control c) => c.GetValue(GlowProperty);
    public static void SetGlow(Control c, string? value) => c.SetValue(GlowProperty, value);
    public static string? GetSplash(Control c) => c.GetValue(SplashProperty);
    public static void SetSplash(Control c, string? value) => c.SetValue(SplashProperty, value);

    /// <summary>Number of image loads still in flight (the off-screen renderer waits for them).</summary>
    public static int InFlight => Pending.Count(p => !p.Value.IsCompleted);

    /// <summary>
    /// The image loads in flight, as one task. Each holds the element it loads for until a pool thread has run it, so a
    /// closed view is collected only after this is done.
    /// </summary>
    internal static async Task LoadsInFlightAsync()
    {
        try
        {
            await Task.WhenAll(Pending.Values.ToArray()).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // ApplyAsync/ApplyGlowAsync report failed loads through Forget. This is a completion barrier,
            // not a second error observer: a lifetime check may include another view's failed image load.
        }
    }

    // Property callbacks cannot await; a failed load is logged instead of reaching the app's crash handler.
    private static void Apply(Control target, ArtKind kind, string? cardId) => ApplyAsync(target, kind, cardId).Forget("Card art");

    private static async Task ApplyAsync(Control target, ArtKind kind, string? cardId)
    {
        // A new card for the element: a fade of the card before it (a recycled row) stops where it is.
        Settle(target);
        if (string.IsNullOrEmpty(cardId))
        {
            SetSource(target, null);
            return;
        }

        if (TryGetCached(kind, cardId, out var cached))
        {
            // Seen before: drawn at once, never animated, so a list shown again does not flicker.
            SetSource(target, cached);
            return;
        }

        if (kind == ArtKind.BattlegroundsZoom)
        {
            await ApplyZoomAsync(target, cardId);
            return;
        }

        SetSource(target, null);
        var image = await GetAsync(kind, cardId);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // The element may have been recycled for another card while we were downloading.
            if (Equals(target.GetValue(PropertyFor(kind)), cardId))
            {
                SetSource(target, image);
                if (image is not null)
                {
                    FadeIn(target);
                }
            }
        });
    }

    private static async Task ApplyGlowAsync(Control target, string? cardId)
    {
        if (target is not Border border)
        {
            return;
        }

        // No card, or the cache holds its art: the wash is drawn at once, on this thread, as any cached art.
        Bitmap? cached = null;
        if (string.IsNullOrEmpty(cardId) || Memory.TryGetValue(Key(ArtKind.Splash, cardId), out cached))
        {
            DrawGlow(border, cardId, cached);
            return;
        }

        var image = await GetAsync(ArtKind.Splash, cardId);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DrawGlow(border, cardId, image))
            {
                FadeIn(border);
            }
        });
    }

    /// <summary>The wash of <paramref name="image"/> on the border, if it still asks for that card; true when drawn.</summary>
    private static bool DrawGlow(Border border, string? cardId, Bitmap? image)
    {
        if (!Equals(border.GetValue(GlowProperty), cardId))
        {
            return false;
        }

        border.Background = image is null ? null : new ImageBrush(image) { SourceRect = GlowPatch, Stretch = Stretch.Fill };
        return image is not null;
    }

    /// <summary>
    /// Whether art that arrives late fades in: <see cref="Motion.On"/>, unless a test says otherwise. Read on the UI
    /// thread when art arrives.
    /// </summary>
    internal static Func<bool> Animate { get; set; } = static () => Motion.On;

    /// <summary>
    /// Whether art shown in <paramref name="control"/> may move (<see cref="ArtMotion"/>): motion is on, the control is
    /// on screen and its window is not a transparent one (the overlay, drawn over the game).
    /// </summary>
    internal static bool Moves(Control control) =>
        Animate() && control.IsEffectivelyVisible
        && TopLevel.GetTopLevel(control) is { IsVisible: true } top && top.ActualTransparencyLevel == WindowTransparencyLevel.None;

    /// <summary>The art the memory cache holds for the card, if it does (shown at once by the attached properties).</summary>
    internal static bool TryGetCached(ArtKind kind, string cardId, [NotNullWhen(true)] out Bitmap? image) =>
        CacheOf(kind).TryGetValue(Key(kind, cardId), out image);

    private static SizedCache<Bitmap> CacheOf(ArtKind kind) => kind == ArtKind.BattlegroundsZoom ? Zooms : Memory;

    /// <summary>
    /// How wide an image of <paramref name="kind"/> is decoded: deck tiles and Constructed renders at their 256, splash art
    /// and the Battlegrounds preview at 512 (sharp at 280 units on any screen), list pictures at 200.
    /// </summary>
    internal static int DecodeWidth(ArtKind kind) => kind switch
    {
        ArtKind.Tile or ArtKind.Card => 256,
        ArtKind.Splash or ArtKind.BattlegroundsZoom => 512,
        _ => 200,
    };

    /// <summary>The fade running on a control's art, so a new card for the control can stop it.</summary>
    private static readonly AttachedProperty<CancellationTokenSource?> FadeProperty =
        AvaloniaProperty.RegisterAttached<Control, CancellationTokenSource?>("Fade", typeof(CardArt));

    /// <summary>
    /// Fades art that has just arrived in over <see cref="Motion.Fast"/>: an image from transparent to its own opacity,
    /// a border's art brush from 0 to 1. Opacity only, so nothing is laid out again; nothing when the art does not move
    /// here.
    /// </summary>
    private static void FadeIn(Control target)
    {
        if (!Moves(target))
        {
            return;
        }

        var cancel = new CancellationTokenSource();
        Task fade;
        switch (target)
        {
            case Border { Background: ImageBrush brush }:
                fade = new Animation
                {
                    Duration = Motion.Fast,
                    Easing = new CubicEaseOut(),
                    Children =
                    {
                        new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Brush.OpacityProperty, 0d) } },
                        new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Brush.OpacityProperty, 1d) } },
                    },
                }.RunAsync(brush, cancel.Token);
                break;
            case Image image:
                // To the image's own opacity (a dimmed tile stays dimmed); once done the value is its own again.
                fade = Motion.FadeAsync(image, 0, image.Opacity, Motion.Fast, cancel.Token);
                break;
            default:
                cancel.Dispose();
                return;
        }

        target.SetValue(FadeProperty, cancel);
        EndAsync(target, fade, cancel).Forget("Card art fade");
    }

    private static async Task EndAsync(Control target, Task fade, CancellationTokenSource cancel)
    {
        try
        {
            await fade;
        }
        finally
        {
            if (ReferenceEquals(target.GetValue(FadeProperty), cancel))
            {
                target.ClearValue(FadeProperty);
            }

            cancel.Dispose();
        }
    }

    /// <summary>True while art that arrived late fades in on <paramref name="control"/>.</summary>
    internal static bool Fading(Control control) => control.GetValue(FadeProperty) is not null;

    /// <summary>Stops the arrival fade on <paramref name="target"/>, if one runs: its art is at full strength again.</summary>
    private static void Settle(Control target)
    {
        if (target.GetValue(FadeProperty) is { } cancel)
        {
            target.ClearValue(FadeProperty);
            cancel.Cancel();
        }
    }

    private static AttachedProperty<string?> PropertyFor(ArtKind kind) => kind switch
    {
        ArtKind.Tile => TileProperty,
        ArtKind.Portrait => PortraitProperty,
        ArtKind.Card => CardProperty,
        ArtKind.Splash => SplashProperty,
        ArtKind.BattlegroundsZoom => BattlegroundsZoomProperty,
        _ => BattlegroundsCardProperty,
    };

    private static void SetSource(Control target, Bitmap? source)
    {
        switch (target)
        {
            case Image image:
                image.Source = source;
                break;
            case Border border:
                // The border's own background (a dark surface token) stays the placeholder while art loads or is missing.
                if (!border.IsSet(PlaceholderProperty))
                {
                    border.SetValue(PlaceholderProperty, border.Background);
                }

                border.Background = source is null
                    ? border.GetValue(PlaceholderProperty)
                    : new ImageBrush(source) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
                break;
        }
    }

    /// <summary>The background a border had before card art replaced it.</summary>
    private static readonly AttachedProperty<IBrush?> PlaceholderProperty =
        AvaloniaProperty.RegisterAttached<Border, IBrush?>("Placeholder", typeof(CardArt));

    private static string Key(ArtKind kind, string cardId) => CardImageFiles.Key(kind, cardId);

    public static Task<Bitmap?> GetAsync(ArtKind kind, string cardId)
    {
        var key = Key(kind, cardId);
        if (Absent.Skips(key))
        {
            return Task.FromResult<Bitmap?>(null);
        }

        // Art already in memory is that image: a load that finished a moment ago is not decoded again (a second, different
        // image would replace the one the screen already shows).
        if (CacheOf(kind).TryGetValue(key, out var cached))
        {
            return Task.FromResult<Bitmap?>(cached);
        }

        var load = Pending.GetOrAdd(key, static (_, art) => Task.Run(() => LoadAsync(art.kind, art.cardId)), (kind, cardId));
        return AwaitAndRemoveAsync(key, load);
    }

    private static async Task<Bitmap?> AwaitAndRemoveAsync(string key, Task<Bitmap?> load)
    {
        try
        {
            return await load.ConfigureAwait(false);
        }
        finally
        {
            // Another waiter can finish after a retry has already registered a new task.
            Pending.TryRemove(new KeyValuePair<string, Task<Bitmap?>>(key, load));
        }
    }

    private static async Task<Bitmap?> LoadAsync(ArtKind kind, string cardId)
    {
        var (url, file) = CardImageFiles.Art(kind, cardId, Locale, AppPaths.Images);
        Bitmap? image = null;
        if (Unreadable.ContainsKey(Key(kind, cardId)))
        {
            return null;
        }

        try
        {
            // GetAsync dispatches the cache miss to the pool, including the offline disk lookup.
            var exists = File.Exists(file);
            if (!exists && Http is { } http)
            {
                // A page hero's splash has no fallback: without HearthstoneJSON's art the page keeps its stone (a Battlegrounds
                // card picture from another source would not fit the backdrop). Nor has the preview's 512 px render: without
                // it the preview takes the lists' 256 px one (GetZoomAsync), never a smaller picture under the 512 px name.
                await Files.EnsureArtAsync(http, url, file, kind is ArtKind.Card or ArtKind.Splash or ArtKind.BattlegroundsZoom ? null : () => FallbackUrl?.Invoke(cardId)).ConfigureAwait(false);
                exists = File.Exists(file);
            }

            if (exists)
            {
                await Decodes.WaitAsync().ConfigureAwait(false);
                try
                {
                    await using var stream = File.OpenRead(file);
                    image = Bitmap.DecodeToWidth(stream, DecodeWidth(kind), BitmapInterpolationMode.HighQuality);
                    image = kind switch
                    {
                        ArtKind.Portrait or ArtKind.Splash => TrimMargins(image),
                        ArtKind.Tile => FadeTileMargin(image),
                        _ => image,
                    };
                }
                catch (Exception ex) when (ex is not (OutOfMemoryException or IOException))
                {
                    Discard(Key(kind, cardId), file, ex);
                }
                finally
                {
                    Decodes.Release();
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or NotSupportedException or InvalidOperationException
                                       or ArgumentException)
        {
            Diag.Error($"Art {kind} {cardId} unavailable", ex);
        }

        if (image is not null)
        {
            Remember(kind, Key(kind, cardId), image);
        }
        else
        {
            Absent.Miss(Key(kind, cardId));
        }

        return image;
    }

    /// <summary>Cuts the white paper margins around square art, which show as a light ring on round portraits.</summary>
    private static Bitmap TrimMargins(Bitmap bitmap)
    {
        if (bitmap.Format is not { BitsPerPixel: 32 } format || bitmap.AlphaFormat is not { } alpha)
        {
            return bitmap;
        }

        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            var address = pin.AddrOfPinnedObject();
            bitmap.CopyPixels(new PixelRect(size), address, buffer.Length, stride);
            if (ArtTrim.FindSquare(buffer, size.Width, size.Height, stride) is not { } crop)
            {
                return bitmap;
            }

            var cropped = new Bitmap(format, alpha, address + (crop.Y * stride) + (crop.X * 4), new PixelSize(crop.Size, crop.Size), bitmap.Dpi, stride);
            bitmap.Dispose();
            return cropped;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The art stays as it is: the caller would delete the cached file as unreadable.
            Diag.Error("Art margins were not trimmed", ex);
            return bitmap;
        }
        finally
        {
            pin.Free();
        }
    }

    /// <summary>
    /// Turns the flat block (white, grey, black...) some deck tiles carry left of the art into a transparent fade (and
    /// hides a white edge line).
    /// </summary>
    private static Bitmap FadeTileMargin(Bitmap bitmap)
    {
        if (bitmap.Format is not { BitsPerPixel: 32 } format || bitmap.AlphaFormat is not { } alpha)
        {
            return bitmap;
        }

        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            var address = pin.AddrOfPinnedObject();
            bitmap.CopyPixels(new PixelRect(size), address, buffer.Length, stride);
            // Opaque pixels read the same premultiplied or not; the faded copy needs an alpha channel either way.
            var premultiplied = alpha != AlphaFormat.Unpremul;
            if (!ArtTrim.CleanTile(buffer, size.Width, size.Height, stride, premultiplied))
            {
                return bitmap;
            }

            var faded = new Bitmap(format, premultiplied ? AlphaFormat.Premul : AlphaFormat.Unpremul, address, size, bitmap.Dpi, stride);
            bitmap.Dispose();
            return faded;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The art stays as it is: the caller would delete the cached file as unreadable.
            Diag.Error("Tile margin was not faded", ex);
            return bitmap;
        }
        finally
        {
            pin.Free();
        }
    }

    /// <summary>Caches the image; the least recently used ones go when the cache is full (not disposed: a control may still show one).</summary>
    private static void Remember(ArtKind kind, string key, Bitmap image)
    {
        CacheOf(kind).Set(key, image);
        Absent.Found(key);
    }

    /// <summary>Decoded size of a bitmap (32 bits a pixel).</summary>
    internal static long PixelBytes(Bitmap bitmap) => (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4;

    /// <summary>Deletes a cached file that cannot be decoded, so the next session downloads it again.</summary>
    private static void Discard(string key, string file, Exception ex)
    {
        // The card is not retried in this session: a format the system cannot decode would otherwise be
        // downloaded and thrown away again on every redraw.
        Unreadable[key] = true;
        Diag.Error($"Cached art {Path.GetFileName(file)} is unreadable and was deleted", ex);
        CardImageFiles.TryDelete(file);
    }
}
