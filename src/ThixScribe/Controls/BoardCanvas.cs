using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;
using Avalonia.Styling;
using Avalonia.VisualTree;
using MatDesktop;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>
/// The surface of the think board: the cards of a project (<see cref="BoardCard"/>) and the lines between them (<see cref="BoardLink"/>) on a
/// surface of <see cref="BoardService.BoardSize"/> that pans and zooms. A click selects a card or a line, dragging moves a card (saved once on
/// release), the right edge of a card changes its width, a double click on the surface makes a card there, on a card or a line it edits the
/// text in place; the round handle of the selected card (or <see cref="IsConnecting"/>) draws a line to another card. Every change goes
/// through <see cref="BoardService"/>; its <see cref="BusinessException"/> comes back as <see cref="Failed"/>. Deleting is the host's
/// (<see cref="DeleteRequested"/>), because it may ask first.
/// <para>
/// Drawing: the control paints the dots of the surface; a world layer (moved and scaled by one transform) holds the scene, cut into tiles of
/// the board (every card and line that is not selected; a tile is drawn again only when something in it, the selection or the theme changes,
/// and the compositor leaves out the tiles outside the view), and above it the live layer (the selected card with its lines, the selection
/// ring, the handle and the line being drawn – the only thing drawn again while dragging). Panning and zooming only change the transform, so a
/// few hundred cards stay smooth. Text layouts are kept per card until its text, width or element changes.
/// </para>
/// </summary>
public sealed class BoardCanvas : Control, ICustomHitTest
{
    public const double MinZoom = 0.25;
    public const double MaxZoom = 2;

    private const double DefaultCardWidth = 200;
    private const double MinCardWidth = 120;
    private const double MaxCardWidth = 600;
    private const double MinCardHeight = 46;
    private const double CardPadding = 12;
    private const double CardPaddingTop = 9;
    private const double CardPaddingBottom = 11;
    private const double EdgeThickness = 4;
    private const double IconSize = 16;
    private const double IconGap = 7;
    private const double TitleGap = 4;
    private const int MaxTextLines = 14;
    private const double ArrowLength = 9;
    private const double ArrowWidth = 9;
    private const double LineGap = 3;
    private const double LabelPaddingX = 8;
    private const double LabelPaddingY = 2;
    private const double LabelMaxWidth = 220;
    private const double HandleRadius = 9;
    private const double HandleDistance = 18;
    private const double ResizeZone = 5;
    private const double LineTolerance = 6;
    private const double DragThreshold = 4;
    private const double NudgeStep = 10;
    private const double DotSpacing = 32;
    private const double WheelStep = 50;
    private const double TileSize = 750;

    private static readonly double[] ZoomSteps = [0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2];

    private readonly Canvas _world = new() { Width = BoardService.BoardSize, Height = BoardService.BoardSize, RenderTransformOrigin = RelativePoint.TopLeft };
    private readonly MatrixTransform _transform = new();
    private readonly Dictionary<(int Column, int Row), BoardLayer> _linkTiles = [];
    private readonly Dictionary<(int Column, int Row), BoardLayer> _cardTiles = [];
    private readonly BoardLayer _live;
    private readonly TextBox _editor = new() { IsVisible = false };
    private readonly List<CardView> _cards = [];
    private readonly Dictionary<Guid, CardView> _cardsById = [];
    private readonly List<LinkView> _links = [];
    private readonly Dictionary<string, Geometry?> _icons = [];
    private Look? _look;
    private int _lookVersion;
    private Size _viewport;
    private double _zoom = 1;
    private Vector _offset;
    private bool _needsInitialView;
    private Guid? _selectedCard;
    private Guid? _selectedLink;
    private bool _isConnecting;
    private Guid? _connectSource;
    private Guid? _connectTarget;
    private Point _pointerWorld;
    private Gesture _gesture;
    private Point _pressPoint;
    private Vector _pressOffset;
    private Vector _grab;
    private bool _hasMoved;
    private Guid? _editingCard;
    private Guid? _editingLink;
    private bool _editingNewCard;
    private Cursor? _resizeCursor;
    private Cursor? _handCursor;
    private Cursor? _crossCursor;

