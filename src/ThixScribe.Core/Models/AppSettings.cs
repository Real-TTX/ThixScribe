namespace ThixScribe.Core.Models;

public enum ThemeChoice
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>The typeface of the editor.</summary>
public enum EditorFont
{
    /// <summary>A book face (Georgia / Iowan Old Style / Cambria).</summary>
    Serif = 0,

    /// <summary>The face of the system (Segoe UI / SF Pro).</summary>
    Sans = 1,

    /// <summary>Typewriter (Courier New) – like a standard manuscript page.</summary>
    Mono = 2,
}

/// <summary>How often ThixScribe backs the projects up by itself.</summary>
public enum BackupInterval
{
    Never = 0,
    Daily = 1,
    Weekly = 2,
}

/// <summary>The settings of this computer (settings.json). Only <see cref="Business.SettingsService"/> writes them.</summary>
public sealed record AppSettings
{
    public static readonly IReadOnlyList<int> FontSizeChoices = [14, 15, 16, 17, 18, 20, 22, 24];
    public static readonly IReadOnlyList<double> LineSpacingChoices = [1.3, 1.5, 1.7, 2.0];
    public static readonly IReadOnlyList<int> TextWidthChoices = [560, 680, 780, 900, 0];
    public static readonly IReadOnlyList<int> KeepBackupChoices = [5, 10, 20, 50];

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    /// <summary>The setting Language (Sprache): "de", "en" or null = like the system (MatDesign docs/LANGUAGES.md); it takes effect at the next start.</summary>
    public string? Language { get; init; }

    /// <summary>
    /// "Anwendung ins Tray minimieren" (installer.json, Einstellungen › Allgemein): on, the icon in the tray (macOS: the menu bar, in the Dock
    /// only while the window is open) and closing the window only hides it; off, no tray icon, closing the window ends ThixScribe and a start
    /// in the background shows the window. Off by default: ThixScribe is a writing program, opened and closed like any other.
    /// </summary>
    public bool MinimizeToTray { get; init; }

    // ---- Editor ---------------------------------------------------------------------------------------------------

    public EditorFont EditorFont { get; init; } = EditorFont.Serif;

    public int EditorFontSize { get; init; } = 17;

    public double LineSpacing { get; init; } = 1.5;

    /// <summary>The width of the text column in pixels (0 = the whole width).</summary>
    public int TextWidth { get; init; } = 680;

    /// <summary>The line with the caret stays in the middle of the editor (typewriter scrolling).</summary>
    public bool TypewriterScrolling { get; init; }

    /// <summary>The style findings (repetitions, filler words, long sentences …) are marked in the text while writing.</summary>
    public bool MarkStyleWhileWriting { get; init; }

    /// <summary>Which kinds of findings are marked (names of <see cref="Business.FindingKind"/>); empty = all.</summary>
    public IReadOnlyList<string> MarkedFindings { get; init; } = [];

    // ---- Goals ----------------------------------------------------------------------------------------------------

    /// <summary>The daily goal of a new project.</summary>
    public int DefaultDailyGoal { get; init; } = 500;

    /// <summary>Remind in a notification when the daily goal is not reached yet.</summary>
    public bool RemindDailyGoal { get; init; } = true;

    /// <summary>The time of the reminder (local, minutes after midnight).</summary>
    public int ReminderMinutes { get; init; } = 19 * 60;

    // ---- Backups --------------------------------------------------------------------------------------------------

    public BackupInterval Backup { get; init; } = BackupInterval.Daily;

    /// <summary>Where the backups go (empty = Documents/ThixScribe/Sicherungen).</summary>
    public string BackupFolder { get; init; } = "";

    public int KeepBackups { get; init; } = 10;

    public DateTimeOffset? LastBackup { get; init; }

    // ---- Updates --------------------------------------------------------------------------------------------------

    public bool CheckForUpdates { get; init; } = true;

    /// <summary>Full auto update: install new versions without asking (on by default, the setup offers it).</summary>
    public bool InstallUpdatesAutomatically { get; init; } = true;

    // ---- Remembered -----------------------------------------------------------------------------------------------

    /// <summary>The normal size of the main window (device-independent pixels; also while it is maximised: the size it goes back to).</summary>
    public double WindowWidth { get; init; } = 1360;

    public double WindowHeight { get; init; } = 860;

    /// <summary>
    /// Where the main window was: its top left corner in the units of the desktop (MatDesktop's MatWindowPlacement), null when it was never
    /// placed (it starts centred). At the start MatDesktop checks it against the screens connected now.
    /// </summary>
    public int? WindowX { get; init; }

    public int? WindowY { get; init; }

    /// <summary>How the main window was shown: Normal, Maximized or FullScreen (MatWindowMode; it starts so again; never the focus mode's full screen).</summary>
    public string WindowMode { get; init; } = "Normal";

    /// <summary>The width of the navigator of the manuscript.</summary>
    public double NavigatorWidth { get; init; } = 280;

    /// <summary>The inspector at the right of the manuscript is shown.</summary>
    public bool IsInspectorShown { get; init; } = true;

    /// <summary>The menu at the left of the main window is folded to its icons.</summary>
    public bool IsSidebarCollapsed { get; init; }

    /// <summary>The project that was open last (opened again at start).</summary>
    public Guid? LastProjectId { get; init; }

    /// <summary>The scene that was open last per project.</summary>
    public IReadOnlyDictionary<Guid, Guid> LastSceneByProject { get; init; } = new Dictionary<Guid, Guid>();

    /// <summary>The sample project was offered once (first start).</summary>
    public bool SampleOffered { get; init; }

    public CloudSettings Cloud { get; init; } = new();
}

/// <summary>The connection to MatCloud. The device token is stored protected (DPAPI / Keychain), not in here.</summary>
public sealed record CloudSettings
{
    /// <summary>The address of the cloud, e.g. https://cloud.example.com. Empty = not connected.</summary>
    public string ServerUrl { get; init; } = "";

    public string UserName { get; init; } = "";

    public string DisplayName { get; init; } = "";

    public string DeviceName { get; init; } = "";

    public long DeviceId { get; init; }

    /// <summary>The highest revision of the account this computer has applied.</summary>
    public long LastRevision { get; init; }

    /// <summary>The device token, protected for this user (Windows DPAPI); on macOS it lives in the Keychain.</summary>
    public string ProtectedToken { get; init; } = "";

    public bool IsConnected => ServerUrl.Length > 0 && DeviceId > 0;
}
