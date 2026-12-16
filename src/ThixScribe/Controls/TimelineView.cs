using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>A place on the timeline that is not an event (a double click there makes a new event): the time under the pointer and the lane.</summary>
public sealed record TimelineSpot(DateTime Time, string Lane);

/// <summary>
/// The visual timeline of a story: a time axis at the top whose ticks follow the span shown (years, months, days, hours – "1912",
/// "März", "14.03.", "14:00", with the larger unit above them: "März 1912"), one lane per plot line with its name at the left, and every
/// event as a chip in its lane at its time – as wide as its title, or as its duration when that is longer – in the soft colour of its
/// palette index with the full colour as its left edge (the edge marks the moment). Chips that would overlap stack into rows of the lane.
/// The wheel moves through time, Ctrl/Cmd+wheel zooms around the pointer, dragging moves both ways, Shift+wheel scrolls the lanes.
/// A click chooses an event (<see cref="EventSelected"/>), a double click opens it (<see cref="EventActivated"/>), a double click on an
/// empty place asks for a new one there (<see cref="SpotActivated"/>); Left/Right go through the events in the order of the story,
/// Up/Down to the next lane, Enter opens. Everything is drawn in one pass, only the visible chips; nothing here is static but constants.
/// </summary>
public sealed class TimelineView : Control
{
    private const double AxisHeight = 52;
    private const double ChipHeight = 28;
    private const double RowGap = 6;
    private const double LanePadding = 12;
    private const double ChipGap = 8;
    private const double EdgeWidth = 4;
    private const double TextLeft = 11;
    private const double TextRight = 10;
    private const double MaxTitleWidth = 240;
    private const double MinChipWidth = 28;
    private const double FitPadding = 32;
    private const double MinTickSpacing = 78;
    private const double ChipFontSize = 13;
    private const double SmallFontSize = 12;
    private const double MinutesPerHour = 60;
    private const double MinutesPerDay = 1440;
    private const double MinutesPerYear = 525_960;
    private const double MinutesPerMonth = MinutesPerYear / 12;
    private const double MinFitSpanWithTime = 6 * MinutesPerHour;
    private const double MinFitSpanOfDays = 3 * MinutesPerDay;
    private const double MinScale = MinTickSpacing / (1000 * MinutesPerYear);
    private const double MaxScale = 6;
    private const double ZoomStep = 1.5;
    private const int MaxTicks = 600;

    private static readonly double MaxMinutes = DateTime.MaxValue.Ticks / (double)TimeSpan.TicksPerMinute;

    /// <summary>The steps of the axis from fine to coarse; the first whose ticks keep <see cref="MinTickSpacing"/> apart is used.</summary>
    private static readonly TickStep[] Steps =
    [
        new(TickUnit.Minute, 15), new(TickUnit.Minute, 30), new(TickUnit.Hour, 1), new(TickUnit.Hour, 2), new(TickUnit.Hour, 3),
        new(TickUnit.Hour, 6), new(TickUnit.Hour, 12), new(TickUnit.Day, 1), new(TickUnit.Day, 2), new(TickUnit.Week, 1),
        new(TickUnit.Month, 1), new(TickUnit.Month, 2), new(TickUnit.Month, 3), new(TickUnit.Month, 6), new(TickUnit.Year, 1),
        new(TickUnit.Year, 2), new(TickUnit.Year, 5), new(TickUnit.Year, 10), new(TickUnit.Year, 20), new(TickUnit.Year, 50),
        new(TickUnit.Year, 100), new(TickUnit.Year, 200), new(TickUnit.Year, 500), new(TickUnit.Year, 1000),
    ];

    private readonly List<Chip> _chips = [];
    private readonly Dictionary<Guid, Chip> _byId = [];
    private List<string> _lanes = [];
    private IReadOnlyDictionary<Guid, string> _names = new Dictionary<Guid, string>();
    private double[] _laneTops = [];
    private double[] _laneHeights = [];
    private int[] _laneCounts = [];
    private FormattedText[] _laneTexts = [];
    private FormattedText[] _countTexts = [];
    private double _contentHeight = LanePadding * 2 + ChipHeight;
    private double _labelWidth = 150;
    private double _start;
    private double _scale = 0.05;
    private double _offsetY;
    private bool _needsFit = true;
    private bool _layoutDirty = true;
    private bool _textDirty = true;
    private Guid? _selectedId;
    private Guid? _pendingReveal;
    private Chip? _hover;
    private Point? _pressPoint;
    private (double Start, double OffsetY) _pressView;
    private bool _isPanning;
    private bool _hasTimes = true;

    static TimelineView()
    {
        FocusableProperty.OverrideDefaultValue<TimelineView>(true);
    }

    public TimelineView()
    {
        ClipToBounds = true;
        AutomationProperties.SetName(this, T("Zeitstrahl", "Timeline"));
        ActualThemeVariantChanged += (_, _) =>
        {
            _textDirty = true;
            InvalidateVisual();
        };
    }

    /// <summary>An event was chosen (click, keys).</summary>
    public event EventHandler<TimelineEvent>? EventSelected;

    /// <summary>An event is to be opened (double click, Enter).</summary>
    public event EventHandler<TimelineEvent>? EventActivated;

    /// <summary>A double click on an empty place of a lane: a new event at that time on that plot line.</summary>
    public event EventHandler<TimelineSpot>? SpotActivated;

    /// <summary>The lanes as drawn, top to bottom (the plot lines, "Haupthandlung" first).</summary>
    public IReadOnlyList<string> Lanes => _lanes;

