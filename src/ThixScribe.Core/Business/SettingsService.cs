using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// Reading and changing the settings of this computer. Every change is checked here (values, policy) before it is
/// saved; the UI only offers. <see cref="Changed"/> tells the app (theme, editor, reminder) what is new.
/// </summary>
public static class SettingsService
{
    /// <summary>Raised after every saved change (any thread).</summary>
    public static event EventHandler<AppSettings>? Changed;

    public static AppSettings Get() => SettingsStore.Read();

    /// <summary>Changes general settings (not the cloud connection: <see cref="SyncService"/>).</summary>
    public static AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        AccessPolicy.EnsureConfigurationEditable();
        var current = SettingsStore.Read();
        var next = change(current) with { Cloud = current.Cloud, LastBackup = current.LastBackup };
        Validate(next);
        return Save(_ => next);
    }

    /// <summary>The modes of the main window that are remembered (MatDesktop's MatWindowMode): never minimised.</summary>
    private static readonly HashSet<string> WindowModes = new(StringComparer.Ordinal) { "Normal", "Maximized", "FullScreen" };

    /// <summary>Things the app remembers by itself (window place, size and mode, panels, the open project and scene, the last backup): no configuration lock.</summary>
    public static AppSettings Remember(Func<AppSettings, AppSettings> change)
    {
        var current = SettingsStore.Read();
        var next = change(current);
        return Save(_ => current with
        {
            WindowWidth = Math.Clamp(next.WindowWidth, 720, 4000),
            WindowHeight = Math.Clamp(next.WindowHeight, 480, 3000),
            WindowX = next.WindowX,
            WindowY = next.WindowY,
            WindowMode = WindowModes.Contains(next.WindowMode) ? next.WindowMode : "Normal",
            NavigatorWidth = Math.Clamp(next.NavigatorWidth, 200, 600),
            IsInspectorShown = next.IsInspectorShown,
            IsSidebarCollapsed = next.IsSidebarCollapsed,
            LastProjectId = next.LastProjectId,
            LastSceneByProject = next.LastSceneByProject,
            SampleOffered = next.SampleOffered,
            LastBackup = next.LastBackup,
        });
    }

    /// <summary>Remembers the scene that is open in a project (opened again with the project).</summary>
    public static void RememberScene(Guid projectId, Guid sceneId) => Remember(settings =>
    {
        var scenes = new Dictionary<Guid, Guid>(settings.LastSceneByProject) { [projectId] = sceneId };
        return settings with { LastProjectId = projectId, LastSceneByProject = scenes };
    });

    /// <summary>The cloud part (only <see cref="SyncService"/>).</summary>
    internal static AppSettings UpdateCloud(Func<CloudSettings, CloudSettings> change) =>
        Save(settings => settings with { Cloud = change(settings.Cloud) });

    private static AppSettings Save(Func<AppSettings, AppSettings> change)
    {
        var saved = SettingsStore.Update(change);
        Changed?.Invoke(null, saved);
        return saved;
    }

    private static void Validate(AppSettings settings)
    {
        if (!Enum.IsDefined(settings.Theme) || !Enum.IsDefined(settings.EditorFont) || !Enum.IsDefined(settings.Backup))
        {
            throw new BusinessException(T("Diese Auswahl gibt es nicht.", "This choice does not exist."));
        }

        if (!AppSettings.FontSizeChoices.Contains(settings.EditorFontSize))
        {
            throw new BusinessException(T("Diese Schriftgröße gibt es nicht.", "This font size does not exist."), nameof(AppSettings.EditorFontSize));
        }

        if (!AppSettings.LineSpacingChoices.Contains(settings.LineSpacing))
        {
            throw new BusinessException(T("Diesen Zeilenabstand gibt es nicht.", "This line spacing does not exist."), nameof(AppSettings.LineSpacing));
        }

        if (!AppSettings.TextWidthChoices.Contains(settings.TextWidth))
        {
            throw new BusinessException(T("Diese Textbreite gibt es nicht.", "This text width does not exist."), nameof(AppSettings.TextWidth));
        }

        if (!AppSettings.KeepBackupChoices.Contains(settings.KeepBackups))
        {
            throw new BusinessException(T("Diese Anzahl gibt es nicht.", "This number does not exist."), nameof(AppSettings.KeepBackups));
        }

        if (settings.DefaultDailyGoal is < 0 or > ProjectService.MaxDailyGoal)
        {
            throw new BusinessException(F("Das Tagesziel muss zwischen 0 und {0:N0} Wörtern liegen.", "The daily goal must be between 0 and {0:N0} words.", ProjectService.MaxDailyGoal), nameof(AppSettings.DefaultDailyGoal));
        }

        if (settings.ReminderMinutes is < 0 or >= 24 * 60)
        {
            throw new BusinessException(T("Bitte eine Uhrzeit zwischen 00:00 und 23:59 wählen.", "Please choose a time between 00:00 and 23:59."), nameof(AppSettings.ReminderMinutes));
        }

        if (settings.BackupFolder.Length > 0 && !Path.IsPathFullyQualified(settings.BackupFolder))
        {
            throw new BusinessException(T("Bitte einen vollständigen Ordner wählen.", "Please choose a full folder path."), nameof(AppSettings.BackupFolder));
        }

        var known = Enum.GetNames<FindingKind>().ToHashSet();
        if (settings.MarkedFindings.Any(name => !known.Contains(name)))
        {
            throw new BusinessException(T("Diese Art von Hinweis gibt es nicht.", "This kind of finding does not exist."), nameof(AppSettings.MarkedFindings));
        }
    }
}
