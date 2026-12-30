using MatCloud.Contract;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Platform;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ThixScribe.Tests;

/// <summary>
/// Every test gets its own data folder (with its own backup folder), no projects, a token store in memory and no machine policies. Nothing
/// a test does touches the real projects, settings, backups, Keychain or registry, no file is opened, shown or moved to the trash by the
/// system (<see cref="FileSystemActions.ForTests"/>), and no address or folder opens (<see cref="Ui.OpenExternalForTests"/>).
/// </summary>
internal sealed class TestData : IDisposable
{
    public TestData()
    {
        UiTestApp.BeginTest();
        Folder = Path.Combine(Path.GetTempPath(), "thixscribe-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        ScribeStore.Close();
        AppPaths.UseDirectoryForTests(Folder);
        SettingsStore.Reset();
        TokenStore.UseMemoryForTests(true);
        CloudHandoff.Folder = Path.Combine(Folder, "handoff"); // never the sign-in a real MatLauncher left
        AccessPolicy.UsePolicyReaderForTests(_ => false);
        CloudClient.HandlerForTests = null;
        Ui.OpenExternalForTests = _ => { }; // never a real browser or folder
        FileSystemActions.ForTests = (action, path) => Actions.Add((action, path));
        SyncService.ResetForTests();
        RoutineService.ResetForTests();
    }

    public string Folder { get; }

    /// <summary>What the system would have done (open, reveal, trash, delete) with which path.</summary>
    public List<(string Action, string Path)> Actions { get; } = [];

    public void Dispose()
    {
        try
        {
            UiTestApp.CloseWindows();
        }
        finally
        {
            Restore();
        }
    }

    private void Restore()
    {
        SyncService.Stop();
        ScribeStore.Close();
        CloudClient.HandlerForTests = null;
        Ui.OpenExternalForTests = null;
        FileSystemActions.ForTests = null;
        AccessPolicy.UsePolicyReaderForTests(null);
        TokenStore.UseMemoryForTests(false);
        CloudHandoff.Folder = CloudHandoff.DefaultFolder();
        SettingsStore.Reset();
        AppPaths.UseDirectoryForTests(null);
        AppClock.Pin(null);
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>The main window in a test.</summary>
internal static class TestWindows
{
    /// <summary>
    /// Closing the window with "Anwendung ins Tray minimieren" off (the default) asks App to end ThixScribe; a test has no App to end, so the
    /// window only leaves the screen – as closing it always did. No window of an earlier test stays shown and remembers its place into a later one.
    /// </summary>
    public static MainWindow HiddenOnExit(this MainWindow window)
    {
        window.ExitRequested += (_, _) => window.Hide();
        return window;
    }
}
