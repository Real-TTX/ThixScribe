using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;
using ThixScribe.Pages;

namespace ThixScribe.Tests;

/// <summary>
/// ThixScribe in English (MatDesign docs/LANGUAGES.md, section 6): every page, tab and form of the main window, opened with the sample project, shows no German text:
/// no ä, ö, ü or ß and none of the German words of <see cref="GermanWord"/>. The texts read are what a person reads or hears: the text of a text block, the content and header of a
/// control, a watermark, a tooltip, the name for a screen reader, the title, description, label and hint of MatDesktop's rows and fields. The sample project "Der Leuchtturm von
/// Kerrin" is a German manuscript (the style analysis reads German prose) and stays as it is: its titles, names, texts, plot lines and cards are data (<see cref="IsData"/>), and so
/// are the words the analysis quotes from it.
/// </summary>
public sealed partial class LanguageTests : IDisposable
{
    /// <summary>
    /// Texts that are German on purpose: the name of a language in itself, and the example of the style analysis, which reads German prose (its word lists and examples are German
    /// whatever the program speaks), and the export's chapter numbers, which the exported book writes in German (the export is the author's document).
    /// </summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "Deutsch", "Worn-out phrases like “wie vom Blitz getroffen”.", "Number the chapters (in German: “Kapitel 1: …”)",
    };

    private readonly TestData _data;

    public LanguageTests()
    {
        // English before the test data, so what the fresh data folder makes is made in the language of the program
        App.ApplyLanguage("en");
        _data = new TestData();
    }

    public void Dispose()
    {
        App.ApplyLanguage("de");
        _data.Dispose();
    }

    [GeneratedRegex(@"[äöüÄÖÜß]|\b(?:und|oder|nicht|kein|keine|keinen|mit|ohne|für|bei|auf|von|vom|zum|zur|der|die|das|den|dem|des|ist|sind|wird|werden|alle|noch|Projekt|Projekte|Manuskript|Kapitel|Szene|Szenen|Figur|Figuren|Welt|Ort|Orte|Gruppe|Zeitstrahl|Ereignis|Denkbrett|Karte|Analyse|Hinweise|Ziele|Tagesziel|Wort|Wörter|Exportieren|Sicherung|Vorlage|Einstellungen|Speichern|Zurück|Abbrechen|Bearbeiten|Ordner|Datei|Dateien|Neu|Neue|Neues|Strg|Uhr|Heute|Gestern|Anmelden|Trennen|Verbindungen?|Einträge|Suchen)\b")]
    private static partial Regex GermanWord();

    [AvaloniaFact]
    public void Every_page_tab_and_form_speak_english()
    {
        Assert.False(MatLanguage.IsGerman);
        // the language of an earlier test may be kept in a result made once per process: English again before anything is drawn
        App.ApplyLanguage("en");
        SampleProjects.Create();
        var data = DataTexts();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        SettingsService.Remember(settings => settings with { WindowWidth = 1360, WindowHeight = 860 });
        var window = new MainWindow { Width = 1360, Height = 860 }.HiddenOnExit();
        window.ShowFromTray();
        Settle(window);

        void Collect(string where)
        {
            foreach (var text in TextsOf(window))
            {
                if (!Allowed.Contains(text) && !IsData(text, data) && GermanWord().IsMatch(text))
                {
                    found.Add($"{where}: {text}");
                }
            }
        }

        // the page as it is, then each tab of every tab control it shows (the content of a tab is only drawn while it is chosen)
        void Look(string where, bool waitLonger = false)
        {
            Settle(window, waitLonger);
            Collect(where);
            foreach (var tabs in window.GetVisualDescendants().OfType<TabControl>().Where(tabs => tabs.IsEffectivelyVisible).ToList())
            {
                var chosen = tabs.SelectedIndex;
                for (var index = 0; index < tabs.ItemCount; index++)
                {
                    if (index == chosen || tabs.ContainerFromIndex(index) is TabItem { IsVisible: false })
                    {
                        continue;
                    }

                    tabs.SelectedIndex = index;
                    Settle(window);
                    Collect($"{where}, tab {index}");
                }

                tabs.SelectedIndex = chosen;
                Settle(window);
            }
        }

        window.ShowProjects();
        Look("Projects");
        window.ProjectsPage.ShowNew();
        Look("Project form, new");
        window.ProjectsPage.ShowEdit(SampleProjects.ProjectId);
        Look("Project form");
        window.ProjectsPage.ShowList();

        window.OpenProject(SampleProjects.ProjectId, SampleProjects.FirstSceneId);
        Look("Manuscript", waitLonger: true);

        window.ShowOrganizer();
        Look("Characters & world", waitLonger: true);
        window.ShowOrganizer(elementId: SampleProjects.MaraId);
        Look("Element", waitLonger: true);
        foreach (var kind in Enum.GetValues<ElementKind>())
        {
            window.ShowOrganizer();
            window.OrganizerPage.ShowNew(kind);
            Look($"Element form, new {kind}");
        }

        window.OrganizerPage.ShowList();
        window.ShowTimeline();
        Look("Timeline", waitLonger: true);
        window.TimelinePage.ShowNew();
        Look("Event form, new");
        if (TimelineService.List(SampleProjects.ProjectId).FirstOrDefault() is { } item)
        {
            window.TimelinePage.ShowEdit(item.Id);
            Look("Event form");
        }

        window.TimelinePage.ShowList();
        window.ShowBoard();
        Look("Board", waitLonger: true);
        window.ShowAnalysis();
        Look("Analysis", waitLonger: true);
        window.ShowGoals();
        Look("Goals", waitLonger: true);
        window.ShowExport();
        Look("Export", waitLonger: true);
        window.ShowSettings(SettingsPage.GeneralTab);
        Look("Settings");
        window.ShowAbout();
        Look("About");

        window.IsExiting = true;
        window.Close();
        Assert.True(found.Count == 0, "German texts in the English program:\n" + string.Join("\n", found));
    }

    [AvaloniaFact]
    public void The_setting_row_offers_the_system_deutsch_and_english_in_english()
    {
        var page = new SettingsPage();
        var row = page.FindControl<MatLanguageRow>("LanguageRow")!;
        Assert.Equal(["Deutsch", "English"], row.Choice.Items.OfType<MatLanguageChoice>().Skip(1).Select(choice => choice.Label));
        Assert.StartsWith("Like the system", row.Choice.Items.OfType<MatLanguageChoice>().First().Label, StringComparison.Ordinal);
    }

    /// <summary>Every string of the sample project's records (project, chapters, scenes with their text, elements, events, plot lines, cards, links), and their words: data, not texts of the program.</summary>
    private static HashSet<string> DataTexts()
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? part)
        {
            if (string.IsNullOrWhiteSpace(part))
            {
                return;
            }

            words.Add(part.Trim());
            // the analysis counts the words of the manuscript in lower case ("großvater")
            words.Add(part.Trim().ToLowerInvariant());
            foreach (var piece in part.Split([' ', '\n', '\r', '/', '.', ',', ';', ':', '!', '?', '-', '_', '(', ')', '„', '“', '"', '»', '«', '–', '…', '*'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (piece.Length > 1)
                {
                    words.Add(piece);
                    words.Add(piece.ToLowerInvariant());
                }
            }
        }

        void AddRecord(object record)
        {
            void Walk(JsonElement element)
            {
                switch (element.ValueKind)
                {
                    case JsonValueKind.String:
                        Add(element.GetString());
                        break;
                    case JsonValueKind.Array:
                        foreach (var child in element.EnumerateArray())
                        {
                            Walk(child);
                        }

                        break;
                    case JsonValueKind.Object:
                        foreach (var property in element.EnumerateObject())
                        {
                            Walk(property.Value);
                        }

                        break;
                }
            }

            Walk(JsonSerializer.SerializeToElement(record, record.GetType()));
        }

        var projectId = SampleProjects.ProjectId;
        AddRecord(ProjectService.Get(projectId)!);
        foreach (var chapter in ManuscriptService.Outline(projectId))
        {
            AddRecord(chapter.Chapter);
            foreach (var scene in chapter.Scenes)
            {
                AddRecord(scene);
            }
        }

        foreach (var element in ElementService.List(projectId))
        {
            AddRecord(element);
        }

        foreach (var item in TimelineService.List(projectId))
        {
            AddRecord(item);
        }

        foreach (var track in ManuscriptService.PlotLines(projectId))
        {
            Add(track);
        }

        foreach (var card in BoardService.Cards(projectId))
        {
            AddRecord(card);
        }

        foreach (var link in BoardService.Links(projectId))
        {
            AddRecord(link);
        }

        return words;
    }

    private static bool IsData(string text, HashSet<string> data) =>
        data.Contains(text) || GermanWord().Matches(text).All(match => data.Any(word => word.Contains(match.Value, StringComparison.Ordinal) && text.Contains(word, StringComparison.Ordinal)));

    /// <summary>What a person reads or hears in a window, as it is drawn now.</summary>
    private static IEnumerable<string> TextsOf(Window window)
    {
        var controls = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Concat(window.GetLogicalDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
            .Distinct();
        foreach (var control in controls)
        {
            foreach (var text in TextsOf(control))
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return text.Trim();
                }
            }
        }
    }

    private static IEnumerable<string?> TextsOf(Control control)
    {
        yield return AutomationProperties.GetName(control);
        yield return ToolTip.GetTip(control) as string;
        switch (control)
        {
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox box:
                yield return box.Watermark;
                break;
            case IconLabel label:
                yield return label.Text;
                break;
            case MatSettingRow row:
                yield return row.Title;
                yield return row.Description;
                break;
            case MatFormField field:
                yield return field.Label;
                yield return field.Hint;
                break;
            case Avalonia.Controls.Primitives.HeaderedContentControl headered:
                yield return headered.Header as string;
                yield return headered.Content as string;
                break;
            case ContentControl content:
                yield return content.Content as string;
                break;
        }
    }

    private static void Settle(Window window, bool waitLonger = false)
    {
        for (var round = 0; round < (waitLonger ? 30 : 8); round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(waitLonger ? 30 : 15);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
