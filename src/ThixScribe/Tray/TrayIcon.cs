using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MatDesktop;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;

namespace ThixScribe.Tray;

/// <summary>
/// The icon in the notification area (Windows) or the menu bar (macOS), with MatDesktop's tray (TRAY-01 … TRAY-04):
/// the menu in the order of every Mat tray – "ThixScribe 1.0.0", the state in words, "ThixScribe öffnen", ThixScribe's own items
/// (today's words, write on in the last project, the other projects, back up now, sync now), "Einstellungen …", "Log-Ordner öffnen",
/// "Update installieren …" while one waits, "Beenden". The state is the dot of the icon: ready green.
/// Windows: a left click opens the window, the right button the menu; macOS: every click opens the menu.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int ProjectsInMenu = 5;

    private readonly App _app;
    private readonly MatTrayMenu _menu;
    private readonly MatTray _tray;
    private bool _updateAvailable;
    private bool _refreshPosted;

    public TrayIcon(App app)
    {
        _app = app;
        _menu = new MatTrayMenu(AppInfo.ProductName, AppInfo.Version, () => _app.ExitApplication())
        {
            Open = () => _app.ShowMainWindow(),
            Settings = () => _app.ShowMainWindow(window => window.ShowSettings()),
            LogFolder = () => Ui.OpenExternal(AppPaths.LogDirectory),
        };
        Update();
        _tray = new MatTray(app, _menu, Mark());
        _tray.MenuOpening += (_, _) => Update();
        SettingsService.Changed += OnChanged;
        DataEvents.Changed += OnChanged;
    }

    /// <summary>The model of the menu (MatTray builds the menu from it).</summary>
    public MatTrayMenu Menu => _menu;

    /// <summary>The state of the tray: ThixScribe is ready.</summary>
    public static MatState State => MatState.Running;

    /// <summary>The mark the tray icons are drawn from: the logo on Windows, the template image (black on transparent) on macOS.</summary>
    public static Bitmap Mark(bool? template = null) =>
        new(AssetLoader.Open(new Uri((template ?? OperatingSystem.IsMacOS()) ? "avares://ThixScribe/Assets/tray-macos.png" : "avares://ThixScribe/Assets/logo-64.png")));

    public void SetUpdateAvailable(bool available)
    {
        _updateAvailable = available;
        Refresh();
    }

    /// <summary>A notification of ThixScribe's own (TRAY-04: only for what the user did not cause); a click opens the window.</summary>
    public void ShowNotification(string title, string text, bool isWarning = false, Action<MainWindow>? navigate = null) =>
        MatNotification.Show(title, text, isWarning, () => _app.ShowMainWindow(navigate));

    public void Dispose()
    {
        SettingsService.Changed -= OnChanged;
        DataEvents.Changed -= OnChanged;
        _tray.Dispose();
    }

    /// <summary>Something changed: the menu and the tooltip follow; coalesced.</summary>
    private void OnChanged(object? sender, object? e)
    {
        if (_refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        Update();
        _tray.Refresh();
    }

    /// <summary>The model: the state, ThixScribe's own items and whether an update waits.</summary>
    private void Update()
    {
        var settings = SettingsService.Get();
        var projects = ProjectService.List();
        var last = settings.LastProjectId is { } lastId ? projects.FirstOrDefault(project => project.Id == lastId) : null;
        var today = GoalService.TodayInAllProjects();
        _menu.State = State;
        _menu.TooltipText = today > 0 ? F("Heute {0} Wörter geschrieben", "{0} words written today", TextStatistics.Format(today)) : T("Schreiben", "Writing");
        _menu.InstallUpdate = _updateAvailable ? () => _app.ShowMainWindow(window => window.ShowSettings(Pages.SettingsPage.UpdatesTab)) : null;
        _menu.ClearOwn();

        if (last is not null)
        {
            var id = last.Id;
            var goal = last.DailyGoal > 0 ? F(" · heute {0} / {1}", " · today {0} / {1}", TextStatistics.Format(Math.Max(0, GoalService.Today(id))), TextStatistics.Format(last.DailyGoal)) : "";
            _menu.AddOwn(F("Weiterschreiben: {0}{1}", "Continue writing: {0}{1}", Short(last.Title), goal), () => _app.ShowMainWindow(window => window.OpenProject(id)));
        }

        var others = projects.Where(project => project.Id != last?.Id && !project.IsArchived).Take(ProjectsInMenu).ToList();
        if (others.Count > 0)
        {
            _menu.AddOwnSeparator();
            foreach (var project in others)
            {
                var id = project.Id;
                _menu.AddOwn(Short(project.Title), () => _app.ShowMainWindow(window => window.OpenProject(id)));
            }
        }

        _menu.AddOwnSeparator();
        _menu.AddOwn(T("Neues Projekt …", "New project …"), () => _app.ShowMainWindow(window =>
        {
            window.ShowProjects();
            window.ProjectsPage.ShowNew();
        }));
        if (projects.Count > 0)
        {
            _menu.AddOwn(T("Jetzt sichern", "Back up now"), () => _ = BackupAsync());
        }

        if (settings.Cloud.IsConnected)
        {
            _menu.AddOwn(T("Jetzt synchronisieren", "Sync now"), SyncService.Kick);
        }
    }

    private async Task BackupAsync()
    {
        _app.MainWindow?.SaveAll();
        try
        {
            var count = await Task.Run(BackupService.BackupNow);
            ShowNotification(T("Gesichert", "Backed up"), count == 1 ? T("1 Projekt wurde gesichert.", "1 project was backed up.") : F("{0} Projekte wurden gesichert.", "{0} projects were backed up.", count),
                navigate: window => window.ShowSettings(Pages.SettingsPage.BackupTab));
        }
        catch (Core.Models.BusinessException exception)
        {
            ShowNotification(T("Sicherung fehlgeschlagen", "Backup failed"), exception.Message, isWarning: true);
        }
    }

    private static string Short(string title) => title.Length <= 40 ? title : title[..39] + "…";
}
