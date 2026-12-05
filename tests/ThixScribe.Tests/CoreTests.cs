using System.IO.Compression;
using System.Text;
using ThixScribe.Core.Business;
using ThixScribe.Core.Business.Export;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Tests;

/// <summary>
/// The business layer on its own data folder: projects and templates, the manuscript (add, move, split, delete, the text and its words, a
/// text changed elsewhere), the world, the timeline, the board, the goals, the style analysis, every export, project files and backups,
/// the reminder, the settings – with every check of the business layer (fields, archived projects, rows of other projects).
/// </summary>
public sealed class CoreTests : IDisposable
{
    private readonly TestData _data = new();

    public void Dispose() => _data.Dispose();

    // ---- Projects --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_project_starts_with_the_chapters_and_scenes_of_its_template()
    {
        var project = ProjectService.Create(new ProjectInput("  Der Turm  ", Author: "Anna", TargetWords: 80_000), ProjectTemplates.HerosJourney);
        Assert.Equal("Der Turm", project.Title);
        var outline = ManuscriptService.Outline(project.Id);
        Assert.Equal(12, outline.Count);
        Assert.Equal("Die gewohnte Welt", outline[0].Chapter.Title);
        Assert.All(outline, chapter => Assert.Single(chapter.Scenes));
        Assert.Contains("Mangel", outline[0].Scenes[0].Synopsis);
        Assert.Equal([1, 2, 3], outline.Take(3).Select(chapter => (int)chapter.Chapter.SortOrder));
    }

    [Fact]
    public void The_project_form_is_checked_by_the_business_layer()
    {
        Assert.Equal(nameof(ProjectInput.Title), Assert.Throws<BusinessException>(() => ProjectService.Create(new ProjectInput("   "))).Field);
        Assert.Equal(nameof(ProjectInput.TargetWords), Assert.Throws<BusinessException>(() => ProjectService.Create(new ProjectInput("A", TargetWords: -1))).Field);
        Assert.Equal(nameof(ProjectInput.DailyGoal), Assert.Throws<BusinessException>(() => ProjectService.Create(new ProjectInput("A", DailyGoal: 200_000))).Field);
        Assert.Equal(nameof(ProjectInput.Title), Assert.Throws<BusinessException>(() => ProjectService.Create(new ProjectInput(new string('x', 201)))).Field);
        Assert.Empty(ProjectService.List());
    }

    [Fact]
    public void An_archived_project_can_be_read_but_not_changed_until_it_is_taken_out_of_the_archive()
    {
        var project = ProjectService.Create(new ProjectInput("Alt"));
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        ProjectService.Update(project.Id, new ProjectInput("Alt", Status: ProjectStatus.Archived));

        Assert.Throws<BusinessException>(() => ManuscriptService.SaveText(scene.Id, "Neu", ""));
        Assert.Throws<BusinessException>(() => ManuscriptService.AddChapter(project.Id));
        Assert.Throws<BusinessException>(() => ElementService.Create(project.Id, new ElementInput(ElementKind.Character, "Mara")));
        Assert.Throws<BusinessException>(() => BoardService.AddCard(project.Id, 0, 0));
        Assert.Single(ManuscriptService.Outline(project.Id));
        Assert.NotNull(ExportService.Prepare(project.Id, new ExportOptions()));

        ProjectService.Update(project.Id, new ProjectInput("Alt", Status: ProjectStatus.Revising));
        ManuscriptService.SaveText(scene.Id, "Neu", "");
        Assert.Equal(1, ManuscriptService.WordCount(project.Id));
    }

    [Fact]
    public void Deleting_a_project_takes_everything_in_it()
    {
        var keep = ProjectService.Create(new ProjectInput("Bleibt"));
        var id = SampleProjects.Create();
        ProjectService.Delete(id);
        Assert.Equal(keep.Id, Assert.Single(ProjectService.List()).Id);
        foreach (var kind in EntityKinds.All)
        {
            Assert.Empty(ScribeStore.IdsOf(kind, id));
        }

        Assert.Throws<BusinessException>(() => ProjectService.Delete(id));
    }

    // ---- Manuscript ------------------------------------------------------------------------------------------------

