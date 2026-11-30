using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// "Zeitstrahl": the events of the open project in two views of the same data – the visual timeline (<see cref="TimelineView"/>: one lane
/// per plot line, the toolbar above it zooms) and the list (toolbar above it: search, plot line, sort). The actions below serve both:
/// Neues Ereignis, Bearbeiten, Szene öffnen … Löschen. The form of one event (<see cref="TimelineEventForm"/>) creates and changes it.
/// Without an open project the page says how to open one; a project without events shows how to begin.
/// </summary>
public sealed class TimelinePage : UserControl, IProjectPage
{
    private const int TimelineTab = 0;
    private const int ListTab = 1;

    private readonly TimelineView _view = new();
    private readonly TabControl _tabs = new();
    private readonly TextBox _search = new() { Width = 240, Watermark = "Ereignisse suchen" };
    private readonly ComboBox _trackFilter = new() { MinWidth = 200 };
    private readonly ComboBox _sort = new() { MinWidth = 220, ItemsSource = new[] { "Nach Zeit der Geschichte", "Nach Titel", "Nach Handlungsstrang" }, SelectedIndex = 0 };
    private readonly ListBox _list = new();
    private readonly TextBlock _listEmpty = new() { Text = "Kein Ereignis passt zur Suche.", Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _count = new();
    private readonly InfoBar _message = new();
    private readonly Button _newButton = new();
    private readonly Button _editButton = new();
    private readonly Button _sceneButton = new();
    private readonly Button _deleteButton = new();
    private readonly Control _noProject;
    private readonly Control _emptyState;
    private readonly Control _actions;
    private readonly Control _intro;
    private readonly Control _page;
    private readonly TimelineEventForm _form = new();
    private List<TimelineEvent> _events = [];
    private List<string> _tracks = [];
    private Dictionary<Guid, string> _names = [];
    private Guid? _projectId;
    private Guid? _selectedId;
    private bool _refreshPosted;
    private bool _isSyncing;

    public TimelinePage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _form.Closed += (_, saved) =>
        {
            Content = _page;
            Refresh();
            if (saved is { } id)
            {
                Select(id);
                _view.Reveal(id);
            }
        };

        _noProject = BuildNoProject();
        _emptyState = BuildEmptyState();
        _actions = BuildActions();
        _intro = new TextBlock
        {
            Text = "Was passiert wann in deiner Geschichte? Jedes Ereignis liegt auf seinem Handlungsstrang – so siehst du Rückblenden, " +
                   "parallele Stränge und Lücken auf einen Blick.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left,
        }.Themed("MatText.Muted");
        _page = BuildPage();
        Content = _page;
        ActualThemeVariantChanged += (_, _) => RefreshList();
        ShowProject(null);
    }

    /// <summary>The open project (null: none).</summary>
    public Guid? ProjectId => _projectId;

    public TimelineView View => _view;

    public TabControl Tabs => _tabs;

    public ListBox List => _list;

    public TextBox SearchBox => _search;

    public ComboBox TrackFilter => _trackFilter;

    public ComboBox Sort => _sort;

    public TextBlock Count => _count;

    public InfoBar Message => _message;

    public Button NewButton => _newButton;

    public Button EditButton => _editButton;

    public Button SceneButton => _sceneButton;

    public Button DeleteButton => _deleteButton;

    public TimelineEventForm Form => _form;

    /// <summary>The chosen event (in both views).</summary>
    public Guid? SelectedId => _selectedId;

    public void ShowProject(Guid? projectId)
    {
        if (projectId != _projectId)
        {
            _projectId = projectId;
            _selectedId = null;
            _message.Hide();
            _search.Text = "";
            _trackFilter.SelectedIndex = 0;
            _view.SelectedId = null;
            _view.RequestFit();
            Content = _page;
        }

        Refresh();
    }

