using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// Hover preview of a whole card. Any control sets <c>CardPreview.CardId</c> (and optionally <c>Caption</c>); while
/// the pointer is over it, the <see cref="CardPreviewHost"/> of the same top level shows the card render next to it.
/// One preview per top level: moving from row to row swaps the card in place instead of closing and reopening it, so
/// the preview does not flicker. Controls inside the click-through overlay also need <c>OverlayHit.Interactive</c>.
/// </summary>
public static class CardPreview
{
    public static readonly AttachedProperty<string?> CardIdProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("CardId", typeof(CardPreview));

    public static readonly AttachedProperty<string?> CaptionProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Caption", typeof(CardPreview));

    public static readonly AttachedProperty<CardPreviewPlacement> PlacementProperty =
        AvaloniaProperty.RegisterAttached<Control, CardPreviewPlacement>("Placement", typeof(CardPreview));

    /// <summary>The card is a Battlegrounds one (minion or tavern spell): its Battlegrounds render, without a mana cost.</summary>
    public static readonly AttachedProperty<bool> BattlegroundsProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Battlegrounds", typeof(CardPreview));

    /// <summary>
    /// False where the previewed card stands for a hidden one (the card that created a card in the opponent's hand):
    /// its related cards would be a guess at that card, so the preview stays one card.
    /// </summary>
    public static readonly AttachedProperty<bool> ShowRelatedProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("ShowRelated", typeof(CardPreview), defaultValue: true);

    /// <summary>
    /// The card rises out of the control (<see cref="CardPreviewLayout.RiseFrom"/>) over <see cref="Motion.Enter"/>, and
    /// on a move to the next control the old card leaves toward its own control over <see cref="Motion.Fast"/> while the
    /// new one rises: the Battlegrounds tokens of the match page. Off: the preview behaves as before.
    /// </summary>
    public static readonly AttachedProperty<bool> RiseProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Rise", typeof(CardPreview));

    /// <summary>Related cards of a previewed card id; set once by the host, null = no related block.</summary>
    public static Func<string, IReadOnlyList<MatchListRow>>? Related { get; set; }

    public static bool GetRise(Control c) => c.GetValue(RiseProperty);

    public static void SetRise(Control c, bool value) => c.SetValue(RiseProperty, value);

    public static bool GetShowRelated(Control c) => c.GetValue(ShowRelatedProperty);

    public static void SetShowRelated(Control c, bool value) => c.SetValue(ShowRelatedProperty, value);

    static CardPreview()
    {
        // Renders load on the first hover: fetching one for every row would crowd out the tiles' downloads and cache.
        CardIdProperty.Changed.AddClassHandler<Control>((c, _) => Hook(c));
        CaptionProperty.Changed.AddClassHandler<Control>((c, _) => Hook(c));
    }

    public static string? GetCardId(Control c) => c.GetValue(CardIdProperty);

    public static void SetCardId(Control c, string? value) => c.SetValue(CardIdProperty, value);

    public static string? GetCaption(Control c) => c.GetValue(CaptionProperty);

    public static void SetCaption(Control c, string? value) => c.SetValue(CaptionProperty, value);

    public static CardPreviewPlacement GetPlacement(Control c) => c.GetValue(PlacementProperty);

    public static void SetPlacement(Control c, CardPreviewPlacement value) => c.SetValue(PlacementProperty, value);

    public static bool GetBattlegrounds(Control c) => c.GetValue(BattlegroundsProperty);

    public static void SetBattlegrounds(Control c, bool value) => c.SetValue(BattlegroundsProperty, value);

    /// <summary>Whether the control has anything to preview.</summary>
    public static bool HasPreview(Control c) => !string.IsNullOrEmpty(GetCardId(c)) || !string.IsNullOrEmpty(GetCaption(c));

    private static void Hook(Control control)
    {
        control.PointerEntered -= OnEnter;
        control.PointerExited -= OnLeave;
        control.PointerEntered += OnEnter;
        control.PointerExited += OnLeave;
    }

