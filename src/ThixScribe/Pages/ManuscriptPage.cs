using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// "Manuskript": where the book is written. At the left the navigator – the chapters and their scenes with status and words, a search over
/// titles and text above it, the actions below it (Kapitel, Szene, up, down … Löschen; more in the context menu). In the middle the text of the
/// scene (<see cref="ScriptEditor"/>) with the format bar above it and the status bar below it (words of the scene, the chapter, the book,
/// today's words of the daily goal, reading time, line and column, saved or not); a chosen chapter shows its scenes as cards. At the right
/// the inspector (<see cref="SceneInspector"/>). The text saves itself a moment after typing, when another scene opens, when the page or the
/// window is left; a text changed on another device meanwhile is never overwritten (it becomes a conflict copy). In the focus mode only the
/// text is left. Keys: Ctrl/Cmd+B bold, +I italic, +F search in the scene, +S save now, +N new scene, +Shift+N new chapter, +Shift+I the
/// inspector, Alt+Up/Down move the scene.
/// </summary>
public sealed class ManuscriptPage : UserControl, IProjectPage
{
    private readonly ScriptEditor _editor = new();
    private readonly SceneInspector _inspector = new();
    private readonly TreeView _tree = new();
    private readonly TextBox _search = new() { Watermark = "Szenen und Text durchsuchen" };
    private readonly ComboBox _statusFilter = new() { ItemsSource = new[] { "Alle Szenen" }.Concat(Enum.GetValues<SceneStatus>().Select(Texts.StatusOf)).ToList(), SelectedIndex = 0 };
    private readonly TextBlock _projectWords = new();
    private readonly InfoBar _message = new();
    private readonly InfoBar _navigatorMessage = new();
    private readonly ListBox _chapterScenes = new();
    private readonly TextBlock _chapterTitle = new();
    private readonly TextBlock _chapterSynopsis = new();
    private readonly Control _chapterView;
    private readonly Grid _editorArea = new();
    private readonly Border _navigator = new();
    private readonly Border _inspectorPanel = new();
    private readonly GridSplitter _splitter = new();
    private readonly ColumnDefinitions _columns;
    private readonly Control _formatBar;
    private readonly Control _statusBar;
    private readonly Control _emptyState;
    private readonly Button _markStyle = new();
    private readonly Button _typewriter = new();
    private readonly Button _inspectorToggle = new();
    private readonly Button _bold = new();
    private readonly Button _italic = new();
    private readonly Button _separator = new();
    private readonly Button _split = new();
    private readonly Button _addChapter = new();
    private readonly Button _addScene = new();
    private readonly Button _moveUp = new();
    private readonly Button _moveDown = new();
    private readonly Button _delete = new();
    private readonly TextBlock _sceneWords = new();
    private readonly TextBlock _chapterWords = new();
    private readonly TextBlock _bookWords = new();
    private readonly TextBlock _todayWords = new();
    private readonly ProgressBar _todayProgress = new() { Maximum = 1, Width = 90, Height = 5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _readingTime = new();
    private readonly TextBlock _position = new();
    private readonly TextBlock _saveState = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private readonly DispatcherTimer _countTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _styleTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly DispatcherTimer _minuteTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly HashSet<Guid> _collapsed = [];
    private Guid? _projectId;
    private Project? _project;
    private Scene? _scene;
    private Chapter? _chapter;
    private List<ChapterOutline> _outline = [];
    private List<StoryElement> _elements = [];
    private string _baseText = "";
    private bool _isDirty;
    private bool _typedThisMinute;
    private bool _isFocusMode;
    private bool _isSelecting;
    private int _savedWordsOfScene;

    public ManuscriptPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _columns = new ColumnDefinitions($"{SettingsService.Get().NavigatorWidth},Auto,*,Auto");
        BuildNavigator();
        _formatBar = BuildFormatBar();
        _statusBar = BuildStatusBar();
        _chapterView = BuildChapterView();
        _emptyState = BuildEmptyState();

        _editorArea.RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");
        _editorArea.Children.Add(_formatBar);
        Grid.SetRow(_message, 1);
        _message.Margin = new Thickness(16, 8, 16, 0);
        _editorArea.Children.Add(_message);
        Grid.SetRow(_editor, 2);
        _editorArea.Children.Add(_editor);
        Grid.SetRow(_chapterView, 2);
        _editorArea.Children.Add(_chapterView);
        Grid.SetRow(_statusBar, 3);
        _editorArea.Children.Add(_statusBar);

        _inspectorPanel.Width = 330;
        _inspectorPanel.Padding = new Thickness(16, 10, 12, 10);
        _inspectorPanel.BorderThickness = new Thickness(1, 0, 0, 0);
        _inspectorPanel.Use(Border.BorderBrushProperty, "Mat.Border");
        _inspectorPanel.Use(Border.BackgroundProperty, "Mat.Bg2");
        _inspectorPanel.Child = _inspector;
        _inspectorPanel.IsVisible = SettingsService.Get().IsInspectorShown;

        _splitter.Width = 5;
        _splitter.ResizeDirection = GridResizeDirection.Columns;
        _splitter.Background = new SolidColorBrush();
        _splitter.DragCompleted += (_, _) => SettingsService.Remember(settings => settings with { NavigatorWidth = _columns[0].ActualWidth });

        var layout = new Grid { ColumnDefinitions = _columns };
        layout.Children.Add(_navigator);
        Grid.SetColumn(_splitter, 1);
        layout.Children.Add(_splitter);
        Grid.SetColumn(_editorArea, 2);
        layout.Children.Add(_editorArea);
        Grid.SetColumn(_inspectorPanel, 3);
        layout.Children.Add(_inspectorPanel);
        Content = new Panel { Children = { layout, _emptyState } };

        _editor.TextEdited += (_, _) => OnTextEdited();
        _editor.CaretMoved += (_, _) => _position.Text = $"Zeile {_editor.CaretLine}, Spalte {_editor.CaretColumn}";
        _saveTimer.Tick += (_, _) => SaveNow();
        _countTimer.Tick += (_, _) =>
        {
            _countTimer.Stop();
            RefreshNumbers();
        };
        _styleTimer.Tick += (_, _) =>
        {
            _styleTimer.Stop();
            RefreshStyleMarks();
        };
        _minuteTimer.Tick += (_, _) => BookMinute();
        _refreshTimer.Tick += (_, _) =>
        {
            _refreshTimer.Stop();
            RefreshOutline();
        };
        DataEvents.Changed += (_, change) => Ui.Post(() => OnDataChanged(change));
        SettingsService.Changed += (_, settings) => Ui.Post(() => ApplySettings(settings));
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        DetachedFromVisualTree += (_, _) => SaveNow();
        ApplySettings(SettingsService.Get());
        ShowNothing();
    }