    [Fact]
    public void Chapters_and_scenes_are_added_moved_split_and_deleted_in_order()
    {
        var project = ProjectService.Create(new ProjectInput("Ordnung"));
        var first = ManuscriptService.Outline(project.Id)[0];
        var (second, secondScene) = ManuscriptService.AddChapter(project.Id);
        var (between, _) = ManuscriptService.AddChapter(project.Id, "Dazwischen", first.Chapter.Id);
        Assert.Equal(["Kapitel 1", "Dazwischen", "Kapitel 2"], ManuscriptService.Outline(project.Id).Select(chapter => chapter.Chapter.Title));

        ManuscriptService.MoveChapter(second.Id, 0);
        Assert.Equal("Kapitel 2", ManuscriptService.Outline(project.Id)[0].Chapter.Title);

        var scene = first.Scenes[0];
        ManuscriptService.SaveText(scene.Id, "Erster Teil.\n\nZweiter Teil, länger.", scene.Text);
        var tail = ManuscriptService.SplitScene(scene.Id, "Erster Teil.".Length);
        Assert.Equal("Erster Teil.", ManuscriptService.GetScene(scene.Id)!.Text);
        Assert.Equal("Zweiter Teil, länger.", tail.Text);
        Assert.Equal(3, tail.WordCount);
        Assert.Equal([scene.Id, tail.Id], ManuscriptService.Outline(project.Id).Single(chapter => chapter.Chapter.Id == first.Chapter.Id).Scenes.Select(item => item.Id));

        ManuscriptService.MoveScene(tail.Id, between.Id, 0);
        Assert.Equal(between.Id, ManuscriptService.GetScene(tail.Id)!.ChapterId);
        Assert.Equal(5, ManuscriptService.WordCount(project.Id));

        ManuscriptService.DeleteChapter(between.Id);
        Assert.Null(ManuscriptService.GetScene(tail.Id));
        ManuscriptService.DeleteScene(secondScene.Id);
        Assert.Equal(2, ManuscriptService.Outline(project.Id).Count);
        Assert.Throws<BusinessException>(() => ManuscriptService.UpdateChapter(first.Chapter.Id, "  ", ""));
    }

    [Fact]
    public void Saving_counts_the_words_books_them_on_today_and_never_overwrites_a_text_changed_elsewhere()
    {
        var project = ProjectService.Create(new ProjectInput("Text"));
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        var saved = ManuscriptService.SaveText(scene.Id, "Mara ging *langsam* zum Turm.", scene.Text);
        Assert.Equal(5, saved.Scene.WordCount);
        Assert.Equal(SceneStatus.Draft, saved.Scene.Status);
        Assert.Equal(5, GoalService.Today(project.Id));

        // the editor still had the empty text when another device wrote this one
        var conflict = ManuscriptService.SaveText(scene.Id, "Ganz anders.", "");
        Assert.NotNull(conflict.ConflictCopy);
        Assert.Equal("Mara ging *langsam* zum Turm.", ManuscriptService.GetScene(scene.Id)!.Text);
        Assert.Equal("Ganz anders.", ManuscriptService.GetScene(conflict.ConflictCopy!.Id)!.Text);
        Assert.Contains("(Konflikt", conflict.ConflictCopy.Title);
        Assert.Equal(7, GoalService.Today(project.Id));

        ManuscriptService.SaveText(scene.Id, "Mara ging.", saved.Scene.Text);
        Assert.Equal(4, GoalService.Today(project.Id));
    }

    [Fact]
    public void Search_and_replace_go_through_the_whole_manuscript()
    {
        var id = SampleProjects.Create();
        var hits = ManuscriptService.Search(id, "Mara", wholeWord: true);
        Assert.True(hits.Count >= 3, $"{hits.Count} hits");
        Assert.All(hits, hit => Assert.Equal("Mara", hit.Scene.Text.Substring(hit.Start, hit.Length)));
        Assert.Empty(ManuscriptService.Search(id, "mara", matchCase: true));

        var words = ManuscriptService.WordCount(id);
        var replaced = ManuscriptService.ReplaceAll(id, "Mara", "Marla", wholeWord: true);
        Assert.Equal(hits.Count, replaced);
        Assert.Empty(ManuscriptService.Search(id, "Mara", wholeWord: true));
        Assert.Equal(words, ManuscriptService.WordCount(id));
    }