    /// <summary>The chosen event (drawn with a ring); setting it raises no event.</summary>
    public Guid? SelectedId
    {
        get => _selectedId;
        set
        {
            if (_selectedId == value)
            {
                return;
            }

            _selectedId = value;
            InvalidateVisual();
        }
    }

    /// <summary>The zoom: device-independent pixels per minute of story time.</summary>
    public double PixelsPerMinute => _scale;

    /// <summary>Shows these events on these lanes (a plot line of an event that is not among them gets a lane at the end).</summary>
    public void SetData(IReadOnlyList<TimelineEvent> events, IReadOnlyList<string> lanes, IReadOnlyDictionary<Guid, string> names)
    {
        _lanes = [.. lanes];
        var laneIndex = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        for (var index = 0; index < _lanes.Count; index++)
        {
            laneIndex.TryAdd(_lanes[index], index);
        }

        _chips.Clear();
        _byId.Clear();
        foreach (var item in events.OrderBy(item => item.Start).ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var track = TimelineService.TrackOf(item);
            if (!laneIndex.TryGetValue(track, out var lane))
            {
                lane = _lanes.Count;
                _lanes.Add(track);
                laneIndex[track] = lane;
            }

            var chip = new Chip(item, lane, Minutes(item.Start));
            _chips.Add(chip);
            _byId[item.Id] = chip;
        }

        _names = names;
        _hasTimes = _chips.Count == 0 || _chips.Any(chip => chip.Event.HasTime);
        if (_hover is { } hover && !_byId.ContainsKey(hover.Event.Id))
        {
            SetHover(null);
        }

        _textDirty = true;
        _layoutDirty = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Fits every event into the width the next time the view is laid out (another project was opened).</summary>
    public void RequestFit()
    {
        _needsFit = true;
        _offsetY = 0;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>"Einpassen": every event in the width, the lanes from the top.</summary>
    public void FitAll()
    {
        var width = Bounds.Width;
        if (_chips.Count == 0)
        {
            return;
        }

        if (width <= _labelWidth + 80)
        {
            RequestFit();
            return;
        }

        PrepareText();
        Fit(width - _labelWidth);
        _needsFit = false;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ZoomIn() => Zoom(ZoomStep, PlotRect().Center.X);

    public void ZoomOut() => Zoom(1 / ZoomStep, PlotRect().Center.X);

    /// <summary>Zooms by <paramref name="factor"/> keeping the time under <paramref name="anchorX"/> where it is.</summary>
    public void Zoom(double factor, double anchorX)
    {
        var plot = PlotRect();
        var offset = Math.Clamp(anchorX, plot.Left, Math.Max(plot.Left, plot.Right)) - plot.Left;
        var anchor = _start + offset / _scale;
        var scale = Math.Clamp(_scale * factor, MinScale, MaxScale);
        if (Math.Abs(scale - _scale) < _scale * 1e-9)
        {
            return;
        }

        _scale = scale;
        _start = anchor - offset / _scale;
        ClampStart();
        _layoutDirty = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Scrolls so that the event is in sight (after the next layout when the view is not shown yet).</summary>
    public void Reveal(Guid id)
    {
        if (!_byId.TryGetValue(id, out var chip))
        {
            return;
        }

        if (Bounds.Width <= _labelWidth + 40 || _needsFit || _layoutDirty)
        {
            _pendingReveal = id;
            InvalidateArrange();
            return;
        }

        RevealChip(chip);
    }

    /// <summary>The lane an event is drawn in (null: not shown).</summary>
    public string? LaneOf(Guid id) => _byId.TryGetValue(id, out var chip) ? _lanes[chip.Lane] : null;

    /// <summary>Where an event's chip is, in the coordinates of the view (null: not shown or not laid out yet).</summary>
    public Rect? ChipBounds(Guid id) => _byId.TryGetValue(id, out var chip) && !_layoutDirty ? RectOf(chip, PlotRect()) : null;

    /// <summary>The labels of the axis as they are drawn now: the ticks and, above them, the larger unit.</summary>
    public (IReadOnlyList<string> Ticks, IReadOnlyList<string> Context) AxisLabels()
    {
        var axis = ComputeAxis(PlotRect().Width);
        var ticks = axis.Ticks.Where(tick => tick.Minutes >= _start).Select(tick => tick.Label).ToList();
        var context = axis.Context.Where(period => period.End > _start).Select(period => period.Label).ToList();
        return (ticks, context);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        EnsureLayout(width);
        var height = AxisHeight + _contentHeight + 1;
        return new Size(width, double.IsInfinity(availableSize.Height) ? height : Math.Min(height, availableSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        EnsureLayout(finalSize.Width);
        ClampOffset(finalSize.Height);
        if (_pendingReveal is { } id && finalSize.Width > _labelWidth + 40)
        {
            _pendingReveal = null;
            if (_byId.TryGetValue(id, out var chip))
            {
                RevealChip(chip, finalSize);
            }
        }

        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 4 || bounds.Height < 4)
        {
            return;
        }

        EnsureLayout(bounds.Width);
        using var corners = context.PushClip(new RoundedRect(bounds, MatDesktop.MatTokens.Size.RadiusLg - 1));
        context.FillRectangle(Brush("Mat.Surface"), bounds);
        var plot = PlotRect(bounds.Size);
        var axis = ComputeAxis(plot.Width);
        using (context.PushClip(plot))
        {
            DrawGrid(context, axis, plot);
            DrawChips(context, plot);
        }

        DrawLanes(context, bounds, plot);
        DrawAxis(context, axis, bounds, plot);
        DrawScrollIndicator(context, bounds, plot);
        if (IsFocused && PseudoClasses.Contains(":focus-visible"))
        {
            context.DrawRectangle(null, new Pen(Brush("Mat.FocusRing"), 2), new RoundedRect(bounds.Deflate(1), MatDesktop.MatTokens.Size.RadiusLg - 1));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus(NavigationMethod.Pointer);
        e.Handled = true;
        var position = point.Position;
        var chip = ChipAt(position);
        if (chip is not null)
        {
            Choose(chip, reveal: false);
        }

        // a double click opens (the page usually shows a form then: no drag begins)
        if (e.ClickCount == 2)
        {
            if (chip is not null)
            {
                EventActivated?.Invoke(this, chip.Event);
            }
            else if (SpotAt(position) is { } spot)
            {
                SpotActivated?.Invoke(this, spot);
            }

            return;
        }

        _pressPoint = position;
        _pressView = (_start, _offsetY);
        _isPanning = false;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetCurrentPoint(this);
        var position = point.Position;
        if (_pressPoint is not null && !point.Properties.IsLeftButtonPressed)
        {
            // the release went elsewhere (a dialog, another page): the drag is over
            EndPress(e.Pointer);
        }

        if (_pressPoint is { } press)
        {
            var delta = position - press;
            if (!_isPanning && Math.Abs(delta.X) + Math.Abs(delta.Y) > 4)
            {
                _isPanning = true;
                SetHover(null);
                Cursor = new Cursor(StandardCursorType.SizeAll);
            }

            if (_isPanning)
            {
                _start = _pressView.Start - delta.X / _scale;
                _offsetY = _pressView.OffsetY - delta.Y;
                ClampStart();
                ClampOffset(Bounds.Height);
                InvalidateVisual();
            }

            return;
        }

        SetHover(ChipAt(position));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndPress(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressPoint = null;
        _isPanning = false;
        Cursor = _hover is null ? null : new Cursor(StandardCursorType.Hand);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _pressPoint = null;
        _isPanning = false;
        SetHover(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_pressPoint is null)
        {
            SetHover(null);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var position = e.GetPosition(this);
        if (e.KeyModifiers.HasFlag(Ui.CommandKey.Modifier))
        {
            var notches = Math.Abs(e.Delta.Y) >= Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
            Zoom(Math.Pow(1.25, notches), position.X);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _offsetY -= (e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) * 48;
            ClampOffset(Bounds.Height);
            InvalidateVisual();
        }
        else
        {
            var notches = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
            _start -= notches * 90 / _scale;
            ClampStart();
            InvalidateVisual();
        }

        SetHover(ChipAt(position));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        var current = _selectedId is { } id && _byId.TryGetValue(id, out var chip) ? chip : null;
        Chip? next = null;
        switch (e.Key)
        {
            case Key.Right:
                next = current is null ? _chips.FirstOrDefault() : _chips.ElementAtOrDefault(_chips.IndexOf(current) + 1);
                break;
            case Key.Left:
                next = current is null ? _chips.LastOrDefault() : _chips.ElementAtOrDefault(_chips.IndexOf(current) - 1);
                break;
            case Key.Home:
                next = _chips.FirstOrDefault();
                break;
            case Key.End:
                next = _chips.LastOrDefault();
                break;
            case Key.Up or Key.Down when current is not null:
                next = NeighbourLane(current, e.Key == Key.Down ? 1 : -1);
                break;
            case Key.Enter when current is not null:
                e.Handled = true;
                EventActivated?.Invoke(this, current.Event);
                return;
            case Key.Add or Key.OemPlus:
                e.Handled = true;
                ZoomIn();
                return;
            case Key.Subtract or Key.OemMinus:
                e.Handled = true;
                ZoomOut();
                return;
            default:
                return;
        }

        e.Handled = true;
        if (next is not null)
        {
            Choose(next, reveal: true);
        }
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    // ---- Layout ------------------------------------------------------------------------------------------------------

    private void EnsureLayout(double width)
    {
        PrepareText();
        if (_needsFit && _chips.Count > 0 && width > _labelWidth + 80)
        {
            Fit(width - _labelWidth);
            _needsFit = false;
        }

        if (_layoutDirty)
        {
            ComputeLayout();
        }
    }

    /// <summary>Measures the titles and the names of the lanes (again after a theme change: the text brush is in the text).</summary>
    private void PrepareText()
    {
        if (!_textDirty)
        {
            return;
        }

        var family = GetValue(TextElement.FontFamilyProperty);
        var regular = new Typeface(family);
        var semiBold = new Typeface(family, FontStyle.Normal, FontWeight.SemiBold);
        var ink = Brush("Mat.Text");
        var muted = Brush("Mat.TextMuted");
        foreach (var chip in _chips)
        {
            chip.Text = Text(chip.Event.Title, regular, ChipFontSize, ink, MaxTitleWidth);
            chip.TextWidth = Math.Ceiling(chip.Text.WidthIncludingTrailingWhitespace);
        }

        _laneCounts = new int[_lanes.Count];
        foreach (var chip in _chips)
        {
            _laneCounts[chip.Lane]++;
        }

        var widest = _lanes.Count == 0 ? 0 : _lanes.Max(lane => Text(lane, semiBold, ChipFontSize, ink, 400).WidthIncludingTrailingWhitespace);
        _labelWidth = Math.Clamp(Math.Ceiling(widest) + 36, 132, 220);
        _laneTexts = _lanes.Select(lane => Text(lane, semiBold, ChipFontSize, ink, _labelWidth - 30)).ToArray();
        _countTexts = _laneCounts.Select(count => Text(CountText(count), regular, SmallFontSize, muted, _labelWidth - 30)).ToArray();
        _textDirty = false;
        _layoutDirty = true;
    }

    /// <summary>Every event in <paramref name="plotWidth"/>: the time from the first to the last end, with room for the last titles.</summary>
    private void Fit(double plotWidth)
    {
        _offsetY = 0;
        if (_chips.Count == 0)
        {
            return;
        }

        // a few events close together: at least some hours around them (some days when none has a time)
        var first = _chips.Min(chip => chip.Start);
        var last = _chips.Max(chip => chip.Start + chip.Event.DurationMinutes);
        var minimum = _chips.Any(chip => chip.Event.HasTime) ? MinFitSpanWithTime : MinFitSpanOfDays;
        if (last - first < minimum)
        {
            var middle = (first + last) / 2;
            first = middle - minimum / 2;
            last = middle + minimum / 2;
        }

        var span = last - first;
        var room = Math.Max(40, plotWidth - 2 * FitPadding);
        var scale = room / span;
        for (var round = 0; round < 4; round++)
        {
            var overflow = _chips.Max(chip => (chip.Start - first) * scale + ChipWidth(chip, scale)) - span * scale;
            scale = Math.Max(room - Math.Max(0, overflow), room * 0.35) / span;
        }

        _scale = Math.Clamp(scale, MinScale, MaxScale);
        _start = first - FitPadding / _scale;
        ClampStart(plotWidth);
        _layoutDirty = true;
    }

    /// <summary>Places the chips: rows inside each lane (a chip goes into the first row where it does not touch another), the lanes below each other.</summary>
    private void ComputeLayout()
    {
        var origin = _chips.Count == 0 ? 0 : _chips.Min(chip => chip.Start);
        var rowEnds = _lanes.Select(_ => new List<double>()).ToArray();
        foreach (var chip in _chips)
        {
            var left = (chip.Start - origin) * _scale;
            chip.Width = ChipWidth(chip, _scale);
            var ends = rowEnds[chip.Lane];
            var row = ends.FindIndex(end => end + ChipGap <= left);
            if (row < 0)
            {
                row = ends.Count;
                ends.Add(0);
            }

            ends[row] = left + chip.Width;
            chip.Row = row;
        }

        _laneTops = new double[_lanes.Count];
        _laneHeights = new double[_lanes.Count];
        double top = 0;
        for (var lane = 0; lane < _lanes.Count; lane++)
        {
            var rows = Math.Max(1, rowEnds[lane].Count);
            _laneTops[lane] = top;
            _laneHeights[lane] = LanePadding * 2 + rows * ChipHeight + (rows - 1) * RowGap;
            top += _laneHeights[lane];
        }

        _contentHeight = Math.Max(top, LanePadding * 2 + ChipHeight);
        _layoutDirty = false;
    }

    private static double ChipWidth(Chip chip, double scale) =>
        Math.Max(Math.Max(chip.TextWidth + TextLeft + TextRight, MinChipWidth), chip.Event.DurationMinutes * scale);

    private Rect PlotRect() => PlotRect(Bounds.Size);

    private Rect PlotRect(Size size) => new(_labelWidth, AxisHeight, Math.Max(0, size.Width - _labelWidth), Math.Max(0, size.Height - AxisHeight));

    private Rect RectOf(Chip chip, Rect plot)
    {
        var x = plot.Left + (chip.Start - _start) * _scale;
        var y = plot.Top + _laneTops[chip.Lane] + LanePadding + chip.Row * (ChipHeight + RowGap) - _offsetY;
        return new Rect(x, y, chip.Width, ChipHeight);
    }

    private void ClampStart(double? plotWidth = null)
    {
        var visible = (plotWidth ?? PlotRect().Width) / _scale;
        _start = Math.Clamp(_start, -visible / 2, Math.Max(-visible / 2, MaxMinutes - visible / 2));
    }

    private void ClampOffset(double height)
    {
        var room = Math.Max(0, height - AxisHeight);
        _offsetY = Math.Clamp(_offsetY, 0, Math.Max(0, _contentHeight - room));
    }

    private void RevealChip(Chip chip, Size? size = null)
    {
        if (_layoutDirty)
        {
            ComputeLayout();
        }

        var plot = PlotRect(size ?? Bounds.Size);
        var rect = RectOf(chip, plot);
        if (rect.Left < plot.Left + 8 || rect.Right > plot.Right - 8)
        {
            var lead = chip.Width < plot.Width - 48 ? (plot.Width - chip.Width) / 2 : 24;
            _start = chip.Start - lead / _scale;
            ClampStart(plot.Width);
        }

        if (rect.Top < plot.Top + 4)
        {
            _offsetY -= plot.Top + 4 - rect.Top;
        }
        else if (rect.Bottom > plot.Bottom - 4)
        {
            _offsetY += rect.Bottom - plot.Bottom + 4;
        }

        ClampOffset(plot.Bottom);
        InvalidateVisual();
    }

    // ---- Choosing ----------------------------------------------------------------------------------------------------

    private void Choose(Chip chip, bool reveal)
    {
        SelectedId = chip.Event.Id;
        if (reveal)
        {
            RevealChip(chip);
        }

        EventSelected?.Invoke(this, chip.Event);
    }

    private Chip? NeighbourLane(Chip current, int direction)
    {
        for (var lane = current.Lane + direction; lane >= 0 && lane < _lanes.Count; lane += direction)
        {
            var candidates = _chips.Where(chip => chip.Lane == lane).ToList();
            if (candidates.Count > 0)
            {
                return candidates.MinBy(chip => Math.Abs(chip.Start - current.Start));
            }
        }

        return null;
    }

    private Chip? ChipAt(Point point)
    {
        var plot = PlotRect();
        if (!plot.Contains(point) || _layoutDirty)
        {
            return null;
        }

        for (var index = _chips.Count - 1; index >= 0; index--)
        {
            if (RectOf(_chips[index], plot).Inflate(2).Contains(point))
            {
                return _chips[index];
            }
        }

        return null;
    }

    private TimelineSpot? SpotAt(Point point)
    {
        var plot = PlotRect();
        if (!plot.Contains(point) || _layoutDirty)
        {
            return null;
        }

        var y = point.Y - plot.Top + _offsetY;
        for (var lane = 0; lane < _lanes.Count; lane++)
        {
            if (y >= _laneTops[lane] && y < _laneTops[lane] + _laneHeights[lane])
            {
                return new TimelineSpot(ToDate(_start + (point.X - plot.Left) / _scale), _lanes[lane]);
            }
        }

        return null;
    }

    private void SetHover(Chip? chip)
    {
        if (ReferenceEquals(chip, _hover))
        {
            return;
        }

        _hover = chip;
        Cursor = chip is null ? null : new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, chip is null ? null : TipOf(chip.Event));
        InvalidateVisual();
    }

    private void EndPress(IPointer pointer)
    {
        if (_pressPoint is null)
        {
            return;
        }

        _pressPoint = null;
        _isPanning = false;
        if (pointer.Captured == this)
        {
            pointer.Capture(null);
        }

        Cursor = _hover is null ? null : new Cursor(StandardCursorType.Hand);
    }

    private Control TipOf(TimelineEvent item)
    {
        var panel = new StackPanel { Spacing = 3, MaxWidth = 340 };
        panel.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"{StoryDates.Weekday(item.Start)}, {StoryDates.When(item)}", TextWrapping = TextWrapping.Wrap });
        if (item.DurationMinutes > 0)
        {
            panel.Children.Add(new TextBlock { Text = F("Dauer: {0}", "Duration: {0}", StoryDates.Duration(item.DurationMinutes)) });
        }

        panel.Children.Add(new TextBlock { Text = F("Handlungsstrang: {0}", "Plot line: {0}", TimelineService.TrackOf(item)), TextWrapping = TextWrapping.Wrap });
        var names = item.ElementIds.Select(id => _names.TryGetValue(id, out var name) ? name : null).OfType<string>().ToList();
        if (names.Count > 0)
        {
            panel.Children.Add(new TextBlock { Text = F("Beteiligte: {0}", "Involved: {0}", string.Join(", ", names)), TextWrapping = TextWrapping.Wrap });
        }

        if (item.Description.Length > 0)
        {
            var description = item.Description.Length > 220 ? item.Description[..220].TrimEnd() + " …" : item.Description;
            panel.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Opacity = 0.8 });
        }

        return panel;
    }

    // ---- Drawing -----------------------------------------------------------------------------------------------------

    private void DrawGrid(DrawingContext context, AxisLayout axis, Rect plot)
    {
        var line = new Pen(Brush("Mat.Border"), 1);
        using (context.PushOpacity(0.55))
        {
            foreach (var tick in axis.Ticks)
            {
                var x = Snap(X(tick.Minutes, plot));
                context.DrawLine(line, new Point(x, plot.Top), new Point(x, plot.Bottom));
            }
        }

        foreach (var period in axis.Context)
        {
            var x = Snap(X(period.Start, plot));
            context.DrawLine(line, new Point(x, plot.Top), new Point(x, plot.Bottom));
        }
    }

    private void DrawChips(DrawingContext context, Rect plot)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        Rect? selected = null;
        foreach (var chip in _chips)
        {
            var rect = RectOf(chip, plot);
            if (rect.Right < plot.Left || rect.Left > plot.Right || rect.Bottom < plot.Top || rect.Top > plot.Bottom)
            {
                continue;
            }

            var shape = new RoundedRect(rect, MatDesktop.MatTokens.Size.RadiusSm);
            context.DrawRectangle(DataColors.Soft(chip.Event.ColorIndex, dark), null, shape);
            using (context.PushClip(shape))
            {
                context.FillRectangle(DataColors.Brush(chip.Event.ColorIndex, dark), new Rect(rect.Left, rect.Top, EdgeWidth, rect.Height));
            }

            if (chip.Text is { } text)
            {
                // a long chip that begins left of the lanes keeps its title in sight
                var x = Math.Min(Math.Max(rect.Left + TextLeft, plot.Left + 8), rect.Right - TextRight - chip.TextWidth);
                x = Math.Max(x, rect.Left + TextLeft);
                context.DrawText(text, new Point(x, rect.Top + (ChipHeight - text.Height) / 2));
            }

            if (ReferenceEquals(chip, _hover))
            {
                context.DrawRectangle(null, new Pen(Brush("Mat.BorderStrong"), 1), new RoundedRect(rect.Deflate(0.5), MatDesktop.MatTokens.Size.RadiusSm));
            }

            if (chip.Event.Id == _selectedId)
            {
                selected = rect;
            }
        }

        if (selected is { } ring)
        {
            context.DrawRectangle(null, new Pen(Brush("Mat.Accent"), 2), new RoundedRect(ring.Inflate(3), MatDesktop.MatTokens.Size.RadiusSm + 3));
        }
    }

    private void DrawLanes(DrawingContext context, Rect bounds, Rect plot)
    {
        var line = new Pen(Brush("Mat.Border"), 1);
        context.FillRectangle(Brush("Mat.Surface2"), new Rect(0, plot.Top, _labelWidth, plot.Height));
        using (context.PushClip(new Rect(0, plot.Top, bounds.Width, plot.Height)))
        {
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                var top = plot.Top + _laneTops[lane] - _offsetY;
                var bottom = top + _laneHeights[lane];
                if (bottom < plot.Top || top > plot.Bottom)
                {
                    continue;
                }

                if (lane < _laneTexts.Length)
                {
                    context.DrawText(_laneTexts[lane], new Point(16, top + LanePadding - 2));
                    context.DrawText(_countTexts[lane], new Point(16, top + LanePadding + 17));
                }

                var y = Snap(bottom - 1);
                context.DrawLine(line, new Point(0, y), new Point(bounds.Width, y));
            }
        }

        var x = Snap(_labelWidth - 1);
        context.DrawLine(line, new Point(x, 0), new Point(x, bounds.Height));
    }

    private void DrawAxis(DrawingContext context, AxisLayout axis, Rect bounds, Rect plot)
    {
        var line = new Pen(Brush("Mat.Border"), 1);
        var family = GetValue(TextElement.FontFamilyProperty);
        var regular = new Typeface(family);
        var semiBold = new Typeface(family, FontStyle.Normal, FontWeight.SemiBold);
        var ink = Brush("Mat.Text");
        var muted = Brush("Mat.TextMuted");
        context.FillRectangle(Brush("Mat.Surface"), new Rect(0, 0, bounds.Width, AxisHeight));
        context.DrawText(Text(T("Handlungsstrang", "Plot line"), regular, SmallFontSize, Brush("Mat.TextFaint"), _labelWidth - 24), new Point(16, AxisHeight - 22));
        var bottom = Snap(AxisHeight - 1);
        context.DrawLine(line, new Point(0, bottom), new Point(bounds.Width, bottom));

        using (context.PushClip(new Rect(plot.Left, 0, plot.Width, AxisHeight)))
        {
            for (var index = 0; index < axis.Context.Count; index++)
            {
                var period = axis.Context[index];
                var left = X(period.Start, plot);
                var right = X(period.End, plot);
                var x = Snap(left);
                context.DrawLine(line, new Point(x, 6), new Point(x, AxisHeight));
                // the label of a period that began further left stays at the left edge until the next period pushes it away
                var label = Text(period.Label, semiBold, SmallFontSize, ink, 400);
                var at = Math.Min(Math.Max(left, plot.Left) + 8, right - label.Width - 8);
                if (at >= left + 4 && at >= plot.Left + 4 && at + label.Width <= plot.Right - 2)
                {
                    context.DrawText(label, new Point(at, 9));
                }
            }

            foreach (var minutes in axis.Minor)
            {
                var x = Snap(X(minutes, plot));
                context.DrawLine(line, new Point(x, AxisHeight - 6), new Point(x, AxisHeight));
            }

            foreach (var tick in axis.Ticks)
            {
                var x = X(tick.Minutes, plot);
                var snapped = Snap(x);
                context.DrawLine(line, new Point(snapped, 30), new Point(snapped, AxisHeight));
                var label = Text(tick.Label, regular, SmallFontSize, muted, MinTickSpacing - 8);
                if (x >= plot.Left && x + 5 + label.Width <= plot.Right - 2)
                {
                    context.DrawText(label, new Point(x + 5, 31));
                }
            }
        }
    }

    private void DrawScrollIndicator(DrawingContext context, Rect bounds, Rect plot)
    {
        if (_contentHeight <= plot.Height + 1 || plot.Height < 24)
        {
            return;
        }

        var thumb = Math.Max(24, plot.Height * plot.Height / _contentHeight);
        var share = _offsetY / (_contentHeight - plot.Height);
        var rect = new Rect(bounds.Width - 7, plot.Top + 2 + share * (plot.Height - thumb - 4), 4, thumb);
        context.DrawRectangle(Brush("Mat.ScrollThumb"), null, new RoundedRect(rect, 2));
    }

    private double X(double minutes, Rect plot) => plot.Left + (minutes - _start) * _scale;

    private static double Snap(double value) => Math.Round(value) + 0.5;

    private static FormattedText Text(string text, Typeface typeface, double size, IBrush ink, double maxWidth) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, ink)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };

