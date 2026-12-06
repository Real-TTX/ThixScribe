using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Pages;

namespace ThixScribe.Tests;

/// <summary>
/// The pages "Analyse" and "Ziele" with the sample project, driven like a user would: the findings with their filter and the way into the
/// manuscript, the settings of the marking, the tiles and the chart of the goals (set THIXSCRIBE_SCREENSHOTS to a folder to keep pictures
/// of both pages, light and dark, wide and narrow).
/// </summary>
public sealed class AnalysisAndGoalsPageTests
{
    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("THIXSCRIBE_SCREENSHOTS");

    [AvaloniaFact]
    public void The_analysis_of_the_sample_lists_its_findings_and_filters_them_by_kind()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowAnalysis();
        var page = window.AnalysisPage;
        WaitForAnalysis(window, page);

        var report = Assert.IsType<ManuscriptReport>(page.Report);
        Assert.NotEmpty(report.Findings);
        Assert.Equal(report.Findings.Count, page.Findings.ItemCount);
        Assert.Equal($"{TextStatistics.Format(report.Findings.Count)} Hinweise", page.Count.Text);
        Assert.Equal(TextStatistics.Format(report.Overall.Numbers.Words), page.Tiles.Children.OfType<StatTile>().First(tile => tile.Label == "Wörter").Value);
        Assert.Equal(ManuscriptService.WordCount(SampleProjects.ProjectId), report.Overall.Numbers.Words);
        Assert.Equal(4, page.ChapterWords.Rows.Count);
        Assert.NotEmpty(page.FrequentWords.Rows);

        // the kind filter names every kind that was found, with its count; choosing one leaves only its findings
        var choices = page.KindFilter.Items.Cast<AnalysisPage.KindChoice>().ToList();
        Assert.Null(choices[0].Kind);
        var kinds = report.Findings.Select(finding => finding.Finding.Kind).Distinct().Order().ToList();
        Assert.Equal(kinds, choices.Skip(1).Select(choice => choice.Kind!.Value));
        var kind = kinds[0];
        var expected = report.Findings.Count(finding => finding.Finding.Kind == kind);
        Assert.Equal($"{StyleAnalyzer.NameOf(kind)} ({expected})", choices[1].Label);
        page.KindFilter.SelectedIndex = 1;
        Settle(window);
        Assert.Equal(expected, page.Findings.ItemCount);
        Assert.All(Rows(page), row => Assert.Equal(kind, row.Finding.Finding.Kind));
        Assert.Equal($"{expected} von {TextStatistics.Format(report.Findings.Count)} Hinweisen", page.Count.Text);

        // the search looks into the message and the snippet; sorting by kind groups the kinds
        page.KindFilter.SelectedIndex = 0;
        page.Search.Text = "Füllwort";
        Settle(window);
        Assert.All(Rows(page), row => Assert.Equal(FindingKind.FillerWord, row.Finding.Finding.Kind));
        page.Search.Text = "";
        page.Sort.SelectedIndex = 1;
        Settle(window);
        var sorted = Rows(page).Select(row => row.Finding.Finding.Kind).ToList();
        Assert.Equal(sorted.Order(), sorted);