    public Guid? ProjectId => _projectId;

    public ScriptEditor Editor => _editor;

    public SceneInspector Inspector => _inspector;

    public TreeView Navigator => _tree;

    /// <summary>The scene in the editor (null: a chapter or nothing is shown).</summary>
    public Scene? CurrentScene => _scene;

    public InfoBar Message => _message;

    /// <summary>The text has changes that are not saved yet.</summary>
    public bool IsDirty => _isDirty;

    public void ShowProject(Guid? projectId)
    {
        if (projectId == _projectId && _project is not null)
        {
            RefreshOutline();
            return;
        }

        SaveNow();
        _projectId = projectId;
        _project = projectId is { } id ? ProjectService.Get(id) : null;
        _scene = null;
        _chapter = null;
        _collapsed.Clear();
        _search.Text = "";
        _message.Hide();
        if (_project is null)
        {
            ShowNothing();
            return;
        }

        _emptyState.IsVisible = false;
        RefreshOutline();
        var remembered = SettingsService.Get().LastSceneByProject.TryGetValue(_project.Id, out var sceneId) ? sceneId : (Guid?)null;
        var first = _outline.SelectMany(chapter => chapter.Scenes).FirstOrDefault();
        if (remembered is { } scene && _outline.Any(chapter => chapter.Scenes.Any(candidate => candidate.Id == scene)))
        {
            OpenScene(scene);
        }
        else if (first is not null)
        {
            OpenScene(first.Id);
        }
        else if (_outline.Count > 0)
        {
            OpenChapter(_outline[0].Chapter.Id);
        }
    }

    /// <summary>Opens a scene in the editor (saving the one before); selects a place of its text when given.</summary>
    public void OpenScene(Guid sceneId, int? start = null, int length = 0)
    {
        var scene = ManuscriptService.GetScene(sceneId);
        if (scene is null || scene.ProjectId != _projectId)
        {
            return;
        }

        if (_scene?.Id != sceneId)
        {
            SaveNow();
            _scene = scene;
            _chapter = _outline.FirstOrDefault(chapter => chapter.Chapter.Id == scene.ChapterId)?.Chapter ?? ManuscriptService.GetChapter(scene.ChapterId);
            _baseText = scene.Text;
            _savedWordsOfScene = scene.WordCount;
            _isDirty = false;
            _editor.Load(scene.Text, IsReadOnly);
            _collapsed.Remove(scene.ChapterId);
            SettingsService.RememberScene(scene.ProjectId, scene.Id);
            LoadInspector();
            RefreshOutline();
        }

        _editor.IsVisible = true;
        _chapterView.IsVisible = false;
        _split.IsEnabled = !IsReadOnly;
        SelectInTree(sceneId);
        RefreshNumbers();
        RefreshStyleMarks();
        UpdateActions();
        if (start is { } position)
        {
            _editor.Select(position, length);
        }
        else if ((_search.Text ?? "").Trim() is { Length: > 0 } query)
        {
            _editor.OpenSearch(query);
        }
        else
        {
            Dispatcher.UIThread.Post(_editor.FocusText, DispatcherPriority.Background);
        }
    }

    /// <summary>Shows a chapter: its scenes as cards in the middle, its title and synopsis in the inspector.</summary>
    public void OpenChapter(Guid chapterId)
    {
        SaveNow();
        var outline = _outline.FirstOrDefault(chapter => chapter.Chapter.Id == chapterId);
        if (outline is null)
        {
            return;
        }

        _scene = null;
        _chapter = outline.Chapter;
        _editor.IsVisible = false;
        _chapterView.IsVisible = true;
        _chapterTitle.Text = outline.Chapter.Title;
        _chapterSynopsis.Text = outline.Chapter.Synopsis.Length > 0 ? outline.Chapter.Synopsis : "Noch ohne Zusammenfassung – schreib sie rechts im Inspektor.";
        _chapterScenes.ItemsSource = outline.Scenes;
        LoadInspector();
        SelectInTree(chapterId);
        RefreshNumbers();
        UpdateActions();
    }

    /// <summary>Saves the text now when it changed (leaving the scene, the page, the window; Ctrl/Cmd+S; the timer).</summary>
    public void SaveNow()
    {
        _saveTimer.Stop();
        _inspector.SaveNow();
        if (_scene is null || !_isDirty)
        {
            return;
        }

        var text = _editor.Text;
        try
        {
            var result = ManuscriptService.SaveText(_scene.Id, text, _baseText);
            _isDirty = false;
            if (result.ConflictCopy is { } copy)
            {
                // the stored text changed elsewhere: it stays, this text is the copy beside it
                _scene = result.Scene;
                _baseText = result.Scene.Text;
                _savedWordsOfScene = result.Scene.WordCount;
                _editor.Replace(result.Scene.Text);
                _message.Show($"Diese Szene wurde inzwischen auf einem anderen Gerät geändert. Dein Text ist nicht verloren: Er liegt als eigene Szene „{copy.Title}“ direkt dahinter.", InfoSeverity.Warning);
            }
            else
            {
                _scene = result.Scene;
                _baseText = text;
                _savedWordsOfScene = result.Scene.WordCount;
            }

            _saveState.Text = "Gespeichert";
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
            _saveState.Text = "Nicht gespeichert";
        }
    }

    /// <summary>The focus mode (the main window goes full screen and hides its chrome): only the text and a quiet status line.</summary>
    public void SetFocusMode(bool on)
    {
        _isFocusMode = on;
        _navigator.IsVisible = _splitter.IsVisible = !on;
        _formatBar.IsVisible = !on;
        _inspectorPanel.IsVisible = !on && SettingsService.Get().IsInspectorShown;
        foreach (var part in new Control[] { _chapterWords, _bookWords, _readingTime, _position })
        {
            part.IsVisible = !on;
        }

        _columns[0].Width = on ? new GridLength(0) : new GridLength(SettingsService.Get().NavigatorWidth);
        _editor.Editor.VerticalScrollBarVisibility = on ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        _editor.Apply(SettingsService.Get(), on);
        if (on && _scene is null && _outline.SelectMany(chapter => chapter.Scenes).FirstOrDefault() is { } first)
        {
            OpenScene(first.Id);
        }

        Dispatcher.UIThread.Post(_editor.FocusText, DispatcherPriority.Background);
    }

    // ---- Building --------------------------------------------------------------------------------------------------