    private static void OnEnter(object? sender, PointerEventArgs e)
    {
        if (sender is Control control && HasPreview(control))
        {
            CardPreviewHost.For(control)?.Show(control);
        }
    }

    private static void OnLeave(object? sender, PointerEventArgs e)
    {
        if (sender is Control control)
        {
            CardPreviewHost.For(control)?.HideSoon(control);
        }
    }
}

/// <summary>
/// The layer that draws the hover preview: a transparent canvas laid over the whole overlay surface (last child, so
/// it sits on top). It never takes the pointer. The preview is placed beside the hovered control's panel (in a window
/// page: beside the row's list, at the row), so it never covers the row being read, and is pulled back inside the
/// canvas near the window edges. The card's related cards (<see cref="CardPreview.Related"/>) stand in a grid beside it,
/// on the side away from the row (<see cref="CardPreviewLayout.PlaceRelated"/>).
/// </summary>
public sealed class CardPreviewHost : Canvas
{
    private const double CardWidth = CardPreviewLayout.CardWidth;
    private const double CardHeight = CardPreviewLayout.CardHeight;

    private static readonly List<WeakReference<CardPreviewHost>> Hosts = new();

    private readonly StackPanel _frame;
    private readonly Border _captionPlate;
    private readonly TextBlock _caption;
    private readonly Image _image;
    private readonly Image _bgImage;
    private readonly DispatcherTimer _hide;
    private readonly StackPanel _related;
    private readonly Border _relatedPlate;
    private readonly TextBlock _relatedTitle;
    private readonly Canvas _relatedGrid;
    private readonly Image[] _relatedImages = new Image[CardPreviewLayout.MaxRelated];
    private IReadOnlyList<MatchListRow> _relatedRows = [];
    private Control? _target;

    /// <summary>Every show and hide has a turn: a wait for art or a fade-out that a later one overtook does nothing.</summary>
    private int _turn;

    /// <summary>The show or hide fade running on the preview, if any.</summary>
    private CancellationTokenSource? _fade;

    /// <summary>The big card's rise: its scale about its centre, then its shift.</summary>
    private readonly ScaleTransform _frameScale = new();
    private readonly TranslateTransform _frameShift = new();

    /// <summary>The card that leaves while the next one rises (<see cref="CardPreview.RiseProperty"/>), under the big card.</summary>
    private readonly Image _leaving;
    private readonly ScaleTransform _leavingScale = new();
    private readonly TranslateTransform _leavingShift = new();

    /// <summary>The rise and the leave running, if any.</summary>
    private CancellationTokenSource? _rise;
    private CancellationTokenSource? _leave;

    /// <summary>The control the card on screen belongs to, and where it was when the card was placed.</summary>
    private Control? _shown;
    private PreviewRect _anchor;