    /// <summary>The form for a new event (at a time and on a plot line when given; else at the chosen event's day).</summary>
    public void ShowNew(DateTime? at = null, string? track = null)
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        var day = at ?? Selected()?.Start.Date ?? _events.LastOrDefault()?.Start.Date ?? AppClock.Today;
        _form.Load(projectId, null, day, track);
        Content = _form;
    }

    public void ShowEdit(Guid id)
    {
        if (_projectId is not { } projectId || TimelineService.Get(id) is not { } item)
        {
            return;
        }

        _form.Load(projectId, item);
        Content = _form;
    }

    /// <summary>Back from the form to the views.</summary>
    public void ShowList()
    {
        Content = _page;
        Refresh();
    }

    /// <summary>Chooses an event in both views (null: none).</summary>
    public void Select(Guid? id)
    {
        _selectedId = id is { } value && _events.Any(item => item.Id == value) ? value : null;
        _view.SelectedId = _selectedId;
        SyncListSelection();
        UpdateActions();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DataEvents.Changed += OnDataChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DataEvents.Changed -= OnDataChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDataChanged(object? sender, DataChange change)
    {
        if (change.ProjectId != _projectId || change.Kind is not (EntityKind.Event or EntityKind.Element or EntityKind.Scene or EntityKind.Chapter) || _refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            Refresh();
        });
    }

    /// <summary>Reads the events, plot lines and names of the open project again and shows them.</summary>
    private void Refresh()
    {
        if (_projectId is not { } projectId)
        {
            _events = [];
            ShowState(hasProject: false, hasEvents: false);
            return;
        }

        _events = TimelineService.List(projectId);
        _tracks = TimelineService.Tracks(projectId);
        _names = ElementService.List(projectId).ToDictionary(element => element.Id, element => element.Name);
        ShowState(hasProject: true, hasEvents: _events.Count > 0);
        if (_selectedId is { } selected && _events.All(item => item.Id != selected))
        {
            _selectedId = null;
        }

        _view.SetData(_events, _tracks, _names);
        _view.SelectedId = _selectedId;
        UpdateTrackFilter();
        RefreshList();
    }

    private void ShowState(bool hasProject, bool hasEvents)
    {
        _noProject.IsVisible = !hasProject;
        _intro.IsVisible = hasProject;
        _emptyState.IsVisible = hasProject && !hasEvents;
        _tabs.IsVisible = _actions.IsVisible = hasProject && hasEvents;
    }

    // ---- Building ----------------------------------------------------------------------------------------------------

    private Control BuildPage()
    {
        _tabs.ItemsSource = new[]
        {
            new TabItem { Header = new IconLabel { Icon = "clock", Text = "Zeitstrahl" }, Content = BuildTimelineTab() },
            new TabItem { Header = new IconLabel { Icon = "list", Text = "Liste" }, Content = BuildListTab() },
        };
        _tabs.PropertyChanged += (_, e) =>
        {
            if (e.Property != SelectingItemsControl.SelectedIndexProperty)
            {
                return;
            }

            if (_tabs.SelectedIndex == TimelineTab && _selectedId is { } id)
            {
                _view.Reveal(id);
            }

            UpdateCount();
        };

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = "Zeitstrahl", Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        Grid.SetRow(_intro, 1);
        page.Children.Add(_intro);
        Grid.SetRow(_message, 2);
        page.Children.Add(_message);
        var body = new Panel { Children = { _noProject, _emptyState, _tabs } };
        Grid.SetRow(body, 3);
        page.Children.Add(body);
        Grid.SetRow(_actions, 4);
        page.Children.Add(_actions);
        return page;
    }

    private Control BuildTimelineTab()
    {
        var fit = new Button { Content = "Einpassen" };
        ToolTip.SetTip(fit, "Alle Ereignisse in die Breite einpassen");
        fit.Click += (_, _) => _view.FitAll();
        var zoomIn = IconButton("zoom-in", "Vergrößern", $"Vergrößern ({Ui.CommandKey.Name}+Mausrad)");
        zoomIn.Click += (_, _) => _view.ZoomIn();
        var zoomOut = IconButton("zoom-out", "Verkleinern", $"Verkleinern ({Ui.CommandKey.Name}+Mausrad)");
        zoomOut.Click += (_, _) => _view.ZoomOut();
        var hint = new TextBlock
        {
            Text = $"Mausrad: durch die Zeit · {Ui.CommandKey.Name}+Mausrad: zoomen · Ziehen: verschieben · Doppelklick: öffnen oder neu",
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
        }.Themed("MatText.Faint");

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { fit, zoomIn, zoomOut })
        {
            control.Margin = new Thickness(0, 0, 8, 6);
            toolbar.Children.Add(control);
        }

        toolbar.Children.Add(hint);

        _view.EventSelected += (_, item) => SelectFromView(item.Id);
        _view.EventActivated += (_, item) => ShowEdit(item.Id);
        _view.SpotActivated += (_, spot) => ShowNew(spot.Time.Date, spot.Lane);
        var card = new Border { Child = _view, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top, MinHeight = 120 }.Themed("MatCard");
        var dock = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        dock.Children.Add(toolbar);
        dock.Children.Add(card);
        return dock;
    }

    private Control BuildListTab()
    {
        _search.Theme = Ui.Theme("MatSearchBox");
        AutomationProperties.SetName(_search, "Ereignisse suchen");
        AutomationProperties.SetName(_trackFilter, "Handlungsstrang");
        AutomationProperties.SetName(_sort, "Sortierung");
        _search.TextChanged += (_, _) => RefreshList();
        _trackFilter.SelectionChanged += (_, _) =>
        {
            if (!_isSyncing)
            {
                RefreshList();
            }
        };
        _sort.SelectionChanged += (_, _) => RefreshList();

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { _search, _trackFilter, _sort })
        {
            control.Margin = new Thickness(0, 0, 10, 6);
            toolbar.Children.Add(control);
        }

        _list.Theme = Ui.Theme("MatList");
        _list.ItemContainerTheme = Ui.Theme("MatCardRow");
        _list.ItemTemplate = new FuncDataTemplate<EventRow>((row, _) => row is null ? new Panel() : Row(row), supportsRecycling: false);
        AutomationProperties.SetName(_list, "Ereignisse");
        _list.SelectionChanged += (_, _) =>
        {
            if (!_isSyncing && _list.SelectedItem is EventRow row)
            {
                _selectedId = row.Event.Id;
                _view.SelectedId = _selectedId;
                UpdateActions();
            }
        };
        _list.DoubleTapped += (_, _) => EditSelected();
        // ListBox handles Enter itself: listen to handled events too
        _list.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                EditSelected();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        _listEmpty.Themed("MatText.Muted");
        var dock = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        dock.Children.Add(toolbar);
        DockPanel.SetDock(_listEmpty, Dock.Top);
        dock.Children.Add(_listEmpty);
        dock.Children.Add(_list);
        return dock;
    }

    private Control BuildActions()
    {
        _newButton.Content = new IconLabel { Icon = "plus", Text = "Neues Ereignis" };
        _newButton.Themed("MatButton.Primary");
        _newButton.Click += (_, _) => ShowNew();
        _editButton.Content = new IconLabel { Icon = "edit", Text = "Bearbeiten" };
        _editButton.Click += (_, _) => EditSelected();
        _sceneButton.Content = new IconLabel { Icon = "file-text", Text = "Szene öffnen" };
        _sceneButton.Click += (_, _) => OpenScene();
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = "Löschen" };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) =>
        {
            if (Selected() is { } item && await ConfirmDeleteAsync(this, item))
            {
                Delete(item);
            }
        };

        var actions = new ActionBar { Children = { _newButton, _editButton, _sceneButton, _deleteButton } };
        _count.Themed("MatText.Muted");
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        _count.Margin = new Thickness(16, 0, 0, 0);
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(actions);
        Grid.SetColumn(_count, 1);
        bottom.Children.Add(_count);
        return bottom;
    }

    private Control BuildNoProject()
    {
        var open = new Button { Content = new IconLabel { Icon = "book", Text = "Zu den Projekten" }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Primary");
        open.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        return new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(0, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                new TextBlock
                {
                    Text = "Öffne zuerst ein Projekt – dann zeigt der Zeitstrahl, was wann in deiner Geschichte passiert.",
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 620,
                }.Themed("MatText.Muted"),
                open,
            },
        };
    }

    private Control BuildEmptyState()
    {
        var icon = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(28),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new MatIcon { Icon = "clock", Size = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Use(MatIcon.ForegroundProperty, "Mat.AccentText"),
        };
        icon.Use(Border.BackgroundProperty, "Mat.AccentSoft");
        var create = new Button { Content = new IconLabel { Icon = "plus", Text = "Neues Ereignis" }, HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatButton.Primary");
        create.Click += (_, _) => ShowNew();
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            MaxWidth = 620,
            Padding = new Thickness(32, 28),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    icon,
                    new TextBlock { Text = "Noch keine Ereignisse", HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatText.SectionTitle"),
                    new TextBlock
                    {
                        Text = "Lege an, was in deiner Geschichte passiert – mit Datum, Uhrzeit und Handlungsstrang. Der Zeitstrahl ordnet alles " +
                               "nach der Zeit der Geschichte, egal in welcher Reihenfolge du erzählst.",
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center,
                    }.Themed("MatText.Muted"),
                    create,
                },
            },
        }.Themed("MatCard");
    }

    private static Button IconButton(string icon, string name, string tip)
    {
        var button = new Button { Content = new MatIcon { Icon = icon, Size = 16 }, Width = MatTokens.Size.ControlH, Padding = new Thickness(0) };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, tip);
        return button;
    }

    // ---- The list ----------------------------------------------------------------------------------------------------

    private void UpdateTrackFilter()
    {
        var chosen = _trackFilter.SelectedIndex > 0 ? _trackFilter.SelectedItem as string : null;
        _isSyncing = true;
        var items = new List<string> { "Alle Handlungsstränge" };
        items.AddRange(_tracks);
        _trackFilter.ItemsSource = items;
        var index = chosen is null ? 0 : items.FindIndex(1, item => string.Equals(item, chosen, StringComparison.CurrentCultureIgnoreCase));
        _trackFilter.SelectedIndex = Math.Max(0, index);
        _isSyncing = false;
    }

    private void RefreshList()
    {
        var search = (_search.Text ?? "").Trim();
        IEnumerable<TimelineEvent> shown = _events;
        if (search.Length > 0)
        {
            shown = shown.Where(item => item.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                        || item.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        if (_trackFilter.SelectedIndex > 0 && _trackFilter.SelectedItem is string track)
        {
            shown = shown.Where(item => string.Equals(TimelineService.TrackOf(item), track, StringComparison.CurrentCultureIgnoreCase));
        }

        shown = _sort.SelectedIndex switch
        {
            1 => shown.OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase),
            2 => shown.OrderBy(item => TrackOrder(item)).ThenBy(item => item.Start),
            _ => shown,
        };

        var rows = shown.Select(item => new EventRow(item, TimelineService.TrackOf(item), Participants(item))).ToList();
        _isSyncing = true;
        _list.ItemsSource = rows;
        _isSyncing = false;
        _listEmpty.IsVisible = rows.Count == 0 && _events.Count > 0;
        SyncListSelection();
        UpdateActions();
        UpdateCount();
    }

    private void SyncListSelection()
    {
        _isSyncing = true;
        _list.SelectedItem = (_list.ItemsSource as IEnumerable<EventRow>)?.FirstOrDefault(row => row.Event.Id == _selectedId);
        _isSyncing = false;
    }

    private Control Row(EventRow row)
    {
        var item = row.Event;
        var dot = new Ellipse { Width = 12, Height = 12, Fill = DataColors.Brush(item.ColorIndex, ActualThemeVariant == ThemeVariant.Dark), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(dot, DataPalette.Get(item.ColorIndex).Name);

        var when = new StackPanel
        {
            Width = 150,
            Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = StoryDates.Date(item.Start), FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = TimeText(item), FontSize = MatTokens.Type.FsXs }.Themed("MatText.Muted"),
            },
        };

        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        title.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        title.Children.Add(new Border { Child = new TextBlock { Text = row.Track } }.Themed("MatBadge.Soft"));
        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Spacing = 3, Children = { title } };
        var details = row.Participants.Length > 0 ? row.Participants : item.Description;
        text.Children.Add(new TextBlock
        {
            Text = details.Length > 0 ? details.ReplaceLineEndings(" ") : "Noch niemand beteiligt",
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        }.Themed("MatText.Muted"));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
        grid.Children.Add(dot);
        Grid.SetColumn(when, 1);
        grid.Children.Add(when);
        Grid.SetColumn(text, 2);
        grid.Children.Add(text);
        return grid;
    }

    private static string TimeText(TimelineEvent item)
    {
        var time = item.HasTime ? $"{StoryDates.Time(item.Start)} Uhr" : "ganztägig";
        return item.DurationMinutes > 0 ? $"{time} · {StoryDates.Duration(item.DurationMinutes)}" : time;
    }

    private int TrackOrder(TimelineEvent item)
    {
        var index = _tracks.FindIndex(track => string.Equals(track, TimelineService.TrackOf(item), StringComparison.CurrentCultureIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }

    private string Participants(TimelineEvent item) =>
        string.Join(", ", item.ElementIds.Select(id => _names.TryGetValue(id, out var name) ? name : null).OfType<string>());

    private void UpdateCount()
    {
        var total = _events.Count;
        var tracks = _events.Select(TimelineService.TrackOf).Distinct(StringComparer.CurrentCultureIgnoreCase).Count();
        if (_tabs.SelectedIndex == ListTab)
        {
            var shown = (_list.ItemsSource as IReadOnlyCollection<EventRow>)?.Count ?? 0;
            _count.Text = shown == total ? Events(total) : $"{shown} von {total} Ereignissen";
            return;
        }

        _count.Text = $"{Events(total)} · {tracks} {(tracks == 1 ? "Handlungsstrang" : "Handlungsstränge")}";
    }

    private static string Events(int count) => count == 1 ? "1 Ereignis" : $"{count} Ereignisse";

    // ---- Actions -----------------------------------------------------------------------------------------------------

    private void SelectFromView(Guid id)
    {
        _selectedId = id;
        SyncListSelection();
        UpdateActions();
    }

    private TimelineEvent? Selected() => _selectedId is { } id ? _events.FirstOrDefault(item => item.Id == id) : null;

    private void UpdateActions()
    {
        var item = Selected();
        _editButton.IsEnabled = _deleteButton.IsEnabled = item is not null;
        _sceneButton.IsVisible = item is not null && FirstScene(item) is not null;
    }

    private static Guid? FirstScene(TimelineEvent item) => item.SceneIds.Cast<Guid?>().FirstOrDefault(id => ManuscriptService.GetScene(id!.Value) is not null);

    private void EditSelected()
    {
        if (Selected() is { } item)
        {
            ShowEdit(item.Id);
        }
    }

    private void OpenScene()
    {
        if (Selected() is { } item && FirstScene(item) is { } scene)
        {
            (Ui.WindowOf(this) as MainWindow)?.ShowManuscript(item.ProjectId, scene);
        }
    }

    private void Delete(TimelineEvent item)
    {
        // the neighbour in the order of the story is chosen next
        var index = _events.FindIndex(candidate => candidate.Id == item.Id);
        try
        {
            TimelineService.Delete(item.Id);
            _message.Show($"„{item.Title}“ wurde gelöscht.", InfoSeverity.Success);
            Refresh();
            var next = _events.ElementAtOrDefault(Math.Min(index, _events.Count - 1));
            Select(next?.Id);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    internal static Task<bool> ConfirmDeleteAsync(Control owner, TimelineEvent item) =>
        ConfirmDialog.AskAsync(Ui.WindowOf(owner), "Ereignis löschen?",
            $"„{item.Title}“ wird vom Zeitstrahl gelöscht – mit der Cloud auf all deinen Computern. Die Szenen und Figuren bleiben, wie sie sind.",
            "Löschen", isDestructive: true);

    /// <summary>An event in the list with the name of its plot line and who takes part.</summary>
    public sealed record EventRow(TimelineEvent Event, string Track, string Participants);
}

/// <summary>
/// The form of one event (create or change) in tabs: "Allgemein" (title, date – with a time only when "mit Uhrzeit" is on –, duration,
/// plot line, colour, description), "Beteiligte" (the elements of the project, characters first) and "Szenen" (the scenes in the order of
/// the manuscript, by chapter). Buttons in one row: Speichern, Zurück … Löschen. The business layer checks everything; an error shows at
/// its field.
/// </summary>
public sealed class TimelineEventForm : UserControl
{
    private const int MinutesPerHour = 60;
    private const int MinutesPerDay = 1440;
    private static readonly int[] UnitMinutes = [1, MinutesPerHour, MinutesPerDay];

    private readonly TextBlock _heading = new();
    private readonly TextBox _title = new();
    private readonly CalendarDatePicker _date = new()
    {
        MinWidth = 180,
        Watermark = "TT.MM.JJJJ",
        SelectedDateFormat = CalendarDatePickerFormat.Custom,
        CustomDateFormatString = "dd.MM.yyyy",
        IsTodayHighlighted = false,
    };
    private readonly ToggleSwitch _withTime = new() { OnContent = "mit Uhrzeit", OffContent = "mit Uhrzeit", VerticalAlignment = VerticalAlignment.Center };
    private readonly TimePicker _time = new() { ClockIdentifier = "24HourClock", MinuteIncrement = 5, VerticalAlignment = VerticalAlignment.Center };
    private readonly NumericUpDown _duration = new() { Minimum = 0, Maximum = 60 * 24 * 365 * 100, Increment = 1, FormatString = "N0", Width = 150 };
    private readonly ComboBox _durationUnit = new() { ItemsSource = new[] { "Minuten", "Stunden", "Tage" }, SelectedIndex = 0, MinWidth = 130 };
    private readonly AutoCompleteBox _track = new() { FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0, Watermark = TimelineService.MainTrack };
    private readonly PaletteChoice _color = new();
    private readonly TextBox _description = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140 };
    private readonly StackPanel _elements = new() { Spacing = 14 };
    private readonly StackPanel _scenes = new() { Spacing = 14 };
    private readonly List<CheckBox> _elementChecks = [];
    private readonly List<CheckBox> _sceneChecks = [];
    private readonly InfoBar _message = new();
    private readonly Button _saveButton = new() { IsDefault = true };
    private readonly Button _deleteButton = new();
    private readonly TabControl _tabs = new();
    private Guid _projectId;
    private TimelineEvent? _event;

    public TimelineEventForm()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _heading.Themed("MatText.PageTitle");
        AutomationProperties.SetName(_withTime, "mit Uhrzeit");
        AutomationProperties.SetName(_time, "Uhrzeit");
        AutomationProperties.SetName(_durationUnit, "Einheit der Dauer");
        _withTime.IsCheckedChanged += (_, _) =>
        {
            _time.IsVisible = _withTime.IsChecked == true;
            if (_time.IsVisible && _time.SelectedTime is null)
            {
                _time.SelectedTime = new TimeSpan(12, 0, 0);
            }
        };

        var when = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in new Control[] { _date, _withTime, _time })
        {
            control.Margin = new Thickness(0, 0, 18, 0);
            when.Children.Add(control);
        }

        var duration = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _duration, _durationUnit } };
        var general = Column(
            Field("Titel", _title, nameof(TimelineEventInput.Title)),
            Field("Datum", when, nameof(TimelineEventInput.Start), "Die Zeit in der Geschichte – jedes Jahr ist möglich, auch weit in der Vergangenheit. Tippe es ein, z. B. 14.03.1912."),
            Field("Dauer", duration, nameof(TimelineEventInput.DurationMinutes), "0 = ein Moment. Was länger dauert, wird auf dem Zeitstrahl so breit, wie es dauert."),
            Field("Handlungsstrang", _track, nameof(TimelineEventInput.Track), "Jeder Handlungsstrang hat seine eigene Spur. Leer = Haupthandlung."),
            Field("Farbe", _color, nameof(TimelineEventInput.ColorIndex)),
            Field("Beschreibung", _description, nameof(TimelineEventInput.Description)));
        var elements = Column(
            new TextBlock { Text = "Wer oder was gehört zu diesem Ereignis?", Margin = new Thickness(0, 0, 0, 12) }.Themed("MatText.Muted"),
            Field("", _elements, nameof(TimelineEventInput.ElementIds)));
        var scenes = Column(
            new TextBlock { Text = "Welche Szenen erzählen dieses Ereignis? „Szene öffnen“ springt dann direkt ins Manuskript.", Margin = new Thickness(0, 0, 0, 12) }.Themed("MatText.Muted"),
            Field("", _scenes, nameof(TimelineEventInput.SceneIds)));
        elements.MaxWidth = scenes.MaxWidth = 960;
        _tabs.ItemsSource = new[]
        {
            new TabItem { Header = "Allgemein", Content = new ScrollViewer { Content = general } },
            new TabItem { Header = "Beteiligte", Content = new ScrollViewer { Content = elements } },
            new TabItem { Header = "Szenen", Content = new ScrollViewer { Content = scenes } },
        };

        _saveButton.Themed("MatButton.Primary");
        _saveButton.Click += (_, _) => Save();
        var back = new Button { Content = new IconLabel { Icon = "back", Text = "Zurück" }, IsCancel = true };
        back.Click += (_, _) => Closed?.Invoke(this, null);
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = "Löschen" };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) =>
        {
            if (_event is not { } item || !await TimelinePage.ConfirmDeleteAsync(this, item))
            {
                return;
            }

            try
            {
                TimelineService.Delete(item.Id);
                Closed?.Invoke(this, null);
            }
            catch (BusinessException exception)
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        };

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(_heading);
        Grid.SetRow(_message, 1);
        _message.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(_message);
        Grid.SetRow(_tabs, 2);
        _tabs.Margin = new Thickness(0, 8, 0, 0);
        page.Children.Add(_tabs);
        var actions = new ActionBar { Margin = new Thickness(0, 14, 0, 0), Children = { _saveButton, back, _deleteButton } };
        Grid.SetRow(actions, 3);
        page.Children.Add(actions);
        Content = page;
    }

    /// <summary>The form was left (saved: the event's id; back or deleted: null).</summary>
    public event EventHandler<Guid?>? Closed;

    public TextBox TitleBox => _title;

    public CalendarDatePicker DatePicker => _date;

    public ToggleSwitch TimeSwitch => _withTime;

    public TimePicker TimePicker => _time;

    public NumericUpDown Duration => _duration;

    public ComboBox DurationUnit => _durationUnit;

    public AutoCompleteBox TrackBox => _track;

    public TabControl Tabs => _tabs;

    public InfoBar Message => _message;

    public Button DeleteButton => _deleteButton;

    /// <summary>The colour chosen (an index of the data palette).</summary>
    public int ColorIndex
    {
        get => _color.SelectedIndex;
        set => _color.SelectedIndex = value;
    }

    /// <summary>The check boxes of the elements (Tag: the element's id).</summary>
    public IReadOnlyList<CheckBox> ElementChecks => _elementChecks;

    /// <summary>The check boxes of the scenes (Tag: the scene's id).</summary>
    public IReadOnlyList<CheckBox> SceneChecks => _sceneChecks;

    /// <summary>Fills the form: an event to change, or a new one (at <paramref name="day"/>, on <paramref name="track"/>).</summary>
    public void Load(Guid projectId, TimelineEvent? item, DateTime? day = null, string? track = null)
    {
        _projectId = projectId;
        _event = item;
        _message.Hide();
        FormErrors.ShowError(this, null, "");
        _heading.Text = item?.Title ?? "Neues Ereignis";
        _title.Text = item?.Title ?? "";
        _date.SelectedDate = (item?.Start ?? day ?? AppClock.Today).Date;
        _date.DisplayDate = _date.SelectedDate.Value;
        _withTime.IsChecked = item?.HasTime ?? false;
        _time.SelectedTime = item is { HasTime: true } ? item.Start.TimeOfDay : null;
        _time.IsVisible = _withTime.IsChecked == true;
        var minutes = item?.DurationMinutes ?? 0;
        var unit = minutes > 0 && minutes % MinutesPerDay == 0 ? 2 : minutes > 0 && minutes % MinutesPerHour == 0 ? 1 : 0;
        _durationUnit.SelectedIndex = unit;
        _duration.Value = minutes / UnitMinutes[unit];
        _track.ItemsSource = TimelineService.Tracks(projectId);
        _track.Text = item is null ? track ?? "" : TimelineService.TrackOf(item);
        _color.SelectedIndex = item?.ColorIndex ?? 0;
        _description.Text = item?.Description ?? "";
        FillElements(item?.ElementIds ?? []);
        FillScenes(item?.SceneIds ?? []);
        _deleteButton.IsVisible = item is not null;
        _saveButton.Content = new IconLabel { Icon = item is null ? "plus" : "save", Text = item is null ? "Anlegen" : "Speichern" };
        _tabs.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _title.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Saves the form (the button "Speichern"/"Anlegen", Enter).</summary>
    public void Save()
    {
        FormErrors.ShowError(this, null, "");
        _message.Hide();
        if (_date.SelectedDate is not { } date)
        {
            ShowError(new BusinessException("Bitte gib ein Datum an, z. B. 14.03.1912.", nameof(TimelineEventInput.Start)));
            return;
        }

        var hasTime = _withTime.IsChecked == true;
        var start = date.Date + (hasTime ? _time.SelectedTime ?? TimeSpan.Zero : TimeSpan.Zero);
        var duration = (_duration.Value ?? 0) * UnitMinutes[Math.Max(0, _durationUnit.SelectedIndex)];
        var input = new TimelineEventInput(
            _title.Text ?? "",
            start,
            hasTime,
            (int)Math.Clamp(Math.Round(duration), int.MinValue, int.MaxValue),
            _track.Text ?? "",
            _description.Text ?? "",
            Checked(_elementChecks),
            Checked(_sceneChecks),
            _color.SelectedIndex);
        try
        {
            var saved = _event is null ? TimelineService.Create(_projectId, input) : TimelineService.Update(_event.Id, input);
            Closed?.Invoke(this, saved.Id);
        }
        catch (BusinessException exception)
        {
            ShowError(exception);
        }
    }

    private void ShowError(BusinessException exception)
    {
        if (exception.Field is { } field)
        {
            _tabs.SelectedIndex = field switch
            {
                nameof(TimelineEventInput.ElementIds) => 1,
                nameof(TimelineEventInput.SceneIds) => 2,
                _ => 0,
            };
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!FormErrors.ShowError(this, exception.Field, exception.Message))
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void FillElements(IReadOnlyList<Guid> chosen)
    {
        _elements.Children.Clear();
        _elementChecks.Clear();
        var elements = ElementService.List(_projectId);
        if (elements.Count == 0)
        {
            _elements.Children.Add(new TextBlock
            {
                Text = "Dieses Projekt hat noch keine Figuren, Orte oder Gegenstände. Lege sie unter „Figuren & Welt“ an.",
                TextWrapping = TextWrapping.Wrap,
            }.Themed("MatText.Faint"));
            return;
        }

        foreach (var group in elements.GroupBy(element => element.Kind).OrderBy(group => group.Key))
        {
            var boxes = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var element in group)
            {
                var box = new CheckBox { Content = element.Name, Tag = element.Id, IsChecked = chosen.Contains(element.Id), Width = 230, Margin = new Thickness(0, 0, 8, 2) };
                if (element.Role.Length > 0 || element.Summary.Length > 0)
                {
                    ToolTip.SetTip(box, string.Join(" – ", new[] { element.Role, element.Summary }.Where(part => part.Length > 0)));
                }

                _elementChecks.Add(box);
                boxes.Children.Add(box);
            }

            _elements.Children.Add(new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = ElementFields.PluralOf(group.Key) }.Themed("MatText.FieldLabel"),
                    boxes,
                },
            });
        }
    }

    private void FillScenes(IReadOnlyList<Guid> chosen)
    {
        _scenes.Children.Clear();
        _sceneChecks.Clear();
        var outline = ManuscriptService.Outline(_projectId).Where(chapter => chapter.Scenes.Count > 0).ToList();
        if (outline.Count == 0)
        {
            _scenes.Children.Add(new TextBlock { Text = "Das Manuskript hat noch keine Szenen.", TextWrapping = TextWrapping.Wrap }.Themed("MatText.Faint"));
            return;
        }

        var number = 0;
        foreach (var chapter in outline)
        {
            number++;
            var boxes = new StackPanel { Spacing = 2 };
            foreach (var scene in chapter.Scenes)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                content.Children.Add(new TextBlock { Text = scene.Title.Length > 0 ? scene.Title : "Ohne Titel" });
                if (scene.StoryTime.Length > 0)
                {
                    content.Children.Add(new TextBlock { Text = scene.StoryTime, VerticalAlignment = VerticalAlignment.Center }.Themed("MatText.Muted"));
                }

                var box = new CheckBox { Content = content, Tag = scene.Id, IsChecked = chosen.Contains(scene.Id) };
                AutomationProperties.SetName(box, scene.Title);
                _sceneChecks.Add(box);
                boxes.Children.Add(box);
            }

            var title = chapter.Chapter.Id == Guid.Empty ? chapter.Chapter.Title : $"{number}. {chapter.Chapter.Title}";
            _scenes.Children.Add(new StackPanel { Children = { new TextBlock { Text = title }.Themed("MatText.FieldLabel"), boxes } });
        }
    }

    private static List<Guid> Checked(IEnumerable<CheckBox> boxes) =>
        boxes.Where(box => box.IsChecked == true && box.Tag is Guid).Select(box => (Guid)box.Tag!).ToList();

    private static MatFormField Field(string label, Control content, string field, string? hint = null)
    {
        var formField = new MatFormField { Label = label, Hint = hint, Content = content };
        FormErrors.SetField(formField, field);
        return formField;
    }

    private static StackPanel Column(params Control[] children)
    {
        var panel = new StackPanel { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.AddRange(children);
        return panel;
    }

    /// <summary>
    /// The eight colours of the data palette as round swatches (the name as tooltip and for screen readers); the chosen one has a ring
    /// and a tick (never the colour alone). The swatches follow light and dark. (The same look and API as Controls/PaletteSwatches of the
    /// organizer; once both are on one branch, this one goes.)
    /// </summary>
    private sealed class PaletteChoice : WrapPanel
    {
        private const double DotSize = 26;
        private readonly List<(Button Button, Ellipse Ring, Ellipse Dot, MatIcon Check)> _swatches = [];
        private int _selectedIndex;

        public PaletteChoice()
        {
            Orientation = Orientation.Horizontal;
            foreach (var color in DataPalette.Colors)
            {
                var ring = new Ellipse { Width = DotSize + 8, Height = DotSize + 8, StrokeThickness = 2 }.Use(Shape.StrokeProperty, "Mat.Text");
                var dot = new Ellipse { Width = DotSize, Height = DotSize };
                var check = new MatIcon { Icon = "check", Size = 14, StrokeWidth = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var button = new Button
                {
                    Content = new Panel { Children = { ring, dot, check } },
                    Width = DotSize + 12,
                    Height = DotSize + 12,
                    MinHeight = 0,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius((DotSize + 12) / 2),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                }.Themed("MatButton.Ghost");
                ToolTip.SetTip(button, color.Name);
                AutomationProperties.SetName(button, color.Name);
                var index = color.Index;
                button.Click += (_, _) => SelectedIndex = index;
                _swatches.Add((button, ring, dot, check));
                Children.Add(button);
            }

            ActualThemeVariantChanged += (_, _) => Paint();
            Paint();
        }

        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                _selectedIndex = Math.Clamp(value, 0, _swatches.Count - 1);
                Paint();
            }
        }

        private void Paint()
        {
            var dark = ActualThemeVariant == ThemeVariant.Dark;
            for (var index = 0; index < _swatches.Count; index++)
            {
                var (button, ring, dot, check) = _swatches[index];
                var chosen = index == _selectedIndex;
                dot.Fill = DataColors.Brush(index, dark);
                check.Foreground = DataColors.LabelOnFill(dark);
                check.IsVisible = ring.IsVisible = chosen;
                AutomationProperties.SetItemStatus(button, chosen ? "gewählt" : "");
            }
        }
    }
}
