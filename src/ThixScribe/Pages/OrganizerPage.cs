using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// "Figuren &amp; Welt": the world of the open project – characters, places, items, groups and research notes. The list (toolbar above it:
/// search, kind, sort; each row with picture or initials, kind, role, summary and the scenes it appears in; actions below it: Neu, Bearbeiten,
/// Im Manuskript zeigen, Aufs Denkbrett … Löschen) and the form of one element (<see cref="ElementForm"/>). Without an open project a hint
/// leads to the projects. The page refreshes when elements or scenes of its project change.
/// </summary>
public sealed class OrganizerPage : UserControl, IProjectPage
{
    private static readonly ElementKind[] Kinds = Enum.GetValues<ElementKind>();

    private readonly TextBox _search = new() { Width = 260, Watermark = T("Name, Rolle, Schlagwort …", "Name, role, tag …") };
    private readonly ComboBox _kindFilter = new() { MinWidth = 220, ItemsSource = new[] { T("Alle", "All") }.Concat(Kinds.Select(ElementFields.PluralOf)).ToList(), SelectedIndex = 0 };
    private readonly ComboBox _sort = new() { MinWidth = 210, ItemsSource = new[] { T("Nach Name", "By name"), T("Nach Art", "By kind"), T("Zuletzt geändert", "Last changed"), T("Häufigkeit im Text", "Frequency in the text") }, SelectedIndex = 0 };
    private readonly ListBox _list = new();
    private readonly TextBlock _empty = new();
    private readonly TextBlock _count = new();
    private readonly InfoBar _message = new();
    private readonly Button _newButton = new();
    private readonly Button _editButton = new();
    private readonly Button _manuscriptButton = new();
    private readonly Button _boardButton = new();
    private readonly Button _deleteButton = new();
    private readonly Dictionary<Guid, SceneStats> _stats = [];
    private readonly Control _listView;
    private readonly Control _noProjectView;
    private readonly ElementForm _form;
    private List<ElementRow> _rows = [];
    private Guid? _projectId;
    private int _generation;
    private bool _refreshPosted;

    public OrganizerPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _form = new ElementForm();
        _form.Closed += (_, saved) =>
        {
            ShowList();
            if (saved is { } id)
            {
                Select(id);
            }
        };
        _form.Deleted += (_, name) =>
        {
            ShowList();
            _message.Show(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", name), InfoSeverity.Success);
        };
        _listView = BuildList();
        _noProjectView = BuildNoProject();
        Content = _noProjectView;

        // only while the page is shown: a page that is not shown reads everything again when it is shown (ShowProject)
        AttachedToVisualTree += (_, _) => DataEvents.Changed += OnDataChanged;
        DetachedFromVisualTree += (_, _) => DataEvents.Changed -= OnDataChanged;
    }

    /// <summary>The open project (null: none, the page shows how to open one).</summary>
    public Guid? ProjectId => _projectId;

    public ListBox List => _list;

    public TextBox SearchBox => _search;

    public ComboBox KindFilter => _kindFilter;

    public ComboBox SortBox => _sort;

    public ElementForm Form => _form;

    public InfoBar Message => _message;

    public Button BoardButton => _boardButton;

    public Button DeleteButton => _deleteButton;

    public TextBlock CountText => _count;

    /// <summary>Whether the form of an element is shown (else the list or the hint).</summary>
    public bool IsFormShown => Content == _form;

    /// <summary>Whether the hint "open a project first" is shown.</summary>
    public bool IsProjectHintShown => Content == _noProjectView;

    public void ShowProject(Guid? projectId)
    {
        if (projectId is null)
        {
            _projectId = null;
            _rows = [];
            _stats.Clear();
            _list.ItemsSource = null;
            Content = _noProjectView;
            return;
        }

        if (projectId != _projectId)
        {
            _projectId = projectId;
            _rows = [];
            _stats.Clear();
            _list.SelectedItem = null;
            _search.Text = "";
            _message.Hide();
            ShowList();
            return;
        }

        // the same project again: an open form stays (with what was typed), unless its element is gone meanwhile
        if (Content == _form && (_form.Element is null || ElementService.Get(_form.Element.Id) is not null))
        {
            return;
        }

        ShowList();
    }

    /// <summary>Shows one element (its form).</summary>
    public void ShowElement(Guid elementId)
    {
        if (_projectId is not { } projectId || ElementService.Get(elementId) is not { } element || element.ProjectId != projectId)
        {
            return;
        }

        _message.Hide();
        _form.Load(projectId, element.Kind, element);
        Content = _form;
    }

    /// <summary>Shows the list filtered to one kind.</summary>
    public void ShowKind(ElementKind kind)
    {
        if (_projectId is null)
        {
            return;
        }

        _search.Text = "";
        _kindFilter.SelectedIndex = Array.IndexOf(Kinds, kind) + 1;
        ShowList();
    }

