using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// "Projekte": the list of books (toolbar above it: search, status, sort; actions below it: Neues Projekt, Öffnen, Bearbeiten, Projektdatei
/// speichern, Importieren … Löschen) and the form of one project (tabs Allgemein | Beschreibung | Ziele, for a new one also Vorlage;
/// Speichern, Zurück … Löschen). Opening a project hands it to the main window (<see cref="ProjectOpened"/>).
/// </summary>
public sealed class ProjectsPage : UserControl
{
    private readonly TextBox _search = new() { Width = 240, Watermark = T("Projekte suchen", "Search projects") };
    private readonly ComboBox _statusFilter = new()
    {
        MinWidth = 170,
        ItemsSource = new[] { T("Alle Projekte", "All projects"), T("In Arbeit", "In progress"), T("Fertig", "Finished"), T("Archiviert", "Archived") },
        SelectedIndex = 0,
    };
    private readonly ComboBox _sort = new() { MinWidth = 200, ItemsSource = new[] { T("Zuletzt bearbeitet", "Last edited"), T("Nach Titel", "By title"), T("Nach Fortschritt", "By progress") }, SelectedIndex = 0 };
    private readonly ListBox _list = new();
    private readonly TextBlock _count = new();
    private readonly InfoBar _message = new();
    private readonly Button _openButton = new();
    private readonly Button _editButton = new();
    private readonly Button _saveFileButton = new();
    private readonly Button _deleteButton = new();
    private readonly Control _listView;
    private readonly ProjectForm _form;
    private Guid? _currentProject;

