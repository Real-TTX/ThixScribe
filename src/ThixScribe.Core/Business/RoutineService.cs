using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>The daily goal of a project is not reached yet at the time of the reminder.</summary>
public sealed record GoalReminder(Project Project, int Today, int Goal);

/// <summary>
/// What ThixScribe does by itself while it runs (also hidden in the tray after the autostart): the automatic backup when it is due, and once a
/// day at the chosen time the reminder of the daily goal – for the project that was open last, when it has a daily goal that is not reached.
/// One check per minute.
/// </summary>
public static class RoutineService
{
    private static Timer? _timer;
    private static DateOnly? _remindedOn;

    /// <summary>Raised when the reminder is due (any thread): the app shows a notification.</summary>
    public static event EventHandler<GoalReminder>? ReminderDue;

    public static void Start()
    {
        _timer?.Dispose();
        _timer = new Timer(_ => Check(), null, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1));
    }

    public static void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>One check now (the timer, tests).</summary>
    internal static void Check()
    {
        try
        {
            BackupService.RunIfDue();
            CheckReminder();
        }
        catch (Exception exception) when (exception is BusinessException or IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Routine check: {exception.Message}");
        }
    }

    /// <summary>Tests start without a reminder sent.</summary>
    internal static void ResetForTests() => _remindedOn = null;

    private static void CheckReminder()
    {
        var settings = SettingsService.Get();
        var now = AppClock.Now;
        var today = DateOnly.FromDateTime(now.DateTime);
        if (!settings.RemindDailyGoal || _remindedOn == today || now.TimeOfDay < TimeSpan.FromMinutes(settings.ReminderMinutes))
        {
            return;
        }

        _remindedOn = today;
        if (settings.LastProjectId is not { } projectId || ProjectService.Get(projectId) is not { DailyGoal: > 0, IsArchived: false } project)
        {
            return;
        }

        var written = GoalService.Today(projectId);
        if (written < project.DailyGoal)
        {
            ReminderDue?.Invoke(null, new GoalReminder(project, written, project.DailyGoal));
        }
    }
}
