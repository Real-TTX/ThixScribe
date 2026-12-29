using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MatCloud.Contract;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// The settings. Every change goes through the business layer (SettingsService, AutostartService, SyncService,
/// UpdateService), which checks values and policies; an error is shown at its field or above the tabs.
/// </summary>
public partial class SettingsPage : UserControl
{
    public const string GeneralTab = "general";
    public const string CloudTab = "cloud";
    public const string UpdatesTab = "updates";
    public const string WritingTab = "writing";
    public const string BackupTab = "backup";

    private bool _isLoading;
    private UpdateManifest? _availableUpdate;
    private CancellationTokenSource? _browserSignIn;
    private string? _browserAddress;

    public SettingsPage()
    {
        InitializeComponent();
        FontSizeChoice.ItemsSource = AppSettings.FontSizeChoices.Select(size => $"{size} pt").ToList();
        var numbers = IsGerman ? System.Globalization.CultureInfo.GetCultureInfo("de-DE") : MatLanguage.Culture;
        LineSpacingChoice.ItemsSource = AppSettings.LineSpacingChoices.Select(spacing => spacing.ToString("0.0#", numbers)).ToList();
        TextWidthChoice.ItemsSource = AppSettings.TextWidthChoices.Select(width => width switch
        {
            0 => T("Ganze Breite", "Full width"),
            <= 560 => T("Schmal", "Narrow"),
            <= 680 => T("Buchseite", "Book page"),
            <= 780 => T("Mittel", "Medium"),
            _ => T("Breit", "Wide"),
        }).ToList();
        KeepBackupsChoice.ItemsSource = AppSettings.KeepBackupChoices.Select(count => F("{0} je Projekt", "{0} per project", count)).ToList();
        ReminderTimeChoice.ItemsSource = Enumerable.Range(6, 18).Select(hour => IsGerman ? $"{hour:00}:00" : DateTime.Today.AddHours(hour).ToString("t", MatLanguage.Culture)).ToList();
        PolicyText.Text = T(@"Administratoren können ThixScribe per Richtlinie einschränken (LockConfiguration, DisableCloud, DisableUpdates) – unter Windows in HKLM\SOFTWARE\Policies\ThixScribe, unter macOS per Konfigurationsprofil info.schmoldt.thixscribe.",
            @"Administrators can restrict ThixScribe by policy (LockConfiguration, DisableCloud, DisableUpdates) – on Windows in HKLM\SOFTWARE\Policies\ThixScribe, on macOS with the configuration profile info.schmoldt.thixscribe.");

        AutostartSwitch.IsCheckedChanged += (_, _) => Apply(() =>
        {
            if (AutostartSwitch.IsChecked == true)
            {
                AutostartService.Enable(App.ExecutablePath);
            }
            else
            {
                AutostartService.Disable();
            }
        });
        TrayRow.Description = TrayBehavior.Description;
        TraySwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { MinimizeToTray = TraySwitch.IsChecked == true }));
        ThemeChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { Theme = (ThemeChoice)Math.Max(0, ThemeChoice.SelectedIndex) }));
        LanguageRow.LanguageChanged += (_, language) => Apply(() => SettingsService.Update(settings => settings with { Language = language }));
        LanguageRow.RestartRequested += (_, _) => App.Instance.Restart();
        ReminderSwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { RemindDailyGoal = ReminderSwitch.IsChecked == true }));
        ReminderTimeChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { ReminderMinutes = (6 + Math.Max(0, ReminderTimeChoice.SelectedIndex)) * 60 }));
        DailyGoalBox.ValueChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { DefaultDailyGoal = (int)(DailyGoalBox.Value ?? 0) }));
        FontChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { EditorFont = (EditorFont)Math.Max(0, FontChoice.SelectedIndex) }));
        FontSizeChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { EditorFontSize = AppSettings.FontSizeChoices[Math.Max(0, FontSizeChoice.SelectedIndex)] }));
        LineSpacingChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { LineSpacing = AppSettings.LineSpacingChoices[Math.Max(0, LineSpacingChoice.SelectedIndex)] }));
        TextWidthChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { TextWidth = AppSettings.TextWidthChoices[Math.Max(0, TextWidthChoice.SelectedIndex)] }));
        TypewriterSwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { TypewriterScrolling = TypewriterSwitch.IsChecked == true }));
        MarkStyleSwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { MarkStyleWhileWriting = MarkStyleSwitch.IsChecked == true }));
        BackupChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { Backup = (BackupInterval)Math.Max(0, BackupChoice.SelectedIndex) }));
        KeepBackupsChoice.SelectionChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { KeepBackups = AppSettings.KeepBackupChoices[Math.Max(0, KeepBackupsChoice.SelectedIndex)] }));
        CheckUpdatesSwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { CheckForUpdates = CheckUpdatesSwitch.IsChecked == true }));
        AutoInstallSwitch.IsCheckedChanged += (_, _) => Apply(() => SettingsService.Update(settings => settings with { InstallUpdatesAutomatically = AutoInstallSwitch.IsChecked == true }));

        SettingsService.Changed += (_, _) => Ui.Post(Load);
        SyncService.StatusChanged += (_, _) => Ui.Post(LoadCloud);
        UpdateCoordinator.Checked += (_, result) => ShowUpdateResult(result);
        Load();
    }

    /// <summary>A sign-in in the browser is waiting for its confirmation (the main window stays open meanwhile).</summary>
    public bool IsSigningInInBrowser => _browserSignIn is not null;

    public void SelectTab(string tab) => Tabs.SelectedItem = tab switch
    {
        CloudTab => CloudTabItem,
        UpdatesTab => UpdatesTabItem,
        WritingTab => WritingTabItem,
        BackupTab => BackupTabItem,
        _ => GeneralTabItem,
    };

    /// <summary>Shows the stored settings (again after every change, also from the tray or the sidebar).</summary>
    private void Load()
    {
        _isLoading = true;
        try
        {
            var settings = SettingsService.Get();
            var locked = AccessPolicy.IsConfigurationLocked;
            PolicyNote.IsVisible = locked || AccessPolicy.IsCloudDisabled || AccessPolicy.AreUpdatesDisabled;

            AutostartSwitch.IsChecked = AutostartService.IsEnabled();
            AutostartSwitch.IsEnabled = AutostartService.IsSupported && !locked;
            TraySwitch.IsChecked = settings.MinimizeToTray;
            TraySwitch.IsEnabled = !locked;
            ThemeChoice.SelectedIndex = (int)settings.Theme;
            LanguageRow.Show(settings.Language);
            ReminderSwitch.IsChecked = settings.RemindDailyGoal;
            ReminderTimeChoice.SelectedIndex = Math.Clamp(settings.ReminderMinutes / 60 - 6, 0, 17);
            DailyGoalBox.Value = settings.DefaultDailyGoal;
            FontChoice.SelectedIndex = (int)settings.EditorFont;
            FontSizeChoice.SelectedIndex = AppSettings.FontSizeChoices.ToList().IndexOf(settings.EditorFontSize);
            LineSpacingChoice.SelectedIndex = AppSettings.LineSpacingChoices.ToList().IndexOf(settings.LineSpacing);
            TextWidthChoice.SelectedIndex = AppSettings.TextWidthChoices.ToList().IndexOf(settings.TextWidth);
            TypewriterSwitch.IsChecked = settings.TypewriterScrolling;
            MarkStyleSwitch.IsChecked = settings.MarkStyleWhileWriting;
            BackupChoice.SelectedIndex = (int)settings.Backup;
            KeepBackupsChoice.SelectedIndex = AppSettings.KeepBackupChoices.ToList().IndexOf(settings.KeepBackups);
            BackupFolderRow.Description = BackupService.BackupFolder;
            LastBackupText.Text = settings.LastBackup is { } lastBackup ? F("Zuletzt gesichert: {0}", "Last backed up: {0}", Ui.FormatDateTime(lastBackup)) : T("Noch keine Sicherung.", "No backup yet.");
            ResetBackupFolderButton.IsVisible = settings.BackupFolder.Length > 0;
            foreach (var control in new Control[] { ThemeChoice, LanguageRow, ReminderSwitch, ReminderTimeChoice, DailyGoalBox, FontChoice, FontSizeChoice, LineSpacingChoice, TextWidthChoice,
                         TypewriterSwitch, MarkStyleSwitch, BackupChoice, KeepBackupsChoice, ChooseBackupFolderButton, ResetBackupFolderButton, CheckUpdatesSwitch, AutoInstallSwitch })
            {
                control.IsEnabled = !locked;
            }

            CheckUpdatesSwitch.IsChecked = settings.CheckForUpdates;
            AutoInstallSwitch.IsChecked = settings.InstallUpdatesAutomatically;
            InstalledVersionText.Text = MatVersion.Value(AppInfo.Version, AppInfo.Channel);
            ChannelText.Text = AppInfo.Channel switch
            {
                "release" => T("Release (Branch main)", "Release (branch main)"),
                "nightly" => T("Nightly (Branch dev)", "Nightly (branch dev)"),
                _ => T("Lokaler Build – keine Updates", "Local build – no updates"),
            };
            LastCheckText.Text = UpdateService.LastCheck is { } last ? Ui.FormatDateTime(last) : "–";
            CheckUpdateButton.IsEnabled = UpdateService.CanUpdate;
            CheckUpdatesSwitch.IsEnabled = AutoInstallSwitch.IsEnabled = UpdateService.CanUpdate && !locked;
            LauncherManagedCard.IsVisible = LauncherLink.IsManaged;

            DataFolderRow.Description = AppPaths.DataDirectory;
            LogFolderRow.Description = AppPaths.LogDirectory;
            LoadCloud();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void LoadCloud()
    {
        var cloud = SettingsService.Get().Cloud;
        var status = SyncService.Status;
        CloudLogin.IsVisible = !cloud.IsConnected;
        CloudConnected.IsVisible = cloud.IsConnected;
        CloudLogin.IsEnabled = !AccessPolicy.IsCloudDisabled;
        if (AccessPolicy.IsCloudDisabled)
        {
            CloudMessage.Show(T("Von deiner Organisation festgelegt: die Cloud-Synchronisierung ist ausgeschaltet (Richtlinie DisableCloud).",
                "Set by your organization: the cloud sync is turned off (policy DisableCloud)."), InfoSeverity.Warning);
        }
        else if (status.State == CloudState.SignedOut)
        {
            CloudMessage.Show(status.Message, InfoSeverity.Warning);
        }

        if (!cloud.IsConnected)
        {
            if (string.IsNullOrEmpty(ServerUrlBox.Text))
            {
                ServerUrlBox.Text = cloud.ServerUrl.Length > 0 ? cloud.ServerUrl : SyncService.DefaultServerUrl;
            }

            if (string.IsNullOrEmpty(UserNameBox.Text))
            {
                UserNameBox.Text = cloud.UserName;
            }

            if (string.IsNullOrEmpty(DeviceNameBox.Text))
            {
                DeviceNameBox.Text = cloud.DeviceName.Length > 0 ? cloud.DeviceName : AppInfo.MachineName;
            }

            return;
        }

        ServerUrlBox.Text = cloud.ServerUrl; // not shown now: after signing out the sign-in starts with it
        CloudServerText.Text = cloud.ServerUrl;
        CloudAccountText.Text = cloud.DisplayName.Length > 0 && cloud.DisplayName != cloud.UserName ? $"{cloud.DisplayName} ({cloud.UserName})" : cloud.UserName;
        CloudDeviceText.Text = cloud.DeviceName;
        CloudStateText.Text = status.Message;
        CloudLastSyncText.Text = status.LastSync is { } last ? Ui.FormatDateTime(last) : "–";
    }

    private void Apply(Action change)
    {
        if (_isLoading)
        {
            return;
        }

        try
        {
            FormErrors.ShowError(this, null, "");
            PageMessage.Hide();
            change();
        }
        catch (BusinessException exception)
        {
            ShowError(exception.Message, exception.Field);
            Load();
        }
    }

    private async Task ApplyAsync(Func<Task> change)
    {
        try
        {
            FormErrors.ShowError(this, null, "");
            PageMessage.Hide();
            await change();
        }
        catch (BusinessException exception)
        {
            ShowError(exception.Message, exception.Field);
            Load();
        }
    }

    private void ShowError(string message, string? field)
    {
        if (!FormErrors.ShowError(this, field, message))
        {
            PageMessage.Show(message, InfoSeverity.Error);
        }
    }

    /// <summary>The first way: MatCloud shows a code, the browser opens, the person confirms it there; ThixScribe waits (Abbrechen ends it).</summary>
    private async void OnBrowserConnectClick(object? sender, RoutedEventArgs e)
    {
        if (_browserSignIn is not null)
        {
            return;
        }

        CloudMessage.Hide();
        FormErrors.ShowError(this, null, "");
        _browserSignIn = new CancellationTokenSource();
        ServerUrlBox.IsEnabled = DeviceNameBox.IsEnabled = BrowserConnectButton.IsEnabled = ShowPasswordSignInButton.IsEnabled = false;
        try
        {
            if (await SyncService.ConnectInBrowserAsync(ServerUrlBox.Text ?? "", DeviceNameBox.Text ?? "", start => Ui.Post(() => ShowBrowserCode(start)),
                    Ui.OpenExternal, _browserSignIn.Token))
            {
                CloudMessage.Show(T("Verbunden. Deine Projekte werden jetzt mit der Cloud abgeglichen.", "Connected. Your projects are now synced with the cloud."), InfoSeverity.Success);
            }
        }
        catch (BusinessException exception)
        {
            if (!FormErrors.ShowError(this, exception.Field, exception.Message))
            {
                CloudMessage.Show(exception.Message, InfoSeverity.Error);
            }
        }
        finally
        {
            _browserSignIn.Dispose();
            _browserSignIn = null;
            ServerUrlBox.IsEnabled = DeviceNameBox.IsEnabled = BrowserConnectButton.IsEnabled = ShowPasswordSignInButton.IsEnabled = true;
            ShowSignInWay(password: false);
            LoadCloud();
        }
    }

    /// <summary>The code of a started sign-in in the browser, big, with the hint to confirm it there.</summary>
    internal void ShowBrowserCode(DeviceLinkStart start)
    {
        _browserAddress = start.VerificationUrl;
        BrowserCodeText.Text = start.Code;
        BrowserSignIn.IsVisible = PasswordSignIn.IsVisible = false;
        BrowserCode.IsVisible = true;
        FocusAfterLayout(CancelLinkButton);
    }

    /// <summary>The way to sign in: in the browser (first) or with user name and password (second).</summary>
    internal void ShowSignInWay(bool password)
    {
        BrowserCode.IsVisible = false;
        BrowserSignIn.IsVisible = !password;
        PasswordSignIn.IsVisible = password;
        BrowserConnectButton.IsDefault = !password;
        ConnectButton.IsDefault = password;
    }

    private void OnShowPasswordSignInClick(object? sender, RoutedEventArgs e)
    {
        ShowSignInWay(password: true);
        FocusAfterLayout(string.IsNullOrEmpty(UserNameBox.Text) ? UserNameBox : PasswordBox);
    }

    private void OnShowBrowserSignInClick(object? sender, RoutedEventArgs e)
    {
        ShowSignInWay(password: false);
        FocusAfterLayout(BrowserConnectButton);
    }

    /// <summary>A control that has just become visible takes the focus once it is laid out (before that it cannot).</summary>
    private static void FocusAfterLayout(Control control) =>
        Dispatcher.UIThread.Post(() => control.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);

    private void OnOpenLinkClick(object? sender, RoutedEventArgs e)
    {
        if (_browserAddress is not null)
        {
            Ui.OpenExternal(_browserAddress);
        }
    }

    private void OnCancelLinkClick(object? sender, RoutedEventArgs e) => _browserSignIn?.Cancel();

    /// <summary>The second way: user name and password of a local account of MatCloud.</summary>
    private async void OnConnectClick(object? sender, RoutedEventArgs e)
    {
        ConnectButton.IsEnabled = false;
        CloudMessage.Hide();
        try
        {
            FormErrors.ShowError(this, null, "");
            await SyncService.ConnectAsync(ServerUrlBox.Text ?? "", UserNameBox.Text ?? "", PasswordBox.Text ?? "", DeviceNameBox.Text ?? "");
            PasswordBox.Text = "";
            CloudMessage.Show(T("Verbunden. Deine Projekte werden jetzt mit der Cloud abgeglichen.", "Connected. Your projects are now synced with the cloud."), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            if (!FormErrors.ShowError(this, exception.Field, exception.Message))
            {
                CloudMessage.Show(exception.Message, InfoSeverity.Error);
            }
        }
        finally
        {
            ConnectButton.IsEnabled = true;
            LoadCloud();
        }
    }

    private void OnSyncNowClick(object? sender, RoutedEventArgs e) => SyncService.Kick();

    private void OnOpenCloudClick(object? sender, RoutedEventArgs e) => Ui.OpenExternal(SettingsService.Get().Cloud.ServerUrl);

    private async void OnDisconnectClick(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), T("Von der Cloud abmelden?", "Sign out of the cloud?"),
                T("Dieser Computer wird aus deinem Cloud-Konto entfernt und gleicht nicht mehr ab. Deine Projekte auf diesem Computer bleiben erhalten.",
                    "This computer is removed from your cloud account and no longer syncs. Your projects on this computer stay."),
                T("Abmelden", "Sign out"), isDestructive: true))
        {
            return;
        }

        await SyncService.DisconnectAsync();
        CloudMessage.Show(T("Abgemeldet.", "Signed out."), InfoSeverity.Info);
        LoadCloud();
    }

    private async void OnCheckUpdateClick(object? sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        try
        {
            ShowUpdateResult(await UpdateCoordinator.CheckAsync());
        }
        catch (BusinessException exception)
        {
            UpdateMessage.Show(exception.Message, InfoSeverity.Error);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = UpdateService.CanUpdate;
            LastCheckText.Text = UpdateService.LastCheck is { } last ? Ui.FormatDateTime(last) : "–";
        }
    }

    private void ShowUpdateResult(UpdateCheckResult result)
    {
        _availableUpdate = result.Manifest;
        InstallUpdateButton.IsVisible = result is { IsUpdateAvailable: true, CanInstall: true }; // else the message names the way
        UpdateMessage.Show(result.Message, result.HasFailed ? InfoSeverity.Warning : result.IsUpdateAvailable ? InfoSeverity.Success : InfoSeverity.Info);
    }

    private async void OnInstallUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null)
        {
            return;
        }

        InstallUpdateButton.IsEnabled = CheckUpdateButton.IsEnabled = false;
        UpdateProgress.IsVisible = true;
        try
        {
            await UpdateCoordinator.InstallAsync(_availableUpdate, new Progress<double>(value => UpdateProgress.Value = value), showWindow: true);
        }
        catch (Exception exception) when (exception is BusinessException or HttpRequestException or IOException)
        {
            UpdateMessage.Show(F("Das Update ist fehlgeschlagen: {0}", "The update failed: {0}", exception.Message), InfoSeverity.Error);
            InstallUpdateButton.IsEnabled = CheckUpdateButton.IsEnabled = true;
            UpdateProgress.IsVisible = false;
        }
    }

    /// <summary>An app MatLauncher keeps up to date: its page in the launcher (MatLauncher docs/MANAGED-APPS.md).</summary>
    private void OnShowInLauncherClick(object? sender, RoutedEventArgs e) => LauncherLink.ShowInLauncher();

    private void OnReleasePageClick(object? sender, RoutedEventArgs e) => Ui.OpenExternal(UpdateService.ReleasePageUrl(AppInfo.IsLocalBuild ? "release" : AppInfo.Channel));

    private void OnOpenDataFolderClick(object? sender, RoutedEventArgs e) => Ui.OpenExternal(AppPaths.DataDirectory);

    private async void OnChooseBackupFolderClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = T("Ordner für die Sicherungen wählen", "Choose a folder for the backups"), AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            Apply(() => SettingsService.Update(settings => settings with { BackupFolder = path }));
        }
    }

    private void OnResetBackupFolderClick(object? sender, RoutedEventArgs e) => Apply(() => SettingsService.Update(settings => settings with { BackupFolder = "" }));

    private async void OnBackupNowClick(object? sender, RoutedEventArgs e)
    {
        BackupNowButton.IsEnabled = false;
        try
        {
            (Ui.WindowOf(this) as MainWindow)?.SaveAll();
            var count = await Task.Run(BackupService.BackupNow);
            BackupMessage.Show(count == 1 ? T("1 Projekt gesichert.", "1 project backed up.") : F("{0} Projekte gesichert.", "{0} projects backed up.", count), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            BackupMessage.Show(exception.Message, InfoSeverity.Error);
        }
        finally
        {
            BackupNowButton.IsEnabled = true;
        }
    }

    private void OnOpenBackupFolderClick(object? sender, RoutedEventArgs e)
    {
        var folder = BackupService.BackupFolder;
        Directory.CreateDirectory(folder);
        Ui.OpenExternal(folder);
    }

    private void OnOpenLogFolderClick(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.LogDirectory);
        Ui.OpenExternal(AppPaths.LogDirectory);
    }
}
