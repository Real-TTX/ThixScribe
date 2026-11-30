using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>
/// "Ziele": where the open project stands with its goals – tiles for today (against the daily goal), the streak, the manuscript (against
/// the word goal), the deadline and the words per day it asks for, the day the book is done at this pace, the average and the best day –,
/// the words of the last 30 days as a chart with the daily goal as its line, the words per chapter and the scenes by status. "Ziele
/// ändern" opens the goals in the project's form. Tiles that do not apply (no deadline, no pace yet) are hidden.
/// </summary>
public sealed class GoalsPage : UserControl, IProjectPage
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly SceneStatus[] Statuses = [SceneStatus.Idea, SceneStatus.Draft, SceneStatus.Revised, SceneStatus.Final];

    private readonly ContentControl _body = new();
    private readonly Control _projectView;
    private readonly Control _noProjectView;
    private readonly ActionBar _actions = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly Button _editButton = new();
    private readonly InfoBar _message = new();
    private readonly TilePanel _tiles = new() { MinTileWidth = 160 };
    private readonly StatTile _today = new("edit", "Heute");
    private readonly StatTile _streak = new("activity", "Serie");
    private readonly StatTile _manuscript = new("file-text", "Manuskript");
    private readonly StatTile _deadline = new("calendar", "Abgabetermin");
    private readonly StatTile _finish = new("clock", "Bei diesem Tempo fertig am");
    private readonly StatTile _average = new("bar-chart", "Ø pro Tag");
    private readonly StatTile _bestDay = new("star", "Bester Tag");
    private readonly ProgressBar _todayProgress = new() { Maximum = 1 };
    private readonly ProgressBar _manuscriptProgress = new() { Maximum = 1 };
    private readonly BarChart _chart = new() { Height = 250 };
    private readonly TextBlock _chartSummary = new();
    private readonly BarList _chapters = new() { MaxLabelWidth = 170 };
    private readonly TextBlock _chaptersEmpty = new() { Text = "Noch keine Kapitel." };
    private readonly SegmentedBar _statusBar = new();
    private readonly TextBlock _statusSummary = new();
    private Guid? _projectId;
    private int _refreshPosted;

    public GoalsPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _todayProgress.Themed("MatProgress");
        _manuscriptProgress.Themed("MatProgress");
        _projectView = BuildProjectView();
        _noProjectView = BuildNoProjectView();

        _editButton.Content = new IconLabel { Icon = "edit", Text = "Ziele ändern" };
        _editButton.Click += (_, _) => EditGoals();
        _actions.Children.Add(_editButton);

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = "Ziele", Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = "Wie weit dein Buch ist und wie viel du schreibst: heute, in den letzten 30 Tagen und auf dem Weg zum Abgabetermin. Gezählt werden Netto-Wörter – geschrieben minus gelöscht, auf all deinen Geräten.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left,
        }.Themed("MatText.Muted");
        Grid.SetRow(intro, 1);
        page.Children.Add(intro);
        Grid.SetRow(_message, 2);
        page.Children.Add(_message);
        Grid.SetRow(_body, 3);
        page.Children.Add(_body);
        Grid.SetRow(_actions, 4);
        page.Children.Add(_actions);
        Content = page;
        ShowProject(null);

        DataEvents.Changed += (_, change) =>
        {
            if (change.ProjectId != _projectId || change.Kind is not (EntityKind.Project or EntityKind.Chapter or EntityKind.Scene or EntityKind.Day)
                || Interlocked.Exchange(ref _refreshPosted, 1) == 1)
            {
                return;
            }

            Ui.Post(() =>
            {
                Interlocked.Exchange(ref _refreshPosted, 0);
                if (TopLevel.GetTopLevel(this) is not null)
                {
                    Refresh();
                }
            });
        };
    }

    public Guid? ProjectId => _projectId;

    public TilePanel Tiles => _tiles;

    public StatTile TodayTile => _today;

    public StatTile StreakTile => _streak;

    public StatTile ManuscriptTile => _manuscript;

    public StatTile DeadlineTile => _deadline;

    public StatTile FinishTile => _finish;

    public BarChart Chart => _chart;

    public BarList Chapters => _chapters;

    public SegmentedBar StatusBar => _statusBar;

    public Button EditGoalsButton => _editButton;

    public void ShowProject(Guid? projectId)
    {
        _projectId = projectId;
        _actions.IsVisible = projectId is not null;
        _body.Content = projectId is null ? _noProjectView : _projectView;
        Refresh();
    }

    /// <summary>Reads the numbers of the open project again.</summary>
    public void Refresh()
    {
        if (_projectId is not { } projectId)
        {
            return;
        }

        ProjectProgress progress;
        List<DayWords> days;
        List<ChapterOutline> outline;
        try
        {
            progress = GoalService.Progress(projectId);
            days = GoalService.Days(projectId, 30);
            outline = ManuscriptService.Outline(projectId);
            _message.Hide();
        }
        catch (BusinessException exception)
        {
            // the project is gone (deleted here or on another device): the window goes back to the projects
            _message.Show(exception.Message, InfoSeverity.Warning);
            return;
        }

        ShowTiles(progress, days);
        ShowChart(progress, days);
        ShowChapters(outline);
        ShowStatuses(outline);
    }

    private void EditGoals()
    {
        if (_projectId is not { } projectId || Ui.WindowOf(this) is not MainWindow window)
        {
            return;
        }

        window.ShowProjects();
        window.ProjectsPage.ShowEdit(projectId);
        var tabs = window.ProjectsPage.Form.Tabs;
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(tab => tab.Header as string == "Ziele") ?? tabs.SelectedItem;
    }

    // ---- Building ------------------------------------------------------------------------------------------------

    private Control BuildProjectView()
    {
        _tiles.Children.AddRange([_today, _streak, _manuscript, _deadline, _finish, _average, _bestDay]);
        AutomationProperties.SetName(_chart, "Wörter pro Tag in den letzten 30 Tagen");
        _chartSummary.Themed("MatText.Muted");
        _chartSummary.Margin = new Thickness(0, 0, 0, 8);
        var chartCard = Card("Die letzten 30 Tage", _chartSummary, _chart);

        _chaptersEmpty.Themed("MatText.Muted");
        var chaptersCard = Card("Wörter je Kapitel", Description("In der Reihenfolge des Manuskripts."), new StackPanel { Children = { _chapters, _chaptersEmpty } });
        _statusSummary.Themed("MatText.Muted");
        _statusSummary.Margin = new Thickness(0, 0, 0, 10);
        AutomationProperties.SetName(_statusBar, "Szenen nach Status");
        var statusCard = Card("Szenen nach Status", _statusSummary, _statusBar);
        var lower = new TilePanel { MinTileWidth = 340, Spacing = 16, Children = { chaptersCard, statusCard } };

        var content = new StackPanel { Spacing = 16, Margin = new Thickness(0, 0, 16, 0), Children = { _tiles, chartCard, lower } };
        return new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, -16, 0) };
    }

    private Control BuildNoProjectView()
    {
        var button = new Button { Content = new IconLabel { Icon = "book", Text = "Zu den Projekten" }, HorizontalAlignment = HorizontalAlignment.Left }.Themed("MatButton.Primary");
        button.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Öffne zuerst ein Projekt – dann siehst du hier seine Ziele und wie viel du geschrieben hast." }.Themed("MatText.Muted"),
                button,
            },
        };
    }

    private static TextBlock Description(string text) => new TextBlock { Text = text, Margin = new Thickness(0, 0, 0, 10) }.Themed("MatText.Muted");

    private static Border Card(string title, Control description, Control content) => new Border
    {
        Child = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsMd }.Use(TextBlock.ForegroundProperty, "Mat.Text"),
                description,
                content,
            },
        },
    }.Themed("MatCard");

    // ---- Showing -------------------------------------------------------------------------------------------------

    private void ShowTiles(ProjectProgress progress, List<DayWords> days)
    {
        // today against the daily goal
        _today.Value = ChartPaint.Number(progress.Today);
        if (progress.DailyGoal <= 0)
        {
            _today.SetDetail(progress.Today == 1 ? "Wort heute – ohne Tagesziel" : "Wörter heute – ohne Tagesziel");
            _today.Extra = null;
        }
        else
        {
            _todayProgress.Value = progress.TodayShare ?? 0;
            _todayProgress.Use(ProgressBar.ForegroundProperty, progress.IsDailyGoalReached ? "Mat.Success" : "Mat.Accent");
            _today.Extra = _todayProgress;
            if (progress.IsDailyGoalReached)
            {
                _today.SetDetail($"Tagesziel erreicht ({TextStatistics.Format(progress.DailyGoal)})", "check-circle", "Mat.SuccessText");
            }
            else
            {
                _today.SetDetail($"von {TextStatistics.Format(progress.DailyGoal)} Wörtern · noch {TextStatistics.Format(progress.DailyGoal - Math.Max(0, progress.Today))}");
            }
        }

        // the streak
        _streak.Value = progress.Streak == 1 ? "1 Tag" : $"{progress.Streak} Tage";
        _streak.SetDetail(progress.Streak > 0 ? "in Folge geschrieben" : "Schreib heute, dann beginnt eine neue Serie.");

        // the manuscript against the word goal
        _manuscript.Value = TextStatistics.Format(progress.Words);
        if (progress.Share is { } share)
        {
            _manuscriptProgress.Value = share;
            _manuscript.Extra = _manuscriptProgress;
            _manuscript.SetDetail($"von {TextStatistics.Format(progress.TargetWords)} Wörtern · {Percent(share)}");
        }
        else
        {
            _manuscript.Extra = null;
            _manuscript.SetDetail("Wörter – ohne Wortziel");
        }

        // the deadline
        _deadline.IsVisible = progress.Deadline is not null;
        if (progress.Deadline is { } deadline)
        {
            _deadline.Value = deadline.ToString("dd.MM.yyyy", German);
            var left = progress.DaysLeft ?? 0;
            var detail = left == 0 ? "Der Termin ist erreicht." : left == 1 ? "noch 1 Tag" : $"noch {TextStatistics.Format(left)} Tage";
            if (progress.WordsPerDayNeeded is { } perDay && left > 0)
            {
                detail += perDay == 0 ? " · Wortziel erreicht" : $" · {TextStatistics.Format(perDay)} Wörter pro Tag nötig";
            }

            _deadline.SetDetail(detail);
        }

        // the day the book is done at this pace
        _finish.IsVisible = progress.FinishedAround is not null;
        if (progress.FinishedAround is { } finished)
        {
            _finish.Value = finished.ToString("dd.MM.yyyy", German);
            if (progress.Deadline is { } due && finished > due)
            {
                _finish.SetDetail($"nach dem Abgabetermin – bei Ø {TextStatistics.Format(progress.AveragePerDay)} Wörtern pro Tag", "alert", "Mat.WarningText");
            }
            else
            {
                _finish.SetDetail($"bei Ø {TextStatistics.Format(progress.AveragePerDay)} Wörtern pro Tag");
            }
        }

        _average.Value = TextStatistics.Format(progress.AveragePerDay);
        _average.SetDetail("Wörter pro Tag in den letzten 30 Tagen");

        var best = days.Where(day => day.Words > 0).MaxBy(day => day.Words);
        _bestDay.Value = best is null ? "–" : TextStatistics.Format(best.Words);
        _bestDay.SetDetail(best is null ? "In den letzten 30 Tagen noch nichts geschrieben." : $"Wörter am {best.Date.ToString("ddd, d. MMMM", German)}");
    }

    private void ShowChart(ProjectProgress progress, List<DayWords> days)
    {
        var today = DateOnly.FromDateTime(AppClock.Today);
        _chart.Bars = days.Select((day, index) => new ChartBar(
            day.Words,
            AxisLabel(day.Date, today, days.Count - 1 - index),
            day.Words switch
            {
                0 => "Nichts geschrieben",
                1 => "1 Wort",
                -1 => "−1 Wort",
                _ => $"{ChartPaint.Number(day.Words)} Wörter",
            },
            (day.Date == today ? "Heute, " : "") + day.Date.ToString("dddd, d. MMMM yyyy", German)
                + (day.Minutes > 0 ? $"\n{TextStatistics.Format(day.Minutes)} Min. geschrieben" : "")
                + (day.Words < 0 ? "\nmehr gelöscht als geschrieben" : ""))).ToList();
        _chart.ReferenceValue = progress.DailyGoal > 0 ? progress.DailyGoal : null;
        _chart.ReferenceLabel = progress.DailyGoal > 0 ? $"Tagesziel {TextStatistics.Format(progress.DailyGoal)}" : null;

        var written = days.Count(day => day.Words > 0);
        var total = days.Sum(day => day.Words);
        var reached = progress.DailyGoal > 0 ? days.Count(day => day.Words >= progress.DailyGoal) : 0;
        var summary = $"{Texts.Words(total)} an {written} {(written == 1 ? "Tag" : "Tagen")}";
        if (progress.DailyGoal > 0)
        {
            summary += reached == 0 ? " · Tagesziel noch an keinem Tag erreicht" : $" · Tagesziel an {reached} {(reached == 1 ? "Tag" : "Tagen")} erreicht";
        }

        _chartSummary.Text = summary + ". Zeig auf einen Balken (oder wähle ihn mit den Pfeiltasten) für Datum, Wörter und Minuten.";
        _chart.Summary = summary;
    }

    /// <summary>"Heute" under the last bar, weekday and date under every seventh before it, nothing under the others.</summary>
    private static string AxisLabel(DateOnly date, DateOnly today, int daysBack) =>
        date == today ? "Heute" : daysBack % 7 == 0 ? date.ToString("ddd d.M.", German) : "";

    private void ShowChapters(List<ChapterOutline> outline)
    {
        _chapters.Show(outline.Select(chapter => new ListBar(chapter.Chapter.Title, chapter.WordCount, TextStatistics.Format(chapter.WordCount),
            $"{chapter.Chapter.Title}: {Texts.Words(chapter.WordCount)} in {chapter.Scenes.Count} {(chapter.Scenes.Count == 1 ? "Szene" : "Szenen")}")).ToList());
        _chapters.IsVisible = outline.Count > 0;
        _chaptersEmpty.IsVisible = outline.Count == 0;
    }

    private void ShowStatuses(List<ChapterOutline> outline)
    {
        var scenes = outline.SelectMany(chapter => chapter.Scenes).ToList();
        var counts = Statuses.Select(status => (Status: status, Count: scenes.Count(scene => scene.Status == status))).ToList();
        // the stages from idea to final as steps of one hue; the legend under the bar names them with their counts
        _statusBar.Segments = counts.Select(item => new BarSegment(Texts.StatusOf(item.Status), item.Count, item.Count.ToString(German),
            $"{Texts.StatusOf(item.Status)}: {SceneCount(item.Count)} ({Percent(scenes.Count == 0 ? 0 : (double)item.Count / scenes.Count)})")).ToList();
        _statusSummary.Text = scenes.Count == 0 ? "Noch keine Szenen." : $"{SceneCount(scenes.Count)} – wie weit sie sind.";
    }

    private static string SceneCount(int count) => count == 1 ? "1 Szene" : $"{TextStatistics.Format(count)} Szenen";

    private static string Percent(double share) => (100 * share).ToString(share is > 0 and < 0.01 ? "0.0" : "0", German) + " %";
}