    [Fact]
    public void An_element_is_found_in_the_scenes_by_its_links_and_its_names()
    {
        var id = SampleProjects.Create();
        var mara = ElementService.Get(SampleProjects.MaraId)!;
        Assert.Contains("Mara", ManuscriptService.NamesOf(mara));
        var scenes = ManuscriptService.ScenesOf(mara);
        Assert.True(scenes.Count >= 3);
        Assert.Contains(scenes, entry => entry.Mentions > 0);
        Assert.Equal(SampleProjects.MaraId, ElementService.FindByName(id, "Mara")!.Id);
    }

    // ---- World, timeline, board -------------------------------------------------------------------------------------

    [Fact]
    public void An_element_keeps_only_the_fields_of_its_kind_and_leaves_no_traces_when_deleted()
    {
        var id = SampleProjects.Create();
        var place = ElementService.Create(id, new ElementInput(ElementKind.Place, "Leuchtfeuer", "Turm",
            Fields: new Dictionary<string, string> { ["atmosphere"] = "windig", ["age"] = "81", ["notes"] = "" }, Aliases: ["Feuer", "Leuchtfeuer", " "]));
        Assert.Equal("windig", place.Field("atmosphere"));
        Assert.False(place.Fields.ContainsKey("age"), "a place has no age");
        Assert.False(place.Fields.ContainsKey("notes"), "an empty field is not kept");
        Assert.Equal(["Feuer"], place.Aliases);
        Assert.Throws<BusinessException>(() => ElementService.Create(id, new ElementInput(ElementKind.Place, "leuchtfeuer")));
        Assert.Throws<BusinessException>(() => ElementService.Update(place.Id, new ElementInput(ElementKind.Item, "Leuchtfeuer")));

        ElementService.Delete(SampleProjects.MaraId);
        Assert.DoesNotContain(ManuscriptService.ScenesInOrder(id), scene => scene.PovId == SampleProjects.MaraId || scene.CharacterIds.Contains(SampleProjects.MaraId));
        Assert.DoesNotContain(TimelineService.List(id), item => item.ElementIds.Contains(SampleProjects.MaraId));
        Assert.DoesNotContain(BoardService.Cards(id), card => card.ElementId == SampleProjects.MaraId);
    }

    [Fact]
    public void A_scene_only_points_to_characters_and_places_of_its_own_project()
    {
        var sample = SampleProjects.Create();
        var other = ProjectService.Create(new ProjectInput("Anderes"));
        var scene = ManuscriptService.ScenesInOrder(other.Id)[0];
        var error = Assert.Throws<BusinessException>(() => ManuscriptService.UpdateDetails(scene.Id, new SceneDetails("Szene", PovId: SampleProjects.MaraId)));
        Assert.Equal(nameof(SceneDetails.PovId), error.Field);
        Assert.Throws<BusinessException>(() => ManuscriptService.UpdateDetails(scene.Id, new SceneDetails("Szene", PlaceId: SampleProjects.MaraId)));
        var updated = ManuscriptService.UpdateDetails(scene.Id, new SceneDetails("Szene", CharacterIds: [SampleProjects.MaraId]));
        Assert.Empty(updated.CharacterIds);
        Assert.Throws<BusinessException>(() => ManuscriptService.MoveScene(scene.Id, ManuscriptService.Outline(sample)[0].Chapter.Id, 0));
    }

    [Fact]
    public void Timeline_events_are_ordered_by_story_time_and_know_their_plot_lines()
    {
        var project = ProjectService.Create(new ProjectInput("Zeit"));
        TimelineService.Create(project.Id, new TimelineEventInput("Später", new DateTime(1912, 4, 15, 2, 20, 0), HasTime: true, Track: "Rückblende"));
        var early = TimelineService.Create(project.Id, new TimelineEventInput("Früher", new DateTime(1912, 4, 10, 12, 0, 0)));
        Assert.Equal(new DateTime(1912, 4, 10), early.Start);
        Assert.Equal(["Früher", "Später"], TimelineService.List(project.Id).Select(item => item.Title));
        Assert.Equal([TimelineService.MainTrack, "Rückblende"], TimelineService.Tracks(project.Id));
        Assert.Equal(nameof(TimelineEventInput.Title), Assert.Throws<BusinessException>(() => TimelineService.Create(project.Id, new TimelineEventInput("", DateTime.Today))).Field);
        var main = TimelineService.Update(early.Id, new TimelineEventInput("Früher", new DateTime(1912, 4, 10), Track: TimelineService.MainTrack));
        Assert.Equal("", main.Track);
    }