    private static string CountText(int count) => count switch
    {
        0 => T("noch leer", "empty so far"),
        1 => T("1 Ereignis", "1 event"),
        _ => F("{0} Ereignisse", "{0} events", count),
    };

    /// <summary>A brush of MatDesktop's theme in the mode the view shows.</summary>
    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : NoBrush;

    /// <summary>The empty brush when a key is missing (it never is: MatDesktop defines every one).</summary>
    private static readonly IBrush NoBrush = new ImmutableSolidColorBrush(default(Color));

    // ---- The axis ----------------------------------------------------------------------------------------------------

    private AxisLayout ComputeAxis(double plotWidth)
    {
        var from = _start;
        var to = _start + Math.Max(1, plotWidth) / _scale;
        // a story without times of day never shows hours
        var step = Steps.FirstOrDefault(
            candidate => candidate.ApproxMinutes * _scale >= MinTickSpacing && (_hasTimes || candidate.Unit >= TickUnit.Day),
            Steps[^1]);
        var ticks = Boundaries(step.Unit, step.Count, from, to)
            .Select(minutes => new AxisTick(minutes, TickLabel(step.Unit, ToDate(minutes))))
            .ToList();
        var contextUnit = step.Unit switch
        {
            TickUnit.Minute or TickUnit.Hour => TickUnit.Day,
            TickUnit.Day or TickUnit.Week => TickUnit.Month,
            TickUnit.Month => TickUnit.Year,
            _ => (TickUnit?)null,
        };
        var context = new List<AxisPeriod>();
        if (contextUnit is { } unit)
        {
            foreach (var start in Boundaries(unit, 1, from, to))
            {
                context.Add(new AxisPeriod(start, Next(unit, start), ContextLabel(unit, ToDate(start))));
            }
        }

        // short marks of the next finer unit between the labelled ticks (the days between weekly ticks …), when they keep apart
        var minor = MinorOf(step) is { } fine && fine.ApproxMinutes * _scale >= 8 && (_hasTimes || fine.Unit >= TickUnit.Day)
            ? Boundaries(fine.Unit, fine.Count, from, to)
            : [];
        return new AxisLayout(ticks, context, minor);
    }