    private void BuildNavigator()
    {
        _search.Theme = Ui.Theme("MatSearchBox");
        AutomationProperties.SetName(_search, "Szenen und Text durchsuchen");
        AutomationProperties.SetName(_statusFilter, "Status");
        _search.TextChanged += (_, _) => RefreshOutline();
        _statusFilter.SelectionChanged += (_, _) => RefreshOutline();
        _statusFilter.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(_tree, "Kapitel und Szenen");
        _tree.SelectionChanged += (_, _) => OnTreeSelection();
        _tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);

        Configure(_addChapter, "plus", "Kapitel", "Neues Kapitel", $"{Ui.CommandKey.Name}+Umschalt+N");
        _addChapter.Click += (_, _) => AddChapter();
        Configure(_addScene, "plus", "Szene", "Neue Szene", $"{Ui.CommandKey.Name}+N");
        _addScene.Click += (_, _) => AddScene();
        Configure(_moveUp, "arrow-up", null, "Nach oben", "Alt+↑");
        _moveUp.Click += (_, _) => Move(-1);
        Configure(_moveDown, "arrow-down", null, "Nach unten", "Alt+↓");
        _moveDown.Click += (_, _) => Move(1);
        Configure(_delete, "trash", null, "Löschen", "Entf");
        _delete.Themed("MatButton.Danger");
        ActionBar.SetSeparated(_delete, true);
        _delete.Click += async (_, _) => await DeleteSelectedAsync();
        _addChapter.Themed("MatButton.Primary");

