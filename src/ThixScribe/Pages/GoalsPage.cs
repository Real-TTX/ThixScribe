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
    private readonly StatTile _today = new("edit", T("Heute", "Today"));
    private readonly StatTile _streak = new("activity", T("Serie", "Streak"));
    private readonly StatTile _manuscript = new("file-text", T("Manuskript", "Manuscript"));
    private readonly StatTile _deadline = new("calendar", T("Abgabetermin", "Deadline"));
    private readonly StatTile _finish = new("clock", T("Bei diesem Tempo fertig am", "Finished at this pace on"));
    private readonly StatTile _average = new("bar-chart", T("Ø pro Tag", "Ø per day"));
    private readonly StatTile _bestDay = new("star", T("Bester Tag", "Best day"));
    private readonly ProgressBar _todayProgress = new() { Maximum = 1 };
    private readonly ProgressBar _manuscriptProgress = new() { Maximum = 1 };
    private readonly BarChart _chart = new() { Height = 250 };
    private readonly TextBlock _chartSummary = new();
    private readonly BarList _chapters = new() { MaxLabelWidth = 170 };
    private readonly TextBlock _chaptersEmpty = new() { Text = T("Noch keine Kapitel.", "No chapters yet.") };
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

        _editButton.Content = new IconLabel { Icon = "edit", Text = T("Ziele ändern", "Change goals") };
        _editButton.Click += (_, _) => EditGoals();
        _actions.Children.Add(_editButton);

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = T("Ziele", "Goals"), Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = T("Wie weit dein Buch ist und wie viel du schreibst: heute, in den letzten 30 Tagen und auf dem Weg zum Abgabetermin. Gezählt werden Netto-Wörter – geschrieben minus gelöscht, auf all deinen Geräten.",
                "How far your book is and how much you write: today, in the last 30 days and on the way to the deadline. Net words are counted – written minus deleted, on all your devices."),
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
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().FirstOrDefault(tab => tab.Header as string == T("Ziele", "Goals")) ?? tabs.SelectedItem;
    }

    // ---- Building ------------------------------------------------------------------------------------------------

    private Control BuildProjectView()
    {
        _tiles.Children.AddRange([_today, _streak, _manuscript, _deadline, _finish, _average, _bestDay]);
        AutomationProperties.SetName(_chart, T("Wörter pro Tag in den letzten 30 Tagen", "Words per day in the last 30 days"));
        _chartSummary.Themed("MatText.Muted");
        _chartSummary.Margin = new Thickness(0, 0, 0, 8);
        var chartCard = Card(T("Die letzten 30 Tage", "The last 30 days"), _chartSummary, _chart);

        _chaptersEmpty.Themed("MatText.Muted");
        var chaptersCard = Card(T("Wörter je Kapitel", "Words per chapter"), Description(T("In der Reihenfolge des Manuskripts.", "In the order of the manuscript.")),
            new StackPanel { Children = { _chapters, _chaptersEmpty } });
        _statusSummary.Themed("MatText.Muted");
        _statusSummary.Margin = new Thickness(0, 0, 0, 10);
        AutomationProperties.SetName(_statusBar, T("Szenen nach Status", "Scenes by status"));
        var statusCard = Card(T("Szenen nach Status", "Scenes by status"), _statusSummary, _statusBar);
        var lower = new TilePanel { MinTileWidth = 340, Spacing = 16, Children = { chaptersCard, statusCard } };

        var content = new StackPanel { Spacing = 16, Margin = new Thickness(0, 0, 16, 0), Children = { _tiles, chartCard, lower } };
        return new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, -16, 0) };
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
                new TextBlock { Text = T("Öffne zuerst ein Projekt – dann siehst du hier seine Ziele und wie viel du geschrieben hast.", "Open a project first – then you see its goals here and how much you have written.") }.Themed("MatText.Muted"),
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
            _today.SetDetail(progress.Today == 1 ? T("Wort heute – ohne Tagesziel", "word today – no daily goal") : T("Wörter heute – ohne Tagesziel", "words today – no daily goal"));
            _today.Extra = null;
        }
        else
        {
            _todayProgress.Value = progress.TodayShare ?? 0;
            _todayProgress.Use(ProgressBar.ForegroundProperty, progress.IsDailyGoalReached ? "Mat.Success" : "Mat.Accent");
            _today.Extra = _todayProgress;
            if (progress.IsDailyGoalReached)
            {
                _today.SetDetail(F("Tagesziel erreicht ({0})", "Daily goal reached ({0})", TextStatistics.Format(progress.DailyGoal)), "check-circle", "Mat.SuccessText");
            }
            else
            {
                _today.SetDetail(F("von {0} Wörtern · noch {1}", "of {0} words · {1} to go",
                    TextStatistics.Format(progress.DailyGoal), TextStatistics.Format(progress.DailyGoal - Math.Max(0, progress.Today))));
            }
        }

        // the streak
        _streak.Value = progress.Streak == 1 ? T("1 Tag", "1 day") : F("{0} Tage", "{0} days", progress.Streak);
        _streak.SetDetail(progress.Streak > 0 ? T("in Folge geschrieben", "written in a row") : T("Schreib heute, dann beginnt eine neue Serie.", "Write today and a new streak begins."));

        // the manuscript against the word goal
        _manuscript.Value = TextStatistics.Format(progress.Words);
        if (progress.Share is { } share)
        {
            _manuscriptProgress.Value = share;
            _manuscript.Extra = _manuscriptProgress;
            _manuscript.SetDetail(F("von {0} Wörtern · {1}", "of {0} words · {1}", TextStatistics.Format(progress.TargetWords), Percent(share)));
        }
        else
        {
            _manuscript.Extra = null;
            _manuscript.SetDetail(T("Wörter – ohne Wortziel", "words – no word goal"));
        }

        // the deadline
        _deadline.IsVisible = progress.Deadline is not null;
        if (progress.Deadline is { } deadline)
        {
            _deadline.Value = ShortDate(deadline);
            var left = progress.DaysLeft ?? 0;
            var detail = left == 0 ? T("Der Termin ist erreicht.", "The deadline has come.") : left == 1 ? T("noch 1 Tag", "1 day left") : F("noch {0} Tage", "{0} days left", TextStatistics.Format(left));
            if (progress.WordsPerDayNeeded is { } perDay && left > 0)
            {
                detail += perDay == 0 ? T(" · Wortziel erreicht", " · word goal reached") : F(" · {0} Wörter pro Tag nötig", " · {0} words per day needed", TextStatistics.Format(perDay));
            }

            _deadline.SetDetail(detail);
        }

        // the day the book is done at this pace
        _finish.IsVisible = progress.FinishedAround is not null;
        if (progress.FinishedAround is { } finished)
        {
            _finish.Value = ShortDate(finished);
            if (progress.Deadline is { } due && finished > due)
            {
                _finish.SetDetail(F("nach dem Abgabetermin – bei Ø {0} Wörtern pro Tag", "after the deadline – at Ø {0} words per day", TextStatistics.Format(progress.AveragePerDay)), "alert", "Mat.WarningText");
            }
            else
            {
                _finish.SetDetail(F("bei Ø {0} Wörtern pro Tag", "at Ø {0} words per day", TextStatistics.Format(progress.AveragePerDay)));
            }
        }

        _average.Value = TextStatistics.Format(progress.AveragePerDay);
        _average.SetDetail(T("Wörter pro Tag in den letzten 30 Tagen", "Words per day in the last 30 days"));

        var best = days.Where(day => day.Words > 0).MaxBy(day => day.Words);
        _bestDay.Value = best is null ? "–" : TextStatistics.Format(best.Words);
        _bestDay.SetDetail(best is null
            ? T("In den letzten 30 Tagen noch nichts geschrieben.", "Nothing written in the last 30 days yet.")
            : IsGerman ? $"Wörter am {best.Date.ToString("ddd, d. MMMM", German)}" : $"words on {best.Date.ToString("ddd", MatLanguage.Culture)}, {MonthDay(best.Date, abbreviated: false)}");
    }

    private void ShowChart(ProjectProgress progress, List<DayWords> days)
    {
        var today = DateOnly.FromDateTime(AppClock.Today);
        _chart.Bars = days.Select((day, index) => new ChartBar(
            day.Words,
            AxisLabel(day.Date, today, days.Count - 1 - index),
            day.Words switch
            {
                0 => T("Nichts geschrieben", "Nothing written"),
                1 => T("1 Wort", "1 word"),
                -1 => T("−1 Wort", "−1 word"),
                _ => F("{0} Wörter", "{0} words", ChartPaint.Number(day.Words)),
            },
            (day.Date == today ? T("Heute, ", "Today, ") : "") + (IsGerman ? day.Date.ToString("dddd, d. MMMM yyyy", German) : day.Date.ToString("D", MatLanguage.Culture))
                + (day.Minutes > 0 ? F("\n{0} Min. geschrieben", "\n{0} min written", TextStatistics.Format(day.Minutes)) : "")
                + (day.Words < 0 ? T("\nmehr gelöscht als geschrieben", "\nmore deleted than written") : ""))).ToList();
        _chart.ReferenceValue = progress.DailyGoal > 0 ? progress.DailyGoal : null;
        _chart.ReferenceLabel = progress.DailyGoal > 0 ? F("Tagesziel {0}", "Daily goal {0}", TextStatistics.Format(progress.DailyGoal)) : null;

        var written = days.Count(day => day.Words > 0);
        var total = days.Sum(day => day.Words);
        var reached = progress.DailyGoal > 0 ? days.Count(day => day.Words >= progress.DailyGoal) : 0;
        var summary = written == 1 ? F("{0} an 1 Tag", "{0} on 1 day", Texts.Words(total)) : F("{0} an {1} Tagen", "{0} on {1} days", Texts.Words(total), written);
        if (progress.DailyGoal > 0)
        {
            summary += reached == 0
                ? T(" · Tagesziel noch an keinem Tag erreicht", " · daily goal not reached on any day yet")
                : reached == 1
                    ? T(" · Tagesziel an 1 Tag erreicht", " · daily goal reached on 1 day")
                    : F(" · Tagesziel an {0} Tagen erreicht", " · daily goal reached on {0} days", reached);
        }

        _chartSummary.Text = summary + T(". Zeig auf einen Balken (oder wähle ihn mit den Pfeiltasten) für Datum, Wörter und Minuten.",
            ". Point at a bar (or choose it with the arrow keys) for the date, words and minutes.");
        _chart.Summary = summary;
    }

    /// <summary>"Heute" under the last bar, weekday and date under every seventh before it, nothing under the others.</summary>
    private static string AxisLabel(DateOnly date, DateOnly today, int daysBack) =>
        date == today ? T("Heute", "Today")
        : daysBack % 7 != 0 ? ""
        : IsGerman ? date.ToString("ddd d.M.", German) : $"{date.ToString("ddd", MatLanguage.Culture)} {MonthDay(date, abbreviated: true)}";

    /// <summary>A date a person reads: "30.11.2026" in German as always, the culture's short date in English.</summary>
    private static string ShortDate(DateOnly date) => IsGerman ? date.ToString("dd.MM.yyyy", German) : date.ToString("d", MatLanguage.Culture);

    /// <summary>The month and day in the culture in force ("November 12", with <paramref name="abbreviated"/> "Nov 12").</summary>
    private static string MonthDay(DateOnly date, bool abbreviated)
    {
        var pattern = MatLanguage.Culture.DateTimeFormat.MonthDayPattern;
        return date.ToString(abbreviated ? pattern.Replace("MMMM", "MMM") : pattern, MatLanguage.Culture);
    }

    private void ShowChapters(List<ChapterOutline> outline)
    {
        _chapters.Show(outline.Select(chapter => new ListBar(chapter.Chapter.Title, chapter.WordCount, TextStatistics.Format(chapter.WordCount),
            chapter.Scenes.Count == 1
                ? F("{0}: {1} in 1 Szene", "{0}: {1} in 1 scene", chapter.Chapter.Title, Texts.Words(chapter.WordCount))
                : F("{0}: {1} in {2} Szenen", "{0}: {1} in {2} scenes", chapter.Chapter.Title, Texts.Words(chapter.WordCount), chapter.Scenes.Count))).ToList());
        _chapters.IsVisible = outline.Count > 0;
        _chaptersEmpty.IsVisible = outline.Count == 0;
    }

    private void ShowStatuses(List<ChapterOutline> outline)
    {
        var scenes = outline.SelectMany(chapter => chapter.Scenes).ToList();
        var counts = Statuses.Select(status => (Status: status, Count: scenes.Count(scene => scene.Status == status))).ToList();
        // the stages from idea to final as steps of one hue; the legend under the bar names them with their counts
        _statusBar.Segments = counts.Select(item => new BarSegment(Texts.StatusOf(item.Status), item.Count, item.Count.ToString(Numbers),
            $"{Texts.StatusOf(item.Status)}: {SceneCount(item.Count)} ({Percent(scenes.Count == 0 ? 0 : (double)item.Count / scenes.Count)})")).ToList();
        _statusSummary.Text = scenes.Count == 0 ? T("Noch keine Szenen.", "No scenes yet.") : F("{0} – wie weit sie sind.", "{0} – how far they are.", SceneCount(scenes.Count));
    }

    private static string SceneCount(int count) => count == 1 ? T("1 Szene", "1 scene") : F("{0} Szenen", "{0} scenes", TextStatistics.Format(count));

    /// <summary>The culture of the numbers a person reads: German as it always was, else the culture in force.</summary>
    private static CultureInfo Numbers => IsGerman ? German : MatLanguage.Culture;

    private static string Percent(double share) => (100 * share).ToString(share is > 0 and < 0.01 ? "0.0" : "0", Numbers) + (IsGerman ? " %" : "%");
}
