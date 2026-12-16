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
using ThixScribe.Core.Business.Export;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>
/// "Exportieren": the manuscript as a file for publishers, agents, beta readers or e-readers. The format as cards (Word, PDF, EPUB, Markdown,
/// text, web page), then what goes in: the page (Normseite or book page – only for Word and PDF, hidden otherwise), title page, numbered
/// chapters, scene titles, the scenes from which status on, and the chapters (all or some). Below the numbers of what will be exported, and the
/// actions: Exportieren … (a save dialog), the project file and the folder of the last export.
/// </summary>
public sealed class ExportPage : UserControl, IProjectPage
{
    private readonly ListBox _formats = new();
    private readonly ComboBox _layout = new() { MinWidth = 260, ItemsSource = new[] { T("Normseite (Courier, 30 × 60 Zeichen)", "Standard manuscript page (Courier, 30 × 60 characters)"), T("Buchseite (A5, Serifenschrift, Blocksatz)", "Book page (A5, serif, justified)") }, SelectedIndex = 0 };
    private readonly CheckBox _titlePage = new() { Content = T("Titelseite mit Titel, Autor und Wortzahl", "Title page with title, author and word count"), IsChecked = true };
    private readonly CheckBox _numberChapters = new() { Content = T("Kapitel nummerieren („Kapitel 1: …“)", "Number the chapters (in German: “Kapitel 1: …”)"), IsChecked = true };
    private readonly CheckBox _sceneTitles = new() { Content = T("Szenentitel als Zwischenüberschriften (sonst „* * *“ zwischen den Szenen)", "Scene titles as subheadings (otherwise “* * *” between the scenes)") };
    private readonly ComboBox _minimumStatus = new() { MinWidth = 260 };
    private readonly ListBox _chapters = new() { SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle, MaxHeight = 260 };
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly InfoBar _message = new();
    private readonly Button _export = new() { IsDefault = true };
    private readonly Button _openFolder = new();
    private readonly MatFormField _layoutField;
    private readonly Control _content;
    private readonly Control _noProject;
    private Guid? _projectId;
    private string? _lastFolder;
    private bool _isLoading;

