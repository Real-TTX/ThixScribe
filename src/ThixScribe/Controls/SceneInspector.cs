using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MatDesktop;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>
/// The panel at the right of the manuscript: tab "Szene" (title, status, point of view, the characters as chips, the place, the story time,
/// the plot line, the word goal, synopsis and notes – and the elements the text names that are not linked yet) and tab "Kapitel" (title and
/// synopsis of the chapter). Every change is saved by itself a moment later (ManuscriptService checks it; an error shows at its field).
/// </summary>
public sealed class SceneInspector : UserControl
{
    private readonly TabControl _tabs = new();
    private readonly TabItem _sceneTab;
    private readonly TabItem _chapterTab;
    private readonly InfoBar _message = new();
    private readonly TextBox _title = new();
    private readonly ComboBox _status = new() { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = Enum.GetValues<SceneStatus>().Select(Texts.StatusOf).ToList() };
    private readonly ComboBox _pov = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly WrapPanel _characters = new() { Orientation = Orientation.Horizontal };
    private readonly ComboBox _place = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _storyTime = new() { Watermark = T("z. B. Tag 3, abends", "e.g. day 3, evening") };
    private readonly AutoCompleteBox _plotLine = new() { FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0, Watermark = T("Haupthandlung", "Main plot") };
    private readonly NumericUpDown _targetWords = new() { Minimum = 0, Maximum = 200_000, Increment = 250, FormatString = "N0" };
    private readonly TextBox _synopsis = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90 };
    private readonly TextBox _notes = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90 };
    private readonly StackPanel _detected = new() { Spacing = 6 };
    private readonly Control _detectedBox;
    private readonly TextBox _chapterTitle = new();
    private readonly TextBox _chapterSynopsis = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140 };
    private readonly TextBlock _chapterNumbers = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private IReadOnlyList<StoryElement> _elements = [];
    private IReadOnlyList<StoryElement> _named = [];
    private readonly HashSet<Guid> _chosenCharacters = [];
    private Scene? _scene;
    private Chapter? _chapter;
    private bool _isLoading;
    private bool _sceneChanged;
    private bool _chapterChanged;

    public SceneInspector()
    {
        AutomationProperties.SetName(_status, "Status");
        AutomationProperties.SetName(_pov, T("Sichtweise", "Point of view"));
        AutomationProperties.SetName(_place, T("Ort", "Place"));
        _detectedBox = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 4, 0, 12),
            Children = { new TextBlock { Text = T("Im Text erkannt, noch nicht verknüpft", "Found in the text, not linked yet") }.Themed("MatText.FieldLabel"), _detected },
        };

        var scene = new StackPanel
        {
            Margin = new Thickness(0, 10, 4, 12),
            Children =
            {
                Field(T("Titel", "Title"), _title, nameof(SceneDetails.Title)),
                Field("Status", _status, nameof(SceneDetails.Status)),
                Field(T("Sichtweise", "Point of view"), _pov, nameof(SceneDetails.PovId), T("Aus wessen Perspektive wird erzählt?", "From whose point of view is it told?")),
                Field(T("Figuren", "Characters"), _characters, nameof(SceneDetails.CharacterIds), T("Klicke an, wer in der Szene vorkommt.", "Click who appears in the scene.")),
                _detectedBox,
                Field(T("Ort", "Place"), _place, nameof(SceneDetails.PlaceId)),
                Field(T("Zeit in der Geschichte", "Time in the story"), _storyTime, nameof(SceneDetails.StoryTime)),
                Field(T("Handlungsstrang", "Plot line"), _plotLine, nameof(SceneDetails.PlotLine)),
                Field(T("Wortziel der Szene", "Word goal of the scene"), _targetWords, nameof(SceneDetails.TargetWords)),
                Field(T("Zusammenfassung", "Summary"), _synopsis, nameof(SceneDetails.Synopsis), T("Was passiert? Ein, zwei Sätze für den Überblick.", "What happens? A sentence or two for the overview.")),
                Field(T("Notizen", "Notes"), _notes, nameof(SceneDetails.Notes)),
            },
        };
        var chapter = new StackPanel
        {
            Margin = new Thickness(0, 10, 4, 12),
            Children =
            {
                Field(T("Titel des Kapitels", "Chapter title"), _chapterTitle, "ChapterTitle"),
                Field(T("Zusammenfassung", "Summary"), _chapterSynopsis, "ChapterSynopsis", T("Worum geht es in diesem Kapitel?", "What is this chapter about?")),
                _chapterNumbers.Themed("MatText.Muted"),
            },
        };
        _sceneTab = new TabItem { Header = T("Szene", "Scene"), Content = new ScrollViewer { Content = scene, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        _chapterTab = new TabItem { Header = T("Kapitel", "Chapter"), Content = new ScrollViewer { Content = chapter, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        _tabs.ItemsSource = new[] { _sceneTab, _chapterTab };

        foreach (var box in new[] { _title, _storyTime, _synopsis, _notes })
        {
            box.TextChanged += (_, _) => SceneChanged();
        }

        _plotLine.TextChanged += (_, _) => SceneChanged();
        _status.SelectionChanged += (_, _) => SceneChanged();
        _pov.SelectionChanged += (_, _) => SceneChanged();
        _place.SelectionChanged += (_, _) => SceneChanged();
        _targetWords.ValueChanged += (_, _) => SceneChanged();
        _chapterTitle.TextChanged += (_, _) => ChapterChanged();
        _chapterSynopsis.TextChanged += (_, _) => ChapterChanged();
        _saveTimer.Tick += (_, _) => SaveNow();

        var dock = new DockPanel();
        DockPanel.SetDock(_message, Dock.Top);
        dock.Children.Add(_message);
        dock.Children.Add(_tabs);
        Content = dock;
    }

    public TextBox TitleBox => _title;

    public TabControl Tabs => _tabs;

    /// <summary>Shows a scene (and its chapter) or a chapter alone; the elements are those of the project (for the choices).</summary>
    public void Load(Scene? scene, Chapter? chapter, IReadOnlyList<StoryElement> elements, IReadOnlyList<string> plotLines, bool isReadOnly)
    {
        SaveNow();
        _isLoading = true;
        try
        {
            _scene = scene;
            _chapter = chapter;
            _elements = elements;
            _message.Hide();
            FormErrors.ShowError(this, null, "");
            _sceneTab.IsVisible = scene is not null;
            _tabs.SelectedItem = scene is null ? _chapterTab : _tabs.SelectedItem ?? _sceneTab;
            if (scene is null && _tabs.SelectedItem == _sceneTab)
            {
                _tabs.SelectedItem = _chapterTab;
            }

            var characters = elements.Where(element => element.Kind == ElementKind.Character).ToList();
            var places = elements.Where(element => element.Kind == ElementKind.Place).ToList();
            _pov.ItemsSource = new List<string> { "—" }.Concat(characters.Select(element => element.Name)).ToList();
            _place.ItemsSource = new List<string> { "—" }.Concat(places.Select(element => element.Name)).ToList();
            _plotLine.ItemsSource = plotLines;
            if (scene is not null)
            {
                _title.Text = scene.Title;
                _status.SelectedIndex = (int)scene.Status;
                _pov.SelectedIndex = scene.PovId is { } pov ? characters.FindIndex(element => element.Id == pov) + 1 : 0;
                _place.SelectedIndex = scene.PlaceId is { } place ? places.FindIndex(element => element.Id == place) + 1 : 0;
                _storyTime.Text = scene.StoryTime;
                _plotLine.Text = scene.PlotLine;
                _targetWords.Value = scene.TargetWords;
                _synopsis.Text = scene.Synopsis;
                _notes.Text = scene.Notes;
                _chosenCharacters.Clear();
                _chosenCharacters.UnionWith(scene.CharacterIds);
                BuildCharacterChips(characters);
            }

            _chapterTitle.Text = chapter?.Title ?? "";
            _chapterSynopsis.Text = chapter?.Synopsis ?? "";
            _chapterTab.IsVisible = chapter is not null && chapter.Id != Guid.Empty;
            foreach (var control in new Control[] { _title, _status, _pov, _characters, _place, _storyTime, _plotLine, _targetWords, _synopsis, _notes, _chapterTitle, _chapterSynopsis, _detected })
            {
                control.IsEnabled = !isReadOnly;
            }
        }
        finally
        {
            _isLoading = false;
            _sceneChanged = _chapterChanged = false;
        }
    }

    /// <summary>The words of the chapter for the tab "Kapitel".</summary>
    public void ShowChapterNumbers(int scenes, int words) =>
        _chapterNumbers.Text = (scenes == 1 ? T("1 Szene", "1 scene") : F("{0} Szenen", "{0} scenes", scenes)) + $" · {Texts.Words(words)}";

    /// <summary>The elements the text of the scene names that the scene does not link yet: one click links them.</summary>
    public void ShowDetected(IReadOnlyList<StoryElement> named)
    {
        _named = named;
        _detected.Children.Clear();
        var missing = named.Where(element => _scene is not null
                                             && ((element.Kind == ElementKind.Character && !_chosenCharacters.Contains(element.Id))
                                                 || (element.Kind == ElementKind.Place && _scene.PlaceId is null))).ToList();
        foreach (var element in missing)
        {
            var add = new Button { Content = new IconLabel { Icon = ElementFields.IconOf(element.Kind), Text = element.Name }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Ghost");
            ToolTip.SetTip(add, element.Kind == ElementKind.Place ? T("Als Ort der Szene setzen", "Set as the place of the scene") : T("Zu den Figuren der Szene", "Add to the characters of the scene"));
            add.Click += (_, _) => Link(element);
            _detected.Children.Add(add);
        }

        _detectedBox.IsVisible = missing.Count > 0;
    }

    /// <summary>Saves what changed (the timer, leaving the scene).</summary>
    public void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            if (_sceneChanged && _scene is not null)
            {
                _sceneChanged = false;
                _scene = ManuscriptService.UpdateDetails(_scene.Id, CurrentDetails());
                FormErrors.ShowError(this, null, "");
            }

            if (_chapterChanged && _chapter is { } chapter && chapter.Id != Guid.Empty)
            {
                _chapterChanged = false;
                _chapter = ManuscriptService.UpdateChapter(chapter.Id, _chapterTitle.Text ?? "", _chapterSynopsis.Text ?? "");
                FormErrors.ShowError(this, null, "");
            }

            _message.Hide();
        }
        catch (BusinessException exception)
        {
            var field = exception.Field == "Title" && _tabs.SelectedItem == _chapterTab ? "ChapterTitle" : exception.Field;
            if (!FormErrors.ShowError(this, field, exception.Message))
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        }
    }

    private SceneDetails CurrentDetails()
    {
        var characters = _elements.Where(element => element.Kind == ElementKind.Character).ToList();
        var places = _elements.Where(element => element.Kind == ElementKind.Place).ToList();
        return new SceneDetails(
            _title.Text ?? "",
            (SceneStatus)Math.Max(0, _status.SelectedIndex),
            _pov.SelectedIndex > 0 ? characters[_pov.SelectedIndex - 1].Id : null,
            _chosenCharacters.ToList(),
            _place.SelectedIndex > 0 ? places[_place.SelectedIndex - 1].Id : null,
            _storyTime.Text ?? "",
            _plotLine.Text ?? "",
            _synopsis.Text ?? "",
            _notes.Text ?? "",
            (int)(_targetWords.Value ?? 0));
    }

    private void Link(StoryElement element)
    {
        if (element.Kind == ElementKind.Place)
        {
            var places = _elements.Where(candidate => candidate.Kind == ElementKind.Place).ToList();
            _place.SelectedIndex = places.FindIndex(candidate => candidate.Id == element.Id) + 1;
        }
        else
        {
            _chosenCharacters.Add(element.Id);
            BuildCharacterChips(_elements.Where(candidate => candidate.Kind == ElementKind.Character).ToList());
            SceneChanged();
        }

        SaveNow();
        ShowDetected(_named);
    }

    /// <summary>The characters of the project as chips: chosen ones in the accent.</summary>
    private void BuildCharacterChips(IReadOnlyList<StoryElement> characters)
    {
        _characters.Children.Clear();
        if (characters.Count == 0)
        {
            _characters.Children.Add(new TextBlock { Text = T("Noch keine Figuren – lege sie unter „Figuren & Welt“ an.", "No characters yet – add them under “Characters & world”."), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"));
            return;
        }

        foreach (var character in characters)
        {
            var chip = new ToggleButton
            {
                Content = character.Name,
                IsChecked = _chosenCharacters.Contains(character.Id),
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 3),
            };
            chip.Use(ToggleButton.CornerRadiusProperty, "Mat.RadiusPill");
            AutomationProperties.SetName(chip, character.Name);
            var id = character.Id;
            chip.IsCheckedChanged += (_, _) =>
            {
                if (_isLoading)
                {
                    return;
                }

                if (chip.IsChecked == true)
                {
                    _chosenCharacters.Add(id);
                }
                else
                {
                    _chosenCharacters.Remove(id);
                }

                SceneChanged();
            };
            _characters.Children.Add(chip);
        }
    }

    private void SceneChanged()
    {
        if (_isLoading)
        {
            return;
        }

        _sceneChanged = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void ChapterChanged()
    {
        if (_isLoading)
        {
            return;
        }

        _chapterChanged = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private static MatFormField Field(string label, Control content, string field, string? hint = null)
    {
        var formField = new MatFormField { Label = label, Hint = hint, Content = content };
        FormErrors.SetField(formField, field);
        return formField;
    }
}