        _projectWords.Themed("MatText.Muted");
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        _projectWords.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_projectWords, Dock.Right);
        header.Children.Add(_projectWords);
        header.Children.Add(new TextBlock { Text = "Manuskript", FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsLg });

        var actions = new ActionBar { Spacing = 6, Separation = 18, Children = { _addChapter, _addScene, _moveUp, _moveDown, _delete } };
        var panel = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), Margin = new Thickness(14, 14, 10, 12) };
        panel.Children.Add(header);
        Grid.SetRow(_search, 1);
        _search.Margin = new Thickness(0, 0, 0, 6);
        panel.Children.Add(_search);
        Grid.SetRow(_statusFilter, 2);
        _statusFilter.Margin = new Thickness(0, 0, 0, 8);
        panel.Children.Add(_statusFilter);
        Grid.SetRow(_navigatorMessage, 3);
        panel.Children.Add(_navigatorMessage);
        Grid.SetRow(_tree, 4);
        panel.Children.Add(_tree);
        Grid.SetRow(actions, 5);
        actions.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(actions);

        _navigator.Child = panel;
        _navigator.BorderThickness = new Thickness(0, 0, 1, 0);
        _navigator.Use(Border.BorderBrushProperty, "Mat.Border");
        _navigator.Use(Border.BackgroundProperty, "Mat.Bg2");
    }

    private Control BuildFormatBar()
    {
        Configure(_bold, null, "B", "Fett", $"{Ui.CommandKey.Name}+B");
        ((TextBlock)((IconLabel)_bold.Content!).Children.OfType<TextBlock>().First()).FontWeight = FontWeight.Bold;
        _bold.Click += (_, _) => _editor.ToggleEmphasis("**");
        Configure(_italic, null, "I", "Kursiv", $"{Ui.CommandKey.Name}+I");
        ((TextBlock)((IconLabel)_italic.Content!).Children.OfType<TextBlock>().First()).FontStyle = FontStyle.Italic;
        _italic.Click += (_, _) => _editor.ToggleEmphasis("*");
        Configure(_separator, "minus", null, "Szenentrenner * * * einfügen", null);
        _separator.Click += (_, _) => _editor.InsertSeparator();
        var find = new Button();
        Configure(find, "search", null, "In dieser Szene suchen", $"{Ui.CommandKey.Name}+F");
        find.Click += (_, _) => _editor.OpenSearch();
        var replace = new Button();
        Configure(replace, "refresh", null, "Im ganzen Manuskript suchen und ersetzen", null);
        replace.Flyout = BuildReplaceFlyout();
        Configure(_split, "layers", null, "Szene am Cursor teilen", null);
        _split.Click += (_, _) => SplitScene();

        Configure(_markStyle, "sparkles", null, "Stilhinweise im Text markieren", null);
        _markStyle.Click += (_, _) => ApplyToggle(settings => settings with { MarkStyleWhileWriting = !settings.MarkStyleWhileWriting });
        Configure(_typewriter, "type", null, "Schreibmaschinenmodus: die Zeile mit dem Cursor bleibt in der Mitte", null);
        _typewriter.Click += (_, _) => ApplyToggle(settings => settings with { TypewriterScrolling = !settings.TypewriterScrolling });
        Configure(_inspectorToggle, "sidebar", null, "Inspektor ein- und ausblenden", $"{Ui.CommandKey.Name}+Umschalt+I");
        _inspectorToggle.Click += (_, _) => ToggleInspector(!_inspectorPanel.IsVisible);
        var focus = new Button();
        Configure(focus, "eye", null, "Fokusmodus: nur der Text", $"F11 oder {Ui.CommandKey.Name}+Umschalt+F");
        focus.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.EnterFocusMode();

        var bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 6, 12, 6) };
        foreach (var control in new Control[] { _bold, _italic, _separator, Gap(), find, replace, _split, Gap(), _markStyle, _typewriter, focus, _inspectorToggle })
        {
            control.Margin = control is Border ? new Thickness(6, 6) : new Thickness(0, 0, 4, 0);
            bar.Children.Add(control);
        }

        var border = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
        border.Use(Border.BorderBrushProperty, "Mat.Border");
        return border;
    }

    private Flyout BuildReplaceFlyout()
    {
        var find = new TextBox { Watermark = "Suchen nach", Width = 280 };
        var replacement = new TextBox { Watermark = "Ersetzen durch", Width = 280 };
        var matchCase = new CheckBox { Content = "Groß-/Kleinschreibung beachten" };
        var wholeWord = new CheckBox { Content = "Nur ganze Wörter" };
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 280 }.Themed("MatText.Muted");
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var replaceAll = new Button { Content = new IconLabel { Icon = "refresh", Text = "Alle ersetzen" } }.Themed("MatButton.Primary");
        replaceAll.Click += async (_, _) =>
        {
            if (_projectId is not { } projectId || string.IsNullOrEmpty(find.Text))
            {
                result.Text = "Bitte gib an, was ersetzt werden soll.";
                return;
            }

            SaveNow();
            var hits = ManuscriptService.Search(projectId, find.Text, matchCase.IsChecked == true, wholeWord.IsChecked == true, limit: 100_000).Count;
            if (hits == 0)
            {
                result.Text = $"„{find.Text}“ kommt im Manuskript nicht vor.";
                return;
            }

            flyout.Hide();
            if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), "Im ganzen Manuskript ersetzen?",
                    $"„{find.Text}“ wird {hits}-mal durch „{replacement.Text}“ ersetzt – in allen Szenen.", "Ersetzen"))
            {
                return;
            }

            try
            {
                var count = ManuscriptService.ReplaceAll(projectId, find.Text, replacement.Text ?? "", matchCase.IsChecked == true, wholeWord.IsChecked == true);
                ReloadCurrentScene();
                _message.Show($"{count}-mal ersetzt.", InfoSeverity.Success);
            }
            catch (BusinessException exception)
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        };
        flyout.Content = new StackPanel { Spacing = 8, Margin = new Thickness(4), Children = { find, replacement, matchCase, wholeWord, replaceAll, result } };
        return flyout;
    }

    private Control BuildStatusBar()
    {
        foreach (var text in new[] { _sceneWords, _chapterWords, _bookWords, _todayWords, _readingTime, _position, _saveState })
        {
            text.FontSize = MatTokens.Type.FsSm;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Themed("MatText.Muted");
        }

        _todayProgress.Themed("MatProgress");
        var today = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _todayWords, _todayProgress } };
        var left = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var part in new Control[] { _sceneWords, _chapterWords, _bookWords, today, _readingTime, _position })
        {
            part.Margin = new Thickness(0, 2, 20, 2);
            left.Children.Add(part);
        }

        _saveState.Margin = new Thickness(12, 2, 0, 2);
        _saveState.VerticalAlignment = VerticalAlignment.Top;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 5) };
        bar.Children.Add(left);
        Grid.SetColumn(_saveState, 1);
        bar.Children.Add(_saveState);
        var border = new Border { Child = bar, BorderThickness = new Thickness(0, 1, 0, 0) };
        border.Use(Border.BorderBrushProperty, "Mat.Border");
        return border;
    }

    private Control BuildChapterView()
    {
        _chapterTitle.Themed("MatText.PageTitle");
        _chapterSynopsis.TextWrapping = TextWrapping.Wrap;
        _chapterSynopsis.MaxWidth = 760;
        _chapterSynopsis.HorizontalAlignment = HorizontalAlignment.Left;
        _chapterSynopsis.Themed("MatText.Muted");
        _chapterScenes.Theme = Ui.Theme("MatList");
        _chapterScenes.ItemContainerTheme = Ui.Theme("MatCardRow");
        AutomationProperties.SetName(_chapterScenes, "Szenen des Kapitels");
        _chapterScenes.ItemTemplate = new FuncDataTemplate<Scene>((scene, _) => scene is null ? new Panel() : SceneCard(scene), supportsRecycling: false);
        _chapterScenes.DoubleTapped += (_, _) =>
        {
            if (_chapterScenes.SelectedItem is Scene scene)
            {
                OpenScene(scene.Id);
            }
        };
        _chapterScenes.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && _chapterScenes.SelectedItem is Scene scene)
            {
                e.Handled = true;
                OpenScene(scene.Id);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        var open = new Button { Content = new IconLabel { Icon = "file-text", Text = "Szene öffnen" } }.Themed("MatButton.Primary");
        open.Click += (_, _) =>
        {
            if (_chapterScenes.SelectedItem is Scene scene)
            {
                OpenScene(scene.Id);
            }
        };
        var add = new Button { Content = new IconLabel { Icon = "plus", Text = "Neue Szene" } };
        add.Click += (_, _) => AddScene();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 16) };
        grid.Children.Add(_chapterTitle);
        Grid.SetRow(_chapterSynopsis, 1);
        _chapterSynopsis.Margin = new Thickness(0, 4, 0, 14);
        grid.Children.Add(_chapterSynopsis);
        Grid.SetRow(_chapterScenes, 2);
        grid.Children.Add(_chapterScenes);
        var actions = new ActionBar { Margin = new Thickness(0, 12, 0, 0), Children = { open, add } };
        Grid.SetRow(actions, 3);
        grid.Children.Add(actions);
        grid.IsVisible = false;
        return grid;
    }

    private Control BuildEmptyState()
    {
        var open = new Button { Content = new IconLabel { Icon = "book", Text = "Zu den Projekten" }, HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatButton.Primary");
        open.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        var panel = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new MatIcon { Icon = "file-text", Size = 40, HorizontalAlignment = HorizontalAlignment.Center }.Use(MatIcon.ForegroundProperty, "Mat.TextFaint"),
                new TextBlock { Text = "Kein Projekt geöffnet", HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatText.SectionTitle"),
                new TextBlock { Text = "Öffne ein Projekt oder lege ein neues an, um zu schreiben.", HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatText.Muted"),
                open,
            },
        };
        var border = new Border { Child = panel };
        border.Use(Border.BackgroundProperty, "Mat.Surface");
        return border;
    }

    private static Control SceneCard(Scene scene)
    {
        var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
        dot.Use(Avalonia.Controls.Shapes.Shape.FillProperty, Texts.ColorOf(scene.Status));
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dot, new TextBlock { Text = scene.Title, FontWeight = FontWeight.SemiBold } } };
        title.Children.Add(new Border { Child = new TextBlock { Text = Texts.StatusOf(scene.Status) } }.Themed("MatBadge.Soft"));
        if (scene.PlotLine.Length > 0)
        {
            title.Children.Add(new Border { Child = new TextBlock { Text = scene.PlotLine } }.Themed("MatBadge.Soft"));
        }

        var text = new StackPanel { Spacing = 3, Children = { title } };
        text.Children.Add(new TextBlock
        {
            Text = scene.Synopsis.Length > 0 ? scene.Synopsis : scene.Text.Length > 0 ? Preview(scene.Text) : "Noch leer.",
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        }.Themed("MatText.Muted"));
        var words = new TextBlock { Text = Texts.Words(scene.WordCount), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }.Themed("MatText.Muted");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(text);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        return grid;
    }

    private static string Preview(string text)
    {
        var plain = TextStatistics.StripMarkup(text).Replace('\n', ' ').Trim();
        return plain.Length > 220 ? plain[..220] + " …" : plain;
    }

    private static Control Gap() => new Border { Width = 1, Margin = new Thickness(6, 6), }.Use(Border.BackgroundProperty, "Mat.Border");

    private static void Configure(Button button, string? icon, string? text, string name, string? shortcut)
    {
        button.Content = new IconLabel { Icon = icon, Text = text ?? "" };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, shortcut is null ? name : $"{name} ({shortcut})");
        if (text is null || text.Length <= 1)
        {
            button.Themed("MatButton.Ghost");
            button.Padding = new Thickness(9, 5);
            button.MinWidth = 0;
        }
    }

    /// <summary>A switch of the format bar shows that it is on: a soft accent behind it, the icon in the accent.</summary>
    private static void ShowOn(Button button, bool isOn)
    {
        if (isOn)
        {
            button.Use(Button.BackgroundProperty, "Mat.AccentSoft");
            button.Use(Button.ForegroundProperty, "Mat.AccentText");
        }
        else
        {
            button.ClearValue(Button.BackgroundProperty);
            button.ClearValue(Button.ForegroundProperty);
        }
    }

    // ---- Behaviour -------------------------------------------------------------------------------------------------

    private bool IsReadOnly => _project?.IsArchived ?? true;

    private void ShowNothing()
    {
        _emptyState.IsVisible = true;
        _tree.ItemsSource = null;
        _editor.Load("", isReadOnly: true);
        _scene = null;
        _chapter = null;
    }

    private void OnTextEdited()
    {
        if (_scene is null)
        {
            return;
        }

        _isDirty = true;
        _typedThisMinute = true;
        _saveState.Text = "Ungespeicherte Änderungen";
        _saveTimer.Stop();
        _saveTimer.Start();
        _countTimer.Stop();
        _countTimer.Start();
        if (SettingsService.Get().MarkStyleWhileWriting)
        {
            _styleTimer.Stop();
            _styleTimer.Start();
        }

        if (!_minuteTimer.IsEnabled)
        {
            _minuteTimer.Start();
        }
    }

    private void BookMinute()
    {
        if (!_typedThisMinute || _projectId is not { } projectId)
        {
            _minuteTimer.Stop();
            return;
        }

        _typedThisMinute = false;
        try
        {
            GoalService.RecordMinute(projectId);
        }
        catch (BusinessException)
        {
        }
    }

    private void OnDataChanged(DataChange change)
    {
        if (_projectId is not { } projectId || change.ProjectId != projectId)
        {
            return;
        }

        if (change.Kind == EntityKind.Project)
        {
            _project = ProjectService.Get(projectId);
            if (_project is null)
            {
                return;
            }

            _editor.IsReadOnly = IsReadOnly;
            ShowArchivedNote();
        }

        if (change.Kind == EntityKind.Scene && change.IsRemote && _scene is { } shown && change.Id == shown.Id && ManuscriptService.GetScene(shown.Id) is { } stored)
        {
            if (!_isDirty && stored.Text != _editor.Text)
            {
                _editor.Replace(stored.Text);
                _baseText = stored.Text;
                _savedWordsOfScene = stored.WordCount;
            }

            _scene = stored;
            LoadInspector();
        }
        else if (change.Kind == EntityKind.Scene && change.IsRemote && _scene is { } open && ManuscriptService.GetScene(open.Id) is null)
        {
            // the open scene was deleted on another device: its text stays in the editor until another scene opens
            _message.Show("Diese Szene wurde auf einem anderen Gerät gelöscht.", InfoSeverity.Warning);
        }

        if (change.Kind == EntityKind.Element)
        {
            _elements = ElementService.List(projectId);
            _editor.SetNames(_elements.SelectMany(ManuscriptService.NamesOf));
            if (change.IsRemote || _scene is null)
            {
                LoadInspector();
            }
        }

        if (change.Kind is EntityKind.Chapter or EntityKind.Scene or EntityKind.Project or EntityKind.Day)
        {
            _refreshTimer.Stop();
            _refreshTimer.Start();
        }
    }

    private void ApplySettings(AppSettings settings)
    {
        _editor.Apply(settings, _isFocusMode);
        ShowOn(_markStyle, settings.MarkStyleWhileWriting);
        ShowOn(_typewriter, settings.TypewriterScrolling);
        ShowOn(_inspectorToggle, settings.IsInspectorShown);
        RefreshStyleMarks();
    }

    private void ApplyToggle(Func<AppSettings, AppSettings> change)
    {
        try
        {
            SettingsService.Update(change);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Warning);
            ApplySettings(SettingsService.Get());
        }
    }

    private void ToggleInspector(bool shown)
    {
        _inspectorPanel.IsVisible = shown && !_isFocusMode;
        ShowOn(_inspectorToggle, shown);
        if (SettingsService.Get().IsInspectorShown != shown)
        {
            SettingsService.Remember(settings => settings with { IsInspectorShown = shown });
        }
    }

    /// <summary>The navigator again: the chapters and scenes (filtered by the search and the status), expanded as they were, the selection kept.</summary>
    private void RefreshOutline()
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        _project = ProjectService.Get(projectId);
        if (_project is null)
        {
            return;
        }

        _outline = ManuscriptService.Outline(projectId);
        _elements = ElementService.List(projectId);
        _editor.SetNames(_elements.SelectMany(ManuscriptService.NamesOf));
        var query = (_search.Text ?? "").Trim();
        var status = _statusFilter.SelectedIndex > 0 ? (SceneStatus?)(_statusFilter.SelectedIndex - 1) : null;
        var items = new List<TreeViewItem>();
        foreach (var chapter in _outline)
        {
            var scenes = chapter.Scenes.Where(scene => status is null || scene.Status == status)
                .Select(scene => (Scene: scene, Hits: query.Length == 0 ? 0 : CountHits(scene, query)))
                .Where(entry => query.Length == 0 || entry.Hits > 0 || entry.Scene.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .ToList();
            var chapterMatches = query.Length > 0 && chapter.Chapter.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase);
            if ((query.Length > 0 || status is not null) && scenes.Count == 0 && !chapterMatches)
            {
                continue;
            }

            var chapterItem = new TreeViewItem
            {
                Header = ChapterHeader(chapter),
                Tag = chapter.Chapter,
                IsExpanded = query.Length > 0 || status is not null || !_collapsed.Contains(chapter.Chapter.Id),
                ContextMenu = ChapterMenu(chapter.Chapter),
            };
            var id = chapter.Chapter.Id;
            chapterItem.PropertyChanged += (_, e) =>
            {
                if (e.Property == TreeViewItem.IsExpandedProperty && query.Length == 0 && status is null)
                {
                    if (chapterItem.IsExpanded)
                    {
                        _collapsed.Remove(id);
                    }
                    else
                    {
                        _collapsed.Add(id);
                    }
                }
            };
            chapterItem.ItemsSource = scenes.Select(entry => new TreeViewItem { Header = SceneHeader(entry.Scene, entry.Hits), Tag = entry.Scene, ContextMenu = SceneMenu(entry.Scene) }).ToList();
            items.Add(chapterItem);
        }

        _isSelecting = true;
        try
        {
            _tree.ItemsSource = items;
        }
        finally
        {
            _isSelecting = false;
        }

        _navigatorMessage.IsVisible = false;
        if (items.Count == 0)
        {
            _navigatorMessage.Show(query.Length > 0 || status is not null ? "Keine Szene passt zur Suche." : "Noch kein Kapitel – lege mit „Kapitel“ eines an.", InfoSeverity.Info);
        }

        var words = _outline.Sum(chapter => chapter.WordCount);
        _projectWords.Text = Texts.Words(words);
        if (_scene is not null && _outline.SelectMany(chapter => chapter.Scenes).FirstOrDefault(scene => scene.Id == _scene.Id) is { } current)
        {
            _scene = current with { Text = _scene.Text };
            SelectInTree(current.Id);
        }
        else if (_scene is null && _chapter is not null)
        {
            if (_outline.FirstOrDefault(chapter => chapter.Chapter.Id == _chapter.Id) is { } chapter)
            {
                _chapterScenes.ItemsSource = chapter.Scenes;
                _chapterTitle.Text = chapter.Chapter.Title;
            }

            SelectInTree(_chapter.Id);
        }

        ShowArchivedNote();
        RefreshNumbers();
        UpdateActions();
    }

    private static int CountHits(Scene scene, string query)
    {
        var count = 0;
        for (var index = scene.Text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase); index >= 0; index = scene.Text.IndexOf(query, index + query.Length, StringComparison.CurrentCultureIgnoreCase))
        {
            count++;
        }

        return count;
    }

    private Control ChapterHeader(ChapterOutline chapter)
    {
        var words = new TextBlock { Text = TextStatistics.Format(chapter.WordCount), FontSize = MatTokens.Type.FsXs, VerticalAlignment = VerticalAlignment.Center }.Themed("MatText.Faint");
        var title = new TextBlock { Text = chapter.Chapter.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2) };
        grid.Children.Add(title);
        Grid.SetColumn(words, 1);
        words.Margin = new Thickness(8, 0, 4, 0);
        grid.Children.Add(words);
        return grid;
    }

    private static Control SceneHeader(Scene scene, int hits)
    {
        var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        dot.Use(Avalonia.Controls.Shapes.Shape.FillProperty, Texts.ColorOf(scene.Status));
        ToolTip.SetTip(dot, Texts.StatusOf(scene.Status));
        var title = new TextBlock { Text = scene.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var right = new TextBlock
        {
            Text = hits > 0 ? $"{hits}×" : TextStatistics.Format(scene.WordCount),
            FontSize = MatTokens.Type.FsXs,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0),
        }.Themed(hits > 0 ? "MatText.Muted" : "MatText.Faint");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 1) };
        grid.Children.Add(dot);
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        ToolTip.SetTip(grid, scene.Synopsis.Length > 0 ? scene.Synopsis : null);
        return grid;
    }

    private ContextMenu ChapterMenu(Chapter chapter) => new()
    {
        ItemsSource = new Control[]
        {
            MenuItem("Neue Szene in diesem Kapitel", () => AddScene(chapter.Id)),
            MenuItem("Neues Kapitel danach", () => AddChapter(chapter.Id)),
            MenuItem("Umbenennen", () =>
            {
                OpenChapter(chapter.Id);
                _inspector.Tabs.SelectedIndex = 1;
            }),
            new Separator(),
            MenuItem("Nach oben", () => MoveChapter(chapter.Id, -1)),
            MenuItem("Nach unten", () => MoveChapter(chapter.Id, 1)),
            new Separator(),
            MenuItem("Kapitel löschen …", () => _ = DeleteChapterAsync(chapter)),
        },
    };

    private ContextMenu SceneMenu(Scene scene)
    {
        var moveTo = new MenuItem { Header = "In Kapitel verschieben" };
        moveTo.ItemsSource = _outline.Where(chapter => chapter.Chapter.Id != scene.ChapterId && chapter.Chapter.Id != Guid.Empty)
            .Select(chapter => MenuItem(chapter.Chapter.Title, () => MoveSceneTo(scene.Id, chapter.Chapter.Id))).ToList();
        return new ContextMenu
        {
            ItemsSource = new Control[]
            {
                MenuItem("Neue Szene danach", () => AddScene(scene.ChapterId, scene.Id)),
                MenuItem("Umbenennen", () =>
                {
                    OpenScene(scene.Id);
                    ToggleInspector(true);
                    _inspector.Tabs.SelectedIndex = 0;
                    _inspector.TitleBox.Focus();
                    _inspector.TitleBox.SelectAll();
                }),
                new Separator(),
                MenuItem("Nach oben", () => MoveScene(scene, -1)),
                MenuItem("Nach unten", () => MoveScene(scene, 1)),
                moveTo,
                new Separator(),
                MenuItem("Szene löschen …", () => _ = DeleteSceneAsync(scene)),
            },
        };
    }

    private MenuItem MenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header, IsEnabled = !IsReadOnly };
        item.Click += (_, _) => action();
        return item;
    }

    private void OnTreeSelection()
    {
        if (_isSelecting || _tree.SelectedItem is not TreeViewItem { Tag: var tag })
        {
            return;
        }

        switch (tag)
        {
            case Scene scene when scene.Id != _scene?.Id:
                OpenScene(scene.Id);
                break;
            case Chapter chapter when chapter.Id != Guid.Empty && (_scene is not null || chapter.Id != _chapter?.Id):
                OpenChapter(chapter.Id);
                break;
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Up or Key.Down)
        {
            e.Handled = true;
            Move(e.Key == Key.Up ? -1 : 1);
        }
        else if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            _ = DeleteSelectedAsync();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var command = e.KeyModifiers.HasFlag(Ui.CommandKey.Modifier);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (!command)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.B when !shift:
                e.Handled = true;
                _editor.ToggleEmphasis("**");
                break;
            case Key.I when !shift:
                e.Handled = true;
                _editor.ToggleEmphasis("*");
                break;
            case Key.I when shift:
                e.Handled = true;
                ToggleInspector(!_inspectorPanel.IsVisible);
                break;
            case Key.F when !shift:
                e.Handled = true;
                _editor.OpenSearch();
                break;
            case Key.S:
                e.Handled = true;
                SaveNow();
                break;
            case Key.N when shift:
                e.Handled = true;
                AddChapter(_chapter?.Id);
                break;
            case Key.N:
                e.Handled = true;
                AddScene();
                break;
        }
    }

    private void SelectInTree(Guid id)
    {
        if (_tree.ItemsSource is not IEnumerable<TreeViewItem> chapters)
        {
            return;
        }

        foreach (var chapter in chapters)
        {
            var target = chapter.Tag is Chapter { } chapterTag && chapterTag.Id == id
                ? chapter
                : (chapter.ItemsSource as IEnumerable<TreeViewItem>)?.FirstOrDefault(item => item.Tag is Scene scene && scene.Id == id);
            if (target is null)
            {
                continue;
            }

            _isSelecting = true;
            try
            {
                if (target != chapter)
                {
                    chapter.IsExpanded = true;
                }

                _tree.SelectedItem = target;
                target.BringIntoView();
            }
            finally
            {
                _isSelecting = false;
            }

            return;
        }
    }

    private void LoadInspector()
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        _inspector.Load(_scene, _chapter, _elements, TimelineService.Tracks(projectId).Skip(1).ToList(), IsReadOnly);
        if (_chapter is not null && _outline.FirstOrDefault(chapter => chapter.Chapter.Id == _chapter.Id) is { } outline)
        {
            _inspector.ShowChapterNumbers(outline.Scenes.Count, outline.WordCount);
        }

        RefreshDetected();
    }

    /// <summary>The elements the text names (for the inspector's "Im Text erkannt").</summary>
    private void RefreshDetected()
    {
        if (_scene is null)
        {
            _inspector.ShowDetected([]);
            return;
        }

        var text = _editor.Text;
        var named = _elements.Where(element => element.Kind is ElementKind.Character or ElementKind.Place
                                               && ManuscriptService.NamesOf(element).Any(name => ContainsWord(text, name))).ToList();
        _inspector.ShowDetected(named);
    }

    private static bool ContainsWord(string text, string word)
    {
        for (var index = text.IndexOf(word, StringComparison.Ordinal); index >= 0; index = text.IndexOf(word, index + 1, StringComparison.Ordinal))
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var after = index + word.Length >= text.Length || !char.IsLetterOrDigit(text[index + word.Length]);
            if (before && after)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The numbers of the status bar: the scene as it is typed, the chapter and the book with it, today's words of the goal.</summary>
    private void RefreshNumbers()
    {
        if (_project is null)
        {
            return;
        }

        var sceneWords = _scene is null ? 0 : TextStatistics.CountWords(_editor.Text);
        var unsaved = _scene is null ? 0 : sceneWords - _savedWordsOfScene;
        var chapter = _chapter is null ? null : _outline.FirstOrDefault(candidate => candidate.Chapter.Id == _chapter.Id);
        var chapterWords = (chapter?.WordCount ?? 0) + unsaved;
        var bookWords = _outline.Sum(candidate => candidate.WordCount) + unsaved;
        var today = GoalService.Today(_project.Id) + unsaved;

        _sceneWords.IsVisible = _scene is not null;
        _sceneWords.Text = _scene is { TargetWords: > 0 } target ? $"Szene: {TextStatistics.Format(sceneWords)} / {TextStatistics.Format(target.TargetWords)}" : $"Szene: {Texts.Words(sceneWords)}";
        _chapterWords.Text = $"Kapitel: {TextStatistics.Format(chapterWords)}";
        _bookWords.Text = _project.TargetWords > 0 ? $"Buch: {TextStatistics.Format(bookWords)} / {TextStatistics.Format(_project.TargetWords)}" : $"Buch: {TextStatistics.Format(bookWords)}";
        _todayWords.Text = _project.DailyGoal > 0 ? $"Heute: {TextStatistics.Format(Math.Max(0, today))} / {TextStatistics.Format(_project.DailyGoal)}" : $"Heute: {TextStatistics.Format(Math.Max(0, today))}";
        _todayProgress.IsVisible = _project.DailyGoal > 0;
        _todayProgress.Value = _project.DailyGoal > 0 ? Math.Clamp(Math.Max(0, today) / (double)_project.DailyGoal, 0, 1) : 0;
        ToolTip.SetTip(_todayWords, _project.DailyGoal > 0 && today >= _project.DailyGoal ? "Tagesziel erreicht!" : "Netto geschriebene Wörter heute (alle Geräte)");
        var minutes = Math.Max(1, (int)Math.Round(sceneWords / 230.0));
        _readingTime.Text = _scene is null ? "" : $"Lesezeit ca. {minutes} Min.";
        _readingTime.IsVisible = _scene is not null && !_isFocusMode;
        _position.IsVisible = _scene is not null && !_isFocusMode;
        if (!_isDirty)
        {
            _saveState.Text = _scene is null ? "" : IsReadOnly ? "Schreibgeschützt" : "Gespeichert";
        }

        RefreshDetected();
    }

    /// <summary>The style findings of the scene in the text (the kinds chosen under Analyse), when the setting is on.</summary>
    private void RefreshStyleMarks()
    {
        var settings = SettingsService.Get();
        if (!settings.MarkStyleWhileWriting || _scene is null)
        {
            _editor.SetFindings([]);
            return;
        }

        var chosen = settings.MarkedFindings.Count == 0 ? null : settings.MarkedFindings.ToHashSet();
        var findings = StyleAnalyzer.Analyze(_editor.Text).Findings.Where(finding => chosen is null || chosen.Contains(finding.Kind.ToString())).ToList();
        _editor.SetFindings(findings);
    }

    private void ShowArchivedNote()
    {
        if (_project is { IsArchived: true })
        {
            _message.Show($"„{_project.Title}“ ist archiviert: lesen, exportieren und analysieren geht, ändern nicht. Den Status änderst du unter Projekte › Bearbeiten.", InfoSeverity.Info);
        }
    }

    private void UpdateActions()
    {
        var writable = !IsReadOnly;
        _addChapter.IsEnabled = writable && _projectId is not null;
        _addScene.IsEnabled = writable && _outline.Any(chapter => chapter.Chapter.Id != Guid.Empty);
        _moveUp.IsEnabled = _moveDown.IsEnabled = _delete.IsEnabled = writable && (_scene is not null || _chapter is not null);
        foreach (var button in new Control[] { _bold, _italic, _separator, _split })
        {
            button.IsEnabled = writable && _scene is not null;
        }
    }

    private void ReloadCurrentScene()
    {
        if (_scene is { } scene && ManuscriptService.GetScene(scene.Id) is { } stored)
        {
            _scene = stored;
            _baseText = stored.Text;
            _savedWordsOfScene = stored.WordCount;
            _isDirty = false;
            _editor.Replace(stored.Text);
        }

        RefreshOutline();
    }

    // ---- Actions ---------------------------------------------------------------------------------------------------

    private void AddChapter(Guid? after = null)
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        Run(() =>
        {
            SaveNow();
            var (_, scene) = ManuscriptService.AddChapter(projectId, afterChapterId: after ?? _chapter?.Id);
            RefreshOutline();
            OpenScene(scene.Id);
        });
    }

    private void AddScene(Guid? chapterId = null, Guid? after = null)
    {
        var chapter = chapterId ?? _chapter?.Id ?? _outline.LastOrDefault(candidate => candidate.Chapter.Id != Guid.Empty)?.Chapter.Id;
        if (chapter is not { } id || id == Guid.Empty)
        {
            return;
        }

        Run(() =>
        {
            SaveNow();
            var scene = ManuscriptService.AddScene(id, afterSceneId: after ?? (_scene?.ChapterId == id ? _scene.Id : null));
            RefreshOutline();
            OpenScene(scene.Id);
        });
    }

    private void Move(int direction)
    {
        if (_scene is { } scene)
        {
            MoveScene(scene, direction);
        }
        else if (_chapter is { } chapter)
        {
            MoveChapter(chapter.Id, direction);
        }
    }

    private void MoveScene(Scene scene, int direction) => Run(() =>
    {
        SaveNow();
        var chapters = _outline.Where(chapter => chapter.Chapter.Id != Guid.Empty).ToList();
        var chapterIndex = chapters.FindIndex(chapter => chapter.Chapter.Id == scene.ChapterId);
        if (chapterIndex < 0)
        {
            return;
        }

        var siblings = chapters[chapterIndex].Scenes.ToList();
        var index = siblings.FindIndex(candidate => candidate.Id == scene.Id) + direction;
        if (index >= 0 && index < siblings.Count)
        {
            ManuscriptService.MoveScene(scene.Id, scene.ChapterId, index);
        }
        else if (direction < 0 && chapterIndex > 0)
        {
            // over the top of its chapter: to the end of the chapter before
            ManuscriptService.MoveScene(scene.Id, chapters[chapterIndex - 1].Chapter.Id, chapters[chapterIndex - 1].Scenes.Count);
        }
        else if (direction > 0 && chapterIndex < chapters.Count - 1)
        {
            ManuscriptService.MoveScene(scene.Id, chapters[chapterIndex + 1].Chapter.Id, 0);
        }

        RefreshOutline();
        SelectInTree(scene.Id);
    });

    private void MoveSceneTo(Guid sceneId, Guid chapterId) => Run(() =>
    {
        SaveNow();
        var target = _outline.First(chapter => chapter.Chapter.Id == chapterId);
        ManuscriptService.MoveScene(sceneId, chapterId, target.Scenes.Count);
        RefreshOutline();
        OpenScene(sceneId);
    });

    private void MoveChapter(Guid chapterId, int direction) => Run(() =>
    {
        var chapters = _outline.Where(chapter => chapter.Chapter.Id != Guid.Empty).ToList();
        var index = chapters.FindIndex(chapter => chapter.Chapter.Id == chapterId) + direction;
        if (index < 0 || index >= chapters.Count)
        {
            return;
        }

        ManuscriptService.MoveChapter(chapterId, index);
        RefreshOutline();
        SelectInTree(chapterId);
    });

    private void SplitScene()
    {
        if (_scene is not { } scene)
        {
            return;
        }

        Run(() =>
        {
            SaveNow();
            var tail = ManuscriptService.SplitScene(scene.Id, _editor.CaretOffset);
            ReloadCurrentScene();
            OpenScene(tail.Id);
            _message.Show($"Die Szene wurde am Cursor geteilt: Der Rest steht jetzt in „{tail.Title}“.", InfoSeverity.Success);
        });
    }

    private async Task DeleteSelectedAsync()
    {
        if (_scene is { } scene)
        {
            await DeleteSceneAsync(scene);
        }
        else if (_chapter is { } chapter)
        {
            await DeleteChapterAsync(chapter);
        }
    }

    private async Task DeleteSceneAsync(Scene scene)
    {
        var words = scene.Id == _scene?.Id ? TextStatistics.CountWords(_editor.Text) : scene.WordCount;
        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), "Szene löschen?",
                $"„{scene.Title}“ mit {Texts.Words(words)} wird gelöscht – mit der Cloud auf all deinen Computern. Eine Sicherung hast du unter Einstellungen › Sicherung.",
                "Löschen", isDestructive: true))
        {
            return;
        }

        Run(() =>
        {
            if (scene.Id == _scene?.Id)
            {
                _isDirty = false;
                _saveTimer.Stop();
            }

            var next = NeighbourOf(scene);
            ManuscriptService.DeleteScene(scene.Id);
            _scene = null;
            RefreshOutline();
            if (next is { } id)
            {
                OpenScene(id);
            }
            else if (_outline.FirstOrDefault(chapter => chapter.Chapter.Id == scene.ChapterId) is { } chapter)
            {
                OpenChapter(chapter.Chapter.Id);
            }
        });
    }

    private async Task DeleteChapterAsync(Chapter chapter)
    {
        var outline = _outline.FirstOrDefault(candidate => candidate.Chapter.Id == chapter.Id);
        var scenes = outline?.Scenes.Count ?? 0;
        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), "Kapitel löschen?",
                $"„{chapter.Title}“ mit {scenes} {(scenes == 1 ? "Szene" : "Szenen")} und {Texts.Words(outline?.WordCount ?? 0)} wird gelöscht – mit der Cloud auf all deinen Computern.",
                "Löschen", isDestructive: true))
        {
            return;
        }

        Run(() =>
        {
            if (_scene?.ChapterId == chapter.Id)
            {
                _isDirty = false;
                _scene = null;
            }

            ManuscriptService.DeleteChapter(chapter.Id);
            _chapter = null;
            RefreshOutline();
            if (_outline.SelectMany(candidate => candidate.Scenes).FirstOrDefault() is { } first)
            {
                OpenScene(first.Id);
            }
            else if (_outline.FirstOrDefault() is { } remaining)
            {
                OpenChapter(remaining.Chapter.Id);
            }
            else
            {
                _editor.Load("", isReadOnly: true);
                _chapterView.IsVisible = false;
                UpdateActions();
            }
        });
    }

    /// <summary>The scene to show after deleting one: the next in its chapter, else the one before.</summary>
    private Guid? NeighbourOf(Scene scene)
    {
        var siblings = _outline.FirstOrDefault(chapter => chapter.Chapter.Id == scene.ChapterId)?.Scenes.ToList() ?? [];
        var index = siblings.FindIndex(candidate => candidate.Id == scene.Id);
        if (index < 0)
        {
            return null;
        }

        return index + 1 < siblings.Count ? siblings[index + 1].Id : index > 0 ? siblings[index - 1].Id : null;
    }

    /// <summary>Runs an action of the business layer; its message shows above the text.</summary>
    private void Run(Action action)
    {
        try
        {
            _message.Hide();
            action();
            ShowArchivedNote();
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }
}