    private static TickStep? MinorOf(TickStep step) => (step.Unit, step.Count) switch
    {
        (TickUnit.Minute, _) => new TickStep(TickUnit.Minute, 5),
        (TickUnit.Hour, 1) => new TickStep(TickUnit.Minute, 15),
        (TickUnit.Hour, _) => new TickStep(TickUnit.Hour, 1),
        (TickUnit.Day, 1) => new TickStep(TickUnit.Hour, 6),
        (TickUnit.Day or TickUnit.Week, _) => new TickStep(TickUnit.Day, 1),
        (TickUnit.Month, > 1) => new TickStep(TickUnit.Month, 1),
        (TickUnit.Year, 1) => new TickStep(TickUnit.Month, 3),
        (TickUnit.Year, <= 10) => new TickStep(TickUnit.Year, 1),
        (TickUnit.Year, <= 100) => new TickStep(TickUnit.Year, 10),
        (TickUnit.Year, _) => new TickStep(TickUnit.Year, 100),
        _ => null,
    };

    /// <summary>The boundaries of a unit from the one at or before <paramref name="from"/> up to <paramref name="to"/>.</summary>
    private static List<double> Boundaries(TickUnit unit, int count, double from, double to)
    {
        var result = new List<double>();
        from = Math.Clamp(from, 0, MaxMinutes);
        to = Math.Clamp(to, 0, MaxMinutes);
        if (to < from)
        {
            return result;
        }

        switch (unit)
        {
            case TickUnit.Year:
                var year = ToDate(from).Year / count * count;
                if (year < 1)
                {
                    result.Add(0);
                    year = count;
                }

                for (; year <= 9999 && result.Count < MaxTicks; year += count)
                {
                    var minutes = Minutes(new DateTime(year, 1, 1));
                    if (minutes > to)
                    {
                        break;
                    }

                    result.Add(minutes);
                }

                break;
            case TickUnit.Month:
                var date = ToDate(from);
                var index = (date.Year - 1) * 12 + date.Month - 1;
                for (index -= index % count; index / 12 + 1 <= 9999 && result.Count < MaxTicks; index += count)
                {
                    var minutes = Minutes(new DateTime(index / 12 + 1, index % 12 + 1, 1));
                    if (minutes > to)
                    {
                        break;
                    }

                    result.Add(minutes);
                }

                break;
            default:
                var length = count * UnitMinutes(unit);
                for (var minutes = Math.Floor(from / length) * length; minutes <= to && result.Count < MaxTicks; minutes += length)
                {
                    result.Add(minutes);
                }

                break;
        }

        return result;
    }