        // the snippet marks the place of the finding
        var first = Rows(page)[0];
        var (start, length) = first.Marked();
        Assert.True(length > 0);
        Assert.Equal(first.SceneText.Substring(first.Finding.Finding.Start, length).Replace('\n', ' '), first.Finding.Snippet.Substring(start, length));
        window.Close();
    }

    [AvaloniaFact]
    public void Im_Manuskript_zeigen_opens_the_scene_of_the_finding_also_with_Enter()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowAnalysis();
        var page = window.AnalysisPage;
        WaitForAnalysis(window, page);
        Assert.NotNull(page.Findings.SelectedItem);
        Assert.True(page.ShowInManuscriptButton.IsEnabled);

        page.ShowInManuscriptButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ManuscriptPage>(window.CurrentPage);

        // back to the analysis: the text did not change, so the result stays; Enter on a finding does the same as the button
        window.ShowAnalysis();
        Settle(window);
        Assert.False(page.IsAnalyzing);
        page.Findings.SelectedIndex = page.Findings.ItemCount - 1;
        Settle(window);
        page.Findings.ContainerFromIndex(page.Findings.SelectedIndex)!.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
        Assert.IsType<ManuscriptPage>(window.CurrentPage);
        window.Close();
    }

    [AvaloniaFact]
    public void A_changed_text_or_another_scope_is_analysed_again()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowAnalysis();
        var page = window.AnalysisPage;
        WaitForAnalysis(window, page);
        var before = page.Report!;

        // one scene: only its findings
        var scene = ManuscriptService.GetScene(SampleProjects.FirstSceneId)!;
        page.Scope.SelectedIndex = 2; // Ganzes Manuskript, Kapitel "Ankunft", its first scene "Die Fähre"
        WaitForAnalysis(window, page);
        Assert.NotSame(before, page.Report);
        Assert.All(page.Report!.Findings, finding => Assert.Equal(SampleProjects.FirstSceneId, finding.SceneId));
        Assert.Equal(scene.WordCount, page.Report.Overall.Numbers.Words);

        // the text changes while the page is away: shown again, it analyses the new text
        window.ShowManuscript();
        Settle(window);
        ManuscriptService.SaveText(scene.Id, scene.Text + "\n\nEs war eigentlich eigentlich ziemlich still.", scene.Text);
        window.ShowAnalysis();
        WaitForAnalysis(window, page);
        Assert.Contains(page.Report!.Findings, finding => finding.Finding.Kind == FindingKind.DoubledWord);
        window.Close();
    }

    [AvaloniaFact]
    public void The_marking_while_writing_is_saved_and_locked_by_the_policy()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowAnalysis();
        var page = window.AnalysisPage;
        WaitForAnalysis(window, page);
        page.Tabs.SelectedIndex = 3;
        Settle(window);

        Assert.False(page.MarkSwitch.IsChecked);
        Assert.All(page.KindBoxes, item => Assert.False(item.Box.IsEnabled));
        page.MarkSwitch.IsChecked = true;
        Settle(window);
        Assert.True(SettingsService.Get().MarkStyleWhileWriting);
        Assert.All(page.KindBoxes, item => Assert.True(item.Box.IsEnabled && item.Box.IsChecked == true));

        // one kind less: the others are stored by name; all again: the empty list (= all)
        Box(page, FindingKind.FillerWord).IsChecked = false;
        Settle(window);
        Assert.Equal(Enum.GetNames<FindingKind>().Where(name => name != nameof(FindingKind.FillerWord)), SettingsService.Get().MarkedFindings);
        Box(page, FindingKind.FillerWord).IsChecked = true;
        Settle(window);
        Assert.Empty(SettingsService.Get().MarkedFindings);

        // the last kind cannot go (an empty list would mean all of them)
        foreach (var (_, box) in page.KindBoxes.Skip(1))
        {
            box.IsChecked = false;
        }

        Settle(window);
        Assert.Equal([nameof(FindingKind.Repetition)], SettingsService.Get().MarkedFindings);
        page.KindBoxes[0].Box.IsChecked = false;
        Settle(window);
        Assert.True(page.KindBoxes[0].Box.IsChecked);
        Assert.Equal([nameof(FindingKind.Repetition)], SettingsService.Get().MarkedFindings);
        Assert.True(page.MarkMessage.IsVisible);

        // an administrator locked the settings: the controls are off, the message says why, nothing changes
        AccessPolicy.UsePolicyReaderForTests(name => name == "LockConfiguration");
        window.ShowGoals();
        window.ShowAnalysis();
        Settle(window);
        Assert.False(page.MarkSwitch.IsEnabled);
        Assert.All(page.KindBoxes, item => Assert.False(item.Box.IsEnabled));
        Assert.True(page.MarkMessage.IsVisible);
        Assert.Contains("LockConfiguration", page.MarkMessage.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void The_goals_show_today_the_30_days_of_the_sample_the_chapters_and_the_statuses()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowGoals();
        Settle(window);
        var page = window.GoalsPage;
        var progress = GoalService.Progress(SampleProjects.ProjectId);

        Assert.Equal("140", page.TodayTile.Value);
        Assert.Equal("von 600 Wörtern · noch 460", page.TodayTile.Detail);
        Assert.True(page.DeadlineTile.IsVisible);
        Assert.Contains("noch 120 Tage", page.DeadlineTile.Detail);
        Assert.Equal(TextStatistics.Format(progress.Words), page.ManuscriptTile.Value);
        Assert.Equal(progress.Streak == 1 ? "1 Tag" : $"{progress.Streak} Tage", page.StreakTile.Value);

        // 30 bars, today last, the daily goal as the line
        Assert.Equal(30, page.Chart.Bars.Count);
        Assert.Equal(140, page.Chart.Bars[^1].Value);
        Assert.Equal("Heute", page.Chart.Bars[^1].AxisLabel);
        Assert.Equal(GoalService.Days(SampleProjects.ProjectId, 30).Select(day => (double)day.Words), page.Chart.Bars.Select(bar => bar.Value));
        Assert.Equal(600, page.Chart.ReferenceValue);
        Assert.Equal(5, page.Chart.Bars.Count(bar => bar.AxisLabel.Length > 0));
        page.Chart.Highlight(29);
        Assert.Equal("140 Wörter", page.Chart.Bars[page.Chart.HighlightedIndex!.Value].TipValue);

        // words per chapter and the scenes by status (Idee 2, Rohfassung 2, Überarbeitet 1, Fertig 0)
        Assert.Equal(["Ankunft", "Fragen", "Die Sturmnacht", "Das Licht"], page.Chapters.Rows.Select(row => row.Label));
        Assert.Equal([2.0, 2, 1, 0], page.StatusBar.Segments.Select(segment => segment.Value));
        Assert.Equal(["Idee", "Rohfassung", "Überarbeitet", "Fertig"], page.StatusBar.Segments.Select(segment => segment.Name));

        // writing more today: the page follows
        GoalService.RecordMinute(SampleProjects.ProjectId);
        var scene = ManuscriptService.GetScene(SampleProjects.FirstSceneId)!;
        ManuscriptService.SaveText(scene.Id, scene.Text + "\n\n" + string.Join(" ", Enumerable.Repeat("Wellen", 500)), scene.Text);
        Settle(window);
        Assert.Equal("640", page.TodayTile.Value);
        Assert.StartsWith("Tagesziel erreicht", page.TodayTile.Detail);
        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_deadline_the_deadline_tile_is_hidden_and_Ziele_aendern_opens_the_goals_of_the_project()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowGoals();
        Settle(window);
        var page = window.GoalsPage;
        Assert.True(page.DeadlineTile.IsVisible);

        var project = ProjectService.Get(SampleProjects.ProjectId)!;
        ProjectService.Update(project.Id, new ProjectInput(project.Title, project.Subtitle, project.Author, project.Genre, project.Status, project.Description,
            project.TargetWords, project.DailyGoal, Deadline: null));
        Settle(window);
        Assert.False(page.DeadlineTile.IsVisible);
        Assert.True(page.FinishTile.IsVisible);

        // a new project without goals and without words: no deadline, no pace, an empty chart
        var empty = ProjectService.Create(new ProjectInput("Ohne Ziele", DailyGoal: 0, TargetWords: 0));
        window.OpenProject(empty.Id);
        window.ShowGoals();
        Settle(window);
        Assert.False(page.DeadlineTile.IsVisible);
        Assert.False(page.FinishTile.IsVisible);
        Assert.Null(page.Chart.ReferenceValue);
        Assert.All(page.Chart.Bars, bar => Assert.Equal(0, bar.Value));
        Assert.Equal(2, page.Tiles.Children.Count(tile => !tile.IsVisible));

        page.EditGoalsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ProjectsPage>(window.CurrentPage);
        Assert.Same(window.ProjectsPage.Form, window.ProjectsPage.Content);
        Assert.Equal("Ziele", (window.ProjectsPage.Form.Tabs.SelectedItem as TabItem)?.Header);
        Assert.Equal("Ohne Ziele", window.ProjectsPage.Form.TitleBox.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Without_an_open_project_both_pages_lead_to_the_projects()
    {
        using var data = new TestData();
        var window = Open();
        Assert.Null(window.CurrentProjectId);
        foreach (var show in new Action[] { window.ShowAnalysis, window.ShowGoals })
        {
            show();
            Settle(window);
            var page = (Control)window.CurrentPage!;
            var button = page.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Content is IconLabel { Text: "Zu den Projekten" });
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            Assert.IsType<ProjectsPage>(window.CurrentPage);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void Both_pages_render_in_light_and_dark_wide_and_narrow()
    {
        using var data = new TestData();
        SampleProjects.Create();
        foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            foreach (var width in new[] { 1360, 1000 })
            {
                var window = Open(width, 860);
                window.OpenProject(SampleProjects.ProjectId);
                window.ShowAnalysis();
                WaitForAnalysis(window, window.AnalysisPage);
                Save(window, $"analysis-{width}-{theme}");
                foreach (var (tab, name) in new[] { (1, "chapters"), (2, "words"), (3, "marking") })
                {
                    window.AnalysisPage.Tabs.SelectedIndex = tab;
                    Settle(window);
                    Save(window, $"analysis-{name}-{width}-{theme}");
                }

                window.ShowGoals();
                Settle(window, waitLonger: true);
                Save(window, $"goals-{width}-{theme}");
                window.GoalsPage.Chart.Highlight(26);
                Settle(window);
                Save(window, $"goals-tip-{width}-{theme}");
                window.GoalsPage.GetVisualDescendants().OfType<ScrollViewer>().First().ScrollToEnd();
                Settle(window);
                Save(window, $"goals-end-{width}-{theme}");
                window.Close();
            }
        }

        Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
    }

    private static List<AnalysisPage.FindingRow> Rows(AnalysisPage page) => page.Findings.Items.Cast<AnalysisPage.FindingRow>().ToList();

    private static CheckBox Box(AnalysisPage page, FindingKind kind) => page.KindBoxes.Single(item => item.Kind == kind).Box;

    private static void WaitForAnalysis(Window window, AnalysisPage page)
    {
        Settle(window);
        WaitUntil(window, () => !page.IsAnalyzing && page.Report is not null);
        Settle(window);
        Assert.False(page.IsAnalyzing);
    }

    private static MainWindow Open(double width = 1360, double height = 860)
    {
        SettingsService.Remember(settings => settings with { WindowWidth = width, WindowHeight = height });
        var window = new MainWindow { Width = width, Height = height }.HiddenOnExit();
        window.ShowFromTray();
        window.Width = width;
        window.Height = height;
        Settle(window);
        return window;
    }

    /// <summary>Runs the dispatcher until the condition holds (background work), at most five seconds.</summary>
    private static void WaitUntil(Window window, Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Settle(window);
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

    private static void Save(Window window, string name)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (ShotFolder is null)
        {
            return;
        }

        Directory.CreateDirectory(ShotFolder);
        frame.Save(Path.Combine(ShotFolder, $"{name}.png"));
    }
}