    public ExportPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _formats.Theme = Ui.Theme("MatList");
        _formats.ItemContainerTheme = Ui.Theme("MatChoiceRow");
        _formats.ItemsSource = Enum.GetValues<ExportFormat>();
        _formats.ItemTemplate = new FuncDataTemplate<ExportFormat>((format, _) => FormatRow(format));
        _formats.ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { Orientation = Orientation.Horizontal });
        _formats.SelectedIndex = 0;
        AutomationProperties.SetName(_formats, "Format");
        _formats.SelectionChanged += (_, _) => Refresh();
        _minimumStatus.ItemsSource = new[] { T("Alle Szenen", "All scenes"), T("ab Rohfassung", "From draft on"), T("ab Überarbeitet", "From revised on"), T("nur fertige Szenen", "Only finished scenes") };
        _minimumStatus.SelectedIndex = 0;
        AutomationProperties.SetName(_minimumStatus, T("Welche Szenen", "Which scenes"));
        AutomationProperties.SetName(_layout, T("Seite", "Page"));
        _chapters.Theme = Ui.Theme("MatList");
        _chapters.ItemContainerTheme = Ui.Theme("MatChoiceRow");
        _chapters.ItemTemplate = new FuncDataTemplate<ChapterOutline>((chapter, _) => chapter is null
            ? new Panel()
            : new TextBlock { Text = $"{chapter.Chapter.Title}  ·  {Texts.Words(chapter.WordCount)}", VerticalAlignment = VerticalAlignment.Center });
        AutomationProperties.SetName(_chapters, T("Kapitel", "Chapters"));
        foreach (var control in new Control[] { _layout, _minimumStatus })
        {
            ((Avalonia.Controls.Primitives.SelectingItemsControl)control).SelectionChanged += (_, _) => Refresh();
        }

        foreach (var box in new[] { _titlePage, _numberChapters, _sceneTitles })
        {
            box.IsCheckedChanged += (_, _) => Refresh();
        }

        _chapters.SelectionChanged += (_, _) => Refresh();

        _layoutField = new MatFormField { Label = T("Seite", "Page"), Hint = T("Die Normseite erwarten Verlage und Agenturen; die Buchseite ist zum Lesen und Drucken.", "Publishers and agencies expect the standard manuscript page; the book page is for reading and printing."), Content = _layout };
        var chaptersField = new MatFormField { Label = T("Kapitel", "Chapters"), Hint = T("Alle sind gewählt; ein Klick nimmt ein Kapitel heraus oder wieder hinein.", "All are selected; a click takes a chapter out or puts it back in."), Content = _chapters };
        FormErrors.SetField(chaptersField, nameof(ExportOptions.ChapterIds));
        var options = new StackPanel
        {
            Spacing = 8,
            MaxWidth = 720,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                _layoutField,
                new MatFormField { Label = T("Szenen", "Scenes"), Content = _minimumStatus, Hint = T("Nur Szenen ab diesem Status kommen in die Datei.", "Only scenes from this status on go into the file.") },
                _titlePage,
                _numberChapters,
                _sceneTitles,
                chaptersField,
            },
        };

        _export.Content = new IconLabel { Icon = "upload", Text = T("Exportieren …", "Export …") };
        _export.Themed("MatButton.Primary");
        _export.Click += async (_, _) => await ExportAsync();
        _openFolder.Content = new IconLabel { Icon = "folder-open", Text = T("Ordner öffnen", "Open folder") };
        _openFolder.IsVisible = false;
        _openFolder.Click += (_, _) =>
        {
            if (_lastFolder is not null)
            {
                Ui.OpenExternal(_lastFolder);
            }
        };
        var projectFile = new Button { Content = new IconLabel { Icon = "download", Text = T("Projektdatei speichern …", "Save project file …") } };
        projectFile.Click += async (_, _) => await SaveProjectFileAsync();

        var summaryCard = new Border { Child = _summary, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatCard");
        var page = new StackPanel
        {
            Margin = new Thickness(28, 22, 28, 24),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = T("Exportieren", "Export") }.Themed("MatText.PageTitle"),
                new TextBlock
                {
                    Text = T("Das Manuskript als Datei – für Verlage und Agenturen (Normseite), für Testleser (Word, PDF) oder für E-Reader (EPUB). Die Texte bleiben dabei unverändert in ThixScribe.", "The manuscript as a file – for publishers and agencies (standard manuscript page), for beta readers (Word, PDF) or for e-readers (EPUB). The texts stay unchanged in ThixScribe."),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 860,
                    HorizontalAlignment = HorizontalAlignment.Left,
                }.Themed("MatText.Muted"),
                _message,
                new TextBlock { Text = "Format", Margin = new Thickness(0, 6, 0, 0) }.Themed("MatText.SectionTitle"),
                _formats,
                new TextBlock { Text = T("Inhalt", "Content"), Margin = new Thickness(0, 10, 0, 0) }.Themed("MatText.SectionTitle"),
                options,
                summaryCard,
                new ActionBar { Margin = new Thickness(0, 10, 0, 0), Children = { _export, _openFolder, projectFile } },
            },
        };
        _content = new ScrollViewer { Content = page };

        var toProjects = new Button { Content = new IconLabel { Icon = "book", Text = T("Zu den Projekten", "To the projects") }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Primary");
        toProjects.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        _noProject = new StackPanel
        {
            Margin = new Thickness(28, 22),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = T("Exportieren", "Export") }.Themed("MatText.PageTitle"),
                new TextBlock { Text = T("Öffne zuerst ein Projekt – dann lässt sich sein Manuskript hier exportieren.", "Open a project first – then its manuscript can be exported here.") }.Themed("MatText.Muted"),
                toProjects,
            },
        };
        Content = new Panel { Children = { _content, _noProject } };
        ShowProject(null);
    }

    public Guid? ProjectId => _projectId;

    public ListBox Formats => _formats;

    public InfoBar Message => _message;

    /// <summary>The options as they are chosen now.</summary>
    public ExportOptions Options => new()
    {
        Format = _formats.SelectedItem is ExportFormat format ? format : ExportFormat.Docx,
        Layout = (PageLayout)Math.Max(0, _layout.SelectedIndex),
        IncludeTitlePage = _titlePage.IsChecked == true,
        NumberChapters = _numberChapters.IsChecked == true,
        IncludeSceneTitles = _sceneTitles.IsChecked == true,
        MinimumStatus = (SceneStatus)Math.Max(0, _minimumStatus.SelectedIndex),
        ChapterIds = _chapters.ItemCount == _chapters.SelectedItems?.Count ? null : _chapters.SelectedItems?.OfType<ChapterOutline>().Select(chapter => chapter.Chapter.Id).ToList() ?? [],
    };

    public void ShowProject(Guid? projectId)
    {
        _noProject.IsVisible = projectId is null;
        _content.IsVisible = projectId is not null;
        if (projectId != _projectId)
        {
            _message.Hide();
        }

        _projectId = projectId;
        if (projectId is not { } id)
        {
            return;
        }

        _isLoading = true;
        try
        {
            var outline = ManuscriptService.Outline(id).Where(chapter => chapter.Chapter.Id != Guid.Empty).ToList();
            _chapters.ItemsSource = outline;
            _chapters.SelectAll();
        }
        finally
        {
            _isLoading = false;
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_isLoading || _projectId is not { } projectId)
        {
            return;
        }

        var options = Options;
        _layoutField.IsVisible = options.Format is ExportFormat.Docx or ExportFormat.Pdf;
        FormErrors.ShowError(this, null, "");
        try
        {
            var document = ExportService.Prepare(projectId, options);
            var scenes = document.Chapters.Sum(chapter => chapter.Scenes.Count);
            // a Normseite holds about 1 500 characters; every paragraph starts a new line (about 60 more)
            var characters = document.Chapters.Sum(chapter => chapter.Scenes.Sum(scene => scene.Paragraphs.Sum(paragraph => paragraph.PlainText.Length + 60)));
            var pages = options.Layout == PageLayout.StandardManuscript && _layoutField.IsVisible
                ? StandardPages(Math.Max(1, (int)Math.Ceiling(characters / 1500.0)))
                : "";
            var chapterText = document.Chapters.Count == 1 ? T("1 Kapitel", "1 chapter") : F("{0} Kapitel", "{0} chapters", document.Chapters.Count);
            var sceneText = scenes == 1 ? T("1 Szene", "1 scene") : F("{0} Szenen", "{0} scenes", scenes);
            _summary.Text = $"{ExportService.NameOf(options.Format)}: {chapterText}, {sceneText}, {Texts.Words(document.Words)}{pages}.";
            _export.IsEnabled = true;
        }
        catch (BusinessException exception)
        {
            _summary.Text = exception.Message;
            _export.IsEnabled = false;
        }
    }

    private async Task ExportAsync()
    {
        if (_projectId is not { } projectId || ProjectService.Get(projectId) is not { } project || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        (Ui.WindowOf(this) as MainWindow)?.SaveAll();
        var options = Options;
        var extension = ExportService.ExtensionOf(options.Format);
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Manuskript exportieren", "Export manuscript"),
            SuggestedFileName = ExportService.SuggestedFileName(project, options.Format),
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(ExportService.NameOf(options.Format)) { Patterns = ["*" + extension] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        _export.IsEnabled = false;
        try
        {
            var result = await Task.Run(() => ExportService.Export(projectId, options, path));
            _lastFolder = Path.GetDirectoryName(result.Path);
            _openFolder.IsVisible = true;
            _message.Show(F("Exportiert: {0} ({1}, {2}).", "Exported: {0} ({1}, {2}).", Path.GetFileName(result.Path), Texts.Words(result.Words), Ui.FormatSize(result.Bytes)), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            if (!FormErrors.ShowError(this, exception.Field, exception.Message))
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }
        }
        finally
        {
            _export.IsEnabled = true;
        }
    }

    private async Task SaveProjectFileAsync()
    {
        if (_projectId is not { } projectId || ProjectService.Get(projectId) is not { } project || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        (Ui.WindowOf(this) as MainWindow)?.SaveAll();
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Projektdatei speichern", "Save project file"),
            SuggestedFileName = BackupService.SuggestedFileName(project),
            DefaultExtension = BackupService.Extension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(T("ThixScribe-Projekt", "ThixScribe project")) { Patterns = ["*" + BackupService.Extension] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            BackupService.SaveProjectFile(projectId, path);
            _message.Show(F("Projektdatei gespeichert: {0}. Sie enthält das ganze Projekt und lässt sich unter Projekte › Importieren öffnen.", "Project file saved: {0}. It holds the whole project and can be opened under Projects › Import.", Path.GetFileName(path)), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    /// <summary>" · etwa 12 Normseiten" (German as it always was, singular only in English).</summary>
    private static string StandardPages(int pages) => IsGerman
        ? $" · etwa {pages} Normseiten"
        : pages == 1 ? " · about 1 standard manuscript page" : $" · about {pages} standard manuscript pages";

    private static Control FormatRow(ExportFormat format)
    {
        var (icon, description) = format switch
        {
            ExportFormat.Docx => ("file-text", T("Für Verlage, Lektorat und Testleser", "For publishers, editors and beta readers")),
            ExportFormat.Pdf => ("file", T("Normseite oder druckfertige Buchseite", "Standard manuscript page or print-ready book page")),
            ExportFormat.Epub => ("book", T("E-Book für Tolino, Kobo, Apple Books", "E-book for Tolino, Kobo, Apple Books")),
            ExportFormat.Markdown => ("code", T("Text mit *kursiv* und **fett**", "Text with *italic* and **bold**")),
            ExportFormat.Html => ("globe", T("Eine Webseite zum Lesen im Browser", "A web page to read in the browser")),
            _ => ("type", T("Nur der Text, ohne Formatierung", "Just the text, without formatting")),
        };
        return new StackPanel
        {
            Width = 230,
            Margin = new Thickness(2, 4, 10, 4),
            Spacing = 3,
            Children =
            {
                new IconLabel { Icon = icon, Text = ExportService.NameOf(format) },
                new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, FontSize = MatTokens.Type.FsSm }.Themed("MatText.Muted"),
            },
        };
    }
}