    /// <summary>The next boundary of a unit after <paramref name="minutes"/>.</summary>
    private static double Next(TickUnit unit, double minutes)
    {
        var date = ToDate(minutes);
        return unit switch
        {
            TickUnit.Year => date.Year < 9999 ? Minutes(date.AddYears(1)) : MaxMinutes,
            TickUnit.Month => date.Year < 9999 || date.Month < 12 ? Minutes(date.AddMonths(1)) : MaxMinutes,
            _ => Math.Min(MaxMinutes, minutes + UnitMinutes(unit)),
        };
    }

    private static double UnitMinutes(TickUnit unit) => unit switch
    {
        TickUnit.Minute => 1,
        TickUnit.Hour => MinutesPerHour,
        TickUnit.Day => MinutesPerDay,
        TickUnit.Week => 7 * MinutesPerDay,
        TickUnit.Month => MinutesPerMonth,
        _ => MinutesPerYear,
    };

    private static string TickLabel(TickUnit unit, DateTime date) => unit switch
    {
        TickUnit.Minute or TickUnit.Hour => StoryDates.Time(date),
        TickUnit.Day or TickUnit.Week => StoryDates.DayMonth(date),
        TickUnit.Month => StoryDates.ShortMonth(date.Month),
        _ => date.Year.ToString(CultureInfo.InvariantCulture),
    };