    /// <summary>The form for a new element of a kind.</summary>
    public void ShowNew(ElementKind kind)
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        _message.Hide();
        _form.Load(projectId, kind, null);
        Content = _form;
    }

    public void ShowList()
    {
        if (_projectId is null)
        {
            Content = _noProjectView;
            return;
        }

        Content = _listView;
        Reload();
    }

    private void OnDataChanged(object? sender, DataChange change)
    {
        if (change.Kind is not (EntityKind.Element or EntityKind.Scene) || change.ProjectId != _projectId || _refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            if (Content == _listView)
            {
                Reload();
            }
        });
    }

    /// <summary>
    /// Reads the elements of the project again and shows them at once (with the scene numbers known so far); the scenes each element appears in
    /// are counted once per refresh in the background (that reads the whole manuscript) and the list follows when they are there.
    /// </summary>
    private void Reload()
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        var elements = ElementService.List(projectId);
        _rows = elements.Select(element => new ElementRow(element, _stats.GetValueOrDefault(element.Id))).ToList();
        ApplyFilter();
        _ = CountScenesAsync(projectId, elements, ++_generation);
    }

    private async Task CountScenesAsync(Guid projectId, List<StoryElement> elements, int generation)
    {
        Dictionary<Guid, SceneStats> stats;
        try
        {
            stats = await Task.Run(() => ManuscriptService.ScenesOf(elements).ToDictionary(entry => entry.Key, entry => SceneStats.Of(entry.Value)));
        }
        catch (Exception exception)
        {
            Log.Warning($"The scenes of the elements could not be counted: {exception.Message}");
            return;
        }

        if (generation != _generation || projectId != _projectId)
        {
            return; // a newer refresh is on its way
        }

        _stats.Clear();
        foreach (var (id, value) in stats)
        {
            _stats[id] = value;
        }

        _rows = _rows.Select(row => row with { Stats = _stats.GetValueOrDefault(row.Element.Id) }).ToList();
        ApplyFilter();
    }

    /// <summary>Filters and sorts the rows read last (no reading: typing in the search stays quick).</summary>
    private void ApplyFilter()
    {
        var search = (_search.Text ?? "").Trim();
        IEnumerable<ElementRow> shown = _rows;
        if (_kindFilter.SelectedIndex > 0)
        {
            var kind = Kinds[_kindFilter.SelectedIndex - 1];
            shown = shown.Where(row => row.Element.Kind == kind);
        }

        if (search.Length > 0)
        {
            shown = shown.Where(row => Matches(row.Element, search));
        }

        shown = _sort.SelectedIndex switch
        {
            1 => shown.OrderBy(row => row.Element.Kind).ThenBy(row => row.Element.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => shown.OrderByDescending(row => row.Element.UpdateDate),
            3 => shown.OrderByDescending(row => row.Stats?.Mentions ?? 0).ThenByDescending(row => row.Stats?.Scenes ?? 0)
                .ThenBy(row => row.Element.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => shown.OrderBy(row => row.Element.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        var selected = (_list.SelectedItem as ElementRow)?.Element.Id;
        var list = shown.ToList();
        _list.ItemsSource = list;
        _list.SelectedItem = list.FirstOrDefault(row => row.Element.Id == selected) ?? list.FirstOrDefault();
        _count.Text = list.Count == _rows.Count ? Entries(_rows.Count) : F("{0} von {1} Einträgen", "{0} of {1} entries", list.Count, _rows.Count);
        _empty.Text = _rows.Count == 0
            ? T("Noch ist die Welt leer. Lege mit „Neu“ die erste Figur, den ersten Ort oder eine Notiz an.", "The world is still empty. Use “New” to add the first character, the first place or a note.")
            : T("Nichts gefunden. Ändere die Suche oder wähle eine andere Art.", "Nothing found. Change the search or choose another kind.");
        _empty.IsVisible = list.Count == 0;
        UpdateActions();
    }

    private static bool Matches(StoryElement element, string search) =>
        element.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || element.Role.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || element.Summary.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || element.Aliases.Any(alias => alias.Contains(search, StringComparison.CurrentCultureIgnoreCase))
        || element.Tags.Any(tag => tag.Contains(search, StringComparison.CurrentCultureIgnoreCase));

    private static string Entries(int count) => count == 1 ? T("1 Eintrag", "1 entry") : F("{0} Einträge", "{0} entries", count);

    /// <summary>Chooses an element in the list (after it was saved); when the search or the kind hides it, they are cleared first.</summary>
    private void Select(Guid id)
    {
        var rows = (_list.ItemsSource as IEnumerable<ElementRow>) ?? [];
        if (!rows.Any(row => row.Element.Id == id))
        {
            _search.Text = "";
            _kindFilter.SelectedIndex = 0;
            ApplyFilter();
            rows = (_list.ItemsSource as IEnumerable<ElementRow>) ?? [];
        }

        if (rows.FirstOrDefault(row => row.Element.Id == id) is { } row)
        {
            _list.SelectedItem = row;
            _list.ScrollIntoView(row);
        }
    }

    private Control BuildList()
    {
        _search.Theme = Ui.Theme("MatSearchBox");
        AutomationProperties.SetName(_search, T("Figuren und Welt durchsuchen", "Search characters and world"));
        AutomationProperties.SetName(_kindFilter, T("Art", "Kind"));
        AutomationProperties.SetName(_sort, T("Sortierung", "Sort order"));
        _search.TextChanged += (_, _) => ApplyFilter();
        _kindFilter.SelectionChanged += (_, _) => ApplyFilter();
        _sort.SelectionChanged += (_, _) => ApplyFilter();

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { _search, _kindFilter, _sort })
        {
            control.Margin = new Thickness(0, 0, 10, 6);
            toolbar.Children.Add(control);
        }

        _list.Theme = Ui.Theme("MatList");
        _list.ItemContainerTheme = Ui.Theme("MatCardRow");
        _list.ItemTemplate = new FuncDataTemplate<ElementRow>((row, _) => row is null ? new Panel() : Row(row), supportsRecycling: false);
        AutomationProperties.SetName(_list, T("Figuren und Welt", "Characters and world"));
        _list.SelectionChanged += (_, _) => UpdateActions();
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

        _empty.Themed("MatText.Muted");
        _empty.Margin = new Thickness(2, 4, 0, 0);
        _empty.IsVisible = false;
        _empty.MaxWidth = 640;
        _empty.HorizontalAlignment = HorizontalAlignment.Left;
        _empty.VerticalAlignment = VerticalAlignment.Top;

        _newButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new IconLabel { Icon = "plus", Text = T("Neu", "New") },
                new MatIcon { Icon = "chevron-down", Size = 14, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        _newButton.Themed("MatButton.Primary");
        AutomationProperties.SetName(_newButton, T("Neu", "New"));
        var newMenu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
        foreach (var kind in Kinds)
        {
            var item = new MenuItem { Header = ElementFields.NameOf(kind), Icon = new MatIcon { Icon = ElementFields.IconOf(kind) } };
            item.Click += (_, _) => ShowNew(kind);
            newMenu.Items.Add(item);
        }

        _newButton.Flyout = newMenu;
        _editButton.Content = new IconLabel { Icon = "edit", Text = T("Bearbeiten", "Edit") };
        _editButton.Click += (_, _) => EditSelected();
        _manuscriptButton.Content = new IconLabel { Icon = "file-text", Text = T("Im Manuskript zeigen", "Show in the manuscript") };
        _manuscriptButton.Click += (_, _) => ShowSelectedInManuscript();
        _boardButton.Content = new IconLabel { Icon = "layers", Text = T("Aufs Denkbrett", "To the think board") };
        _boardButton.Click += (_, _) => PutSelectedOnBoard();
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = T("Löschen", "Delete") };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) =>
        {
            if (_list.SelectedItem is ElementRow row && await ConfirmDeleteAsync(this, row.Element))
            {
                Delete(row.Element);
            }
        };

        var actions = new ActionBar { Children = { _newButton, _editButton, _manuscriptButton, _boardButton, _deleteButton } };
        _count.Themed("MatText.Muted");
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(actions);
        Grid.SetColumn(_count, 1);
        bottom.Children.Add(_count);

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = T("Figuren & Welt", "Characters & world"), Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = T("Die Welt deiner Geschichte: Figuren, Orte, Gegenstände, Gruppen und Recherche. Der Editor erkennt sie im Text an ihren Namen – " +
                     "hier siehst du, in wie vielen Szenen sie vorkommen.",
                     "The world of your story: characters, places, items, groups and research. The editor recognizes them in the text by their names – " +
                     "here you see in how many scenes they appear."),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left,
        }.Themed("MatText.Muted");
        Grid.SetRow(intro, 1);
        page.Children.Add(intro);
        Grid.SetRow(toolbar, 2);
        page.Children.Add(toolbar);
        Grid.SetRow(_message, 3);
        page.Children.Add(_message);
        Grid.SetRow(_list, 4);
        page.Children.Add(_list);
        Grid.SetRow(_empty, 4);
        page.Children.Add(_empty);
        Grid.SetRow(bottom, 5);
        page.Children.Add(bottom);
        return page;
    }

    private Control BuildNoProject()
    {
        var button = new Button { Content = new IconLabel { Icon = "book", Text = T("Zu den Projekten", "To the projects") }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Primary");
        button.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        return new StackPanel
        {
            Margin = new Thickness(28, 22, 28, 20),
            Children =
            {
                new TextBlock { Text = T("Figuren & Welt", "Characters & world"), Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"),
                new TextBlock
                {
                    Text = T("Öffne zuerst ein Projekt – dann stehen hier seine Figuren, Orte, Gegenstände, Gruppen und Notizen.", "Open a project first – then its characters, places, items, groups and notes are listed here."),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 860,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 16),
                }.Themed("MatText.Muted"),
                button,
            },
        };
    }

    private static Control Row(ElementRow row)
    {
        var element = row.Element;
        var avatar = new ElementAvatar(44) { VerticalAlignment = VerticalAlignment.Center };
        avatar.Show(element.Name, element.ColorIndex, element.Picture);

        var title = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
        title.Children.Add(new TextBlock { Text = element.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center });
        var badge = new Border
        {
            Margin = new Thickness(8, 0, 0, 0),
            Child = new IconLabel { Icon = ElementFields.IconOf(element.Kind), Text = ElementFields.NameOf(element.Kind), IconSize = 12, Spacing = 4 },
        }.Themed("MatBadge.Soft");
        Grid.SetColumn(badge, 1);
        title.Children.Add(badge);
        if (element.Role.Length > 0)
        {
            var role = new TextBlock { Text = element.Role, Margin = new Thickness(8, 0, 0, 0), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }
                .Themed("MatText.Muted");
            Grid.SetColumn(role, 2);
            title.Children.Add(role);
        }

        var details = new List<string>();
        if (element.Aliases.Count > 0)
        {
            details.Add(F("auch: {0}", "also: {0}", string.Join(", ", element.Aliases)));
        }

        if (element.Tags.Count > 0)
        {
            details.Add(string.Join(" ", element.Tags.Select(tag => $"#{tag}")));
        }

        details.Add(F("geändert {0}", "changed {0}", Ui.FormatTime(element.UpdateDate)));
        var text = new StackPanel
        {
            Margin = new Thickness(14, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                title,
                new TextBlock { Text = element.Summary.Length > 0 ? element.Summary : T("Noch ohne Beschreibung", "No description yet"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis }
                    .Themed("MatText.Muted"),
                new TextBlock { Text = string.Join("  ·  ", details), FontSize = MatTokens.Type.FsXs, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis }
                    .Themed("MatText.Muted"),
            },
        };

        var scenes = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Spacing = 3, MinWidth = 120 };
        scenes.Children.Add(new TextBlock { Text = ScenesText(row.Stats), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right });
        scenes.Children.Add(new TextBlock { Text = MentionsText(row.Stats), FontSize = MatTokens.Type.FsXs, HorizontalAlignment = HorizontalAlignment.Right }.Themed("MatText.Muted"));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(avatar);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(scenes, 2);
        grid.Children.Add(scenes);
        return grid;
    }

    private static string ScenesText(SceneStats? stats) => stats switch
    {
        null => "…",
        { Scenes: 0 } => T("in keiner Szene", "in no scene"),
        { Scenes: 1 } => T("in 1 Szene", "in 1 scene"),
        _ => F("in {0} Szenen", "in {0} scenes", stats.Scenes),
    };

    private static string MentionsText(SceneStats? stats) => stats switch
    {
        null => T("wird gezählt", "counting"),
        { Mentions: 0, Scenes: 0 } => T("nicht im Text", "not in the text"),
        { Mentions: 0 } => T("verknüpft", "linked"),
        { Mentions: 1 } => T("1 Nennung", "1 mention"),
        _ => F("{0} Nennungen", "{0} mentions", TextStatistics.Format(stats.Mentions)),
    };

    private void UpdateActions()
    {
        var row = _list.SelectedItem as ElementRow;
        _editButton.IsEnabled = _boardButton.IsEnabled = _deleteButton.IsEnabled = row is not null;
        _manuscriptButton.IsEnabled = row is not null && row.Stats is not { Scenes: 0 };
    }

    private void EditSelected()
    {
        if (_list.SelectedItem is ElementRow row)
        {
            ShowElement(row.Element.Id);
        }
    }

    private void ShowSelectedInManuscript()
    {
        if (_list.SelectedItem is not ElementRow row || _projectId is not { } projectId)
        {
            return;
        }

        var first = ManuscriptService.ScenesOf(row.Element).Select(item => (Guid?)item.Scene.Id).FirstOrDefault();
        if (first is not { } sceneId)
        {
            _message.Show(F("„{0}“ kommt noch in keiner Szene vor.", "“{0}” does not appear in any scene yet.", row.Element.Name), InfoSeverity.Info);
            return;
        }

        (Ui.WindowOf(this) as MainWindow)?.ShowManuscript(projectId, sceneId);
    }

    private void PutSelectedOnBoard()
    {
        if (_list.SelectedItem is not ElementRow row || _projectId is not { } projectId)
        {
            return;
        }

        var element = row.Element;
        try
        {
            var cards = BoardService.Cards(projectId);
            if (cards.Any(card => card.ElementId == element.Id))
            {
                _message.Show(F("„{0}“ liegt schon auf dem Denkbrett.", "“{0}” is already on the think board.", element.Name), InfoSeverity.Info);
                return;
            }

            var spot = FreeSpot(cards);
            BoardService.AddCard(projectId, spot.X, spot.Y, element.Name, element.ColorIndex, element.Id);
            _message.Show(F("„{0}“ liegt jetzt als Karte auf dem Denkbrett.", "“{0}” is now on the think board as a card.", element.Name), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    /// <summary>A place on the board where a new card does not cover another: the first free cell of a grid, row by row from the top left.</summary>
    internal static Point FreeSpot(IReadOnlyCollection<BoardCard> cards)
    {
        const double Left = 60, Top = 60, CellWidth = 240, CellHeight = 170, CardWidth = 200, CardHeight = 120, Gap = 20;
        for (var row = 0; row < 30; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                var x = Left + column * CellWidth;
                var y = Top + row * CellHeight;
                var covered = cards.Any(card => card.X < x + CardWidth + Gap && card.X + card.Width + Gap > x
                                                && card.Y < y + CardHeight + Gap && card.Y + CardHeight + Gap > y);
                if (!covered)
                {
                    return new Point(x, y);
                }
            }
        }

        return new Point(Left, Top);
    }

    private void Delete(StoryElement element)
    {
        try
        {
            ElementService.Delete(element.Id);
            _message.Show(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", element.Name), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    internal static Task<bool> ConfirmDeleteAsync(Control owner, StoryElement element) =>
        ConfirmDialog.AskAsync(Ui.WindowOf(owner), F("{0} löschen?", "Delete {0}?", IsGerman ? ElementFields.NameOf(element.Kind) : ElementFields.NameOf(element.Kind).ToLower(Culture)),
            F("„{0}“ wird gelöscht und aus allen Szenen, Ereignissen des Zeitstrahls und Karten des Denkbretts genommen. " +
              "Der Text des Manuskripts und die Karten selbst bleiben, wie sie sind.",
              "“{0}” is deleted and taken out of all scenes, events of the timeline and cards of the think board. " +
              "The text of the manuscript and the cards themselves stay as they are.", element.Name),
            T("Löschen", "Delete"), isDestructive: true);

    /// <summary>The scenes an element appears in: how many, how often its names are in their text, the first one.</summary>
    public sealed record SceneStats(int Scenes, int Mentions, Guid? FirstSceneId)
    {
        public static SceneStats Of(IReadOnlyList<(Scene Scene, int Mentions)> scenes) =>
            new(scenes.Count, scenes.Sum(item => item.Mentions), scenes.Count > 0 ? scenes[0].Scene.Id : null);
    }

    /// <summary>An element in the list with its scenes (null while they are being counted).</summary>
    public sealed record ElementRow(StoryElement Element, SceneStats? Stats);
}

/// <summary>
/// The form of one element (create or change) in the tabs of its kind (<see cref="ElementFields.TabsOf"/>): "Allgemein" (name, role, summary,
/// other names, tags and the kind's own general fields; picture and colour beside them), the kind's other tabs and – when editing – "Szenen"
/// (where it appears; a double click opens the scene in the manuscript). Only the fields of the kind are shown: a place has no age. Buttons in
/// one row: Speichern, Zurück … Löschen. The business layer checks everything; an error shows at its field.
/// </summary>
public sealed class ElementForm : UserControl
{
    /// <summary>The longest side of a picture (the business layer keeps PNGs of at most 1 MB).</summary>
    public const int MaxPictureSize = 512;

    private readonly TextBlock _title = new();
    private readonly Border _kindBadge;
    private readonly IconLabel _kindLabel = new() { IconSize = 12, Spacing = 4 };
    private readonly InfoBar _message = new();
    private readonly TabControl _tabs = new();
    private readonly Button _saveButton = new() { IsDefault = true };
    private readonly Button _deleteButton = new();
    private readonly Dictionary<string, TextBox> _fields = [];
    private TextBox _name = new();
    private TextBox _role = new();
    private AutoCompleteBox? _characterRole;
    private TextBox _summary = new();
    private TextBox _aliases = new();
    private TextBox _tags = new();
    private PaletteSwatches _colors = new();
    private ElementAvatar _preview = new(112);
    private Button _pickPicture = new();
    private Button _removePicture = new();
    private ListBox _scenes = new();
    private Guid _projectId;
    private ElementKind _kind;
    private StoryElement? _element;

    public ElementForm()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        _title.TextWrapping = TextWrapping.NoWrap;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.MaxWidth = 720;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _kindBadge = new Border { Child = _kindLabel, Margin = new Thickness(12, 0, 0, 0) }.Themed("MatBadge.Soft");

        _saveButton.Themed("MatButton.Primary");
        _saveButton.Click += (_, _) => Save();
        var back = new Button { Content = new IconLabel { Icon = "back", Text = T("Zurück", "Back") }, IsCancel = true };
        back.Click += (_, _) => Closed?.Invoke(this, null);
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = T("Löschen", "Delete") };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) => await DeleteAsync();

        var header = new StackPanel { Orientation = Orientation.Horizontal, Children = { _title, _kindBadge } };
        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(header);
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

    /// <summary>The form was left (saved: the element's id; back: null).</summary>
    public event EventHandler<Guid?>? Closed;

    /// <summary>The element was deleted (its name).</summary>
    public event EventHandler<string>? Deleted;

    /// <summary>The element being changed (null: a new one).</summary>
    public StoryElement? Element => _element;

    public ElementKind Kind => _kind;

    public TextBox NameBox => _name;

    /// <summary>The role of a character (a choice with free text); null for the other kinds.</summary>
    public AutoCompleteBox? CharacterRoleBox => _characterRole;

    public TextBox SummaryBox => _summary;

    public PaletteSwatches ColorChoice => _colors;

    public ElementAvatar Picture => _preview;

    public ListBox Scenes => _scenes;

    public TabControl Tabs => _tabs;

    public InfoBar Message => _message;

    public Button SaveButton => _saveButton;

    public Button DeleteButton => _deleteButton;

    /// <summary>The headers of the tabs ("Allgemein", "Aussehen" …, "Szenen (3)").</summary>
    public IReadOnlyList<string> TabHeaders => _tabs.Items.OfType<TabItem>().Select(tab => tab.Header as string ?? "").ToList();

    /// <summary>Every field of the form, on all tabs (label and <see cref="FormErrors"/> key).</summary>
    public IReadOnlyList<MatFormField> AllFields => _tabs.Items.OfType<TabItem>()
        .SelectMany(tab => tab.Content is ILogical content ? content.GetSelfAndLogicalDescendants().OfType<MatFormField>() : [])
        .ToList();

    /// <summary>The text box of a field of the kind (by <see cref="ElementField.Key"/>), or null when the kind does not have it.</summary>
    public TextBox? FieldBox(string key) => _fields.GetValueOrDefault(key);

    /// <summary>Fills the form: a new element of <paramref name="kind"/> (element null) or the given one.</summary>
    public void Load(Guid projectId, ElementKind kind, StoryElement? element)
    {
        _projectId = projectId;
        _element = element;
        _kind = element?.Kind ?? kind;
        _message.Hide();
        _title.Text = element?.Name ?? NewTitleOf(_kind);
        _kindLabel.Icon = ElementFields.IconOf(_kind);
        _kindLabel.Text = ElementFields.NameOf(_kind);
        _kindBadge.IsVisible = element is not null;
        _fields.Clear();

        var tabs = new List<TabItem> { new() { Header = ElementFields.GeneralTab, Content = new ScrollViewer { Content = BuildGeneral(element) } } };
        foreach (var tab in ElementFields.TabsOf(_kind).Skip(1))
        {
            var fields = ElementFields.For(_kind).Where(field => field.Tab == tab).ToList();
            var column = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var field in fields)
            {
                column.Children.Add(KindField(field, element, fields.Count == 1));
            }

            tabs.Add(new TabItem { Header = tab, Content = new ScrollViewer { Content = LeftColumn(column, 760) } });
        }

        if (element is not null)
        {
            tabs.Add(BuildScenes(element));
        }

        _tabs.ItemsSource = tabs;
        _tabs.SelectedIndex = 0;
        _deleteButton.IsVisible = element is not null;
        _saveButton.Content = new IconLabel { Icon = element is null ? "plus" : "save", Text = element is null ? T("Anlegen", "Create") : T("Speichern", "Save") };
        FormErrors.ShowError(this, null, "");
        Dispatcher.UIThread.Post(() => _name.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>A picture made ready for an element: scaled to at most <see cref="MaxPictureSize"/> px (smaller when it would exceed 1 MB), as PNG.</summary>
    internal static byte[] EncodePicture(Bitmap bitmap)
    {
        byte[] png = [];
        foreach (var longest in new[] { MaxPictureSize, 384, 256 })
        {
            var size = bitmap.PixelSize;
            var scale = Math.Min(1.0, (double)longest / Math.Max(size.Width, size.Height));
            using var stream = new MemoryStream();
            if (scale < 1)
            {
                var target = new PixelSize(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));
                using var scaled = bitmap.CreateScaledBitmap(target, BitmapInterpolationMode.HighQuality);
                scaled.Save(stream);
            }
            else
            {
                bitmap.Save(stream);
            }

            png = stream.ToArray();
            if (png.Length <= ElementService.MaxPictureBytes)
            {
                break;
            }
        }

        return png;
    }

    private Control BuildGeneral(StoryElement? element)
    {
        _name = new TextBox { Text = element?.Name ?? "" };
        var nameLabel = _kind == ElementKind.Note ? T("Titel", "Title") : "Name";
        AutomationProperties.SetName(_name, nameLabel);
        _name.TextChanged += (_, _) => UpdatePreview();

        Control role;
        if (_kind == ElementKind.Character)
        {
            _characterRole = new AutoCompleteBox
            {
                FilterMode = AutoCompleteFilterMode.ContainsOrdinal,
                MinimumPrefixLength = 0,
                ItemsSource = ElementFields.CharacterRoles,
                Text = element?.Role ?? "",
            };
            role = _characterRole;
        }
        else
        {
            _characterRole = null;
            _role = new TextBox { Text = element?.Role ?? "" };
            role = _role;
        }

        AutomationProperties.SetName(role, ElementFields.RoleLabelOf(_kind));
        _summary = new TextBox { Text = element?.Summary ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, MaxHeight = 200 };
        AutomationProperties.SetName(_summary, T("Kurzbeschreibung", "Short description"));
        _aliases = new TextBox { Text = string.Join(", ", element?.Aliases ?? []) };
        AutomationProperties.SetName(_aliases, T("Weitere Namen", "Other names"));
        _tags = new TextBox { Text = string.Join(", ", element?.Tags ?? []) };
        AutomationProperties.SetName(_tags, T("Schlagwörter", "Tags"));

        var left = new StackPanel { Width = 540, Margin = new Thickness(0, 0, 40, 0) };
        left.Children.Add(Field(nameLabel, _name, nameof(ElementInput.Name)));
        left.Children.Add(Field(ElementFields.RoleLabelOf(_kind), role, nameof(ElementInput.Role), RoleHintOf(_kind)));
        left.Children.Add(Field(T("Kurzbeschreibung", "Short description"), _summary, nameof(ElementInput.Summary), T("Ein, zwei Sätze: Wer oder was ist das?", "A sentence or two: who or what is it?")));
        left.Children.Add(Field(T("Weitere Namen", "Other names"), _aliases, nameof(ElementInput.Aliases),
            T("Durch Kommas getrennt, z. B. Spitznamen oder „der Alte“. Der Editor findet den Eintrag im Text auch unter diesen Namen.",
                "Separated by commas, e.g. nicknames or “the old man”. The editor also finds the entry in the text under these names.")));
        left.Children.Add(Field(T("Schlagwörter", "Tags"), _tags, nameof(ElementInput.Tags), T("Durch Kommas getrennt – die Suche findet den Eintrag auch darüber.", "Separated by commas – the search also finds the entry by them.")));
        foreach (var field in ElementFields.For(_kind).Where(field => field.Tab == ElementFields.GeneralTab))
        {
            left.Children.Add(KindField(field, element, alone: false));
        }

        var right = new StackPanel { Width = 320 };
        right.Children.Add(PictureField(element));
        right.Children.Add(ColorField(element));
        return new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { left, right } };
    }

    private MatFormField PictureField(StoryElement? element)
    {
        _preview = new ElementAvatar(112) { HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(_preview, T("Bild", "Picture"));
        _pickPicture = new Button { Content = new IconLabel { Icon = "image", Text = T("Bild wählen …", "Choose picture …") }, IsEnabled = element is not null };
        _pickPicture.Click += async (_, _) => await PickPictureAsync();
        _removePicture = new Button { Content = new IconLabel { Icon = "x", Text = T("Entfernen", "Remove") }, IsVisible = element?.Picture is not null };
        _removePicture.Click += (_, _) => SetPicture(null);
        var panel = new StackPanel { Spacing = 12, Children = { _preview, new ActionBar { Children = { _pickPicture, _removePicture } } } };
        var hint = element is null
            ? T("Lege den Eintrag zuerst an – dann kannst du ein Bild wählen.", "Create the entry first – then you can choose a picture.")
            : F("PNG, JPG oder ein anderes Bild; es wird auf höchstens {0} Pixel verkleinert.", "PNG, JPG or another picture; it is scaled down to at most {0} pixels.", MaxPictureSize);
        return Field(T("Bild", "Picture"), panel, nameof(StoryElement.Picture), hint);
    }

    private MatFormField ColorField(StoryElement? element)
    {
        // a new element takes the next colour of the palette, so that the world does not become all blue
        var palette = DataPalette.Colors;
        var index = element?.ColorIndex ?? ElementService.List(_projectId).Count % palette.Count;
        _colors = new PaletteSwatches { SelectedIndex = index };
        AutomationProperties.SetName(_colors, T("Farbe", "Color"));
        _colors.SelectionChanged += (_, _) => UpdatePreview();
        UpdatePreview();
        return Field(T("Farbe", "Color"), _colors, nameof(ElementInput.ColorIndex), T("Die Farbe der Karte auf dem Denkbrett und auf dem Zeitstrahl.", "The color of the card on the think board and on the timeline."));
    }

    private MatFormField KindField(ElementField field, StoryElement? element, bool alone)
    {
        var box = new TextBox { Text = element?.Field(field.Key) ?? "" };
        if (field.IsMultiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.MinHeight = alone ? 280 : 92;
            box.MaxHeight = alone ? 640 : 320;
        }

        AutomationProperties.SetName(box, field.Label);
        _fields[field.Key] = box;
        return Field(field.Label, box, field.Key, field.Hint.Length > 0 ? field.Hint : null);
    }

    private TabItem BuildScenes(StoryElement element)
    {
        var outline = ManuscriptService.Outline(element.ProjectId);
        var chapters = new Dictionary<Guid, string>();
        for (var index = 0; index < outline.Count; index++)
        {
            var chapter = outline[index].Chapter;
            chapters[chapter.Id] = chapter.Id == Guid.Empty ? chapter.Title
                : chapter.Title.Length > 0 ? F("Kapitel {0} · {1}", "Chapter {0} · {1}", index + 1, chapter.Title) : F("Kapitel {0}", "Chapter {0}", index + 1);
        }

        var rows = ManuscriptService.ScenesOf(element)
            .Select(item => new SceneRow(
                item.Scene.Id,
                item.Scene.Title.Length > 0 ? item.Scene.Title : T("Ohne Titel", "Untitled"),
                chapters.GetValueOrDefault(item.Scene.ChapterId, ""),
                item.Mentions,
                RolesIn(item.Scene, element.Id)))
            .ToList();

        _scenes = new ListBox
        {
            Theme = Ui.Theme("MatList"),
            ItemContainerTheme = Ui.Theme("MatCardRow"),
            ItemsSource = rows,
            ItemTemplate = new FuncDataTemplate<SceneRow>((row, _) => row is null ? new Panel() : SceneRowView(row), supportsRecycling: false),
            IsVisible = rows.Count > 0,
        };
        AutomationProperties.SetName(_scenes, T("Szenen", "Scenes"));
        _scenes.DoubleTapped += (_, _) => OpenSelectedScene();
        _scenes.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                OpenSelectedScene();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        var names = ManuscriptService.NamesOf(element).Select(name => IsGerman ? $"„{name}“" : $"“{name}”");
        var hint = new TextBlock
        {
            Text = rows.Count == 0
                ? F("„{0}“ kommt noch in keiner Szene vor: Keine Szene ist damit verknüpft, und der Text nennt es nicht (gesucht: {1}).",
                    "“{0}” does not appear in any scene yet: no scene is linked to it, and the text does not name it (searched for: {1}).", element.Name, string.Join(", ", names))
                : F("Die Szenen, die mit „{0}“ verknüpft sind oder es im Text nennen (gesucht: {1}). Ein Doppelklick öffnet die Szene im Manuskript.",
                    "The scenes linked to “{0}” or naming it in the text (searched for: {1}). A double-click opens the scene in the manuscript.", element.Name, string.Join(", ", names)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        }.Themed("MatText.Muted");
        DockPanel.SetDock(hint, Dock.Top);
        var panel = new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { hint, _scenes } };
        return new TabItem { Header = F("Szenen ({0})", "Scenes ({0})", rows.Count), Content = LeftColumn(panel, 820) };
    }

    private static Control SceneRowView(SceneRow row)
    {
        var text = new StackPanel
        {
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = row.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = row.Chapter, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"),
            },
        };
        var numbers = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        numbers.Children.Add(new TextBlock
        {
            Text = row.Mentions switch { 0 => T("nicht im Text", "not in the text"), 1 => T("1 Nennung", "1 mention"), _ => F("{0} Nennungen", "{0} mentions", row.Mentions) },
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        if (row.Roles.Length > 0)
        {
            numbers.Children.Add(new TextBlock { Text = row.Roles, FontSize = MatTokens.Type.FsXs, HorizontalAlignment = HorizontalAlignment.Right }.Themed("MatText.Muted"));
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(text);
        Grid.SetColumn(numbers, 1);
        grid.Children.Add(numbers);
        return grid;
    }

    private static string RolesIn(Scene scene, Guid id)
    {
        var roles = new List<string>();
        if (scene.PovId == id)
        {
            roles.Add(T("Erzählperspektive", "Point of view"));
        }

        if (scene.CharacterIds.Contains(id))
        {
            roles.Add(T("tritt auf", "appears"));
        }

        if (scene.PlaceId == id)
        {
            roles.Add(T("Schauplatz", "Setting"));
        }

        return string.Join(" · ", roles);
    }

    private void OpenSelectedScene()
    {
        if (_scenes.SelectedItem is SceneRow row)
        {
            (Ui.WindowOf(this) as MainWindow)?.ShowManuscript(_projectId, row.SceneId);
        }
    }

    private void UpdatePreview() => _preview.Show(_name.Text ?? "", _colors.SelectedIndex, _element?.Picture, ElementFields.IconOf(_kind));

    private void Save()
    {
        var input = new ElementInput(
            _kind,
            _name.Text ?? "",
            _characterRole is not null ? _characterRole.Text ?? "" : _role.Text ?? "",
            _summary.Text ?? "",
            _fields.ToDictionary(pair => pair.Key, pair => pair.Value.Text ?? ""),
            SplitList(_tags.Text),
            _colors.SelectedIndex,
            SplitList(_aliases.Text));
        try
        {
            FormErrors.ShowError(this, null, "");
            _message.Hide();
            var saved = _element is null ? ElementService.Create(_projectId, input) : ElementService.Update(_element.Id, input);
            Closed?.Invoke(this, saved.Id);
        }
        catch (BusinessException exception)
        {
            ShowError(exception);
        }
    }

    /// <summary>Shows an error of the business layer at its field (on its tab), else in the bar above the tabs.</summary>
    private void ShowError(BusinessException exception)
    {
        if (exception.Field is { } field)
        {
            _tabs.SelectedIndex = TabIndexOf(field);
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (!FormErrors.ShowError(this, exception.Field, exception.Message))
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>The tab that holds a field: a field of the kind is on its own tab, the general ones (name, role, picture …) on "Allgemein".</summary>
    private int TabIndexOf(string field)
    {
        var kindField = ElementFields.For(_kind).FirstOrDefault(candidate => string.Equals(candidate.Key, field, StringComparison.OrdinalIgnoreCase));
        if (kindField is null)
        {
            return 0;
        }

        var index = ElementFields.TabsOf(_kind).ToList().IndexOf(kindField.Tab);
        return Math.Max(0, index);
    }

    private async Task DeleteAsync()
    {
        if (_element is not { } element || !await OrganizerPage.ConfirmDeleteAsync(this, element))
        {
            return;
        }

        try
        {
            ElementService.Delete(element.Id);
            Deleted?.Invoke(this, element.Name);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private async Task PickPictureAsync()
    {
        if (_element is null || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = T("Bild wählen", "Choose picture"), AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        if (files.Count == 0)
        {
            return;
        }

        byte[] png;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var bitmap = new Bitmap(stream);
            png = EncodePicture(bitmap);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Log.Warning($"A picture could not be read: {exception.GetType().Name}");
            ShowError(new BusinessException(T("Das Bild konnte nicht gelesen werden. Wähle ein PNG-, JPG- oder BMP-Bild.", "The picture could not be read. Choose a PNG, JPG or BMP picture."), nameof(StoryElement.Picture)));
            return;
        }

        SetPicture(png);
    }

    private void SetPicture(byte[]? png)
    {
        if (_element is null)
        {
            return;
        }

        try
        {
            FormErrors.ShowError(this, null, "");
            _element = ElementService.SetPicture(_element.Id, png);
            _removePicture.IsVisible = _element.Picture is not null;
            UpdatePreview();
        }
        catch (BusinessException exception)
        {
            ShowError(exception);
        }
    }

    private static List<string> SplitList(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    private static string NewTitleOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => T("Neue Figur", "New character"),
        ElementKind.Place => T("Neuer Ort", "New place"),
        ElementKind.Item => T("Neuer Gegenstand", "New item"),
        ElementKind.Group => T("Neue Gruppe", "New group"),
        _ => T("Neue Notiz", "New note"),
    };

    private static string RoleHintOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => T("Wähle eine Rolle oder schreib eine eigene.", "Choose a role or write your own."),
        ElementKind.Place => T("z. B. Stadt, Haus, Landschaft", "e.g. city, house, landscape"),
        ElementKind.Item => T("z. B. Waffe, Brief, Schmuckstück", "e.g. weapon, letter, piece of jewelry"),
        ElementKind.Group => T("z. B. Familie, Firma, Orden", "e.g. family, company, order"),
        _ => T("z. B. Recherche, Idee, Quelle", "e.g. research, idea, source"),
    };

    private static MatFormField Field(string label, Control content, string field, string? hint = null)
    {
        var formField = new MatFormField { Label = label, Hint = hint, Content = content };
        FormErrors.SetField(formField, field);
        return formField;
    }

    /// <summary>Content as wide as the page allows, but at most <paramref name="maxWidth"/>, at the left (a stretched panel with a limit would be centred).</summary>
    private static Grid LeftColumn(Control content, double maxWidth)
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star) { MaxWidth = maxWidth } } };
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>A scene the element appears in: its title, its chapter, how often the text names the element, its part in the scene.</summary>
    public sealed record SceneRow(Guid SceneId, string Title, string Chapter, int Mentions, string Roles);
}