    [Fact]
    public void Board_lines_join_two_cards_once_and_go_with_their_cards()
    {
        var project = ProjectService.Create(new ProjectInput("Brett"));
        var a = BoardService.AddCard(project.Id, -50, 99_999, "A");
        var b = BoardService.AddCard(project.Id, 300, 100, "B");
        Assert.Equal(0, a.X);
        Assert.Equal(BoardService.BoardSize - 120, a.Y);
        BoardService.Link(a.Id, b.Id, "kennt");
        BoardService.Link(b.Id, a.Id, "liebt");
        Assert.Equal("liebt", Assert.Single(BoardService.Links(project.Id)).Label);
        Assert.Throws<BusinessException>(() => BoardService.Link(a.Id, a.Id));
        BoardService.DeleteCard(a.Id);
        Assert.Empty(BoardService.Links(project.Id));
        Assert.Single(BoardService.Cards(project.Id));
    }

    // ---- Goals -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_goals_count_days_streaks_and_the_words_the_deadline_asks_for()
    {
        AppClock.Pin(new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.FromHours(1)));
        var project = ProjectService.Create(new ProjectInput("Ziel", TargetWords: 1_000, DailyGoal: 10, Deadline: new DateOnly(2026, 12, 10)));
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        AppClock.Pin(new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.FromHours(1)));
        ManuscriptService.SaveText(scene.Id, string.Join(' ', Enumerable.Repeat("Wort", 100)), "");
        AppClock.Pin(new DateTimeOffset(2026, 11, 29, 18, 0, 0, TimeSpan.FromHours(1)));
        ManuscriptService.SaveText(scene.Id, string.Join(' ', Enumerable.Repeat("Wort", 300)), ManuscriptService.GetScene(scene.Id)!.Text);
        AppClock.Pin(new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.FromHours(1)));

        var progress = GoalService.Progress(project.Id);
        Assert.Equal(300, progress.Words);
        Assert.Equal(0, progress.Today);
        Assert.Equal(2, progress.Streak);
        Assert.Equal(10, progress.DaysLeft);
        Assert.Equal(70, progress.WordsPerDayNeeded);
        Assert.Equal(0.3, progress.Share);
        Assert.Equal(200, progress.BestDay);
        Assert.Equal(new DateOnly(2026, 11, 29), GoalService.Days(project.Id, 30)[^2].Date);
        Assert.Equal(200, GoalService.Days(project.Id, 30)[^2].Words);
    }

    [Fact]
    public void The_reminder_comes_once_a_day_when_the_daily_goal_is_not_reached()
    {
        var project = ProjectService.Create(new ProjectInput("Erinnerung", DailyGoal: 50));
        SettingsService.Remember(settings => settings with { LastProjectId = project.Id });
        var reminders = new List<GoalReminder>();
        void OnDue(object? sender, GoalReminder reminder) => reminders.Add(reminder);
        RoutineService.ReminderDue += OnDue;
        try
        {
            AppClock.Pin(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero).ToLocalTime().Date.AddHours(10));
            RoutineService.Check();
            Assert.Empty(reminders);
            AppClock.Pin(new DateTimeOffset(AppClock.Today.AddHours(19).AddMinutes(1)));
            RoutineService.Check();
            RoutineService.Check();
            Assert.Equal(50, Assert.Single(reminders).Goal);
        }
        finally
        {
            RoutineService.ReminderDue -= OnDue;
        }
    }

    // ---- Analysis --------------------------------------------------------------------------------------------------

    [Fact]
    public void The_style_analysis_points_at_repetitions_filler_words_passive_and_typography()
    {
        const string text = "Der Turm war eigentlich alt. Der Turm wurde 1897 gebaut. Der Wind war wie vom Blitz getroffen. Das ist ist  falsch... - so \"geht\" das nicht .";
        var report = StyleAnalyzer.Analyze(text);
        Assert.Equal(1, report.Count(FindingKind.FillerWord));
        Assert.True(report.Count(FindingKind.Repetition) >= 1, "Turm twice");
        Assert.Equal(1, report.Count(FindingKind.Passive));
        Assert.Equal(1, report.Count(FindingKind.StockPhrase));
        Assert.Equal(1, report.Count(FindingKind.DoubledWord));
        Assert.Equal(1, report.Count(FindingKind.SameStart));
        Assert.True(report.Count(FindingKind.Typography) >= 4, $"{report.Count(FindingKind.Typography)} typography findings");
        Assert.All(report.Findings, finding => Assert.InRange(finding.Start + finding.Length, 1, text.Length));
    }

    [Fact]
    public void Words_sentences_and_readability_are_counted_for_german_prose()
    {
        Assert.Equal(10, TextStatistics.CountWords("Hans-Peter geht’s gut, sagte *sie*. Am 3. März kam er."));
        var sentences = TextStatistics.Sentences("Er kam z. B. am 3. März. Dann ging er! „Wohin?“, fragte sie.\nNeue Zeile ohne Punkt");
        Assert.Equal(4, sentences.Count);
        Assert.Equal("Wort", TextStatistics.StripMarkup("**Wort**"));
        Assert.True(TextStatistics.IsSeparator("* * *"));
        Assert.Equal([new TextRun("ein ", false, false), new TextRun("kursives", true, false), new TextRun(" und ", false, false), new TextRun("fettes", false, true)],
            TextStatistics.Runs("ein *kursives* und **fettes**"));
        var easy = StyleAnalyzer.Analyze("Das Haus ist rot. Der Hund ist alt. Wir sind da.");
        var hard = StyleAnalyzer.Analyze("Die Implementierungsverantwortlichkeiten der Verwaltungsorganisationseinheiten wurden aufgrund unzureichender Kommunikationsstrukturen grundsätzlich neu verteilt.");
        Assert.True(easy.Readability > hard.Readability);
        Assert.Equal("sehr schwer", hard.ReadabilityLabel);
        Assert.Equal(0.5, StyleAnalyzer.DialogueShare("„abcd“ efgh"), 1);
    }

    // ---- Export, project files, backups -----------------------------------------------------------------------------

    [Fact]
    public void Every_export_writes_a_file_of_its_kind()
    {
        var id = SampleProjects.Create();
        var folder = Path.Combine(_data.Folder, "export");
        Directory.CreateDirectory(folder);

        var docx = Path.Combine(folder, "a.docx");
        ExportService.Export(id, new ExportOptions { Format = ExportFormat.Docx }, docx);
        using (var zip = ZipFile.OpenRead(docx))
        {
            using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
            var xml = reader.ReadToEnd();
            Assert.Contains("Der Leuchtturm von Kerrin", xml);
            Assert.Contains("Kapitel 1: Ankunft", xml);
            Assert.Contains("Courier New", new StreamReader(zip.GetEntry("word/styles.xml")!.Open()).ReadToEnd());
        }

        var epub = Path.Combine(folder, "a.epub");
        ExportService.Export(id, new ExportOptions { Format = ExportFormat.Epub }, epub);
        using (var zip = ZipFile.OpenRead(epub))
        {
            Assert.Equal("mimetype", zip.Entries[0].FullName);
            Assert.Equal(zip.Entries[0].Length, zip.Entries[0].CompressedLength);
            Assert.Contains(zip.Entries, entry => entry.FullName == "OEBPS/chapter-001.xhtml");
            System.Xml.Linq.XDocument.Load(zip.GetEntry("OEBPS/chapter-001.xhtml")!.Open());
        }

        foreach (var layout in Enum.GetValues<PageLayout>())
        {
            var pdf = Path.Combine(folder, $"{layout}.pdf");
            ExportService.Export(id, new ExportOptions { Format = ExportFormat.Pdf, Layout = layout }, pdf);
            var bytes = File.ReadAllBytes(pdf);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
            Assert.True(bytes.Length > 5_000, $"{layout}: {bytes.Length} bytes");
        }

        var markdown = Path.Combine(folder, "a.md");
        ExportService.Export(id, new ExportOptions { Format = ExportFormat.Markdown, IncludeSceneTitles = true }, markdown);
        var text = File.ReadAllText(markdown);
        Assert.Contains("## Kapitel 1: Ankunft", text);
        Assert.Contains("### Die Fähre", text);

        var finalOnly = ExportService.Prepare(id, new ExportOptions { MinimumStatus = SceneStatus.Revised });
        Assert.Equal(1, finalOnly.Chapters.Sum(chapter => chapter.Scenes.Count));
        Assert.Throws<BusinessException>(() => ExportService.Export(id, new ExportOptions { ChapterIds = [] }, markdown));
    }

    [Fact]
    public void A_project_file_imports_as_a_new_project_with_its_references()
    {
        var id = SampleProjects.Create();
        var file = Path.Combine(_data.Folder, "kerrin" + BackupService.Extension);
        BackupService.SaveProjectFile(id, file);
        var copy = BackupService.ImportProjectFile(file);

        Assert.NotEqual(id, copy.Id);
        Assert.Equal("Der Leuchtturm von Kerrin (importiert)", copy.Title);
        Assert.Equal(ManuscriptService.WordCount(id), ManuscriptService.WordCount(copy.Id));
        var characters = ElementService.List(copy.Id, ElementKind.Character).Select(element => element.Id).ToHashSet();
        Assert.All(ManuscriptService.ScenesInOrder(copy.Id).Where(scene => scene.PovId is not null), scene => Assert.Contains(scene.PovId!.Value, characters));
        var cards = BoardService.Cards(copy.Id).Select(card => card.Id).ToHashSet();
        Assert.Equal(BoardService.Links(id).Count, BoardService.Links(copy.Id).Count);
        Assert.All(BoardService.Links(copy.Id), link => Assert.Contains(link.FromId, cards));

        File.WriteAllText(file, "{\"format\":\"etwas anderes\"}");
        Assert.Throws<BusinessException>(() => BackupService.ImportProjectFile(file));
    }

    [Fact]
    public void The_backup_writes_every_project_and_keeps_the_newest_few()
    {
        SampleProjects.Create();
        ProjectService.Create(new ProjectInput("Zweites"));
        SettingsService.Update(settings => settings with { KeepBackups = 5 });
        for (var round = 0; round < 7; round++)
        {
            AppClock.Pin(DateTimeOffset.Now.AddMinutes(round));
            Assert.Equal(2, BackupService.BackupNow());
        }

        var backups = BackupService.List();
        Assert.Equal(10, backups.Count);
        Assert.StartsWith(_data.Folder, backups[0].Path);
        Assert.False(BackupService.RunIfDue(), "a daily backup ran a moment ago");
    }

    [Fact]
    public void The_settings_take_only_the_values_they_offer()
    {
        SettingsService.Update(settings => settings with { EditorFontSize = 20, LineSpacing = 1.7, TextWidth = 0 });
        Assert.Equal(20, SettingsService.Get().EditorFontSize);
        Assert.Equal(nameof(AppSettings.EditorFontSize), Assert.Throws<BusinessException>(() => SettingsService.Update(settings => settings with { EditorFontSize = 99 })).Field);
        Assert.Equal(nameof(AppSettings.BackupFolder), Assert.Throws<BusinessException>(() => SettingsService.Update(settings => settings with { BackupFolder = "relativ" })).Field);
        Assert.Throws<BusinessException>(() => SettingsService.Update(settings => settings with { MarkedFindings = ["Unsinn"] }));
        AccessPolicy.UsePolicyReaderForTests(name => name == "LockConfiguration");
        Assert.Throws<BusinessException>(() => SettingsService.Update(settings => settings with { EditorFontSize = 18 }));
    }

    [Fact]
    public void The_window_place_and_mode_are_remembered_and_a_strange_mode_is_normal()
    {
        Assert.Equal((null, null, "Normal"), (SettingsService.Get().WindowX, SettingsService.Get().WindowY, SettingsService.Get().WindowMode));

        SettingsService.Remember(settings => settings with { WindowX = -1800, WindowY = 120, WindowMode = "Maximized" });
        SettingsStore.Reset();
        Assert.Equal((-1800, 120, "Maximized"), (SettingsService.Get().WindowX, SettingsService.Get().WindowY, SettingsService.Get().WindowMode));

        SettingsService.Remember(settings => settings with { WindowMode = "Minimized" });
        Assert.Equal("Normal", SettingsService.Get().WindowMode);
    }
}