    private static string ContextLabel(TickUnit unit, DateTime date) => unit switch
    {
        TickUnit.Day => StoryDates.LongDate(date),
        TickUnit.Month => StoryDates.MonthYear(date),
        _ => date.Year.ToString(CultureInfo.InvariantCulture),
    };

    private static double Minutes(DateTime date) => date.Ticks / (double)TimeSpan.TicksPerMinute;

    private static DateTime ToDate(double minutes) =>
        new((long)Math.Clamp(Math.Round(minutes * TimeSpan.TicksPerMinute), 0, DateTime.MaxValue.Ticks));

    private enum TickUnit
    {
        Minute,
        Hour,
        Day,
        Week,
        Month,
        Year,
    }

    private readonly record struct TickStep(TickUnit Unit, int Count)
    {
        public double ApproxMinutes => Count * UnitMinutes(Unit);
    }

    private readonly record struct AxisTick(double Minutes, string Label);

    private readonly record struct AxisPeriod(double Start, double End, string Label);

    private sealed record AxisLayout(IReadOnlyList<AxisTick> Ticks, IReadOnlyList<AxisPeriod> Context, IReadOnlyList<double> Minor);

    /// <summary>An event as drawn: its lane, its row in the lane, its width (title or duration) and its measured title.</summary>
    private sealed class Chip(TimelineEvent item, int lane, double start)
    {
        public TimelineEvent Event { get; } = item;