    public BoardCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        FocusAdorner = null;
        AutomationProperties.SetName(this, T("Denkbrett", "Think board"));
        _live = new BoardLayer(RenderLive);
        _world.RenderTransform = _transform;
        _world.Children.Add(_live);
        _world.Children.Add(_editor);
        _editor.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        _editor.LostFocus += (_, _) => CommitEdit();
        LogicalChildren.Add(_world);
        VisualChildren.Add(_world);
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
    }

    /// <summary>The selection changed (a card, a line, nothing) or the colour of the selected card.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>The cards or lines shown changed (after loading or a change).</summary>
    public event EventHandler? ContentChanged;

    /// <summary>The zoom changed.</summary>
    public event EventHandler? ZoomChanged;

    /// <summary>The connect mode was switched or its first card chosen.</summary>
    public event EventHandler? ConnectingChanged;

    /// <summary>A change was saved (the host hides an earlier error).</summary>
    public event EventHandler? Saved;

    /// <summary>The business layer refused a change: its message.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Delete or Backspace with a selection (the host deletes, asking first when a card has lines).</summary>
    public event EventHandler? DeleteRequested;

    private enum Gesture
    {
        None,
        Pan,
        Move,
        Resize,
        Connect,
    }

    /// <summary>The project the board shows (null: none).</summary>
    public Guid? ProjectId { get; private set; }

    public IReadOnlyList<BoardCard> Cards => _cards.Select(view => view.Card).ToList();

    public IReadOnlyList<BoardLink> Links => _links.Select(view => view.Link).ToList();

    public int CardCount => _cards.Count;

    public Guid? SelectedCardId => _selectedCard;

    public Guid? SelectedLinkId => _selectedLink;

    public BoardCard? SelectedCard => SelectedView?.Card;

    public double Zoom => _zoom;

    /// <summary>A card's text or a line's label is being edited in place.</summary>
    public bool IsEditing => _editingCard is not null || _editingLink is not null;

    /// <summary>The text box of the editing in place (tests).</summary>
    public TextBox Editor => _editor;

    /// <summary>The first card of the line being drawn (connect mode or the handle), or null.</summary>
    public Guid? ConnectSourceId => _connectSource;

    /// <summary>The connect mode ("Verbinden"): a click on one card, then on another draws a line between them. Ends after one line or with Esc.</summary>
    public bool IsConnecting
    {
        get => _isConnecting;
        set
        {
            if (_isConnecting == value)
            {
                return;
            }

            _isConnecting = value;
            _connectSource = value ? _selectedCard : null;
            _connectTarget = null;
            Cursor = value ? _crossCursor ??= new Cursor(StandardCursorType.Cross) : null;
            _live.InvalidateVisual();
            ConnectingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private CardView? SelectedView => _selectedCard is { } id && _cardsById.TryGetValue(id, out var view) ? view : null;

    /// <summary>Shows the board of a project: another project starts with a view of all its cards; the same one keeps zoom and position.</summary>
    public void Show(Guid? projectId)
    {
        if (projectId != ProjectId)
        {
            CommitEdit();
            CancelGesture();
            ProjectId = projectId;
            _selectedCard = _selectedLink = null;
            IsConnecting = false;
            ClearViews();
            RedrawAll();
            _needsInitialView = true;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        Reload();
        if (_needsInitialView && _viewport.Width > 0)
        {
            _needsInitialView = false;
            FitToCards();
        }
    }

    /// <summary>Loads the cards and lines again (after a change here or from the cloud): zoom, position, selection and editing stay.</summary>
    public void Reload()
    {
        if (ProjectId is not { } projectId)
        {
            ClearViews();
            RedrawAll();
            ContentChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Only the tiles whose cards or lines look different now (or that lost one) are drawn again.
        var dirty = new HashSet<(int Column, int Row)>();
        var elements = ElementService.List(projectId).ToDictionary(element => element.Id);
        var previousCards = new Dictionary<Guid, CardView>(_cardsById);
        _cards.Clear();
        _cardsById.Clear();
        foreach (var card in BoardService.Cards(projectId))
        {
            var isNew = !previousCards.Remove(card.Id, out var view);
            view ??= new CardView { Card = card };
            view.Card = card;
            view.Element = card.ElementId is { } elementId && elements.TryGetValue(elementId, out var element) ? element : null;
            if (!IsDragging(card.Id))
            {
                view.X = card.X;
                view.Y = card.Y;
                view.Width = card.Width;
            }

            LayoutCard(view);
            var tile = TileOf(view);
            var signature = (view.X, view.Y, view.Width, view.Height, card.ColorIndex, view.LayoutKey);
            if (isNew || signature != view.Signature || tile != view.SceneTile)
            {
                dirty.Add(tile);
                dirty.Add(view.SceneTile);
            }

            view.Signature = signature;
            view.SceneTile = tile;
            _cards.Add(view);
            _cardsById[card.Id] = view;
        }

        foreach (var gone in previousCards.Values)
        {
            dirty.Add(gone.SceneTile);
            gone.Dispose();
        }

        var previousLinks = _links.ToDictionary(view => view.Link.Id);
        _links.Clear();
        foreach (var link in BoardService.Links(projectId))
        {
            if (!_cardsById.TryGetValue(link.FromId, out var from) || !_cardsById.TryGetValue(link.ToId, out var to))
            {
                continue;
            }

            var isNew = !previousLinks.Remove(link.Id, out var view);
            view ??= new LinkView { Link = link, From = from, To = to };
            view.Link = link;
            view.From = from;
            view.To = to;
            LayoutLabel(view);
            var signature = (from.Bounds, to.Bounds, view.LabelKey);
            if (isNew || signature != view.Signature || from.SceneTile != view.SceneTile)
            {
                dirty.Add(from.SceneTile);
                dirty.Add(view.SceneTile);
            }

            view.Signature = signature;
            view.SceneTile = from.SceneTile;
            _links.Add(view);
        }

        foreach (var gone in previousLinks.Values)
        {
            dirty.Add(gone.SceneTile);
            gone.Dispose();
        }

        KeepWhatIsStillThere();
        foreach (var tile in dirty)
        {
            InvalidateTile(tile);
        }

        _live.InvalidateVisual();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects a card or a line (or nothing).</summary>
    public void Select(Guid? cardId, Guid? linkId = null)
    {
        var card = cardId is { } id && _cardsById.ContainsKey(id) ? cardId : null;
        var link = card is null && linkId is { } lid && _links.Any(view => view.Link.Id == lid) ? linkId : null;
        if (card == _selectedCard && link == _selectedLink)
        {
            return;
        }

        // the card or line that was selected goes back into its tile, the new one leaves its tile for the live layer
        InvalidateAround(_selectedCard, _selectedLink);
        _selectedCard = card;
        _selectedLink = link;
        InvalidateAround(card, link);
        _live.InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A new card in the middle of what is visible (a little aside when another card lies right there); its text is edited at once.</summary>
    public BoardCard? AddCardInView() => AddCard(FreeSpotInView(), "", SelectedView?.Card.ColorIndex ?? 0, null, edit: true);

    /// <summary>A card for an element of the world (in the middle of the view); when it lies on the board already, that card is chosen and shown.</summary>
    public BoardCard? AddElementCard(StoryElement element)
    {
        if (_cards.FirstOrDefault(view => view.Card.ElementId == element.Id) is { } existing)
        {
            Select(existing.Id);
            CenterOn(existing.Id);
            return existing.Card;
        }

        return AddCard(FreeSpotInView(), "", element.ColorIndex, element.Id, edit: false);
    }

    /// <summary>Gives the selected card a colour of the palette.</summary>
    public void SetColor(int colorIndex)
    {
        if (SelectedView is not { } view || view.Card.ColorIndex == colorIndex)
        {
            return;
        }

        var updated = Call(() => BoardService.UpdateCard(view.Id, view.Card.Text, colorIndex));
        if (updated is null)
        {
            return;
        }

        view.Card = updated;
        _live.InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Edits the text of the selected card or the label of the selected line in place.</summary>
    public void EditSelection()
    {
        if (_selectedCard is { } card)
        {
            BeginEditCard(card);
        }
        else if (_selectedLink is { } link)
        {
            BeginEditLink(link);
        }
    }

    /// <summary>How many lines a card has.</summary>
    public int LinkCountOf(Guid cardId) => _links.Count(view => view.Link.FromId == cardId || view.Link.ToId == cardId);

    /// <summary>What a card is called in a message: its element's name or the beginning of its text.</summary>
    public string TitleOf(BoardCard card)
    {
        var name = _cardsById.TryGetValue(card.Id, out var view) && view.Element is { } element ? element.Name : card.Text.ReplaceLineEndings(" ").Trim();
        if (name.Length == 0)
        {
            return T("Leere Karte", "Empty card");
        }

        return name.Length > 40 ? name[..39].TrimEnd() + "…" : name;
    }

    /// <summary>Where a card lies on the board (board coordinates), as it is drawn.</summary>
    public Rect? BoundsOf(Guid cardId) => _cardsById.TryGetValue(cardId, out var view) ? view.Bounds : null;

    /// <summary>Where a line is drawn (board coordinates): from the edge of one card to the edge of the other.</summary>
    public (Point Start, Point End)? LineOf(Guid linkId) =>
        _links.FirstOrDefault(view => view.Link.Id == linkId) is { } link ? (ShapeOf(link).Start, ShapeOf(link).End) : null;

    /// <summary>A point of the board in the coordinates of this control.</summary>
    public Point ToLocal(Point world) => new(world.X * _zoom + _offset.X, world.Y * _zoom + _offset.Y);

    /// <summary>A point of this control in the coordinates of the board.</summary>
    public Point ToWorld(Point local) => new((local.X - _offset.X) / _zoom, (local.Y - _offset.Y) / _zoom);

    public void ZoomIn() => ZoomTo(ZoomSteps.FirstOrDefault(step => step > _zoom + 0.001, MaxZoom));

    public void ZoomOut() => ZoomTo(ZoomSteps.LastOrDefault(step => step < _zoom - 0.001, MinZoom));

    /// <summary>Zooms to <paramref name="zoom"/> (25 % … 200 %) around a point of this control (the middle when null): that point stays where it is.</summary>
    public void ZoomTo(double zoom, Point? around = null)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(zoom - _zoom) < 0.0001)
        {
            return;
        }

        var anchor = around ?? new Point(_viewport.Width / 2, _viewport.Height / 2);
        var world = ToWorld(anchor);
        _zoom = zoom;
        _offset = new Vector(anchor.X - world.X * zoom, anchor.Y - world.Y * zoom);
        ApplyView();
        _live.InvalidateVisual();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Einpassen": every card in view (at most 100 %), in the middle.</summary>
    public void FitToCards()
    {
        if (_viewport.Width <= 0 || _viewport.Height <= 0)
        {
            _needsInitialView = true;
            return;
        }

        var zoom = 1.0;
        var area = new Rect(0, 0, _viewport.Width, _viewport.Height);
        if (_cards.Count > 0)
        {
            area = _cards.Select(view => view.Bounds).Aggregate((all, next) => all.Union(next)).Inflate(48);
            zoom = Math.Clamp(Math.Min(_viewport.Width / area.Width, _viewport.Height / area.Height), MinZoom, 1);
        }

        _zoom = zoom;
        _offset = new Vector((_viewport.Width - area.Width * zoom) / 2 - area.X * zoom, (_viewport.Height - area.Height * zoom) / 2 - area.Y * zoom);
        ApplyView();
        _live.InvalidateVisual();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves the view so that a card is in the middle.</summary>
    public void CenterOn(Guid cardId)
    {
        if (!_cardsById.TryGetValue(cardId, out var view))
        {
            return;
        }

        var center = view.Bounds.Center;
        _offset = new Vector(_viewport.Width / 2 - center.X * _zoom, _viewport.Height / 2 - center.Y * _zoom);
        ApplyView();
    }

    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        _world.Measure(Size.Infinity);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _world.Arrange(new Rect(0, 0, BoardService.BoardSize, BoardService.BoardSize));
        _viewport = finalSize;
        if (finalSize.Width > 0 && finalSize.Height > 0)
        {
            if (_needsInitialView)
            {
                _needsInitialView = false;
                FitToCards();
            }
            else
            {
                ApplyView();
            }
        }

        return finalSize;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CommitEdit();
        CancelGesture();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>The dots of the surface (in the coordinates of the screen, so that panning only paints them).</summary>
    public override void Render(DrawingContext context)
    {
        if (_look?.Dot is not { } dot || _viewport.Width <= 0)
        {
            return;
        }

        var spacing = DotSpacing * _zoom;
        while (spacing < 24)
        {
            spacing *= 2;
        }

        var size = _zoom < 0.6 ? 1.5 : 2;
        var board = new Rect(_offset.X, _offset.Y, BoardService.BoardSize * _zoom, BoardService.BoardSize * _zoom).Intersect(new Rect(_viewport));
        var startX = _offset.X + Math.Ceiling((board.X - _offset.X) / spacing) * spacing;
        var startY = _offset.Y + Math.Ceiling((board.Y - _offset.Y) / spacing) * spacing;
        for (var y = startY; y < board.Bottom; y += spacing)
        {
            for (var x = startX; x < board.Right; x += spacing)
            {
                context.FillRectangle(dot, new Rect(x - size / 2, y - size / 2, size, size));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsInsideEditor(e.Source))
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed && !point.Properties.IsMiddleButtonPressed)
        {
            return;
        }

        e.Handled = true;
        if (IsEditing)
        {
            CommitEdit();
        }

        Focus();
        var local = point.Position;
        var world = ToWorld(local);
        _pressPoint = local;
        _pointerWorld = world;
        _hasMoved = false;
        if (point.Properties.IsMiddleButtonPressed)
        {
            Begin(Gesture.Pan, e);
            return;
        }

        if (_isConnecting)
        {
            PressWhileConnecting(e, local, world);
            return;
        }

        if (SelectedView is { } selected && HitsHandle(selected, local))
        {
            _connectSource = selected.Id;
            _connectTarget = null;
            Begin(Gesture.Connect, e);
            return;
        }

        var (card, onEdge) = HitCard(local, world);
        if (card is not null)
        {
            Select(card.Id);
            if (onEdge)
            {
                _grab = new Vector(card.X + card.Width - world.X, 0);
                Begin(Gesture.Resize, e);
            }
            else if (e.ClickCount >= 2)
            {
                BeginEditCard(card.Id);
            }
            else
            {
                _grab = world - new Point(card.X, card.Y);
                Begin(Gesture.Move, e);
            }

            return;
        }

        if (HitLink(world) is { } link)
        {
            Select(null, link.Link.Id);
            if (e.ClickCount >= 2)
            {
                BeginEditLink(link.Link.Id);
            }

            return;
        }

        Select(null);
        if (e.ClickCount >= 2)
        {
            AddCard(new Point(world.X - DefaultCardWidth / 2, world.Y - MinCardHeight / 2), "", 0, null, edit: true);
            return;
        }

        Begin(Gesture.Pan, e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var local = e.GetPosition(this);
        var world = ToWorld(local);
        if (_gesture == Gesture.None)
        {
            Hover(local, world);
            return;
        }

        if (!_hasMoved && Distance(local, _pressPoint) < DragThreshold)
        {
            return;
        }

        _hasMoved = true;
        switch (_gesture)
        {
            case Gesture.Pan:
                _offset = _pressOffset + (local - _pressPoint);
                ApplyView();
                break;
            case Gesture.Move when SelectedView is { } view:
                view.X = ClampPosition(world.X - _grab.X);
                view.Y = ClampPosition(world.Y - _grab.Y);
                _live.InvalidateVisual();
                break;
            case Gesture.Resize when SelectedView is { } view:
                view.Width = Math.Clamp(world.X + _grab.X - view.X, MinCardWidth, MaxCardWidth);
                LayoutCard(view);
                _live.InvalidateVisual();
                break;
            case Gesture.Connect:
                TrackConnectTarget(local, world);
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_gesture == Gesture.None)
        {
            return;
        }

        var gesture = _gesture;
        _gesture = Gesture.None;
        e.Handled = true;
        e.Pointer.Capture(null);
        Finish(gesture);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_gesture == Gesture.None)
        {
            return;
        }

        var gesture = _gesture;
        _gesture = Gesture.None;
        Finish(gesture);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            ZoomTo(_zoom * Math.Pow(1.1, e.Delta.Y), e.GetPosition(this));
            return;
        }

        var delta = e.Delta;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && delta.X == 0)
        {
            delta = new Vector(delta.Y, 0);
        }

        _offset += delta * WheelStep;
        ApplyView();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || IsEditing)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Delete or Key.Back when _selectedCard is not null || _selectedLink is not null:
                e.Handled = true;
                DeleteRequested?.Invoke(this, EventArgs.Empty);
                break;
            case Key.Left when _selectedCard is not null:
                e.Handled = true;
                Nudge(-NudgeStep, 0);
                break;
            case Key.Right when _selectedCard is not null:
                e.Handled = true;
                Nudge(NudgeStep, 0);
                break;
            case Key.Up when _selectedCard is not null:
                e.Handled = true;
                Nudge(0, -NudgeStep);
                break;
            case Key.Down when _selectedCard is not null:
                e.Handled = true;
                Nudge(0, NudgeStep);
                break;
            case Key.Enter or Key.F2 when _selectedCard is not null || _selectedLink is not null:
                e.Handled = true;
                EditSelection();
                break;
            case Key.Escape when _isConnecting:
                e.Handled = true;
                IsConnecting = false;
                break;
            case Key.Escape when _selectedCard is not null || _selectedLink is not null:
                e.Handled = true;
                Select(null);
                break;
        }
    }

    // ----- gestures -----

    private void Begin(Gesture gesture, PointerPressedEventArgs e)
    {
        _gesture = gesture;
        _pressOffset = _offset;
        e.Pointer.Capture(this);
    }

    private void Finish(Gesture gesture)
    {
        switch (gesture)
        {
            case Gesture.Move when _hasMoved && SelectedView is { } view:
                SavePosition(view, null);
                break;
            case Gesture.Resize when _hasMoved && SelectedView is { } view:
                SavePosition(view, view.Width);
                break;
            case Gesture.Connect:
                FinishConnect();
                break;
        }
    }

    /// <summary>Ends a drag without saving (the page is left, another project is shown): the card goes back to where it is stored.</summary>
    private void CancelGesture()
    {
        if (_gesture == Gesture.None)
        {
            return;
        }

        _gesture = Gesture.None;
        _connectTarget = null;
        if (!_isConnecting)
        {
            _connectSource = null;
        }

        if (SelectedView is { } view)
        {
            view.X = view.Card.X;
            view.Y = view.Card.Y;
            view.Width = view.Card.Width;
            LayoutCard(view);
        }

        _live.InvalidateVisual();
    }

    private bool IsDragging(Guid cardId) => _gesture is Gesture.Move or Gesture.Resize && _hasMoved && _selectedCard == cardId;

    private void Hover(Point local, Point world)
    {
        if (_isConnecting)
        {
            if (_connectSource is not null)
            {
                TrackConnectTarget(local, world);
            }

            return;
        }

        if (SelectedView is { } selected && !IsEditing && HitsHandle(selected, local))
        {
            Cursor = _handCursor ??= new Cursor(StandardCursorType.Hand);
            return;
        }

        var (card, onEdge) = HitCard(local, world);
        Cursor = card is not null && onEdge ? _resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast) : null;
    }

    private void PressWhileConnecting(PointerPressedEventArgs e, Point local, Point world)
    {
        var (card, _) = HitCard(local, world);
        if (card is null)
        {
            Begin(Gesture.Pan, e);
            return;
        }

        if (_connectSource is { } source && source != card.Id)
        {
            Connect(source, card.Id);
            return;
        }

        _connectSource = card.Id;
        _connectTarget = null;
        Select(card.Id);
        Begin(Gesture.Connect, e);
        ConnectingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void TrackConnectTarget(Point local, Point world)
    {
        _pointerWorld = world;
        var (card, _) = HitCard(local, world);
        _connectTarget = card is not null && card.Id != _connectSource ? card.Id : null;
        _live.InvalidateVisual();
    }

    private void FinishConnect()
    {
        if (_connectSource is { } source && _connectTarget is { } target)
        {
            Connect(source, target);
            return;
        }

        // In the connect mode a click chooses the first card and the next click the other one; a drag that ends on the surface starts over.
        if (!_isConnecting || _hasMoved)
        {
            _connectSource = null;
            ConnectingChanged?.Invoke(this, EventArgs.Empty);
        }

        _connectTarget = null;
        _live.InvalidateVisual();
    }

    /// <summary>Draws a line from one card to another (joining a pair again keeps its label), then asks for a label in place.</summary>
    private void Connect(Guid from, Guid to)
    {
        var existing = _links.FirstOrDefault(view => (view.Link.FromId == from && view.Link.ToId == to) || (view.Link.FromId == to && view.Link.ToId == from));
        var link = Call(() => BoardService.Link(from, to, existing?.Link.Label ?? ""));
        _connectSource = null;
        _connectTarget = null;
        IsConnecting = false;
        if (link is null)
        {
            _live.InvalidateVisual();
            return;
        }

        Reload();
        Select(null, link.Id);
        BeginEditLink(link.Id);
    }

    private void SavePosition(CardView view, double? width)
    {
        var updated = Call(() => BoardService.MoveCard(view.Id, view.X, view.Y, width));
        if (updated is null)
        {
            Reload();
            return;
        }

        view.Card = updated;
        view.X = updated.X;
        view.Y = updated.Y;
        view.Width = updated.Width;
        LayoutCard(view);
        _live.InvalidateVisual();
    }

    private void Nudge(double dx, double dy)
    {
        if (SelectedView is not { } view)
        {
            return;
        }

        view.X = ClampPosition(view.X + dx);
        view.Y = ClampPosition(view.Y + dy);
        SavePosition(view, null);
    }

    private BoardCard? AddCard(Point topLeft, string text, int colorIndex, Guid? elementId, bool edit)
    {
        if (ProjectId is not { } projectId)
        {
            return null;
        }

        var card = Call(() => BoardService.AddCard(projectId, topLeft.X, topLeft.Y, text, colorIndex, elementId));
        if (card is null)
        {
            return null;
        }

        Reload();
        Select(card.Id);
        if (edit)
        {
            BeginEditCard(card.Id, isNew: true);
        }

        return card;
    }

    /// <summary>Where a new card goes: the free place nearest to the middle of the view (searched outwards in steps), on no card, line or label.</summary>
    private Point FreeSpotInView()
    {
        const double step = 32;
        const int rings = 12;
        var size = new Size(DefaultCardWidth, 64);
        var center = ToWorld(new Point(_viewport.Width / 2, _viewport.Height / 2));
        var start = new Point(ClampPosition(center.X - size.Width / 2), ClampPosition(center.Y - size.Height / 2));
        var lines = _links.Select(ShapeOf).ToList();
        var candidates =
            from column in Enumerable.Range(-rings, 2 * rings + 1)
            from row in Enumerable.Range(-rings, 2 * rings + 1)
            orderby column * column + row * row
            select new Point(ClampPosition(start.X + column * step), ClampPosition(start.Y + row * step));
        foreach (var spot in candidates)
        {
            var area = new Rect(spot, size).Inflate(12);
            if (!_cards.Any(view => view.Bounds.Intersects(area))
                && !lines.Any(line => (line.HasLine && Crosses(area, line.Start, line.End)) || line.LabelBounds.Intersects(area)))
            {
                return spot;
            }
        }

        return start;
    }

    /// <summary>Whether a line from <paramref name="start"/> to <paramref name="end"/> runs through <paramref name="area"/> (Liang–Barsky).</summary>
    private static bool Crosses(Rect area, Point start, Point end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        double enter = 0, leave = 1;
        foreach (var (p, q) in new[] { (-dx, start.X - area.Left), (dx, area.Right - start.X), (-dy, start.Y - area.Top), (dy, area.Bottom - start.Y) })
        {
            if (Math.Abs(p) < 1e-9)
            {
                if (q < 0)
                {
                    return false;
                }

                continue;
            }

            var t = q / p;
            if (p < 0)
            {
                enter = Math.Max(enter, t);
            }
            else
            {
                leave = Math.Min(leave, t);
            }

            if (enter > leave)
            {
                return false;
            }
        }

        return true;
    }

    // ----- editing in place -----

    private void BeginEditCard(Guid cardId, bool isNew = false)
    {
        if (!_cardsById.TryGetValue(cardId, out var view))
        {
            return;
        }

        CommitEdit();
        _editingCard = cardId;
        _editingNewCard = isNew;
        _editor.AcceptsReturn = true;
        _editor.TextWrapping = TextWrapping.Wrap;
        _editor.MaxLength = BoardService.MaxTextLength;
        _editor.Watermark = view.Element is null ? T("Ein Gedanke, eine Frage, eine Idee …", "A thought, a question, an idea …") : F("Notiz zu {0}", "Note on {0}", view.Element.Name);
        _editor.FontSize = MatTokens.Type.FsMd;
        _editor.Padding = new Thickness(CardPadding - 1, EdgeThickness + CardPaddingTop - 1, CardPadding - 1, CardPaddingBottom - 1);
        _editor.Width = view.Width;
        _editor.MinHeight = view.Height;
        _editor.Text = view.Card.Text;
        AutomationProperties.SetName(_editor, T("Text der Karte", "Text of the card"));
        ShowEditor(view.X, view.Y);
    }

    private void BeginEditLink(Guid linkId)
    {
        if (_links.FirstOrDefault(view => view.Link.Id == linkId) is not { } link)
        {
            return;
        }

        CommitEdit();
        _editingLink = linkId;
        _editor.AcceptsReturn = false;
        _editor.TextWrapping = TextWrapping.NoWrap;
        _editor.MaxLength = 60;
        _editor.Watermark = T("Beschriftung (optional)", "Label (optional)");
        _editor.FontSize = MatTokens.Type.FsSm;
        _editor.ClearValue(TextBox.PaddingProperty);
        _editor.Width = 190;
        _editor.MinHeight = 0;
        _editor.Text = link.Link.Label;
        AutomationProperties.SetName(_editor, T("Beschriftung der Linie", "Label of the link"));
        var middle = ShapeOf(link).Middle;
        ShowEditor(middle.X - 95, middle.Y - 16);
    }

    private void ShowEditor(double x, double y)
    {
        Canvas.SetLeft(_editor, x);
        Canvas.SetTop(_editor, y);
        EnsureVisible(new Rect(x, y, _editor.Width, Math.Max(_editor.MinHeight, 40) + 24));
        _editor.IsVisible = true;
        _live.InvalidateVisual();
        _editor.Focus();
        _editor.CaretIndex = _editor.Text?.Length ?? 0;
        if (_editingLink is not null)
        {
            _editor.SelectAll();
        }
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEdit();
        }
        else if (e.Key == Key.Enter && (_editingLink is not null || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0))
        {
            e.Handled = true;
            CommitEdit();
        }
    }

    /// <summary>Saves what the editor holds (Enter with Ctrl/Cmd, a click elsewhere, leaving the page).</summary>
    private void CommitEdit()
    {
        if (!IsEditing)
        {
            return;
        }

        var text = (_editor.Text ?? "").Trim();
        var cardId = _editingCard;
        var linkId = _editingLink;
        CloseEditor();
        if (cardId is { } card && _cardsById.TryGetValue(card, out var view) && text != view.Card.Text)
        {
            var updated = Call(() => BoardService.UpdateCard(card, text, view.Card.ColorIndex));
            if (updated is not null)
            {
                view.Card = updated;
                LayoutCard(view);
                InvalidateAround(card, null);
                _live.InvalidateVisual();
            }
        }
        else if (linkId is { } id && _links.FirstOrDefault(candidate => candidate.Link.Id == id) is { } link && text != link.Link.Label)
        {
            if (Call(() => BoardService.Link(link.Link.FromId, link.Link.ToId, text)) is not null)
            {
                Reload();
            }
        }
    }

    /// <summary>Esc: the text stays as it was; a card that was just made and is still empty goes again.</summary>
    private void CancelEdit()
    {
        var cardId = _editingCard;
        var isNew = _editingNewCard;
        CloseEditor();
        if (isNew && cardId is { } id && _cardsById.TryGetValue(id, out var view) && view.Card.Text.Length == 0 && view.Card.ElementId is null)
        {
            try
            {
                BoardService.DeleteCard(id);
                Reload();
            }
            catch (BusinessException exception)
            {
                Failed?.Invoke(this, exception.Message);
            }
        }
    }

    private void CloseEditor()
    {
        var hadFocus = _editor.IsKeyboardFocusWithin;
        _editingCard = null;
        _editingLink = null;
        _editingNewCard = false;
        _editor.IsVisible = false;
        if (hadFocus)
        {
            Focus();
        }

        _live.InvalidateVisual();
    }

    private bool IsInsideEditor(object? source) => source is Visual visual && (visual == _editor || _editor.IsVisualAncestorOf(visual));

    // ----- data -----

    private T? Call<T>(Func<T> change)
        where T : class
    {
        try
        {
            var result = change();
            Saved?.Invoke(this, EventArgs.Empty);
            return result;
        }
        catch (BusinessException exception)
        {
            Failed?.Invoke(this, exception.Message);
            return null;
        }
    }

    /// <summary>After loading: the selection, the first card of a line and the editor only stay while their card or line is still there.</summary>
    private void KeepWhatIsStillThere()
    {
        var selectionGone = false;
        if (_selectedCard is { } card && !_cardsById.ContainsKey(card))
        {
            _selectedCard = null;
            selectionGone = true;
        }

        if (_selectedLink is { } link && _links.All(view => view.Link.Id != link))
        {
            _selectedLink = null;
            selectionGone = true;
        }

        if (_connectSource is { } source && !_cardsById.ContainsKey(source))
        {
            _connectSource = null;
        }

        if ((_editingCard is { } editing && !_cardsById.ContainsKey(editing)) || (_editingLink is { } editingLink && _links.All(view => view.Link.Id != editingLink)))
        {
            CloseEditor();
        }

        if (_gesture != Gesture.None && _gesture != Gesture.Pan && SelectedView is null)
        {
            _gesture = Gesture.None;
        }

        if (selectionGone)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ClearViews()
    {
        foreach (var view in _cards)
        {
            view.Dispose();
        }

        foreach (var view in _links)
        {
            view.Dispose();
        }

        _cards.Clear();
        _cardsById.Clear();
        _links.Clear();
    }

    // ----- view -----

    private void ApplyView()
    {
        _offset = ClampOffset(_offset);
        _transform.Matrix = Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_offset.X, _offset.Y);
        InvalidateVisual();
    }

    /// <summary>Pans as little as needed to bring a part of the board (board coordinates) into view, with a margin.</summary>
    private void EnsureVisible(Rect area)
    {
        const double margin = 16;
        if (_viewport.Width <= 0 || _viewport.Height <= 0)
        {
            return;
        }

        var topLeft = ToLocal(area.TopLeft);
        var bottomRight = ToLocal(area.BottomRight);
        double Shift(double start, double end, double view) =>
            end > view - margin ? Math.Max(view - margin - end, margin - start) : start < margin ? margin - start : 0;
        var shift = new Vector(Shift(topLeft.X, bottomRight.X, _viewport.Width), Shift(topLeft.Y, bottomRight.Y, _viewport.Height));
        if (shift != default)
        {
            _offset += shift;
            ApplyView();
        }
    }

    /// <summary>The board may be pushed until its edge reaches the middle of the view, not further.</summary>
    private Vector ClampOffset(Vector offset)
    {
        if (_viewport.Width <= 0 || _viewport.Height <= 0)
        {
            return offset;
        }

        var extent = BoardService.BoardSize * _zoom;
        return new Vector(
            Math.Clamp(offset.X, _viewport.Width / 2 - extent, _viewport.Width / 2),
            Math.Clamp(offset.Y, _viewport.Height / 2 - extent, _viewport.Height / 2));
    }

    private static double ClampPosition(double value) => Math.Clamp(value, 0, BoardService.BoardSize - MinCardWidth);

    /// <summary>Draws every tile and the live layer again (another project, another theme).</summary>
    private void RedrawAll()
    {
        foreach (var tile in _cardTiles.Keys.Concat(_linkTiles.Keys).Concat(_cards.Select(view => view.SceneTile)).ToList())
        {
            InvalidateTile(tile);
        }

        _live.InvalidateVisual();
    }

    // ----- tiles of the scene -----
    // The scene is cut into tiles of the board (TileSize square), each a layer of its own: the compositor leaves out the tiles outside the
    // view, and a change draws only the tiles it touches. A card belongs to the tile of its top left corner (SceneTile, fixed at loading), a
    // line to the tile of its first card; every line tile lies below every card tile, so lines never cover cards.

    private static (int Column, int Row) TileOf(CardView view) => ((int)Math.Floor(view.X / TileSize), (int)Math.Floor(view.Y / TileSize));

    private void InvalidateTile((int Column, int Row) tile)
    {
        TileLayer(_linkTiles, tile, isLinks: true).InvalidateVisual();
        TileLayer(_cardTiles, tile, isLinks: false).InvalidateVisual();
    }

    /// <summary>The tiles a card (with its lines) or a line is drawn in.</summary>
    private void InvalidateAround(Guid? cardId, Guid? linkId)
    {
        if (cardId is { } card && _cardsById.TryGetValue(card, out var view))
        {
            InvalidateTile(view.SceneTile);
            foreach (var link in _links.Where(link => link.Link.FromId == card || link.Link.ToId == card))
            {
                InvalidateTile(link.SceneTile);
            }
        }

        if (linkId is { } id && _links.FirstOrDefault(link => link.Link.Id == id) is { } selected)
        {
            InvalidateTile(selected.SceneTile);
        }
    }

    private BoardLayer TileLayer(Dictionary<(int Column, int Row), BoardLayer> tiles, (int Column, int Row) tile, bool isLinks)
    {
        if (tiles.TryGetValue(tile, out var layer))
        {
            return layer;
        }

        layer = isLinks ? new BoardLayer(context => RenderLinkTile(context, tile)) : new BoardLayer(context => RenderCardTile(context, tile));
        _world.Children.Insert(isLinks ? _linkTiles.Count : _linkTiles.Count + _cardTiles.Count, layer);
        tiles[tile] = layer;
        return layer;
    }

    // ----- hit testing -----

    /// <summary>The topmost card under the pointer and whether the pointer is on its right edge (to change the width).</summary>
    private (CardView? Card, bool OnEdge) HitCard(Point local, Point world)
    {
        foreach (var view in TopDown())
        {
            var topLeft = ToLocal(new Point(view.X, view.Y));
            var bottomRight = ToLocal(new Point(view.X + view.Width, view.Y + view.Height));
            if (Math.Abs(local.X - bottomRight.X) <= ResizeZone && local.Y >= topLeft.Y && local.Y <= bottomRight.Y)
            {
                return (view, true);
            }

            if (view.Bounds.Contains(world))
            {
                return (view, false);
            }
        }

        return (null, false);
    }

    private IEnumerable<CardView> TopDown()
    {
        if (SelectedView is { } selected)
        {
            yield return selected;
        }

        for (var index = _cards.Count - 1; index >= 0; index--)
        {
            if (_cards[index].Id != _selectedCard)
            {
                yield return _cards[index];
            }
        }
    }

    private LinkView? HitLink(Point world)
    {
        var tolerance = LineTolerance / _zoom;
        for (var index = _links.Count - 1; index >= 0; index--)
        {
            var link = _links[index];
            var shape = ShapeOf(link);
            if (link.Label is not null && shape.LabelBounds.Contains(world))
            {
                return link;
            }

            if (shape.HasLine && DistanceToSegment(world, shape.Start, shape.End) <= tolerance)
            {
                return link;
            }
        }

        return null;
    }

    private bool HitsHandle(CardView view, Point local) => Distance(local, ToLocal(HandleCenter(view))) <= HandleRadius + 3;

    private Point HandleCenter(CardView view) => new(view.X + view.Width + HandleDistance / _zoom, view.Y + view.Height / 2);

    private static double DistanceToSegment(Point point, Point start, Point end)
    {
        Vector segment = end - start;
        var lengthSquared = segment.SquaredLength;
        if (lengthSquared < 0.0001)
        {
            return Distance(point, start);
        }

        var t = Math.Clamp(Vector.Dot(point - start, segment) / lengthSquared, 0, 1);
        return Distance(point, start + segment * t);
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ----- layout of cards and lines -----

    private void LayoutCard(CardView view)
    {
        if (_look is not { } look)
        {
            return;
        }

        var element = view.Element;
        var key = $"{_lookVersion}|{view.Width}|{view.Card.Text}|{element?.Name}|{element?.Kind}";
        if (key == view.LayoutKey)
        {
            return;
        }

        view.LayoutKey = key;
        view.DisposeLayouts();
        var inner = Math.Max(24, view.Width - 2 * CardPadding);
        var height = EdgeThickness + CardPaddingTop;
        if (element is not null)
        {
            view.Icon = ElementFields.IconOf(element.Kind);
            view.Title = new TextLayout(element.Name, look.Bold, MatTokens.Type.FsMd, look.Text, textWrapping: TextWrapping.Wrap,
                textTrimming: TextTrimming.CharacterEllipsis, maxWidth: inner - IconSize - IconGap, maxLines: 3);
            height += Math.Max(IconSize + 2, view.Title.Height);
        }

        var text = view.Card.Text;
        var showText = text.Length > 0 && !string.Equals(text, element?.Name, StringComparison.Ordinal);
        if (showText || element is null)
        {
            if (element is not null)
            {
                height += TitleGap;
            }

            view.Body = showText
                ? new TextLayout(text, look.Regular, MatTokens.Type.FsMd, look.Text, textWrapping: TextWrapping.Wrap, textTrimming: TextTrimming.WordEllipsis,
                    maxWidth: inner, maxLines: MaxTextLines)
                : new TextLayout(T("Doppelklick zum Schreiben", "Double-click to write"), look.Italic, MatTokens.Type.FsMd, look.TextFaint, textWrapping: TextWrapping.Wrap, maxWidth: inner);
            height += view.Body.Height;
        }

        view.Height = Math.Max(MinCardHeight, height + CardPaddingBottom);
    }

    private void LayoutLabel(LinkView link)
    {
        if (_look is not { } look)
        {
            return;
        }

        var key = $"{_lookVersion}|{link.Link.Label}";
        if (key == link.LabelKey)
        {
            return;
        }

        link.LabelKey = key;
        link.Dispose();
        link.Label = link.Link.Label.Length == 0
            ? null
            : new TextLayout(link.Link.Label, look.Regular, MatTokens.Type.FsXs, look.TextMuted, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: LabelMaxWidth, maxLines: 1);
    }

    /// <summary>Where a line runs: from the edge of one card towards the other (not from the middles hidden under the cards), with its label in the middle.</summary>
    private static LinkShape ShapeOf(LinkView link)
    {
        var from = link.From.Bounds;
        var to = link.To.Bounds;
        var start = EdgePoint(from, to.Center);
        var end = EdgePoint(to, from.Center);
        Vector along = end - start;
        var hasLine = !from.Intersects(to) && along.Length > ArrowLength + 2 * LineGap + 2 && Vector.Dot(along, to.Center - from.Center) > 0;
        if (hasLine)
        {
            var direction = along.Normalize();
            start += direction * LineGap;
            end -= direction * LineGap;
        }

        var middle = hasLine
            ? new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2)
            : new Point((from.Center.X + to.Center.X) / 2, (from.Center.Y + to.Center.Y) / 2);
        var label = default(Rect);
        if (link.Label is { } layout)
        {
            var size = new Size(layout.WidthIncludingTrailingWhitespace + 2 * LabelPaddingX, layout.Height + 2 * LabelPaddingY);
            label = new Rect(middle.X - size.Width / 2, middle.Y - size.Height / 2, size.Width, size.Height);
        }

        return new LinkShape(start, end, middle, label, hasLine);
    }

    private static Point EdgePoint(Rect rect, Point toward)
    {
        var center = rect.Center;
        Vector direction = toward - center;
        if (Math.Abs(direction.X) < 0.0001 && Math.Abs(direction.Y) < 0.0001)
        {
            return center;
        }

        var tx = Math.Abs(direction.X) < 0.0001 ? double.PositiveInfinity : rect.Width / 2 / Math.Abs(direction.X);
        var ty = Math.Abs(direction.Y) < 0.0001 ? double.PositiveInfinity : rect.Height / 2 / Math.Abs(direction.Y);
        return center + direction * Math.Min(tx, ty);
    }

    // ----- drawing -----

    private void ApplyTheme()
    {
        if (this.GetVisualRoot() is null)
        {
            return;
        }

        _look = Look.Read(this);
        _lookVersion++;
        _icons.Clear();
        foreach (var view in _cards)
        {
            LayoutCard(view);
        }

        foreach (var link in _links)
        {
            LayoutLabel(link);
        }

        RedrawAll();
        InvalidateVisual();
    }

    /// <summary>The lines of one tile that are not selected (drawn again only when they, the selection or the theme change).</summary>
    private void RenderLinkTile(DrawingContext context, (int Column, int Row) tile)
    {
        if (_look is not { } look)
        {
            return;
        }

        foreach (var link in _links)
        {
            if (link.SceneTile == tile && !IsLive(link))
            {
                DrawLink(context, link, look, selected: false);
            }
        }
    }

    /// <summary>The cards of one tile that are not selected.</summary>
    private void RenderCardTile(DrawingContext context, (int Column, int Row) tile)
    {
        if (_look is not { } look)
        {
            return;
        }

        foreach (var view in _cards)
        {
            if (view.SceneTile == tile && view.Id != _selectedCard)
            {
                DrawCard(context, view, look);
            }
        }
    }

    /// <summary>The live layer: the selected card with its lines, the selection, the handle and the line being drawn (drawn again while dragging).</summary>
    private void RenderLive(DrawingContext context)
    {
        if (_look is not { } look)
        {
            return;
        }

        foreach (var link in _links)
        {
            if (IsLive(link))
            {
                DrawLink(context, link, look, selected: link.Link.Id == _selectedLink);
            }
        }

        if (SelectedView is { } selected)
        {
            DrawCard(context, selected, look);
            var inset = 3 / _zoom;
            context.DrawRectangle(null, new ImmutablePen(look.Accent, 2 / _zoom), new RoundedRect(selected.Bounds.Inflate(inset), look.Radius + inset));
            if (!IsEditing && !_isConnecting && _gesture != Gesture.Connect)
            {
                DrawHandle(context, selected, look);
            }
        }

        DrawConnecting(context, look);
    }

    private bool IsLive(LinkView link) =>
        link.Link.Id == _selectedLink || (_selectedCard is { } card && (link.Link.FromId == card || link.Link.ToId == card));

    private void DrawCard(DrawingContext context, CardView view, Look look)
    {
        var bounds = view.Bounds;
        var shape = new RoundedRect(bounds, look.Radius);
        var color = view.Card.ColorIndex;
        context.DrawRectangle(look.Surface, null, shape);
        context.DrawRectangle(DataColors.Soft(color, look.IsDark), look.CardPen, shape);
        using (context.PushClip(shape))
        {
            context.FillRectangle(DataColors.Brush(color, look.IsDark), new Rect(bounds.X, bounds.Y, bounds.Width, EdgeThickness));
        }

        var x = bounds.X + CardPadding;
        var y = bounds.Y + EdgeThickness + CardPaddingTop;
        if (view.Title is { } title)
        {
            var firstLine = title.TextLines.Count > 0 ? title.TextLines[0].Height : IconSize;
            if (view.Icon is { } icon)
            {
                DrawIcon(context, icon, new Rect(x, y + (firstLine - IconSize) / 2, IconSize, IconSize), look.TextMuted);
            }

            title.Draw(context, new Point(x + IconSize + IconGap, y));
            y += Math.Max(IconSize + 2, title.Height) + TitleGap;
        }

        view.Body?.Draw(context, new Point(x, y));
    }

    private void DrawLink(DrawingContext context, LinkView link, Look look, bool selected)
    {
        var shape = ShapeOf(link);
        if (shape.HasLine)
        {
            DrawArrow(context, shape.Start, shape.End, selected ? look.SelectedLinkPen : look.LinkPen, selected ? look.Accent : look.TextMuted, 1);
        }

        if (link.Label is { } label)
        {
            context.DrawRectangle(look.Surface, selected ? look.SelectedLabelPen : look.LabelPen, new RoundedRect(shape.LabelBounds, shape.LabelBounds.Height / 2));
            label.Draw(context, new Point(shape.LabelBounds.X + LabelPaddingX, shape.LabelBounds.Y + LabelPaddingY));
        }
    }

    private static void DrawArrow(DrawingContext context, Point start, Point end, IPen pen, IImmutableBrush? head, double scale)
    {
        Vector along = end - start;
        if (along.Length < 0.5)
        {
            return;
        }

        var direction = along.Normalize();
        var length = Math.Min(ArrowLength * scale, along.Length);
        var arrowBase = end - direction * length;
        var normal = new Vector(-direction.Y, direction.X) * (ArrowWidth * scale / 2);
        context.DrawLine(pen, start, arrowBase);
        var arrow = new StreamGeometry();
        using (var geometry = arrow.Open())
        {
            geometry.BeginFigure(end, true);
            geometry.LineTo(arrowBase + normal);
            geometry.LineTo(arrowBase - normal);
            geometry.EndFigure(true);
        }

        context.DrawGeometry(head, null, arrow);
    }

    /// <summary>The round handle at the right of the selected card: dragged onto another card it draws a line.</summary>
    private void DrawHandle(DrawingContext context, CardView view, Look look)
    {
        var center = HandleCenter(view);
        var radius = HandleRadius / _zoom;
        context.DrawEllipse(look.Accent, new ImmutablePen(look.Surface, 2 / _zoom), center, radius, radius);
        var icon = 11 / _zoom;
        DrawIcon(context, "link", new Rect(center.X - icon / 2, center.Y - icon / 2, icon, icon), look.OnAccent, 2.6);
    }

    /// <summary>The line being drawn: from the first card to the pointer, or to the card under it (ringed).</summary>
    private void DrawConnecting(DrawingContext context, Look look)
    {
        if (_connectSource is not { } sourceId || !_cardsById.TryGetValue(sourceId, out var source))
        {
            return;
        }

        var ring = new ImmutablePen(look.Accent, 2 / _zoom, new ImmutableDashStyle([3, 2], 0));
        var inset = 3 / _zoom;
        if (_selectedCard != sourceId)
        {
            context.DrawRectangle(null, ring, new RoundedRect(source.Bounds.Inflate(inset), look.Radius + inset));
        }

        var hasTarget = _connectTarget is { } targetId && _cardsById.ContainsKey(targetId);
        if (!hasTarget && (_gesture != Gesture.Connect || !_hasMoved) && !_isConnecting)
        {
            return;
        }

        var target = hasTarget ? _cardsById[_connectTarget!.Value] : null;
        if (target is null && source.Bounds.Contains(_pointerWorld))
        {
            return;
        }

        var end = target is null ? _pointerWorld : EdgePoint(target.Bounds, source.Bounds.Center);
        var start = EdgePoint(source.Bounds, target?.Bounds.Center ?? _pointerWorld);
        DrawArrow(context, start, end, new ImmutablePen(look.Accent, 2 / _zoom, new ImmutableDashStyle([3, 2], 0), PenLineCap.Round), look.Accent, 1 / _zoom);
        if (target is not null)
        {
            context.DrawRectangle(null, new ImmutablePen(look.Accent, 2 / _zoom), new RoundedRect(target.Bounds.Inflate(inset), look.Radius + inset));
        }
    }

    /// <summary>An icon of MatDesktop's sprite (24 × 24 grid, stroked like MatIcon; its filled parts filled).</summary>
    private void DrawIcon(DrawingContext context, string name, Rect bounds, IImmutableBrush? brush, double strokeWidth = 2)
    {
        if (brush is null || IconGeometry(name) is not { } stroke)
        {
            return;
        }

        var scale = bounds.Width / 24;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(bounds.X, bounds.Y)))
        {
            context.DrawGeometry(null, new ImmutablePen(brush, strokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), stroke);
            if (IconGeometry(name + ".Fill") is { } fill)
            {
                context.DrawGeometry(brush, null, fill);
            }
        }
    }

    private Geometry? IconGeometry(string name)
    {
        if (!_icons.TryGetValue(name, out var geometry))
        {
            geometry = this.TryFindResource("MatIcon." + name, out var value) ? value as Geometry : MatIcon.Find(name);
            _icons[name] = geometry;
        }

        return geometry;
    }

    private readonly record struct LinkShape(Point Start, Point End, Point Middle, Rect LabelBounds, bool HasLine);

    /// <summary>A card as it is drawn: where (also while it is dragged), how wide and high, its text laid out.</summary>
    private sealed class CardView : IDisposable
    {
        public required BoardCard Card { get; set; }

        public StoryElement? Element { get; set; }

        public Guid Id => Card.Id;

        public double X { get; set; }

        public double Y { get; set; }

        public double Width { get; set; } = DefaultCardWidth;

        public double Height { get; set; } = MinCardHeight;

        public Rect Bounds => new(X, Y, Width, Height);

        public string? Icon { get; set; }

        public TextLayout? Title { get; set; }

        public TextLayout? Body { get; set; }

        public string LayoutKey { get; set; } = "";

        /// <summary>The tile of the scene the card is drawn in (fixed at loading).</summary>
        public (int Column, int Row) SceneTile { get; set; }

        /// <summary>What the card looked like when it was last loaded (a change draws its tile again).</summary>
        public (double X, double Y, double Width, double Height, int Color, string Layout) Signature { get; set; }

        public void DisposeLayouts()
        {
            Title?.Dispose();
            Body?.Dispose();
            Title = Body = null;
            Icon = null;
        }

        public void Dispose()
        {
            DisposeLayouts();
            LayoutKey = "";
        }
    }

    /// <summary>A line as it is drawn: its cards and its label laid out.</summary>
    private sealed class LinkView : IDisposable
    {
        public required BoardLink Link { get; set; }

        public required CardView From { get; set; }

        public required CardView To { get; set; }

        public TextLayout? Label { get; set; }

        public string LabelKey { get; set; } = "";

        /// <summary>The tile of the scene the line is drawn in: the one of its first card (fixed at loading).</summary>
        public (int Column, int Row) SceneTile { get; set; }

        /// <summary>Where its cards were and what its label was when it was last loaded.</summary>
        public (Rect From, Rect To, string Label) Signature { get; set; }

        public void Dispose()
        {
            Label?.Dispose();
            Label = null;
        }
    }

    /// <summary>The brushes, pens and fonts of the theme in effect (read again when it changes).</summary>
    private sealed class Look
    {
        public bool IsDark { get; private init; }

        public IImmutableBrush? Text { get; private init; }

        public IImmutableBrush? TextMuted { get; private init; }

        public IImmutableBrush? TextFaint { get; private init; }

        public IImmutableBrush? Surface { get; private init; }

        public IImmutableBrush? Accent { get; private init; }

        public IImmutableBrush? OnAccent { get; private init; }

        public IImmutableBrush? Dot { get; private init; }

        public required ImmutablePen CardPen { get; init; }

        public required ImmutablePen LinkPen { get; init; }

        public required ImmutablePen SelectedLinkPen { get; init; }

        public required ImmutablePen LabelPen { get; init; }

        public required ImmutablePen SelectedLabelPen { get; init; }

        public double Radius { get; private init; }

        public Typeface Regular { get; private init; }

        public Typeface Bold { get; private init; }

        public Typeface Italic { get; private init; }

        public static Look Read(Control owner)
        {
            var theme = owner.ActualThemeVariant;
            IImmutableBrush? Brush(string key) => owner.TryFindResource(key, theme, out var value) && value is IBrush brush ? brush.ToImmutable() : null;
            var border = Brush("Mat.Border");
            var muted = Brush("Mat.TextMuted");
            var accent = Brush("Mat.Accent");
            var family = owner.GetValue(TextElement.FontFamilyProperty);
            return new Look
            {
                IsDark = theme == ThemeVariant.Dark,
                Text = Brush("Mat.Text"),
                TextMuted = muted,
                TextFaint = Brush("Mat.TextFaint"),
                Surface = Brush("Mat.Surface"),
                Accent = accent,
                OnAccent = Brush("Mat.OnAccent"),
                Dot = Brush("Mat.BorderStrong"),
                CardPen = new ImmutablePen(border, 1),
                LinkPen = new ImmutablePen(muted, 1.5, lineCap: PenLineCap.Round),
                SelectedLinkPen = new ImmutablePen(accent, 2.5, lineCap: PenLineCap.Round),
                LabelPen = new ImmutablePen(border, 1),
                SelectedLabelPen = new ImmutablePen(accent, 1.5),
                Radius = owner.TryFindResource("Mat.RadiusLg", theme, out var radius) && radius is CornerRadius corner ? corner.TopLeft : MatTokens.Size.RadiusLg,
                Regular = new Typeface(family),
                Bold = new Typeface(family, FontStyle.Normal, FontWeight.SemiBold),
                Italic = new Typeface(family, FontStyle.Italic),
            };
        }
    }

    /// <summary>One layer of the world: draws what its owner gives it; never hit by the pointer (the canvas handles that).</summary>
    private sealed class BoardLayer : Control
    {
        private readonly Action<DrawingContext> _draw;

        public BoardLayer(Action<DrawingContext> draw)
        {
            _draw = draw;
            Width = BoardService.BoardSize;
            Height = BoardService.BoardSize;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _draw(context);
    }
}
