using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MatDesktop;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Core.Platform;
using ThixScribe.Pages;

namespace ThixScribe;

/// <summary>
/// The main window: the projects, the manuscript, the world, the timeline, the think board, the analysis, the goals, the export, the settings
/// and About in one window (DESK-03/04). Closing it only hides it (after saving) when "Anwendung ins Tray minimieren" is on: ThixScribe keeps
/// running in the tray / menu bar (backups, reminder); off, closing it ends ThixScribe (TrayBehavior). Keys: Ctrl/Cmd+1 … 8 the sections,
/// +, settings, +B fold the menu, F11 or Ctrl/Cmd+Shift+F the focus mode (Esc leaves it).
/// </summary>
public partial class MainWindow : MatWindow
{
    private readonly ProjectsPage _projects = new();
    private readonly Lazy<ManuscriptPage> _manuscript = new(() => new ManuscriptPage());
    private readonly Lazy<OrganizerPage> _organizer = new(() => new OrganizerPage());
    private readonly Lazy<TimelinePage> _timeline = new(() => new TimelinePage());
    private readonly Lazy<BoardPage> _board = new(() => new BoardPage());
    private readonly Lazy<AnalysisPage> _analysis = new(() => new AnalysisPage());
    private readonly Lazy<GoalsPage> _goals = new(() => new GoalsPage());
    private readonly Lazy<ExportPage> _export = new(() => new ExportPage());
    private readonly Lazy<SettingsPage> _settings = new(() => new SettingsPage());
    private readonly Lazy<AboutPage> _about = new(() => new AboutPage());
    private readonly MatNavItem _navProjects;
    private readonly MatNavItem _navManuscript;
    private readonly MatNavItem _navOrganizer;
    private readonly MatNavItem _navTimeline;
    private readonly MatNavItem _navBoard;
    private readonly MatNavItem _navAnalysis;
    private readonly MatNavItem _navGoals;
    private readonly MatNavItem _navExport;
    private readonly MatNavItem _navSettings;
    private readonly List<MatNavItem> _projectItems;
    private WindowState _stateBeforeFocus = WindowState.Normal;
    private bool _headerPosted;

    public MainWindow()
    {
        InitializeComponent();
        UseOwnTitleBar();
        var settings = SettingsService.Get();
        // where it was; outside the screens connected now centred in its default size, maximised again on its screen (MatDesktop)
        var defaults = new AppSettings();
        RestorePlacement(
            new MatWindowPlacement(settings.WindowX, settings.WindowY, settings.WindowWidth, settings.WindowHeight, MatWindowPlacement.ParseMode(settings.WindowMode)),
            new Size(defaults.WindowWidth, defaults.WindowHeight));

        TitleBar.Logo = Ui.Logo;
        TitleBar.CloseRequested += (_, e) =>
        {
            e.Handled = true;
            CloseToTrayOrExit();
        };

        var command = Ui.CommandKey.Name;
        _navProjects = new MatNavItem("book", T("Projekte", "Projects"), $"{command}+1");
        _navManuscript = new MatNavItem("file-text", T("Manuskript", "Manuscript"), $"{command}+2");
        _navOrganizer = new MatNavItem("users", T("Figuren & Welt", "Characters & world"), $"{command}+3");
        _navTimeline = new MatNavItem("clock", T("Zeitstrahl", "Timeline"), $"{command}+4");
        _navBoard = new MatNavItem("layers", T("Denkbrett", "Think board"), $"{command}+5");
        _navAnalysis = new MatNavItem("activity", T("Analyse", "Analysis"), $"{command}+6");
        _navGoals = new MatNavItem("bar-chart", T("Ziele", "Goals"), $"{command}+7");
        _navExport = new MatNavItem("upload", T("Exportieren", "Export"), $"{command}+8");
        _navSettings = new MatNavItem("settings", T("Einstellungen", "Settings"), $"{command}+,");
        _projectItems = [_navManuscript, _navOrganizer, _navTimeline, _navBoard, _navAnalysis, _navGoals, _navExport];
        Sidebar.Items.AddRange([_navProjects, .. _projectItems]);
        Sidebar.Settings = _navSettings;
        Sidebar.Version = AppInfo.Version;
        Sidebar.Channel = AppInfo.Channel;
        Sidebar.TitleBar = TitleBar;
        Sidebar.IsFolded = settings.IsSidebarCollapsed;
        Sidebar.FoldShortcut = $"{command}+B";
        Sidebar.ItemInvoked += (_, item) => OnNavInvoked(item);
        Sidebar.AboutRequested += (_, _) => ShowAbout();
        Sidebar.UpdateRequested += (_, _) => ShowAbout();
        Sidebar.FoldChanged += (_, folded) =>
        {
            SettingsService.Remember(current => current with { IsSidebarCollapsed = folded });
            ApplySidebar();
        };
        AddToMenuFoot();
        _projects.ProjectOpened += (_, id) => OpenProject(id);

        PlacementChanged += (_, placement) => SettingsService.Remember(current => current with
        {
            WindowX = placement.X,
            WindowY = placement.Y,
            WindowWidth = placement.Width,
            WindowHeight = placement.Height,
            // the full screen of the focus mode is for the moment: the window starts again as it was before it
            WindowMode = (IsFocusMode ? (StateAfterFocus == WindowState.Maximized ? MatWindowMode.Maximized : MatWindowMode.Normal) : placement.Mode).ToString(),
        });

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => LastActivity = DateTime.UtcNow, RoutingStrategies.Tunnel, handledEventsToo: true);
        UpdateCoordinator.Checked += (_, _) => Ui.Post(ApplySidebar);
        SyncService.StatusChanged += (_, _) => Ui.Post(RefreshCloudStatus);
        SettingsService.Changed += (_, _) => Ui.Post(RefreshCloudStatus);
        DataEvents.Changed += (_, change) => OnDataChanged(change);
        ApplySidebar();

