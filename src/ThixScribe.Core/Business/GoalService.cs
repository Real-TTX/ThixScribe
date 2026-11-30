using System.Security.Cryptography;
using System.Text;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>The words and minutes of one day (all devices together).</summary>
public sealed record DayWords(DateOnly Date, int Words, int Minutes);

/// <summary>Where a project stands with its goals.</summary>
public sealed record ProjectProgress(
    int Words,
    int TargetWords,
    int DailyGoal,
    int Today,
    DateOnly? Deadline,
    int? DaysLeft,
    int? WordsPerDayNeeded,
    int Streak,
    int AveragePerDay,
    int BestDay,
    DateOnly? FinishedAround)
{
    /// <summary>0..1 of the word goal (null without one).</summary>
    public double? Share => TargetWords > 0 ? Math.Clamp((double)Words / TargetWords, 0, 1) : null;

    /// <summary>0..1 of the daily goal (null without one).</summary>
    public double? TodayShare => DailyGoal > 0 ? Math.Clamp((double)Math.Max(0, Today) / DailyGoal, 0, 1) : null;

    public bool IsDailyGoalReached => DailyGoal > 0 && Today >= DailyGoal;
}

/// <summary>
/// The writing goals and the statistics: what was written per day (net words: written minus deleted) and how long, the streak of days with
/// writing, and the way to the word goal and the deadline. Every device books its own row per project and day (<see cref="WritingDay"/>), so
/// two computers never overwrite each other; the numbers add up all of them.
/// </summary>
public static class GoalService
{
    /// <summary>Books <paramref name="delta"/> words on today's row of this device (called by the manuscript when it saves).</summary>
    internal static void RecordWords(Guid projectId, int delta)
    {
        if (delta == 0)
        {
            return;
        }

        var day = TodayRow(projectId);
        ScribeStore.Save(day with { Words = day.Words + delta, UpdateDate = AppClock.Stamp() });
        DataEvents.Raise(EntityKind.Day, projectId, day.Id);
    }

    /// <summary>One more minute of writing today (the editor calls it once per minute in which something was typed).</summary>
    public static void RecordMinute(Guid projectId)
    {
        if (ScribeStore.Find<Project>(projectId) is not { IsArchived: false })
        {
            return;
        }

        var day = TodayRow(projectId);
        ScribeStore.Save(day with { Minutes = day.Minutes + 1, UpdateDate = AppClock.Stamp() });
        DataEvents.Raise(EntityKind.Day, projectId, day.Id);
        SyncService.Kick();
    }

    /// <summary>The last <paramref name="count"/> days up to today (days without writing included, with 0).</summary>
    public static List<DayWords> Days(Guid projectId, int count = 30)
    {
        var today = DateOnly.FromDateTime(AppClock.Today);
        var first = today.AddDays(1 - count);
        var byDate = ScribeStore.Load<WritingDay>(projectId).Where(day => day.Date >= first && day.Date <= today)
            .GroupBy(day => day.Date).ToDictionary(group => group.Key, group => (Words: group.Sum(day => day.Words), Minutes: group.Sum(day => day.Minutes)));
        return Enumerable.Range(0, count).Select(offset => first.AddDays(offset))
            .Select(date => byDate.TryGetValue(date, out var sum) ? new DayWords(date, sum.Words, sum.Minutes) : new DayWords(date, 0, 0)).ToList();
    }

    /// <summary>The net words of today in a project (all devices).</summary>
    public static int Today(Guid projectId)
    {
        var today = DateOnly.FromDateTime(AppClock.Today);
        return ScribeStore.Load<WritingDay>(projectId).Where(day => day.Date == today).Sum(day => day.Words);
    }

    /// <summary>The net words of today in all projects (the tray).</summary>
    public static int TodayInAllProjects() => ProjectService.List().Sum(project => Today(project.Id));

    /// <summary>Days in a row with writing, up to today (today counts once something is written; until then the streak of yesterday holds).</summary>
    public static int Streak(Guid projectId)
    {
        var written = ScribeStore.Load<WritingDay>(projectId).GroupBy(day => day.Date).Where(group => group.Sum(day => day.Words) > 0)
            .Select(group => group.Key).ToHashSet();
        var day = DateOnly.FromDateTime(AppClock.Today);
        if (!written.Contains(day))
        {
            day = day.AddDays(-1);
        }

        var streak = 0;
        while (written.Contains(day))
        {
            streak++;
            day = day.AddDays(-1);
        }

        return streak;
    }

    /// <summary>The way to the goals: words, today, streak, the words per day the deadline asks for, and when the book is done at this pace.</summary>
    public static ProjectProgress Progress(Guid projectId)
    {
        var project = AccessGuard.EnsureReadable(projectId);
        var words = ManuscriptService.WordCount(projectId);
        var today = DateOnly.FromDateTime(AppClock.Today);
        var last30 = Days(projectId, 30);
        var average = (int)Math.Round(last30.Sum(day => Math.Max(0, day.Words)) / 30.0);
        int? daysLeft = project.Deadline is { } deadline ? Math.Max(0, deadline.DayNumber - today.DayNumber) : null;
        var remaining = Math.Max(0, project.TargetWords - words);
        int? perDay = daysLeft is { } left && project.TargetWords > 0 ? (int)Math.Ceiling(remaining / (double)Math.Max(1, left)) : null;
        DateOnly? finished = project.TargetWords > 0 && remaining > 0 && average > 0 ? today.AddDays((int)Math.Ceiling(remaining / (double)average)) : null;
        return new ProjectProgress(words, project.TargetWords, project.DailyGoal, Today(projectId), project.Deadline, daysLeft, perDay, Streak(projectId),
            average, last30.Max(day => day.Words), finished);
    }

    /// <summary>The row of today of this device (a new one, not yet saved, when there is none). Its id is the same on every start of the day.</summary>
    private static WritingDay TodayRow(Guid projectId)
    {
        var date = DateOnly.FromDateTime(AppClock.Today);
        var device = AppInfo.MachineName;
        var id = DayId(projectId, date, device);
        var now = AppClock.Stamp();
        return ScribeStore.Find<WritingDay>(id) ?? new WritingDay { Id = id, ProjectId = projectId, Date = date, DeviceName = device, CreateDate = now, UpdateDate = now };
    }

    /// <summary>The id of the row of a project, day and device (a hash: the same on every start).</summary>
    internal static Guid DayId(Guid projectId, DateOnly date, string device)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"{projectId:D}|{date:yyyy-MM-dd}|{device.ToUpperInvariant()}"));
        return new Guid(hash);
    }
}
