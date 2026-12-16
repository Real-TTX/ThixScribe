using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>
/// "Analyse": the style analysis of the manuscript, a chapter or a scene (toolbar: scope, Analysieren). The numbers as tiles (words,
/// sentences, sentence length, readability, dialogue, variety, standard pages, reading time) and tabs: "Hinweise" (the findings with
/// search, kind and sort above, "Im Manuskript zeigen" below), "Kapitel" (words and readability per chapter), "Häufige Wörter" and "Beim
/// Schreiben markieren" (what the editor underlines). The analysis runs in the background when the page is shown for another project or
/// after the text changed, and on demand – never on every keystroke. The analysis points, the author decides.
/// </summary>
public sealed class AnalysisPage : UserControl, IProjectPage
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private readonly ContentControl _body = new();
    private readonly Control _projectView;
    private readonly Control _noProjectView;
    private readonly ComboBox _scope = new() { MinWidth = 280 };
    private readonly Button _analyzeButton = new();
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Width = 140, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
    private readonly InfoBar _message = new();
    private readonly Grid _results = new() { RowDefinitions = new RowDefinitions("Auto,*") };
    private readonly TilePanel _tiles = new() { MinTileWidth = 150, Margin = new Thickness(0, 0, 0, 6) };
    private readonly StatTile _words = new("file-text", T("Wörter", "Words"), compact: true);
    private readonly StatTile _sentences = new("list", T("Sätze", "Sentences"), compact: true);
    private readonly StatTile _averageSentence = new("activity", T("Ø Satzlänge", "Ø sentence length"), compact: true);
    private readonly StatTile _longestSentence = new("arrow-right", T("Längster Satz", "Longest sentence"), compact: true);
    private readonly StatTile _readability = new("eye", T("Lesbarkeit", "Readability"), compact: true);
    private readonly StatTile _dialogue = new("message-square", T("Dialoganteil", "Dialogue"), compact: true);
    private readonly StatTile _variety = new("sparkles", T("Wortvielfalt", "Word variety"), compact: true);
    private readonly StatTile _pages = new("file", T("Normseiten", "Standard pages"), compact: true);
    private readonly StatTile _readingTime = new("clock", T("Lesezeit", "Reading time"), compact: true);
    private readonly TabControl _tabs = new();
    private readonly TabItem _findingsTab = new();
    private readonly TextBlock _findingsHeader = new() { Text = T("Hinweise", "Findings") };
    private readonly TextBox _search = new() { Width = 220, Watermark = T("Hinweise durchsuchen", "Search findings") };
    private readonly ComboBox _kindFilter = new() { MinWidth = 200 };
    private readonly ComboBox _sort = new() { MinWidth = 210, ItemsSource = new[] { T("Nach Stelle im Manuskript", "By place in the manuscript"), T("Nach Art", "By kind") }, SelectedIndex = 0 };
    private readonly ListBox _findings = new();
    private readonly TextBlock _findingsEmpty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _count = new();
    private readonly Button _showButton = new();
    private readonly BarList _chapterWords = new();
    private readonly BarList _chapterReadability = new() { Maximum = 100 };
    private readonly BarList _frequentWords = new() { MaxLabelWidth = 200 };
    private readonly TextBlock _frequentEmpty = new() { Text = T("Noch kein Text – hier stehen später die Wörter, die du am häufigsten benutzt.", "No text yet – the words you use most often will be listed here later.") };
    private readonly ToggleSwitch _markSwitch = new() { OnContent = "", OffContent = "" };
    private readonly List<(FindingKind Kind, CheckBox Box)> _kindBoxes = [];
    private readonly InfoBar _markMessage = new();
    private List<FindingRow> _rows = [];
    private Guid? _projectId;
    private volatile bool _isStale = true;
    private bool _isLoadingScope;
    private bool _isLoadingSettings;
    private int _refreshPosted;
    private int _run;
    private string _stand = "";

    public AnalysisPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _projectView = BuildProjectView();
        _noProjectView = BuildNoProjectView();

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = T("Analyse", "Analysis"), Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = T("Wie dein Text gebaut ist: Satzlängen, Lesbarkeit, Wiederholungen, Füllwörter und mehr. Die Analyse zeigt auf Stellen – ob du etwas änderst, entscheidest du.",
                "How your text is built: sentence lengths, readability, repetitions, filler words and more. The analysis points to places – whether you change anything is up to you."),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left,
        }.Themed("MatText.Muted");
        Grid.SetRow(intro, 1);
        page.Children.Add(intro);
        Grid.SetRow(_body, 2);
        page.Children.Add(_body);
        Content = page;
        _body.Content = _noProjectView;

        DataEvents.Changed += (_, change) =>
        {
            if (change.ProjectId != _projectId || change.Kind is not (EntityKind.Scene or EntityKind.Chapter))
            {
                return;
            }

            // stale at once (the page may be shown before the posted refresh runs); the scopes and the hint once per burst of changes
            _isStale = true;
            if (Interlocked.Exchange(ref _refreshPosted, 1) == 0)
            {
                Ui.Post(OnTextChanged);
            }
        };
        SettingsService.Changed += (_, _) => Ui.Post(LoadSettings);
        LoadSettings();
    }

    public Guid? ProjectId => _projectId;

    /// <summary>The analysis runs in the background.</summary>
    public bool IsAnalyzing { get; private set; }

    /// <summary>The last analysis (null before the first).</summary>
    public ManuscriptReport? Report { get; private set; }

    public ComboBox Scope => _scope;

    public Button AnalyzeButton => _analyzeButton;

    public TabControl Tabs => _tabs;

    public ListBox Findings => _findings;

    public TextBox Search => _search;

    public ComboBox KindFilter => _kindFilter;

    public ComboBox Sort => _sort;

    public Button ShowInManuscriptButton => _showButton;

    public TextBlock Count => _count;

    public TilePanel Tiles => _tiles;

    public BarList ChapterWords => _chapterWords;

    public BarList FrequentWords => _frequentWords;

    public ToggleSwitch MarkSwitch => _markSwitch;

    public IReadOnlyList<(FindingKind Kind, CheckBox Box)> KindBoxes => _kindBoxes;

    public InfoBar MarkMessage => _markMessage;

    public void ShowProject(Guid? projectId)
    {
        var changed = projectId != _projectId;
        _projectId = projectId;
        LoadSettings();
        if (projectId is null)
        {
            _body.Content = _noProjectView;
            return;
        }

        _body.Content = _projectView;
        if (changed)
        {
            _run++;
            Report = null;
            _message.Hide();
            ShowReport(null, []);
        }

        LoadScopes(resetToWhole: changed);
        if (changed || _isStale || Report is null)
        {
            _ = AnalyzeAsync();
        }
        else
        {
            UpdateState();
        }
    }

    /// <summary>Opens the place of the chosen finding in the manuscript.</summary>
    public void ShowSelectedInManuscript()
    {
        if (_findings.SelectedItem is FindingRow row && _projectId is { } projectId)
        {
            (Ui.WindowOf(this) as MainWindow)?.ShowManuscript(projectId, row.Finding.SceneId, row.Finding.Finding.Start, row.Finding.Finding.Length);
        }
    }

    // ---- Building ------------------------------------------------------------------------------------------------

    private Control BuildProjectView()
    {
        _scope.ItemTemplate = new FuncDataTemplate<AnalysisScope>((scope, _) => scope is null ? new Panel() : new TextBlock
        {
            Text = scope.Title,
            Margin = new Thickness(scope.SceneId is null ? 0 : 16, 0, 0, 0),
            FontWeight = scope.ChapterId is not null && scope.SceneId is null ? FontWeight.SemiBold : FontWeight.Normal,
        });
        _scope.SelectionBoxItemTemplate = new FuncDataTemplate<AnalysisScope>((scope, _) => new TextBlock { Text = scope?.FullTitle ?? "", TextTrimming = TextTrimming.CharacterEllipsis });
        AutomationProperties.SetName(_scope, T("Umfang der Analyse", "Scope of the analysis"));
        _scope.SelectionChanged += (_, _) =>
        {
            if (!_isLoadingScope && _projectId is not null)
            {
                _ = AnalyzeAsync();
            }
        };
        _analyzeButton.Content = new IconLabel { Icon = "activity", Text = T("Analysieren", "Analyze") };
        _analyzeButton.Themed("MatButton.Primary");
        _analyzeButton.Click += (_, _) => _ = AnalyzeAsync();
        _progress.Themed("MatProgress");
        _state.Themed("MatText.Muted");
        _state.TextWrapping = TextWrapping.NoWrap;
        _state.TextTrimming = TextTrimming.CharacterEllipsis;

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { _scope, _analyzeButton, _progress, _state })
        {
            control.Margin = new Thickness(0, 0, 12, 6);
            toolbar.Children.Add(control);
        }

        _tiles.Children.AddRange([_words, _sentences, _averageSentence, _longestSentence, _readability, _dialogue, _variety, _pages, _readingTime]);
        ShowNumbers(null);

        _findingsTab.Header = _findingsHeader;
        _findingsTab.Content = BuildFindings();
        _tabs.ItemsSource = new[]
        {
            _findingsTab,
            new TabItem { Header = T("Kapitel", "Chapters"), Content = BuildChapters() },
            new TabItem { Header = T("Häufige Wörter", "Frequent words"), Content = BuildFrequentWords() },
            new TabItem { Header = T("Beim Schreiben markieren", "Mark while writing"), Content = BuildMarking() },
        };
        _tabs.SelectedIndex = 0;

        Grid.SetRow(_tiles, 0);
        _results.Children.Add(_tiles);
        Grid.SetRow(_tabs, 1);
        _results.Children.Add(_tabs);

        var view = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        view.Children.Add(toolbar);
        Grid.SetRow(_message, 1);
        view.Children.Add(_message);
        Grid.SetRow(_results, 2);
        view.Children.Add(_results);
        return view;
    }

    private Control BuildNoProjectView()
    {
        var button = new Button { Content = new IconLabel { Icon = "book", Text = T("Zu den Projekten", "To the projects") }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Primary");
        button.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = T("Öffne zuerst ein Projekt – dann zeigt die Analyse, wie sein Text gebaut ist.", "Open a project first – then the analysis shows how its text is built.") }.Themed("MatText.Muted"),
                button,
            },
        };
    }

    private Control BuildFindings()
    {
        _search.Theme = Ui.Theme("MatSearchBox");
        AutomationProperties.SetName(_search, T("Hinweise durchsuchen", "Search findings"));
        AutomationProperties.SetName(_kindFilter, T("Art der Hinweise", "Kind of findings"));
        AutomationProperties.SetName(_sort, T("Sortierung", "Sort order"));
        _search.TextChanged += (_, _) => RefreshFindings();
        _kindFilter.SelectionChanged += (_, _) => RefreshFindings();
        _sort.SelectionChanged += (_, _) => RefreshFindings();
        _kindFilter.ItemTemplate = new FuncDataTemplate<KindChoice>((choice, _) => new TextBlock { Text = choice?.Label ?? "" });

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var control in new Control[] { _search, _kindFilter, _sort })
        {
            control.Margin = new Thickness(0, 0, 10, 6);
            toolbar.Children.Add(control);
        }

        _findings.Theme = Ui.Theme("MatList");
        _findings.ItemContainerTheme = Ui.Theme("MatCardRow");
        _findings.ItemTemplate = new FuncDataTemplate<FindingRow>((row, _) => row is null ? new Panel() : Row(row), supportsRecycling: false);
        AutomationProperties.SetName(_findings, T("Hinweise", "Findings"));
        _findings.SelectionChanged += (_, _) => UpdateActions();
        _findings.DoubleTapped += (_, _) => ShowSelectedInManuscript();
        // ListBox handles Enter itself: listen to handled events too
        _findings.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                ShowSelectedInManuscript();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        _findingsEmpty.Themed("MatText.Muted");

        _showButton.Content = new IconLabel { Icon = "file-text", Text = T("Im Manuskript zeigen", "Show in the manuscript") };
        _showButton.Themed("MatButton.Primary");
        _showButton.Click += (_, _) => ShowSelectedInManuscript();
        var actions = new ActionBar { Children = { _showButton } };
        _count.Themed("MatText.Muted");
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(actions);
        Grid.SetColumn(_count, 1);
        bottom.Children.Add(_count);

        var view = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        view.Children.Add(toolbar);
        var list = new Panel { Children = { _findings, _findingsEmpty } };
        Grid.SetRow(list, 1);
        view.Children.Add(list);
        Grid.SetRow(bottom, 2);
        view.Children.Add(bottom);
        return view;
    }

    private Control BuildChapters()
    {
        var cards = new TilePanel { MinTileWidth = 340, Spacing = 16 };
        cards.Children.Add(Card(T("Wörter je Kapitel", "Words per chapter"), T("Wie lang die Kapitel sind – in der Reihenfolge des Manuskripts.", "How long the chapters are – in the order of the manuscript."), _chapterWords));
        cards.Children.Add(Card(T("Lesbarkeit je Kapitel", "Readability per chapter"),
            T("Flesch-Wert von 0 (sehr schwer) bis 100 (sehr leicht); Romane liegen oft zwischen 60 und 80.", "Flesch score from 0 (very hard) to 100 (very easy); novels often lie between 60 and 80."), _chapterReadability));
        return Scroller(cards);
    }

    private Control BuildFrequentWords()
    {
        _frequentEmpty.Themed("MatText.Muted");
        var content = new StackPanel { Children = { _frequentWords, _frequentEmpty } };
        var card = Card(T("Häufige Wörter", "Frequent words"),
            T("Die Inhaltswörter, die am häufigsten vorkommen (ohne Artikel, Pronomen und andere kleine Wörter).", "The content words that occur most often (without articles, pronouns and other small words)."), content);
        card.MaxWidth = 720;
        card.HorizontalAlignment = HorizontalAlignment.Left;
        return Scroller(card);
    }

    private Control BuildMarking()
    {
        AutomationProperties.SetName(_markSwitch, T("Stil beim Schreiben markieren", "Mark style while writing"));
        _markSwitch.IsCheckedChanged += (_, _) => ApplySetting(() => SettingsService.Update(settings => settings with { MarkStyleWhileWriting = _markSwitch.IsChecked == true }));
        var panel = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Spacing = 4 };
        panel.Children.Add(_markMessage);
        panel.Children.Add(new MatSettingRow
        {
            Title = T("Stil beim Schreiben markieren", "Mark style while writing"),
            Description = T("Der Editor unterstreicht die Hinweise der Analyse, während du schreibst – zart, damit sie nicht stören.",
                "The editor underlines the findings of the analysis while you write – softly, so that they do not disturb you."),
            Content = _markSwitch,
        });
        panel.Children.Add(new TextBlock { Text = T("Diese Hinweise markieren", "Mark these findings"), Margin = new Thickness(0, 14, 0, 6) }.Themed("MatText.FieldLabel"));
        foreach (var kind in Enum.GetValues<FindingKind>())
        {
            var box = new CheckBox
            {
                Margin = new Thickness(0, 2),
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = StyleAnalyzer.NameOf(kind), FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = StyleAnalyzer.DescriptionOf(kind), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                    },
                },
            };
            AutomationProperties.SetName(box, StyleAnalyzer.NameOf(kind));
            box.IsCheckedChanged += (_, _) => ApplyMarked(box);
            _kindBoxes.Add((kind, box));
            panel.Children.Add(box);
        }

        return Scroller(panel);
    }

    /// <summary>A vertical scroller whose bar sits in the margin of the page, beside the content instead of over its right edge.</summary>
    private static ScrollViewer Scroller(Control content)
    {
        content.Margin = new Thickness(content.Margin.Left, content.Margin.Top, content.Margin.Right + 16, content.Margin.Bottom);
        return new ScrollViewer { Content = content, Margin = new Thickness(0, 0, -16, 0), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    private static Border Card(string title, string description, Control content) => new Border
    {
        Child = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsMd }.Use(TextBlock.ForegroundProperty, "Mat.Text"),
                new TextBlock { Text = description, Margin = new Thickness(0, 0, 0, 10) }.Themed("MatText.Muted"),
                content,
            },
        },
    }.Themed("MatCard");

    /// <summary>A finding as a card: its kind and message, the place in the text with the finding marked, chapter › scene.</summary>
    private static Control Row(FindingRow row)
    {
        var finding = row.Finding;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        header.Children.Add(new Border { Child = new TextBlock { Text = StyleAnalyzer.NameOf(finding.Finding.Kind) } }.Themed("MatBadge.Soft"));
        var message = new TextBlock { Text = finding.Finding.Message, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 12, 0) };
        Grid.SetColumn(message, 1);
        header.Children.Add(message);
        var place = new TextBlock { Text = $"{finding.ChapterTitle} › {finding.SceneTitle}", FontSize = MatTokens.Type.FsXs, MaxWidth = 280, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }
            .Themed("MatText.Muted");
        place.TextWrapping = TextWrapping.NoWrap;
        Grid.SetColumn(place, 2);
        header.Children.Add(place);

        var snippet = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted");
        var (start, length) = row.Marked();
        if (length > 0)
        {
            var marked = new Run(finding.Snippet.Substring(start, length)) { FontWeight = FontWeight.SemiBold };
            marked[!TextElement.ForegroundProperty] = snippet.GetResourceObservable("Mat.Text").ToBinding();
            snippet.Inlines = new InlineCollection { new Run(finding.Snippet[..start]), marked, new Run(finding.Snippet[(start + length)..]) };
        }
        else
        {
            snippet.Text = finding.Snippet;
        }

        var card = new StackPanel { Spacing = 6, Children = { header, snippet } };
        AutomationProperties.SetName(card, $"{StyleAnalyzer.NameOf(finding.Finding.Kind)}: {finding.Finding.Message} ({finding.ChapterTitle} › {finding.SceneTitle})");
        return card;
    }

    // ---- The analysis --------------------------------------------------------------------------------------------

    /// <summary>Analyses the chosen scope in the background; a newer run (or another project) makes the result of an older one void.</summary>
    private async Task AnalyzeAsync()
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        var scope = _scope.SelectedItem as AnalysisScope ?? AnalysisScope.Whole;
        var run = ++_run;
        _isStale = false;
        IsAnalyzing = true;
        _message.Hide();
        UpdateState();
        try
        {
            var chapters = scope.Filter(ManuscriptService.Outline(projectId));
            var report = await Task.Run(() => StyleAnalyzer.AnalyzeManuscript(chapters));
            if (run != _run || projectId != _projectId)
            {
                return;
            }

            Report = report;
            ShowReport(report, chapters);
            _stand = IsGerman ? $"Stand {AppClock.Now:HH:mm} · {scope.FullTitle}" : $"As of {AppClock.Now.ToString("t", MatLanguage.Culture)} · {scope.FullTitle}";
        }
        catch (Exception exception) when (exception is BusinessException or InvalidOperationException or ArgumentException)
        {
            Log.Warning($"The style analysis failed: {exception.Message}");
            if (run == _run)
            {
                _message.Show(exception is BusinessException ? exception.Message : T("Die Analyse ist nicht gelungen. Versuch es bitte noch einmal.", "The analysis did not work. Please try again."), InfoSeverity.Error);
            }
        }
        finally
        {
            if (run == _run)
            {
                IsAnalyzing = false;
                UpdateState();
            }
        }
    }

    /// <summary>The text of the project changed: the result is from before (the analysis runs again when asked or when the page is shown again).</summary>
    private void OnTextChanged()
    {
        Interlocked.Exchange(ref _refreshPosted, 0);
        if (_projectId is null || ProjectService.Get(_projectId.Value) is null)
        {
            return;
        }

        _isStale = true;
        LoadScopes(resetToWhole: false);
        UpdateState();
    }

    private void UpdateState()
    {
        _progress.IsVisible = IsAnalyzing;
        _analyzeButton.IsEnabled = !IsAnalyzing && _projectId is not null;
        _results.Opacity = IsAnalyzing && Report is not null ? 0.55 : 1;
        _state.Text = IsAnalyzing
            ? T("Analysiere …", "Analyzing …")
            : _isStale && Report is not null
                ? T("Der Text hat sich seit der Analyse geändert – „Analysieren“ zeigt den neuen Stand.", "The text has changed since the analysis – “Analyze” shows where it stands now.")
                : _stand;
    }

    /// <summary>The choices of the scope: the whole manuscript, every chapter and its scenes (the chosen one stays chosen when it is still there).</summary>
    private void LoadScopes(bool resetToWhole)
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        var scopes = new List<AnalysisScope> { AnalysisScope.Whole };
        foreach (var chapter in ManuscriptService.Outline(projectId))
        {
            scopes.Add(new AnalysisScope(chapter.Chapter.Title, F("Kapitel: {0}", "Chapter: {0}", chapter.Chapter.Title), chapter.Chapter.Id, null));
            scopes.AddRange(chapter.Scenes.Select(scene => new AnalysisScope(scene.Title, $"{chapter.Chapter.Title} › {scene.Title}", chapter.Chapter.Id, scene.Id)));
        }

        var previous = resetToWhole ? null : _scope.SelectedItem as AnalysisScope;
        _isLoadingScope = true;
        try
        {
            _scope.ItemsSource = scopes;
            var kept = previous is null ? null : scopes.FirstOrDefault(scope => scope.ChapterId == previous.ChapterId && scope.SceneId == previous.SceneId);
            _scope.SelectedItem = kept ?? scopes[0];
            if (previous is not null && kept is null)
            {
                _isStale = true;
            }
        }
        finally
        {
            _isLoadingScope = false;
        }
    }

    // ---- Showing the result --------------------------------------------------------------------------------------

    private void ShowReport(ManuscriptReport? report, IReadOnlyList<ChapterOutline> chapters)
    {
        ShowNumbers(report?.Overall);
        var texts = chapters.SelectMany(chapter => chapter.Scenes).GroupBy(scene => scene.Id).ToDictionary(group => group.Key, group => group.First().Text);
        _rows = (report?.Findings ?? []).Select((finding, index) => new FindingRow(finding, index, texts.GetValueOrDefault(finding.SceneId, ""))).ToList();
        _findingsHeader.Text = _rows.Count == 0 ? T("Hinweise", "Findings") : F("Hinweise ({0})", "Findings ({0})", TextStatistics.Format(_rows.Count));

        // the strip of the tabs keeps the width it measured for the header before: measure it again from the tab control down
        foreach (var layoutable in _findingsHeader.GetVisualAncestors().OfType<Layoutable>().TakeWhile(ancestor => ancestor != _tabs))
        {
            layoutable.InvalidateMeasure();
        }

        LoadKindChoices();
        RefreshFindings();
        if (_findings.ItemCount > 0)
        {
            _findings.SelectedIndex = 0;
        }

        var perChapter = report?.Chapters ?? [];
        _chapterWords.Show(perChapter.Select(chapter => new ListBar(chapter.Chapter, chapter.Words, Texts.Words(chapter.Words))).ToList());
        _chapterReadability.Show(perChapter.Select(chapter => new ListBar(
            chapter.Chapter,
            chapter.Words == 0 ? 0 : chapter.Readability,
            chapter.Words == 0 ? T("kein Text", "no text") : $"{chapter.Readability.ToString("0", Numbers)} · {StyleAnalyzer.ReadabilityLabel(chapter.Readability)}")).ToList());
        var frequent = report?.Overall.FrequentWords.Take(20).ToList() ?? [];
        _frequentWords.Show(frequent.Select(word => new ListBar(word.Word, word.Count, $"{word.Count}×",
            word.Count == 1 ? F("„{0}“ kommt 1-mal vor", "“{0}” occurs once", word.Word) : F("„{0}“ kommt {1}-mal vor", "“{0}” occurs {1} times", word.Word, word.Count))).ToList());
        _frequentWords.IsVisible = frequent.Count > 0;
        _frequentEmpty.IsVisible = frequent.Count == 0;
    }

    private void ShowNumbers(StyleReport? report)
    {
        var numbers = report?.Numbers;
        var hasText = numbers is { Words: > 0 };
        _words.Value = numbers is null ? "–" : TextStatistics.Format(numbers.Words);
        _words.Detail = numbers is null ? "" : F("{0} Zeichen", "{0} characters", TextStatistics.Format(numbers.Characters));
        _sentences.Value = numbers is null ? "–" : TextStatistics.Format(numbers.Sentences);
        _sentences.Detail = numbers is null ? ""
            : numbers.Paragraphs == 1 ? F("{0} Absatz", "{0} paragraph", TextStatistics.Format(numbers.Paragraphs)) : F("{0} Absätze", "{0} paragraphs", TextStatistics.Format(numbers.Paragraphs));
        _averageSentence.Value = hasText ? report!.AverageSentenceLength.ToString("0.0", Numbers) : "–";
        _averageSentence.Detail = T("Wörter je Satz", "words per sentence");
        _longestSentence.Value = hasText ? TextStatistics.Format(report!.LongestSentence) : "–";
        _longestSentence.Detail = hasText && report!.LongestSentence > StyleAnalyzer.LongSentenceWords
            ? T("Wörter – ein langer Satz", "words – a long sentence")
            : T("Wörter", "words");
        _readability.Value = hasText ? report!.Readability.ToString("0", Numbers) : "–";
        _readability.Detail = hasText ? $"{report!.ReadabilityLabel} · Flesch, 0–100" : "Flesch, 0–100";
        _dialogue.Value = hasText ? Percent(report!.DialogueShare) : "–";
        _dialogue.Detail = T("Text in Anführungszeichen", "text in quotation marks");
        _variety.Value = hasText ? Percent(report!.LexicalVariety) : "–";
        _variety.Detail = T("verschiedene Wörter", "different words");
        _pages.Value = numbers is null ? "–" : numbers.StandardPages.ToString(numbers.StandardPages < 10 ? "0.0" : "0", Numbers);
        _pages.Detail = IsGerman ? "je 1.500 Zeichen" : F("je {0:N0} Zeichen", "{0:N0} characters each", 1500);
        _readingTime.Value = numbers is null ? "–" : ReadingTime(numbers.ReadingMinutes);
        _readingTime.Detail = T("bei 230 Wörtern pro Minute", "at 230 words per minute");
    }

    private void LoadKindChoices()
    {
        var previous = (_kindFilter.SelectedItem as KindChoice)?.Kind;
        var choices = new List<KindChoice> { new(null, F("Alle Arten ({0})", "All kinds ({0})", TextStatistics.Format(_rows.Count))) };
        choices.AddRange(_rows.GroupBy(row => row.Finding.Finding.Kind).OrderBy(group => group.Key)
            .Select(group => new KindChoice(group.Key, $"{StyleAnalyzer.NameOf(group.Key)} ({TextStatistics.Format(group.Count())})")));
        _kindFilter.ItemsSource = choices;
        _kindFilter.SelectedItem = choices.FirstOrDefault(choice => choice.Kind == previous) ?? choices[0];
    }

    private void RefreshFindings()
    {
        var search = (_search.Text ?? "").Trim();
        IEnumerable<FindingRow> shown = _rows;
        if ((_kindFilter.SelectedItem as KindChoice)?.Kind is { } kind)
        {
            shown = shown.Where(row => row.Finding.Finding.Kind == kind);
        }

        if (search.Length > 0)
        {
            shown = shown.Where(row => row.Finding.Snippet.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                                       || row.Finding.Finding.Message.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        shown = _sort.SelectedIndex == 1 ? shown.OrderBy(row => row.Finding.Finding.Kind).ThenBy(row => row.Order) : shown.OrderBy(row => row.Order);
        var selected = _findings.SelectedItem as FindingRow;
        var list = shown.ToList();
        _findings.ItemsSource = list;
        _findings.SelectedItem = selected is not null && list.Contains(selected) ? selected : list.FirstOrDefault();
        _count.Text = list.Count == _rows.Count
            ? _rows.Count == 1 ? F("{0} Hinweis", "{0} finding", TextStatistics.Format(_rows.Count)) : F("{0} Hinweise", "{0} findings", TextStatistics.Format(_rows.Count))
            : F("{0} von {1} Hinweisen", "{0} of {1} findings", TextStatistics.Format(list.Count), TextStatistics.Format(_rows.Count));
        _findingsEmpty.Text = Report is null
            ? ""
            : _rows.Count == 0
                ? Report.Overall.Numbers.Words == 0 ? T("Hier steht noch kein Text.", "There is no text here yet.") : T("Keine Hinweise – die Analyse hat nichts gefunden.", "No findings – the analysis found nothing.")
                : T("Kein Hinweis passt zur Suche oder zur Art.", "No finding matches the search or the kind.");
        _findingsEmpty.IsVisible = list.Count == 0;
        UpdateActions();
    }

    private void UpdateActions() => _showButton.IsEnabled = _findings.SelectedItem is FindingRow;

    /// <summary>The culture of the numbers a person reads: German as it always was, else the culture in force.</summary>
    private static CultureInfo Numbers => IsGerman ? German : MatLanguage.Culture;

    private static string Percent(double share) => (100 * share).ToString("0", Numbers) + (IsGerman ? " %" : "%");

    private static string ReadingTime(double minutes) => minutes switch
    {
        <= 0 => T("0 Min.", "0 min"),
        < 1 => T("< 1 Min.", "< 1 min"),
        < 60 => IsGerman ? $"{Math.Round(minutes):0} Min." : $"{Math.Round(minutes):0} min",
        _ => F("{0} Std. {1} Min.", "{0} h {1} min", (int)(minutes / 60), (int)Math.Round(minutes % 60)),
    };

    // ---- Marking while writing -----------------------------------------------------------------------------------

    private void LoadSettings()
    {
        _isLoadingSettings = true;
        try
        {
            var settings = SettingsService.Get();
            var locked = AccessPolicy.IsConfigurationLocked;
            _markSwitch.IsChecked = settings.MarkStyleWhileWriting;
            _markSwitch.IsEnabled = !locked;
            foreach (var (kind, box) in _kindBoxes)
            {
                box.IsChecked = settings.MarkedFindings.Count == 0 || settings.MarkedFindings.Contains(kind.ToString());
                box.IsEnabled = !locked && settings.MarkStyleWhileWriting;
            }

            if (locked)
            {
                try
                {
                    AccessPolicy.EnsureConfigurationEditable();
                }
                catch (BusinessException exception)
                {
                    _markMessage.Show(exception.Message, InfoSeverity.Warning);
                }
            }
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }

    private void ApplyMarked(CheckBox changed)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        var chosen = _kindBoxes.Where(item => item.Box.IsChecked == true).Select(item => item.Kind.ToString()).ToList();
        if (chosen.Count == 0)
        {
            // an empty list means "all": the last kind stays chosen
            _isLoadingSettings = true;
            changed.IsChecked = true;
            _isLoadingSettings = false;
            _markMessage.Show(T("Mindestens eine Art bleibt markiert. Wenn du gar keine Markierung möchtest, schalte sie oben aus.",
                "At least one kind stays marked. If you want no marks at all, turn them off above."), InfoSeverity.Info);
            return;
        }

        IReadOnlyList<string> names = chosen.Count == _kindBoxes.Count ? [] : chosen;
        ApplySetting(() => SettingsService.Update(settings => settings with { MarkedFindings = names }));
    }

    private void ApplySetting(Func<AppSettings> change)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        try
        {
            _markMessage.Hide();
            change();
        }
        catch (BusinessException exception)
        {
            _markMessage.Show(exception.Message, InfoSeverity.Error);
        }

        LoadSettings();
    }

    /// <summary>What is analysed: the whole manuscript, a chapter or a scene.</summary>
    private sealed record AnalysisScope(string Title, string FullTitle, Guid? ChapterId, Guid? SceneId)
    {
        public static AnalysisScope Whole => new(T("Ganzes Manuskript", "Whole manuscript"), T("Ganzes Manuskript", "Whole manuscript"), null, null);

        public IReadOnlyList<ChapterOutline> Filter(IReadOnlyList<ChapterOutline> outline) => (ChapterId, SceneId) switch
        {
            (null, _) => outline,
            ({ } chapter, null) => outline.Where(item => item.Chapter.Id == chapter).ToList(),
            ({ } chapter, { } scene) => outline.Where(item => item.Chapter.Id == chapter)
                .Select(item => new ChapterOutline(item.Chapter, item.Scenes.Where(candidate => candidate.Id == scene).ToList()))
                .Where(item => item.Scenes.Count > 0).ToList(),
        };
    }

    /// <summary>A choice of the kind filter (null: all kinds) with its count.</summary>
    public sealed record KindChoice(FindingKind? Kind, string Label);

    /// <summary>A finding in the list: its place in the order of the manuscript and the text of its scene (to mark it in the snippet).</summary>
    public sealed record FindingRow(SceneFinding Finding, int Order, string SceneText)
    {
        /// <summary>Where the finding is inside the snippet (start, length; length 0 when it cannot be found).</summary>
        public (int Start, int Length) Marked()
        {
            var snippet = Finding.Snippet;
            var start = Finding.Finding.Start;
            if (start < 0 || start >= SceneText.Length)
            {
                return (0, 0);
            }

            // the snippet is a piece of the scene (line breaks as spaces) with "…" where it was cut
            var lead = snippet.StartsWith('…') ? 1 : 0;
            var tail = snippet.Length > lead && snippet.EndsWith('…') ? 1 : 0;
            var body = snippet[lead..^tail];
            var flat = SceneText.Replace('\n', ' ');
            for (var from = start; from >= Math.Max(0, start - body.Length); from--)
            {
                if (from + body.Length <= flat.Length && string.CompareOrdinal(flat, from, body, 0, body.Length) == 0 && start - from < body.Length)
                {
                    var offset = start - from;
                    return (lead + offset, Math.Min(Finding.Finding.Length, body.Length - offset));
                }
            }

            return (0, 0);
        }
    }
}
