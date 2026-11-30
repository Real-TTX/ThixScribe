namespace ThixScribe.Core.Infrastructure;

/// <summary>
/// Where ThixScribe keeps its files. Program files and user data are separate: updates and uninstalling never touch the
/// user data unless the user decides so. Projects, manuscripts and everything that belongs to them live in scribe.db.
///   Windows: %LocalAppData%\ThixScribe (database, settings, updates, logs)
///   macOS:   ~/Library/Application Support/ThixScribe
/// The backups go to Documents/ThixScribe/Sicherungen (or the folder chosen in the settings): where people look for them.
/// </summary>
public static class AppPaths
{
    /// <summary>Developers can point ThixScribe to a separate folder (sample data, screenshots) with this variable.</summary>
    public const string DataDirectoryVariable = "THIXSCRIBE_DATA_DIR";

    private static string? _dataDirectoryOverride = NullIfEmpty(Environment.GetEnvironmentVariable(DataDirectoryVariable));

    public static string DataDirectory => _dataDirectoryOverride ?? Path.Combine(UserFolder(), AppInfo.ProductName);

    /// <summary>Projects, manuscripts and everything else (SQLite).</summary>
    public static string DatabaseFile => Path.Combine(DataDirectory, "scribe.db");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string UpdateDirectory => Path.Combine(DataDirectory, "updates");

    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>The folder of the automatic backups when none is chosen (inside the data folder for a separate instance).</summary>
    public static string DefaultBackupDirectory => HasOverride
        ? Path.Combine(DataDirectory, "Sicherungen")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppInfo.ProductName, "Sicherungen");

    /// <summary>True when a developer or a test pointed ThixScribe to its own folder: it is then its own instance.</summary>
    public static bool HasOverride => _dataDirectoryOverride is not null;

    /// <summary>Tests use a temporary folder.</summary>
    internal static void UseDirectoryForTests(string? directory) => _dataDirectoryOverride = directory;

    private static string UserFolder() => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
        : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