        // the project of last time, or the projects
        if (settings.LastProjectId is { } last && ProjectService.Get(last) is not null)
        {
            CurrentProjectId = last;
            ShowManuscript();
        }
        else
        {
            ShowProjects();
        }

        RefreshHeader();
    }

    /// <summary>Set by App when the application ends: then the window really closes.</summary>
    public bool IsExiting { get; set; }

    /// <summary>When the window was last typed or clicked in (a full auto update waits while it is in use).</summary>
    public DateTime LastActivity { get; private set; } = DateTime.MinValue;

    /// <summary>The project the pages show (null: none open).</summary>
    public Guid? CurrentProjectId { get; private set; }

    /// <summary>The focus mode is on: only the text (full screen, no menu, no title bar).</summary>
    public bool IsFocusMode { get; private set; }

    public bool IsSidebarCollapsed => Sidebar.IsFolded;

    public Button SidebarToggle => Sidebar.FoldButton;

    /// <summary>The version at the foot of the menu (<c>Version 1.0.0 · release</c>, SETUP-07): it opens About.</summary>
    public Button VersionButton => Sidebar.VersionButton;

    public TextBlock CloudText { get; private set; } = null!;

    public ProjectsPage ProjectsPage => _projects;

    public ManuscriptPage ManuscriptPage => _manuscript.Value;

    public OrganizerPage OrganizerPage => _organizer.Value;

    public TimelinePage TimelinePage => _timeline.Value;

    public BoardPage BoardPage => _board.Value;

    public AnalysisPage AnalysisPage => _analysis.Value;

    public GoalsPage GoalsPage => _goals.Value;

    public ExportPage ExportPage => _export.Value;

    public SettingsPage SettingsPage => _settings.Value;

    public object? CurrentPage => PageHost.Content;

    /// <summary>The title of the open project in the title bar (tests).</summary>
    public string ProjectHeader => ProjectTitle.Text ?? "";

    private Button CloudStatus { get; set; } = null!;

    private Ellipse CloudDot { get; set; } = null!;

    public void ToggleSidebar() => Sidebar.IsFolded = !Sidebar.IsFolded;

    /// <summary>Tray, second start, Dock: show the window in front.</summary>
    public void ShowFromTray()
    {
        TrayBehavior.ApplyDock(windowShown: true);
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        WindowActivation.BringToFront(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
    }

    /// <summary>Saves what the editor has not saved yet (hiding, exit, before a backup).</summary>
    public void SaveAll()
    {
        if (_manuscript.IsValueCreated)
        {
            _manuscript.Value.SaveNow();
        }
    }

    /// <summary>Opens a project: the pages show it, the manuscript comes up (at a scene when given).</summary>
    public void OpenProject(Guid projectId, Guid? sceneId = null)
    {
        if (ProjectService.Get(projectId) is null)
        {
            return;
        }

        SaveAll();
        CurrentProjectId = projectId;
        SettingsService.Remember(settings => settings with { LastProjectId = projectId });
        RefreshHeader();
        ShowManuscript(sceneId: sceneId);
    }

    public void ShowProjects()
    {
        Select(_navProjects, _projects);
        _projects.Refresh(CurrentProjectId);
    }

    /// <summary>The manuscript of the open project; at a scene (and a place in its text) when given.</summary>
    public void ShowManuscript(Guid? projectId = null, Guid? sceneId = null, int? start = null, int length = 0)
    {
        if (projectId is { } id && id != CurrentProjectId)
        {
            OpenProject(id, sceneId);
            return;
        }

        Select(_navManuscript, _manuscript.Value);
        if (sceneId is { } scene)
        {
            _manuscript.Value.OpenScene(scene, start, length);
        }
    }

    public void ShowOrganizer(ElementKind? kind = null, Guid? elementId = null)
    {
        Select(_navOrganizer, _organizer.Value);
        if (elementId is { } element)
        {
            _organizer.Value.ShowElement(element);
        }
        else if (kind is { } filter)
        {
            _organizer.Value.ShowKind(filter);
        }
    }

    public void ShowTimeline() => Select(_navTimeline, _timeline.Value);

    public void ShowBoard() => Select(_navBoard, _board.Value);

    public void ShowAnalysis() => Select(_navAnalysis, _analysis.Value);

    public void ShowGoals() => Select(_navGoals, _goals.Value);

    public void ShowExport() => Select(_navExport, _export.Value);

    public void ShowSettings(string? tab = null)
    {
        Select(_navSettings, _settings.Value);
        if (tab is not null)
        {
            _settings.Value.SelectTab(tab);
        }
    }

    public void ShowAbout()
    {
        Sidebar.Select(null);
        PageHost.Content = _about.Value;
    }

    /// <summary>Only the text: full screen, without the menu and the title bar (Esc, F11 or Ctrl/Cmd+Shift+F leave it).</summary>
    public void EnterFocusMode()
    {
        if (IsFocusMode)
        {
            return;
        }

        ShowManuscript();
        IsFocusMode = true;
        _stateBeforeFocus = WindowState;
        Sidebar.IsVisible = false;
        TitleBar.IsVisible = false;
        WindowState = WindowState.FullScreen;
        _manuscript.Value.SetFocusMode(true);
    }

    public void LeaveFocusMode()
    {
        if (!IsFocusMode)
        {
            return;
        }

        IsFocusMode = false;
        Sidebar.IsVisible = true;
        TitleBar.IsVisible = true;
        WindowState = StateAfterFocus;
        _manuscript.Value.SetFocusMode(false);
    }

    /// <summary>The state the window goes back to when the focus mode ends (and the one remembered while it lasts): the one before it, never full screen.</summary>
    private WindowState StateAfterFocus => _stateBeforeFocus == WindowState.FullScreen ? WindowState.Normal : _stateBeforeFocus;

    public void ToggleFocusMode()
    {
        if (IsFocusMode)
        {
            LeaveFocusMode();
        }
        else
        {
            EnterFocusMode();
        }
    }

    /// <summary>The person closes the window. Not so when ThixScribe ends, and when the system logs off or restarts: a window that stays open would refuse that for the whole computer.</summary>
    internal static bool HidesInsteadOfClosing(WindowCloseReason reason, bool isExiting) =>
        !isExiting && reason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // The X (and Alt+F4) only hides: ThixScribe keeps running in the tray / menu bar – unless "Anwendung ins Tray minimieren" is off:
        // then it ends.
        if (HidesInsteadOfClosing(e.CloseReason, IsExiting))
        {
            e.Cancel = true;
            CloseToTrayOrExit();
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// Raised when closing the window should end ThixScribe ("Anwendung ins Tray minimieren" is off); App ends it. Tests listen here instead of
    /// ending the test host.
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// The X, Alt+F4 and Cmd+W: into the tray after saving when "Anwendung ins Tray minimieren" is on (macOS: out of the Dock as well), else
    /// ThixScribe ends (it saves the open texts on its way out).
    /// </summary>
    public void CloseToTrayOrExit()
    {
        if (!TrayBehavior.MinimizeToTray)
        {
            ExitRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        SaveAll();
        LeaveFocusMode();
        Hide();
        TrayBehavior.ApplyDock(windowShown: false);
    }

    /// <summary>Shows a page in the host and marks its item; a project page learns which project is open.</summary>
    private void Select(MatNavItem item, Control page)
    {
        if (IsFocusMode && page != _manuscript.Value)
        {
            LeaveFocusMode();
        }

        if (PageHost.Content == _manuscript.Value && page != _manuscript.Value)
        {
            _manuscript.Value.SaveNow();
        }

        Sidebar.Select(item);
        PageHost.Content = page;
        if (page is IProjectPage projectPage)
        {
            projectPage.ShowProject(CurrentProjectId);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        LastActivity = DateTime.UtcNow;
        var withCommand = e.KeyModifiers.HasFlag(Ui.CommandKey.Modifier);
        var withShift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.D1 when withCommand:
                e.Handled = true;
                ShowProjects();
                break;
            case Key.D2 when withCommand:
                e.Handled = true;
                ShowManuscript();
                break;
            case Key.D3 when withCommand:
                e.Handled = true;
                ShowOrganizer();
                break;
            case Key.D4 when withCommand:
                e.Handled = true;
                ShowTimeline();
                break;
            case Key.D5 when withCommand:
                e.Handled = true;
                ShowBoard();
                break;
            case Key.D6 when withCommand:
                e.Handled = true;
                ShowAnalysis();
                break;
            case Key.D7 when withCommand:
                e.Handled = true;
                ShowGoals();
                break;
            case Key.D8 when withCommand:
                e.Handled = true;
                ShowExport();
                break;
            case Key.OemComma when withCommand:
                e.Handled = true;
                ShowSettings();
                break;
            case Key.B when withCommand && !withShift && PageHost.Content != _manuscript.Value:
                e.Handled = true;
                ToggleSidebar();
                break;
            case Key.F11:
            case Key.F when withCommand && withShift:
                e.Handled = true;
                if (CurrentProjectId is not null)
                {
                    ToggleFocusMode();
                }

                break;
            case Key.Escape when IsFocusMode:
                e.Handled = true;
                LeaveFocusMode();
                break;
        }
    }

    private void OnNavInvoked(MatNavItem item)
    {
        if (item == _navSettings)
        {
            ShowSettings();
        }
        else if (item == _navManuscript)
        {
            ShowManuscript();
        }
        else if (item == _navOrganizer)
        {
            ShowOrganizer();
        }
        else if (item == _navTimeline)
        {
            ShowTimeline();
        }
        else if (item == _navBoard)
        {
            ShowBoard();
        }
        else if (item == _navAnalysis)
        {
            ShowAnalysis();
        }
        else if (item == _navGoals)
        {
            ShowGoals();
        }
        else if (item == _navExport)
        {
            ShowExport();
        }
        else
        {
            ShowProjects();
        }
    }

    private void OnDataChanged(DataChange change)
    {
        if (change.Kind is not (EntityKind.Project or EntityKind.Scene or EntityKind.Day) || _headerPosted)
        {
            return;
        }

        _headerPosted = true;
        Ui.Post(() =>
        {
            _headerPosted = false;
            if (CurrentProjectId is { } current && ProjectService.Get(current) is null)
            {
                // the open project was deleted (here or on another device)
                CurrentProjectId = null;
                SettingsService.Remember(settings => settings with { LastProjectId = null });
                if (PageHost.Content is IProjectPage)
                {
                    ShowProjects();
                }
            }

            RefreshHeader();
        });
    }

    /// <summary>The open project in the title bar: its title, its words and today's words of the daily goal.</summary>
    private void RefreshHeader()
    {
        var project = CurrentProjectId is { } id ? ProjectService.Get(id) : null;
        foreach (var item in _projectItems)
        {
            item.IsEnabled = project is not null;
        }

        if (project is null)
        {
            ProjectTitle.Text = T("Kein Projekt geöffnet", "No project open");
            ProjectNumbers.Text = "";
            Title = "ThixScribe";
            return;
        }

        var words = ManuscriptService.WordCount(project.Id);
        var today = GoalService.Today(project.Id);
        ProjectTitle.Text = project.Title;
        ProjectNumbers.Text = project.DailyGoal > 0
            ? F("{0} Wörter · heute {1} / {2}", "{0} words · today {1} / {2}", TextStatistics.Format(words), TextStatistics.Format(Math.Max(0, today)), TextStatistics.Format(project.DailyGoal))
            : F("{0} Wörter · heute {1}", "{0} words · today {1}", TextStatistics.Format(words), TextStatistics.Format(Math.Max(0, today)));
        Title = $"{project.Title} – ThixScribe";
        ToolTip.SetTip(ProjectButton, T("Zu den Projekten", "To the projects"));
    }

    private void OnProjectButtonClick(object? sender, RoutedEventArgs e) => ShowProjects();

    /// <summary>The cloud state at the foot of the menu (above the version); a waiting update is MatNav's own link.</summary>
    private void AddToMenuFoot()
    {
        CloudDot = new Ellipse { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -1) };
        CloudText = new TextBlock { FontSize = MatTokens.Type.FsSm, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 };
        CloudStatus = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 9,
                Children = { new Panel { Children = { new MatIcon { Icon = "cloud", Size = 18 }, CloudDot } }, CloudText },
            },
        }.Themed("MatButton.Ghost");
        CloudStatus.Click += (_, _) => ShowSettings(SettingsPage.CloudTab);
        Sidebar.Foot = new StackPanel { Spacing = 10, Margin = new Thickness(0, 12, 0, 10), Children = { CloudStatus } };
    }

    private void ApplySidebar()
    {
        var folded = IsSidebarCollapsed;
        CloudText.IsVisible = !folded;
        CloudStatus.HorizontalContentAlignment = folded ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Sidebar.UpdateVersion = UpdateService.LastResult is { IsUpdateAvailable: true, Manifest: { } manifest } ? manifest.Version : null;
        RefreshCloudStatus();
    }

    private void RefreshCloudStatus()
    {
        var cloud = SettingsService.Get().Cloud;
        var status = SyncService.Status;
        (CloudText.Text, var dot) = status.State switch
        {
            CloudState.Online => (F("Synchronisiert · {0}", "Synced · {0}", cloud.UserName), "Mat.Success"),
            CloudState.Syncing => (T("Synchronisiere …", "Syncing …"), "Mat.Accent"),
            CloudState.Connecting => (T("Verbinde …", "Connecting …"), "Mat.Accent"),
            CloudState.Offline => (T("Cloud nicht erreichbar", "Cloud not reachable"), "Mat.Warning"),
            CloudState.SignedOut => (T("Abgemeldet – neu anmelden", "Signed out – sign in again"), "Mat.Danger"),
            _ => cloud.IsConnected ? (T("Cloud verbunden", "Cloud connected"), "Mat.Success") : (T("Mit Cloud verbinden", "Connect to the cloud"), (string?)null),
        };
        CloudDot.IsVisible = dot is not null;
        if (dot is not null)
        {
            CloudDot.Use(Shape.FillProperty, dot);
        }

        var tip = status.LastSync is { } last
            ? IsGerman ? $"{status.Message} (zuletzt {last:HH:mm:ss})" : $"{status.Message} (last {last.ToString("T", MatLanguage.Culture)})"
            : status.Message;
        ToolTip.SetTip(CloudStatus, IsSidebarCollapsed ? $"{CloudText.Text}\n{tip}" : tip);
        AutomationProperties.SetName(CloudStatus, CloudText.Text);
    }
}
