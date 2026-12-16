using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using MatCloud.Contract;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe;

/// <summary>
/// "ThixScribe.exe --self-test &lt;report file&gt;": the published program checks itself – everything trimming or
/// single-file packaging could break silently: JSON of settings, sync and update manifest, SQLite and the store of the projects, the
/// manuscript with its word counts, the style analysis, every export (Word, PDF with Skia, EPUB …), the project file, the protected token
/// store, Windows shortcuts (COM) and the windows of the app with their bindings. It runs in a fresh temporary data folder (Program sets it), never touches the user's data, writes a report
/// and ends with exit code 0 (all passed) or 1. CI runs it on every Windows build.
/// </summary>
internal static class SelfTest
{
    public const string Argument = "--self-test";

    public static async Task<int> RunAsync(string reportPath)
    {
        // the self test looks for German texts, whatever the language of the machine
        App.ApplyLanguage(MatDesktop.MatLanguage.German);
        var report = new StringBuilder($"ThixScribe {AppInfo.Version} self test, data folder {AppPaths.DataDirectory}{Environment.NewLine}");
        var failures = 0;

        async Task Check(string name, Func<Task<string>> check)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var note = await check();
                report.AppendLine($"ok    {name} ({watch.ElapsedMilliseconds} ms){(note.Length > 0 ? " – " + note : "")}");
            }
            catch (Exception exception)
            {
                failures++;
                report.AppendLine($"FAIL  {name}: {exception}");
            }
        }

        await Check("settings (JSON)", () =>
        {
            SettingsService.Update(settings => settings with { EditorFontSize = 20, Theme = ThemeChoice.Dark });
            SettingsStore.Reset();
            var read = SettingsService.Get();
            Ensure(read is { EditorFontSize: 20, Theme: ThemeChoice.Dark }, "settings did not survive a save");
            return Task.FromResult("");
        });

        await Check("update manifest (JSON)", () =>
        {
            const string json = """{"version":"0.1.9-20261115","channel":"release","buildNumber":9,"setup":"ThixScribeSetup.exe","sha256":"AB","packages":{"win-x64":{"file":"ThixScribeSetup.exe","sha256":"AB"}}}""";
            var manifest = new HttpResponseMessage { Content = new StringContent(json, Encoding.UTF8, "application/json") }.Content
                .ReadFromJsonAsync<UpdateManifest>().GetAwaiter().GetResult();
            Ensure(manifest is { BuildNumber: 9 } && UpdateService.PackageFor(manifest, "win-x64")?.File == "ThixScribeSetup.exe", "manifest not read");
            return Task.FromResult("");
        });

        await Check("MatCloud contract (JSON)", () =>
        {
            var now = DateTimeOffset.UtcNow;
            var item = new SyncItemDto { Collection = "scenes", Key = Guid.NewGuid().ToString("D"), Data = "{\"title\":\"x\"}", UpdatedAt = now, Revision = 3 };
            var json = JsonSerializer.Serialize(new SyncChangeSet([item], 3, false), CloudContract.Json);
            var back = JsonSerializer.Deserialize<SyncChangeSet>(json, CloudContract.Json);
            Ensure(back is { Latest: 3 } && back.Items[0].Key == item.Key, "change set not read back");
            Ensure(CloudApps.Find(CloudApps.Scribe)?.Name == "ThixScribe", "app id missing in the contract");
            return Task.FromResult("");
        });

        await Check("projects (SQLite, manuscript, analysis)", () =>
        {
            var project = ProjectService.Create(new ProjectInput("Selbsttest", Author: "ThixScribe"), ProjectTemplates.ThreeActs);
            var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
            var saved = ManuscriptService.SaveText(scene.Id, "Es war einmal ein *Test*. Er lief eigentlich gut, und dann lief er wieder.", scene.Text);
            Ensure(saved.Scene.WordCount == 14 && ManuscriptService.WordCount(project.Id) == 14, $"counted {saved.Scene.WordCount} words");
            Ensure(GoalService.Today(project.Id) == 14, "the words of today were not booked");
            var report = StyleAnalyzer.Analyze(saved.Scene.Text);
            Ensure(report.Count(FindingKind.FillerWord) == 1 && report.Count(FindingKind.Repetition) == 1, $"analysis found {report.Findings.Count} things");
            SampleProjects.Create();
            Ensure(ProjectService.List().Count == 2, "the sample project is missing");
            return Task.FromResult($"{ManuscriptService.ScenesInOrder(project.Id).Count} scenes");
        });

        await Check("export (Word, PDF, EPUB, Markdown) and project file", () =>
        {
            var folder = Path.Combine(AppPaths.DataDirectory, "export");
            Directory.CreateDirectory(folder);
            foreach (var format in Enum.GetValues<Core.Business.Export.ExportFormat>())
            {
                var path = Path.Combine(folder, "probe" + Core.Business.Export.ExportService.ExtensionOf(format));
                Core.Business.Export.ExportService.Export(SampleProjects.ProjectId, new Core.Business.Export.ExportOptions { Format = format }, path);
                Ensure(new FileInfo(path).Length > 200, $"{format} is empty");
            }

            var pdf = File.ReadAllBytes(Path.Combine(folder, "probe.pdf"));
            Ensure(Encoding.ASCII.GetString(pdf, 0, 5) == "%PDF-", "the PDF does not start like one");
            var file = Path.Combine(folder, "probe" + BackupService.Extension);
            BackupService.SaveProjectFile(SampleProjects.ProjectId, file);
            var copy = BackupService.ImportProjectFile(file);
            Ensure(ManuscriptService.WordCount(copy.Id) == ManuscriptService.WordCount(SampleProjects.ProjectId), "the imported project lost words");
            return Task.FromResult($"{new FileInfo(Path.Combine(folder, "probe.pdf")).Length / 1024} KB PDF");
        });

        await Check("install options (installer.json, arguments)", () =>
        {
            Ensure(InstallerOptions.Config is { Autostart: not null, DesktopShortcut: not null, AutomaticUpdates: not null, MinimizeToTray: not null }, "installer.json not read");
            var request = InstallerOptions.Parse([InstallerOptions.QuietArgument, "--autostart=no", "--desktop-shortcut=yes", "--minimize-to-tray=yes"]);
            Ensure(request is { Action: SetupAction.Install, Choices: { Autostart: false, DesktopShortcut: true, MinimizeToTray: true } }, "arguments not read");
            return Task.FromResult("");
        });

        await Check("token store", () =>
        {
            var stored = TokenStore.Save("self-test", "geheim");
            Ensure(TokenStore.Read("self-test", stored) == "geheim", "token not read back");
            TokenStore.Delete("self-test");
            return Task.FromResult("");
        });

        if (OperatingSystem.IsWindows())
        {
            await Check("shortcut (COM)", () =>
            {
                var link = Path.Combine(AppPaths.DataDirectory, "ThixScribe.lnk");
                Core.Platform.Windows.ShellLink.Write(link, App.ExecutablePath, AppPaths.DataDirectory, "Selbsttest", App.ExecutablePath);
                Ensure(File.Exists(link) && new FileInfo(link).Length > 0, "no .lnk written");
                return Task.FromResult("");
            });
        }

        await Check("windows and bindings", async () =>
        {
            var window = new MainWindow();
            window.ShowFromTray();
            await Settle();
            window.OpenProject(SampleProjects.ProjectId, SampleProjects.FirstSceneId);
            await Settle();
            Ensure(window.ProjectHeader == "Der Leuchtturm von Kerrin", $"the title bar shows {window.ProjectHeader}");
            window.ShowProjects();
            await Settle();
            Ensure(window.ProjectsPage.List.ItemCount >= 2, "no project listed");
            window.ProjectsPage.ShowNew();
            await Settle();
            window.ProjectsPage.ShowList();
            window.ShowManuscript();
            await Settle();
            window.EnterFocusMode();
            await Settle();
            window.LeaveFocusMode();
            window.ShowOrganizer();
            await Settle();
            window.ShowOrganizer(elementId: SampleProjects.MaraId);
            await Settle();
            window.ShowTimeline();
            await Settle();
            window.ShowBoard();
            await Settle();
            window.ShowAnalysis();
            await Settle();
            window.ShowGoals();
            await Settle();
            window.ShowExport();
            await Settle();
            window.ShowSettings();
            await Settle();
            window.ShowAbout();
            await Settle();
            if (OperatingSystem.IsWindows())
            {
                var setup = Setup.ThixScribeSetup.Create(isUninstall: false, InstallService.IsInstalled, InstallService.InstalledVersion, InstallService.ProgramFolder, _ => Task.CompletedTask);
                setup.Show();
                await Settle();
                setup.Close();
            }

            ProblemReports.WriteHang(TimeSpan.FromSeconds(9), withDump: false);
            Dialogs.ProblemReportDialog.ShowUnseen()?.Close();
            window.IsExiting = true;
            window.Close();
            return "";
        });

        report.AppendLine(failures == 0 ? "PASSED" : $"FAILED ({failures})");
        await File.WriteAllTextAsync(reportPath, report.ToString(), Encoding.UTF8);

        // The temporary data folder goes again (unless the report was written into it).
        ScribeStore.Close();
        if (!Path.GetFullPath(reportPath).StartsWith(Path.GetFullPath(AppPaths.DataDirectory), StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                Directory.Delete(AppPaths.DataDirectory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static async Task Settle()
    {
        for (var round = 0; round < 10; round++)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            await Task.Delay(30);
        }
    }
}