        public int Lane { get; } = lane;

        /// <summary>The story time in minutes since 1.1.0001.</summary>
        public double Start { get; } = start;

        public FormattedText? Text { get; set; }

        public double TextWidth { get; set; }

        public int Row { get; set; }

        public double Width { get; set; }
    }
}

/// <summary>
/// Story dates in German, for any year from 1 to 9999 (no culture needed, no weekday abbreviations that differ between systems):
/// "14.03.1912", "14.03.1912, 14:30", "14. März 1912", "März 1912", "2 Std. 30 Min."; in English the formats of the culture in force.
/// </summary>
internal static class StoryDates
{
    private static readonly string[] Months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
    private static readonly string[] ShortMonths = ["Jan.", "Feb.", "März", "Apr.", "Mai", "Juni", "Juli", "Aug.", "Sept.", "Okt.", "Nov.", "Dez."];
    private static readonly string[] Weekdays = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    private static DateTimeFormatInfo Formats => Culture.DateTimeFormat;

    public static string MonthName(int month) => IsGerman ? Months[Math.Clamp(month, 1, 12) - 1] : Formats.GetMonthName(Math.Clamp(month, 1, 12));

    public static string ShortMonth(int month) => IsGerman ? ShortMonths[Math.Clamp(month, 1, 12) - 1] : Formats.GetAbbreviatedMonthName(Math.Clamp(month, 1, 12));