    public CardPreviewHost()
    {
        IsHitTestVisible = false;
        // The render is a card shape on a transparent square, so it needs no frame; the caption gets its own plate.
        _caption = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        _captionPlate = new Border { Padding = new Thickness(9, 6, 9, 7), Child = _caption };
        _captionPlate.Classes.Add("overlayCard");
        _image = new Image { Width = CardWidth, Height = CardHeight, Stretch = Stretch.Uniform };
        // Battlegrounds cards have their own render, a little larger from its 512 px file; a second image keeps the two loads
        // from racing on one source.
        _bgImage = new Image
        {
            Width = CardPreviewLayout.BattlegroundsCardWidth, Height = CardPreviewLayout.BattlegroundsCardHeight, Stretch = Stretch.Uniform, IsVisible = false,
        };
        _frame = new StackPanel
        {
            Width = CardWidth, IsVisible = false, RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = new TransformGroup { Children = { _frameScale, _frameShift } },
        };
        _frame.Children.Add(_captionPlate);
        _frame.Children.Add(_image);
        _frame.Children.Add(_bgImage);
        Children.Add(_frame);

        // The related cards: a "Related cards" plate, then the renders in a grid (fixed sizes: a missing render leaves
        // its place empty and the grid does not jump).
        _relatedTitle = new TextBlock { FontWeight = FontWeight.SemiBold };
        _relatedTitle.Bind(TextBlock.FontSizeProperty, _relatedTitle.GetResourceObservable("FontSizeLabel"));
        _relatedTitle.Bind(TextBlock.ForegroundProperty, _relatedTitle.GetResourceObservable("Muted"));
        _relatedPlate = new Border { Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, Child = _relatedTitle };
        _relatedPlate.Classes.Add("overlayCard");
        _relatedGrid = new Canvas { Margin = new Thickness(0, CardPreviewLayout.TightGap, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < _relatedImages.Length; i++)
        {
            _relatedImages[i] = new Image { Stretch = Stretch.Uniform };
            _relatedGrid.Children.Add(_relatedImages[i]);
        }

        _related = new StackPanel { IsVisible = false };
        _related.Children.Add(_relatedPlate);
        _related.Children.Add(_relatedGrid);
        Children.Add(_related);

        // Added last so the frame stays the first child; drawn below the big card.
        _leaving = new Image
        {
            Stretch = Stretch.Uniform, IsVisible = false, ZIndex = -1, RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = new TransformGroup { Children = { _leavingScale, _leavingShift } },
        };
        Children.Add(_leaving);

        // A short grace period: the pointer crossing the gap between two rows must not close and reopen the preview.
        _hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _hide.Tick += (_, _) => HideAfterGrace();
        AttachedToVisualTree += (_, _) => Register(this);
        DetachedFromVisualTree += (_, _) => Unregister(this);
    }

    /// <summary>The host under the same top level as <paramref name="control"/>, if there is one.</summary>
    public static CardPreviewHost? For(Visual control)
    {
        var root = RootOf(control);
        lock (Hosts)
        {
            foreach (var reference in Hosts)
            {
                if (reference.TryGetTarget(out var host) && RootOf(host) == root)
                {
                    return host;
                }
            }
        }

        return null;
    }

    private static Visual RootOf(Visual visual)
    {
        while (visual.GetVisualParent() is { } parent)
        {
            visual = parent;
        }

        return visual;
    }

    /// <summary>
    /// How long a preview whose card art is not in memory waits for it before it shows with whatever is there
    /// (<see cref="ArtMotion.PreviewWait"/>; zero shows at once).
    /// </summary>
    internal TimeSpan ArtWait { get; set; } = ArtMotion.PreviewWait;

    /// <summary>True while the preview waits for its card's art before it shows.</summary>
    internal bool Waiting { get; private set; }

    /// <summary>The big card's art on screen now (null while hidden or loading).</summary>
    internal IImage? CardShown => !_frame.IsVisible ? null
        : _image.IsVisible ? _image.Source
        : _bgImage.IsVisible ? _bgImage.Source
        : null;

    /// <summary>
    /// Shows the preview for a control carrying <see cref="CardPreview"/> properties. Art in memory shows at once;
    /// other art is waited for (<see cref="ArtWait"/>), the preview where it was meanwhile, so it never opens on an empty
    /// frame. Moving from row to row swaps the card in place; a preview that was hidden fades in over
    /// <see cref="Motion.Fast"/> (at once with motion off and in the overlay).
    /// </summary>
    public void Show(Control control)
    {
        _hide.Stop();
        _target = control;
        var turn = ++_turn;
        var cardId = CardPreview.GetCardId(control);
        var kind = CardPreview.GetBattlegrounds(control) ? ArtKind.BattlegroundsZoom : ArtKind.Card;
        if (ArtWait > TimeSpan.Zero && !string.IsNullOrEmpty(cardId) && !CardArt.Drawable(kind, cardId))
        {
            Waiting = true;
            ShowWhenReadyAsync(control, kind, cardId, turn).Forget("Card preview");
            return;
        }

        Present(control);
    }

    private async Task ShowWhenReadyAsync(Control control, ArtKind kind, string cardId, int turn)
    {
        await Task.WhenAny(CardArt.GetFirstAsync(kind, cardId), Task.Delay(ArtWait));
        // Back on the UI thread; a later hover or a hide took over meanwhile.
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (turn == _turn)
            {
                Present(control);
            }
        });
    }

    private void Present(Control control)
    {
        Waiting = false;
        var swap = _frame.IsVisible;
        // The same control again (the pointer back within the grace period) keeps its card as it is.
        var rise = CardPreview.GetRise(control) && CardArt.Moves(this) && !(swap && ReferenceEquals(_shown, control));
        if (rise && swap)
        {
            Leave();
        }

        var cardId = CardPreview.GetCardId(control);
        var caption = CardPreview.GetCaption(control);
        _caption.Text = caption ?? string.Empty;
        _captionPlate.IsVisible = !string.IsNullOrEmpty(caption);
        var battlegrounds = CardPreview.GetBattlegrounds(control);
        _image.IsVisible = !string.IsNullOrEmpty(cardId) && !battlegrounds;
        _bgImage.IsVisible = !string.IsNullOrEmpty(cardId) && battlegrounds;
        CardArt.SetCard(_image, battlegrounds ? null : cardId);
        CardArt.SetBattlegroundsZoom(_bgImage, battlegrounds ? cardId : null);
        _frame.Width = battlegrounds && !string.IsNullOrEmpty(cardId) ? CardPreviewLayout.BattlegroundsCardWidth : CardWidth;
        _frame.IsVisible = true;
        ShowRelated(battlegrounds || string.IsNullOrEmpty(cardId) || !CardPreview.GetShowRelated(control) ? null : cardId);
        Place(control);
        var again = ReferenceEquals(_shown, control);
        _shown = control;
        StopFade();
        if (rise)
        {
            Rise();
            return;
        }

        if (!(again && CardPreview.GetRise(control)))
        {
            Rest();
        }

        // From row to row (or back while it fades out) the card swaps in place at full strength; a new preview fades in.
        if (!swap && CardArt.Moves(this))
        {
            // A card still leaving would vanish and come back with the whole preview's fade.
            StopLeaving();
            Fade(0, 1);
        }
    }

    /// <summary>The rise of the card on screen, the leave of the leaving one (null: the card came without a rise, no card leaves).</summary>
    internal RiseRun? LastRise { get; private set; }

    /// <inheritdoc cref="LastRise"/>
    internal RiseRun? LastLeave { get; private set; }

    /// <summary>How many rises have started.</summary>
    internal int Rises { get; private set; }

    /// <summary>True while the big card rises.</summary>
    internal bool Rising => _rise is not null;

    /// <summary>The leaving card's art while it leaves (null when no card leaves).</summary>
    internal IImage? CardLeaving => _leaving.IsVisible ? _leaving.Source : null;

    /// <summary>
    /// The placed card rises: from <see cref="CardPreviewLayout.RiseFrom"/> toward its control (scale 0.86, shifted,
    /// transparent) to its place over <see cref="Motion.Enter"/>, eased out like every entrance.
    /// </summary>
    private void Rise()
    {
        Rest();
        var size = _frame.DesiredSize;
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, new PreviewRect(GetLeft(_frame), GetTop(_frame), size.Width, size.Height));
        var run = new RiseRun(new RisePose(x, y, scale, 0), RisePose.Rest, Motion.Enter);
        LastRise = run;
        Rises++;
        var cancel = _rise = new CancellationTokenSource();
        EndRunAsync(
            Animate(_frame, run, new QuinticEaseOut(), cancel.Token),
            cancel,
            () => _rise = null).Forget("Card preview rise");
    }

    /// <summary>
    /// The card on screen leaves from where its motion stands now toward its own control (scale 0.86, transparent) over
    /// <see cref="Motion.Fast"/>, on the layer under the big card. A card still leaving gives the layer up at once, so no
    /// more than two cards are ever on screen.
    /// </summary>
    private void Leave()
    {
        var image = _bgImage.IsVisible ? _bgImage : _image;
        if (CardShown is not { } art)
        {
            return;
        }

        // From where it stands, the whole preview's fade included (it may be fading out from a control without a rise).
        var start = new RisePose(_frameShift.X, _frameShift.Y, _frameScale.ScaleX, _frame.Opacity * Opacity);
        StopLeaving();
        var top = GetTop(_frame) + (_captionPlate.IsVisible ? _captionPlate.Bounds.Height : 0);
        var box = new PreviewRect(GetLeft(_frame), top, image.Width, image.Height);
        var (x, y, scale) = CardPreviewLayout.RiseFrom(_anchor, box);
        var run = new RiseRun(start, new RisePose(x, y, scale, 0), Motion.Fast);
        LastLeave = run;
        _leaving.Source = art;
        _leaving.Width = box.Width;
        _leaving.Height = box.Height;
        SetLeft(_leaving, box.X);
        SetTop(_leaving, box.Y);
        _leaving.IsVisible = true;
        var cancel = _leave = new CancellationTokenSource();
        EndRunAsync(
            Animate(_leaving, run, new CubicEaseOut(), cancel.Token),
            cancel,
            StopLeaving).Forget("Card preview leave");
    }

    /// <summary>
    /// Moves <paramref name="layer"/> (opacity, and the scale and shift of its render transform) as <paramref name="run"/>
    /// says; the end values are set under the motion, so they stay once it is over or cancelled.
    /// </summary>
    private static Task Animate(Visual layer, RiseRun run, Easing easing, CancellationToken cancel)
    {
        var (from, to) = (run.From, run.To);
        var group = (TransformGroup)layer.RenderTransform!;
        var (scale, shift) = ((ScaleTransform)group.Children[0], (TranslateTransform)group.Children[1]);
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (to.Scale, to.Scale, to.X, to.Y, to.Opacity);
        return new Animation
        {
            Duration = run.Duration,
            Easing = easing,
            Children =
            {
                Frame(0, from),
                Frame(1, to),
            },
        }.RunAsync(layer, cancel);

        static KeyFrame Frame(double cue, RisePose at) => new()
        {
            Cue = new Cue(cue),
            Setters =
            {
                new Setter(ScaleTransform.ScaleXProperty, at.Scale),
                new Setter(ScaleTransform.ScaleYProperty, at.Scale),
                new Setter(TranslateTransform.XProperty, at.X),
                new Setter(TranslateTransform.YProperty, at.Y),
                new Setter(Visual.OpacityProperty, at.Opacity),
            },
        };
    }

    /// <summary>A rise or a leave ended or was cut short (tests wait for it).</summary>
    internal event EventHandler? MotionEnded;

    private async Task EndRunAsync(Task run, CancellationTokenSource cancel, Action done)
    {
        await run;
        if (!cancel.IsCancellationRequested)
        {
            done();
        }

        cancel.Dispose();
        MotionEnded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The big card at rest: no rise on it, whole, in its place.</summary>
    private void Rest()
    {
        Cancel(ref _rise);
        Still(_frame, _frameScale, _frameShift, 1);
        LastRise = null;
    }

    /// <summary>The leaving card gone.</summary>
    private void StopLeaving()
    {
        Cancel(ref _leave);
        Still(_leaving, _leavingScale, _leavingShift, 0);
        _leaving.IsVisible = false;
        _leaving.Source = null;
        LastLeave = null;
    }

    private static void Cancel(ref CancellationTokenSource? run)
    {
        run?.Cancel();
        run = null;
    }

    private static void Still(Visual layer, ScaleTransform scale, TranslateTransform shift, double opacity) =>
        (scale.ScaleX, scale.ScaleY, shift.X, shift.Y, layer.Opacity) = (1, 1, 0, 0, opacity);

    /// <summary>True while the preview fades in or out.</summary>
    internal bool Fading => _fade is not null;

    /// <summary>
    /// Fades the preview from <paramref name="from"/> to <paramref name="to"/> over <see cref="Motion.Fast"/>, the end value
    /// set under the motion; <paramref name="done"/> runs when it ends unless another fade or a stop took over.
    /// </summary>
    private void Fade(double from, double to, Action? done = null)
    {
        StopFade();
        var cancel = _fade = new CancellationTokenSource();
        Opacity = to;
        EndFadeAsync(Motion.FadeAsync(this, from, to, Motion.Fast, cancel.Token), cancel, done).Forget("Card preview fade");
    }

    private async Task EndFadeAsync(Task fade, CancellationTokenSource cancel, Action? done)
    {
        await fade;
        if (ReferenceEquals(_fade, cancel))
        {
            _fade = null;
            cancel.Dispose();
            done?.Invoke();
        }
    }

    /// <summary>Stops the show or hide fade: the preview at full strength.</summary>
    private void StopFade()
    {
        _fade?.Cancel();
        _fade?.Dispose();
        _fade = null;
        Opacity = 1;
    }

    /// <summary>The card ids in the related grid now (empty when it is hidden).</summary>
    internal IReadOnlyList<string> RelatedShown => _related.IsVisible ? _relatedRows.Select(r => r.CardId).ToList() : [];

    /// <summary>The related grid's width of one card now (0 when hidden).</summary>
    internal double RelatedCardWidth => _related.IsVisible ? _relatedImages[0].Width : 0;

    /// <summary>The related cards' renders for <paramref name="cardId"/>; none for a Battlegrounds card, too many or none.</summary>
    private void ShowRelated(string? cardId)
    {
        var rows = cardId is not null && CardPreview.Related is { } source ? source(cardId) : [];
        _relatedRows = rows.Count <= CardPreviewLayout.MaxRelated ? rows : [];
        _related.IsVisible = false;
        _relatedTitle.Text = Loc.T("Related.Title");
        for (var i = 0; i < _relatedImages.Length; i++)
        {
            CardArt.SetCard(_relatedImages[i], i < _relatedRows.Count ? _relatedRows[i].CardId : null);
        }
    }

    /// <summary>The grid beside the placed big card, or hidden when it has no room (the preview stays one card).</summary>
    private void PlaceRelated(PreviewRect row, double frameLeft, double frameTop)
    {
        _related.IsVisible = false;
        if (_relatedRows.Count == 0 || !_image.IsVisible)
        {
            return;
        }

        var captionHeight = _captionPlate.IsVisible ? _captionPlate.DesiredSize.Height : 0;
        var card = new PreviewRect(frameLeft, frameTop + captionHeight, CardWidth, CardHeight);
        _relatedPlate.Measure(Size.Infinity);
        // How large the host is drawn (the overlay surface scale; 1 in a window page).
        var scale = this.TransformToVisual(RootOf(this)) is { } toRoot ? toRoot.M11 : 1;
        if (CardPreviewLayout.PlaceRelated(_relatedRows.Count, card, row, Bounds.Width, Bounds.Height, _relatedPlate.DesiredSize.Height, scale) is not { } at)
        {
            return;
        }

        for (var i = 0; i < _relatedImages.Length; i++)
        {
            var image = _relatedImages[i];
            image.IsVisible = i < _relatedRows.Count;
            image.Width = at.CardWidth;
            image.Height = at.CardHeight;
            SetLeft(image, i % at.Columns * (at.CardWidth + CardPreviewLayout.TightGap));
            SetTop(image, i / at.Columns * (at.CardHeight + CardPreviewLayout.TightGap));
        }

        _relatedGrid.Width = (at.Columns * at.CardWidth) + ((at.Columns - 1) * CardPreviewLayout.TightGap);
        _relatedGrid.Height = (at.Rows * at.CardHeight) + ((at.Rows - 1) * CardPreviewLayout.TightGap);
        SetLeft(_related, at.Left);
        SetTop(_related, at.Top);
        _related.IsVisible = true;
    }

    /// <summary>Hides the preview shortly, unless another control takes it over first.</summary>
    public void HideSoon(Control control)
    {
        if (_target == control)
        {
            _hide.Stop();
            _hide.Start();
        }
    }

    /// <summary>Hides the preview now (the overlay went click-through or was hidden).</summary>
    public void Hide()
    {
        HideCard();
        StopLeaving();
    }

    /// <summary>The big card and its related cards gone at once; a card already leaving finishes its leave.</summary>
    private void HideCard()
    {
        _hide.Stop();
        _turn++;
        _target = null;
        _shown = null;
        Waiting = false;
        _frame.IsVisible = false;
        _related.IsVisible = false;
        StopFade();
        Rest();
    }

    /// <summary>
    /// The pointer left the rows for good (after the grace period): the preview fades out over <see cref="Motion.Fast"/>,
    /// or goes at once with motion off; a risen card leaves toward its control as on a move to the next one. It takes no
    /// clicks, and a hover meanwhile takes it back at once.
    /// </summary>
    private void HideAfterGrace()
    {
        _hide.Stop();
        if (!_frame.IsVisible || !CardArt.Moves(this))
        {
            Hide();
            return;
        }

        if (_shown is { } shown && CardPreview.GetRise(shown))
        {
            Leave();
            HideCard();
            return;
        }

        var turn = ++_turn;
        _target = null;
        Waiting = false;
        Fade(1, 0, () =>
        {
            if (turn == _turn)
            {
                Hide();
            }
        });
    }

    /// <summary>
    /// Shows the preview for the first visible control under <paramref name="root"/> that has one and passes
    /// <paramref name="filter"/> (off-screen renders, which have no pointer). Returns false when there is none.
    /// </summary>
    public bool ShowFirst(Visual root, Func<Control, bool>? filter = null)
    {
        var control = root.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.IsEffectivelyVisible && CardPreview.HasPreview(c) && (filter is null || filter(c)));
        if (control is null)
        {
            return false;
        }

        Show(control);
        return true;
    }

    private void Place(Control control)
    {
        if (this.GetVisualParent() is not { } surface || !surface.IsVisualAncestorOf(control)
            || control.TransformToVisual(this) is not { } toHost)
        {
            return;
        }

        _frame.Measure(Size.Infinity);
        var size = _frame.DesiredSize;
        var row = Box(new Rect(control.Bounds.Size).TransformToAABB(toHost));
        _anchor = row;
        Visual? panel = null;
        var (left, top) = CardPreviewLayout.Place(CardPreview.GetPlacement(control), row, size.Width, size.Height, Bounds.Width, Bounds.Height,
            () => BoundsIn(panel ??= PanelOf(control, surface)) ?? row,
            () => ListOf(control, panel ??= PanelOf(control, surface)) is { } owner && BoundsIn(owner) is { } list ? list : row);
        SetLeft(_frame, left);
        SetTop(_frame, top);
        PlaceRelated(row, left, top);
    }

    /// <summary>Where <paramref name="visual"/> is on this host; null when it cannot be mapped onto it.</summary>
    private PreviewRect? BoundsIn(Visual visual) =>
        visual.TransformToVisual(this) is { } to ? Box(new Rect(visual.Bounds.Size).TransformToAABB(to)) : null;

    private static PreviewRect Box(Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>The nearest list (items control) holding <paramref name="control"/> below <paramref name="panel"/>, if any.</summary>
    private static Visual? ListOf(Control control, Visual panel)
    {
        Visual node = control;
        while (node.GetVisualParent() is { } parent && parent != panel)
        {
            if (parent is ItemsControl list)
            {
                return list;
            }

            node = parent;
        }

        return null;
    }

    /// <summary>The control's top-level panel: its ancestor that sits directly on the same surface as this host.</summary>
    private static Visual PanelOf(Control control, Visual surface)
    {
        Visual node = control;
        while (node.GetVisualParent() is { } parent && parent != surface)
        {
            node = parent;
        }

        return node;
    }

    private static void Register(CardPreviewHost host)
    {
        lock (Hosts)
        {
            Hosts.RemoveAll(r => !r.TryGetTarget(out var h) || h == host);
            Hosts.Add(new WeakReference<CardPreviewHost>(host));
        }
    }

    private static void Unregister(CardPreviewHost host)
    {
        lock (Hosts)
        {
            Hosts.RemoveAll(r => !r.TryGetTarget(out var h) || h == host);
        }
    }
}