    public ProjectsPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _form = new ProjectForm();
        _form.Closed += (_, saved) =>
        {
            ShowList();
            if (saved is { } id)
            {
                _list.SelectedItem = (_list.ItemsSource as IEnumerable<ProjectRow>)?.FirstOrDefault(row => row.Project.Id == id);
            }
        };
        _form.Created += (_, id) => ProjectOpened?.Invoke(this, id);
        _listView = BuildList();
        Content = _listView;
        DataEvents.Changed += (_, change) =>
        {
            if (change.Kind is EntityKind.Project or EntityKind.Scene or EntityKind.Day)
            {
                Ui.Post(() => Refresh(_currentProject));
            }
        };
        Refresh(null);
    }

    /// <summary>A project is to be opened (double click, "Öffnen", a new one after it was created).</summary>
    public event EventHandler<Guid>? ProjectOpened;

    public ListBox List => _list;

    public ProjectForm Form => _form;

    public InfoBar Message => _message;

    /// <summary>The form for a new project.</summary>
    public void ShowNew()
    {
        _form.Load(null);
        Content = _form;
    }

    public void ShowEdit(Guid id)
    {
        if (ProjectService.Get(id) is { } project)
        {
            _form.Load(project);
            Content = _form;
        }
    }

    public void ShowList()
    {
        Content = _listView;
        Refresh(_currentProject);
    }

    /// <summary>Lists the projects again; <paramref name="currentProject"/> is the open one (marked and chosen).</summary>
    public void Refresh(Guid? currentProject)
    {
        _currentProject = currentProject;
        var search = (_search.Text ?? "").Trim();
        var rows = ProjectService.List().Select(project => new ProjectRow(project, ProjectService.Summarize(project.Id), GoalService.Today(project.Id), project.Id == currentProject)).ToList();
        IEnumerable<ProjectRow> shown = rows;
        if (search.Length > 0)
        {
            shown = shown.Where(row => row.Project.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                       || row.Project.Subtitle.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                       || row.Project.Genre.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                       || row.Project.Author.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        shown = _statusFilter.SelectedIndex switch
        {
            1 => shown.Where(row => row.Project.Status < ProjectStatus.Finished),
            2 => shown.Where(row => row.Project.Status == ProjectStatus.Finished),
            3 => shown.Where(row => row.Project.Status == ProjectStatus.Archived),
            _ => shown,
        };
        shown = _sort.SelectedIndex switch
        {
            1 => shown.OrderBy(row => row.Project.Title, StringComparer.CurrentCultureIgnoreCase),
            2 => shown.OrderByDescending(row => row.Share),
            _ => shown.OrderByDescending(row => row.IsOpen).ThenByDescending(row => row.Project.UpdateDate),
        };

        var selected = (_list.SelectedItem as ProjectRow)?.Project.Id ?? currentProject;
        var list = shown.ToList();
        _list.ItemsSource = list;
        _list.SelectedItem = list.FirstOrDefault(row => row.Project.Id == selected) ?? list.FirstOrDefault();
        _count.Text = list.Count == rows.Count
            ? rows.Count == 1 ? T("1 Projekt", "1 project") : F("{0} Projekte", "{0} projects", rows.Count)
            : F("{0} von {1} Projekten", "{0} of {1} projects", list.Count, rows.Count);
        UpdateActions();
    }

    private Control BuildList()
    {
        _search.Theme = Ui.Theme("MatSearchBox");
        AutomationProperties.SetName(_search, T("Projekte suchen", "Search projects"));
        AutomationProperties.SetName(_statusFilter, "Status");
        AutomationProperties.SetName(_sort, T("Sortierung", "Sort order"));
        _search.TextChanged += (_, _) => Refresh(_currentProject);
        _statusFilter.SelectionChanged += (_, _) => Refresh(_currentProject);
        _sort.SelectionChanged += (_, _) => Refresh(_currentProject);

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { _search, _statusFilter, _sort })
        {
            control.Margin = new Thickness(0, 0, 10, 6);
            toolbar.Children.Add(control);
        }

        _list.Theme = Ui.Theme("MatList");
        _list.ItemContainerTheme = Ui.Theme("MatCardRow");
        _list.ItemTemplate = new FuncDataTemplate<ProjectRow>((row, _) => row is null ? new Panel() : Row(row), supportsRecycling: false);
        AutomationProperties.SetName(_list, T("Projekte", "Projects"));
        _list.SelectionChanged += (_, _) => UpdateActions();
        _list.DoubleTapped += (_, _) => OpenSelected();
        // ListBox handles Enter itself: listen to handled events too
        _list.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                OpenSelected();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);

        var newButton = new Button { Content = new IconLabel { Icon = "plus", Text = T("Neues Projekt", "New project") } }.Themed("MatButton.Primary");
        newButton.Click += (_, _) => ShowNew();
        _openButton.Content = new IconLabel { Icon = "file-text", Text = T("Öffnen", "Open") };
        _openButton.Click += (_, _) => OpenSelected();
        _editButton.Content = new IconLabel { Icon = "edit", Text = T("Bearbeiten", "Edit") };
        _editButton.Click += (_, _) =>
        {
            if (_list.SelectedItem is ProjectRow row)
            {
                ShowEdit(row.Project.Id);
            }
        };
        _saveFileButton.Content = new IconLabel { Icon = "download", Text = T("Projektdatei speichern …", "Save project file …") };
        _saveFileButton.Click += async (_, _) => await SaveProjectFileAsync();
        var importButton = new Button { Content = new IconLabel { Icon = "upload", Text = T("Importieren …", "Import …") } };
        importButton.Click += async (_, _) => await ImportAsync();
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = T("Löschen", "Delete") };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) =>
        {
            if (_list.SelectedItem is ProjectRow row && await ConfirmDeleteAsync(this, row.Project))
            {
                Delete(row.Project.Id);
            }
        };

        var actions = new ActionBar { Children = { newButton, _openButton, _editButton, _saveFileButton, importButton, _deleteButton } };
        _count.Themed("MatText.Muted");
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(actions);
        Grid.SetColumn(_count, 1);
        bottom.Children.Add(_count);

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = T("Projekte", "Projects"), Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = T("Deine Bücher und Geschichten. Öffne eines, um weiterzuschreiben – das Manuskript, die Figuren, der Zeitstrahl und alles andere gehören zum geöffneten Projekt.",
                "Your books and stories. Open one to continue writing – the manuscript, the characters, the timeline and everything else belong to the open project."),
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
        Grid.SetRow(bottom, 5);
        page.Children.Add(bottom);
        return page;
    }

    private static Control Row(ProjectRow row)
    {
        var project = row.Project;
        var icon = new Border
        {
            Width = 44,
            Height = 52,
            CornerRadius = new CornerRadius(4, 8, 8, 4),
            Child = new MatIcon { Icon = project.IsArchived ? "archive" : "book", Size = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Use(MatIcon.ForegroundProperty, "Mat.AccentText"),
        };
        icon.Use(Border.BackgroundProperty, "Mat.AccentSoft");

        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        title.Children.Add(new TextBlock { Text = project.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        title.Children.Add(new Border { Child = new TextBlock { Text = Texts.StatusOf(project.Status) } }.Themed("MatBadge.Soft"));
        if (row.IsOpen)
        {
            title.Children.Add(new Border { Child = new TextBlock { Text = T("Geöffnet", "Open") } }.Themed("MatBadge"));
        }

        var details = string.Join("  ·  ", new[] { project.Subtitle, project.Genre, project.Author.Length > 0 ? F("von {0}", "by {0}", project.Author) : "" }.Where(part => part.Length > 0));
        var text = new StackPanel
        {
            Margin = new Thickness(14, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                title,
                new TextBlock { Text = details.Length > 0 ? details : T("Noch ohne Angaben", "No details yet"), TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"),
                new TextBlock
                {
                    Text = F("{0} · {1} · {2} · zuletzt {3}", "{0} · {1} · {2} · last changed {3}",
                        row.Summary.Chapters == 1 ? T("1 Kapitel", "1 chapter") : F("{0} Kapitel", "{0} chapters", row.Summary.Chapters),
                        row.Summary.Scenes == 1 ? T("1 Szene", "1 scene") : F("{0} Szenen", "{0} scenes", row.Summary.Scenes),
                        row.Summary.Characters == 1 ? T("1 Figur", "1 character") : F("{0} Figuren", "{0} characters", row.Summary.Characters),
                        Ui.FormatTime(project.UpdateDate)),
                    FontSize = MatTokens.Type.FsXs,
                }.Themed("MatText.Muted"),
            },
        };

        var words = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Width = 200 };
        words.Children.Add(new TextBlock
        {
            Text = project.TargetWords > 0
                ? F("{0} / {1} Wörter", "{0} / {1} words", TextStatistics.Format(row.Summary.Words), TextStatistics.Format(project.TargetWords))
                : F("{0} Wörter", "{0} words", TextStatistics.Format(row.Summary.Words)),
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        if (project.TargetWords > 0)
        {
            words.Children.Add(new ProgressBar { Maximum = 1, Value = row.Share, Height = 5, Width = 180, HorizontalAlignment = HorizontalAlignment.Right }.Themed("MatProgress"));
        }

        if (row.Today != 0)
        {
            words.Children.Add(new TextBlock { Text = F("heute {0}{1}", "today {0}{1}", row.Today > 0 ? "+" : "", TextStatistics.Format(row.Today)), FontSize = MatTokens.Type.FsXs, HorizontalAlignment = HorizontalAlignment.Right }.Themed("MatText.Muted"));
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(words, 2);
        grid.Children.Add(words);
        return grid;
    }

    private void UpdateActions()
    {
        var row = _list.SelectedItem as ProjectRow;
        _openButton.IsEnabled = _editButton.IsEnabled = _saveFileButton.IsEnabled = _deleteButton.IsEnabled = row is not null;
    }

    private void OpenSelected()
    {
        if (_list.SelectedItem is ProjectRow row)
        {
            ProjectOpened?.Invoke(this, row.Project.Id);
        }
    }

    private void Delete(Guid id)
    {
        try
        {
            ProjectService.Delete(id);
            _message.Show(T("Das Projekt wurde gelöscht.", "The project was deleted."), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private async Task SaveProjectFileAsync()
    {
        if (_list.SelectedItem is not ProjectRow row || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        (Ui.WindowOf(this) as MainWindow)?.SaveAll();
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Projektdatei speichern", "Save project file"),
            SuggestedFileName = BackupService.SuggestedFileName(row.Project),
            DefaultExtension = BackupService.Extension.TrimStart('.'),
            FileTypeChoices = [ProjectFileType],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            BackupService.SaveProjectFile(row.Project.Id, path);
            _message.Show(F("„{0}“ wurde als Projektdatei gespeichert ({1}). Über „Importieren“ lässt sie sich auf jedem Computer öffnen.",
                "“{0}” was saved as a project file ({1}). With “Import” it can be opened on any computer.", row.Project.Title, Path.GetFileName(path)), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = T("Projektdatei importieren", "Import project file"), AllowMultiple = false, FileTypeFilter = [ProjectFileType] });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var project = BackupService.ImportProjectFile(path);
            Refresh(_currentProject);
            _list.SelectedItem = (_list.ItemsSource as IEnumerable<ProjectRow>)?.FirstOrDefault(row => row.Project.Id == project.Id);
            _message.Show(F("„{0}“ wurde importiert.", "“{0}” was imported.", project.Title), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private static FilePickerFileType ProjectFileType => new(T("ThixScribe-Projekt", "ThixScribe project")) { Patterns = ["*" + BackupService.Extension] };

    internal static Task<bool> ConfirmDeleteAsync(Control owner, Project project)
    {
        var summary = ProjectService.Summarize(project.Id);
        return ConfirmDialog.AskAsync(Ui.WindowOf(owner), T("Projekt löschen?", "Delete project?"),
            F("„{0}“ mit {1} Wörtern in {2} Szenen, allen Figuren, dem Zeitstrahl und dem Denkbrett wird gelöscht – " +
              "mit der Cloud auf all deinen Computern. Sicherungen im Sicherungsordner bleiben erhalten.",
              "“{0}” with {1} words in {2} scenes, all characters, the timeline and the think board will be deleted – " +
              "with the cloud on all your computers. Backups in the backup folder stay.",
              project.Title, TextStatistics.Format(summary.Words), summary.Scenes),
            T("Löschen", "Delete"), isDestructive: true);
    }

    /// <summary>A project in the list with its numbers.</summary>
    public sealed record ProjectRow(Project Project, ProjectSummary Summary, int Today, bool IsOpen)
    {
        public double Share => Project.TargetWords > 0 ? Math.Clamp((double)Summary.Words / Project.TargetWords, 0, 1) : 0;
    }
}

/// <summary>
/// The form of one project (create or change) in tabs: "Allgemein" (title, subtitle, author, genre, status), "Beschreibung" (the blurb),
/// "Ziele" (words, daily goal, deadline) and – only for a new project – "Vorlage" (the structure it starts with). Buttons in one row:
/// Speichern, Zurück … Löschen. The business layer checks everything; an error shows at its field.
/// </summary>
public sealed class ProjectForm : UserControl
{
    private readonly TextBlock _title = new();
    private readonly TextBox _name = new();
    private readonly TextBox _subtitle = new();
    private readonly TextBox _author = new();
    private readonly AutoCompleteBox _genre = new() { FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0 };
    private readonly ComboBox _status = new() { MinWidth = 220, ItemsSource = Enum.GetValues<ProjectStatus>().Select(Texts.StatusOf).ToList() };
    private readonly TextBox _description = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 220 };
    private readonly NumericUpDown _targetWords = new() { Minimum = 0, Maximum = ProjectService.MaxTargetWords, Increment = 5000, FormatString = "N0", MinWidth = 200 };
    private readonly NumericUpDown _dailyGoal = new() { Minimum = 0, Maximum = ProjectService.MaxDailyGoal, Increment = 100, FormatString = "N0", MinWidth = 200 };
    private readonly CalendarDatePicker _deadline = new() { MinWidth = 200, Watermark = T("Kein Termin", "No deadline"), IsTodayHighlighted = true };
    private readonly ListBox _templates = new();
    private readonly InfoBar _message = new();
    private readonly Button _saveButton = new() { IsDefault = true };
    private readonly Button _deleteButton = new();
    private readonly TabControl _tabs = new();
    private readonly TabItem _templateTab;
    private Project? _project;

    public ProjectForm()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        _genre.ItemsSource = Texts.Genres;
        AutomationProperties.SetName(_status, "Status");
        AutomationProperties.SetName(_templates, T("Vorlage", "Template"));

        var general = Column(
            Field(T("Titel", "Title"), _name, nameof(ProjectInput.Title)),
            Field(T("Untertitel", "Subtitle"), _subtitle, nameof(ProjectInput.Subtitle), T("z. B. Roman, Erzählungen, Band 2", "e.g. Novel, Stories, Volume 2")),
            Field(T("Autorin / Autor", "Author"), _author, nameof(ProjectInput.Author), T("Steht auf der Titelseite des Exports – auch ein Pseudonym.", "Appears on the title page of the export – a pen name works too.")),
            Field("Genre", _genre, nameof(ProjectInput.Genre)),
            Field("Status", _status, nameof(ProjectInput.Status), T("„Archiviert“ legt das Projekt weg: Es bleibt lesbar und exportierbar, lässt sich aber nicht mehr ändern.",
                "“Archived” puts the project away: it stays readable and exportable but can no longer be changed.")));
        var description = Column(Field(T("Beschreibung / Klappentext", "Description / blurb"), _description, nameof(ProjectInput.Description),
            T("Worum geht es? Ein paar Sätze, die neugierig machen.", "What is it about? A few sentences that make readers curious.")));
        var goals = Column(
            Field(T("Wortziel", "Word goal"), _targetWords, nameof(ProjectInput.TargetWords),
                T("Wie viele Wörter soll das Manuskript haben? Ein Roman hat oft 60 000 bis 100 000. 0 = kein Ziel.", "How many words should the manuscript have? A novel often has 60,000 to 100,000. 0 = no goal.")),
            Field(T("Tagesziel", "Daily goal"), _dailyGoal, nameof(ProjectInput.DailyGoal), T("Wörter pro Tag. ThixScribe zeigt den Stand und erinnert dich, wenn du magst.", "Words per day. ThixScribe shows where you stand and reminds you if you like.")),
            Field(T("Abgabetermin", "Deadline"), _deadline, nameof(ProjectInput.Deadline),
                T("Mit Termin und Wortziel rechnet ThixScribe aus, wie viel du pro Tag schreiben musst.", "With a deadline and a word goal, ThixScribe works out how much you need to write per day.")));

        _templates.Theme = Ui.Theme("MatList");
        _templates.ItemContainerTheme = Ui.Theme("MatChoiceRow");
        _templates.ItemsSource = ProjectTemplates.All;
        _templates.ItemTemplate = new FuncDataTemplate<ProjectTemplate>((template, _) => template is null ? new Panel() : new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 4),
            Children =
            {
                new TextBlock { Text = template.Name, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    Text = template.Chapters.Count == 1
                        ? F("{0} (1 Kapitel)", "{0} (1 chapter)", template.Description)
                        : F("{0} ({1} Kapitel)", "{0} ({1} chapters)", template.Description, template.Chapters.Count),
                    TextWrapping = TextWrapping.Wrap,
                }.Themed("MatText.Muted"),
            },
        });
        _templateTab = new TabItem { Header = T("Vorlage", "Template"), Content = new DockPanel { Margin = new Thickness(0, 12, 0, 0), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, Children = { _templates } } };
        _tabs.ItemsSource = new[]
        {
            new TabItem { Header = T("Allgemein", "General"), Content = new ScrollViewer { Content = general } },
            new TabItem { Header = T("Beschreibung", "Description"), Content = new ScrollViewer { Content = description } },
            new TabItem { Header = T("Ziele", "Goals"), Content = new ScrollViewer { Content = goals } },
            _templateTab,
        };

        _saveButton.Themed("MatButton.Primary");
        _saveButton.Click += (_, _) => Save();
        var back = new Button { Content = new IconLabel { Icon = "back", Text = T("Zurück", "Back") }, IsCancel = true };
        back.Click += (_, _) => Closed?.Invoke(this, null);
        _deleteButton.Content = new IconLabel { Icon = "trash", Text = T("Löschen", "Delete") };
        _deleteButton.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) =>
        {
            if (_project is { } project && await ProjectsPage.ConfirmDeleteAsync(this, project))
            {
                try
                {
                    ProjectService.Delete(project.Id);
                    Closed?.Invoke(this, null);
                }
                catch (BusinessException exception)
                {
                    _message.Show(exception.Message, InfoSeverity.Error);
                }
            }
        };

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(_title);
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

    /// <summary>The form was left (saved: the project's id; back or deleted: null).</summary>
    public event EventHandler<Guid?>? Closed;

    /// <summary>A new project was created (the page opens it).</summary>
    public event EventHandler<Guid>? Created;

    public TextBox TitleBox => _name;

    public TabControl Tabs => _tabs;

    public ListBox Templates => _templates;

    public InfoBar Message => _message;

    public void Load(Project? project)
    {
        _project = project;
        _message.Hide();
        FormErrors.ShowError(this, null, "");
        _title.Text = project is null ? T("Neues Projekt", "New project") : project.Title;
        _name.Text = project?.Title ?? "";
        _subtitle.Text = project?.Subtitle ?? "";
        _author.Text = project?.Author ?? "";
        _genre.Text = project?.Genre ?? "";
        _status.SelectedIndex = (int)(project?.Status ?? ProjectStatus.Planning);
        _description.Text = project?.Description ?? "";
        _targetWords.Value = project?.TargetWords ?? 80_000;
        _dailyGoal.Value = project?.DailyGoal ?? SettingsService.Get().DefaultDailyGoal;
        _deadline.SelectedDate = project?.Deadline?.ToDateTime(TimeOnly.MinValue);
        _templates.SelectedIndex = 0;
        _templateTab.IsVisible = project is null;
        _deleteButton.IsVisible = project is not null;
        _saveButton.Content = new IconLabel { Icon = project is null ? "plus" : "save", Text = project is null ? T("Anlegen", "Create") : T("Speichern", "Save") };
        _tabs.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _name.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void Save()
    {
        var input = new ProjectInput(
            _name.Text ?? "",
            _subtitle.Text ?? "",
            _author.Text ?? "",
            _genre.Text ?? "",
            (ProjectStatus)Math.Max(0, _status.SelectedIndex),
            _description.Text ?? "",
            (int)(_targetWords.Value ?? 0),
            (int)(_dailyGoal.Value ?? 0),
            _deadline.SelectedDate is { } date ? DateOnly.FromDateTime(date) : null);
        try
        {
            FormErrors.ShowError(this, null, "");
            _message.Hide();
            if (_project is null)
            {
                var template = (_templates.SelectedItem as ProjectTemplate)?.Id ?? ProjectTemplates.Empty;
                var created = ProjectService.Create(input, template);
                Closed?.Invoke(this, created.Id);
                Created?.Invoke(this, created.Id);
            }
            else
            {
                ProjectService.Update(_project.Id, input);
                Closed?.Invoke(this, _project.Id);
            }
        }
        catch (BusinessException exception)
        {
            if (exception.Field is { } field)
            {
                _tabs.SelectedIndex = field switch
                {
                    nameof(ProjectInput.Description) => 1,
                    nameof(ProjectInput.TargetWords) or nameof(ProjectInput.DailyGoal) or nameof(ProjectInput.Deadline) => 2,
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
    }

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
}