    public static string Weekday(DateTime date) => IsGerman ? Weekdays[(int)date.DayOfWeek] : Formats.GetDayName(date.DayOfWeek);

    /// <summary>"14.03.1912".</summary>
    public static string Date(DateTime date) => IsGerman ? $"{date.Day:00}.{date.Month:00}.{date.Year.ToString(CultureInfo.InvariantCulture)}" : date.ToString("d", Culture);

    /// <summary>"14.03." (a tick of the axis).</summary>
    public static string DayMonth(DateTime date) => IsGerman
        ? $"{date.Day:00}.{date.Month:00}."
        : date.ToString(System.Text.RegularExpressions.Regex.Replace(Formats.ShortDatePattern, "^y+[^dM]*|[^dM]*y+", ""), Culture);

    /// <summary>"14:30".</summary>
    public static string Time(DateTime date) => IsGerman ? $"{date.Hour:00}:{date.Minute:00}" : date.ToString("t", Culture);

    /// <summary>"14. März 1912".</summary>
    public static string LongDate(DateTime date) => IsGerman
        ? $"{date.Day}. {MonthName(date.Month)} {date.Year.ToString(CultureInfo.InvariantCulture)}"
        : date.ToString(System.Text.RegularExpressions.Regex.Replace(Formats.LongDatePattern, "d{4}[^dMy]*", "").Trim().TrimEnd(','), Culture);

    /// <summary>"März 1912".</summary>
    public static string MonthYear(DateTime date) => IsGerman
        ? $"{MonthName(date.Month)} {date.Year.ToString(CultureInfo.InvariantCulture)}"
        : date.ToString(Formats.YearMonthPattern, Culture);

    /// <summary>"14.03.1912", "14.03.1912, 14:30", "14.03.1912, 14:30 – 16:00", "14.03.1912, 23:10 – 15.03.1912, 02:00", "14.03.1912 – 16.03.1912".</summary>
    public static string When(TimelineEvent item)
    {
        var start = item.HasTime ? $"{Date(item.Start)}, {Time(item.Start)}" : Date(item.Start);
        if (item.DurationMinutes <= 0 || item.Start.Ticks + item.DurationMinutes * TimeSpan.TicksPerMinute > DateTime.MaxValue.Ticks)
        {
            return start;
        }

        var end = item.Start.AddMinutes(item.DurationMinutes);
        if (item.HasTime)
        {
            return end.Date == item.Start.Date ? $"{start} – {Time(end)}" : $"{start} – {Date(end)}, {Time(end)}";
        }

        // a date without a time lasts whole days: the last day is the one the duration ends in
        var lastDay = end.AddMinutes(-1).Date;
        return lastDay > item.Start.Date ? $"{start} – {Date(lastDay)}" : start;
    }

    /// <summary>"45 Min.", "2 Std.", "2 Std. 30 Min.", "1 Tag", "3 Tage 4 Std.".</summary>
    public static string Duration(int minutes)
    {
        var days = minutes / 1440;
        var hours = minutes % 1440 / 60;
        var rest = minutes % 60;
        var parts = new List<string>();
        if (days > 0)
        {
            parts.Add(days == 1 ? T("1 Tag", "1 day") : IsGerman ? $"{days.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))} Tage" : $"{days.ToString("N0", Culture)} days");
        }

        if (hours > 0)
        {
            parts.Add(F("{0} Std.", "{0} h", hours));
        }

        if (rest > 0 && days == 0)
        {
            parts.Add(F("{0} Min.", "{0} min", rest));
        }

        return parts.Count == 0 ? T("0 Min.", "0 min") : string.Join(" ", parts);
    }
}
