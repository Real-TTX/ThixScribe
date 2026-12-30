# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code: update it whenever architecture, interfaces or conventions change.

## What ThixScribe is

Writing software for authors on **Windows, macOS and Linux** (desktop app with a window; a tray / menu bar icon with "Anwendung ins Tray minimieren"), in the spirit of the big
German author programs but our own: **projects** (books) with a **manuscript** of chapters and scenes, the **world** (characters, places,
items, groups, research notes), a **timeline** on plot lines, a **think board**, a **style analysis** (repetitions, filler words, long
sentences, passive voice, stock phrases, readability …), **goals** with statistics, the **export** (Word, PDF as Normseite or book page,
EPUB, Markdown, text, HTML), project files and automatic **backups**. **MatCloud** (the cloud of all Thix apps, sibling repository
`../MatCloud`, app id `scribe`, the **general sync**, no module of its own) keeps every project the same on every device. UI in **German and English**
(MatDesign docs/LANGUAGES.md): the system decides, the setting Sprache/Language (Einstellungen › Allgemein) overrides it at the next start; code,
comments and identifiers English.
The sign-in at MatCloud starts with `https://matcloud.info` (`SyncService.DefaultServerUrl`) while no cloud was used yet; the address used before stays, also after signing out.

Stack: **.NET 10**, C#. Desktop: **Avalonia 11.3** with **MatDesktop** (the desktop toolkit of MatDesign: Fluent in the colours of the
tokens, title bar, menu, tray, setup window), **AvaloniaEdit 11.4** (the editor of a scene), SQLite (Microsoft.Data.Sqlite), SkiaSharp (the
PDF export). The cloud speaks the copied contract of MatCloud (`src/ThixScribe.Core/MatCloud/`). The app follows MatDesign's rules DESK,
TRAY and SETUP. The scaffolding (setup, updates, autostart, tray, self test, snapshots, CI) comes from ThixSpace / ThixClip.

## Build / run / test

- `dotnet build ThixScribe.slnx` – expected: 0 warnings, 0 errors. On Windows the projects target `net10.0-windows10.0.19041.0`,
  elsewhere `net10.0` (`DesktopTargetFramework` in `Directory.Build.props`).
- `dotnet test tests/ThixScribe.Tests` – the business layer on its own data folder (`CoreTests`: projects and templates, the manuscript,
  conflict copies, search and replace, the world, timeline, board, goals, style analysis, every export, project files, backups, reminder,
  settings), the sync of two computers against `FakeCloud` (MatCloud's general sync in memory, `SyncTests`: a whole project, a scene written
  on both at once, writing days, the sign-in), the pages rendered headless (`UiTests`: keys, forms, focus mode,
  snapshot, version, tray, colours, the copies; `ManuscriptPageTests`, `OrganizerPageTests`, `TimelinePageTests`, `BoardPageTests`,
  `AnalysisAndGoalsPageTests`) and `PlatformTests` (setup, autostart, updates). `THIXSCRIBE_SCREENSHOTS=<folder>` keeps the
  screenshots. Tests never touch real projects, backups, the Keychain, the registry or LaunchAgents (`TestData`); a test's main window
  only hides where closing it would end ThixScribe (`TestWindows.HiddenOnExit`).
- **UI tests** (`[AvaloniaFact]`) run on the UI thread, so the app goes on only when the test lets it: through `Settle`, `WaitUntil` and `RunFor` of
  `UiLoop` (`using static ThixScribe.Tests.UiLoop;`), never through a pump of their own. `Dispatcher.RunJobs` looks at the timers only after a job it
  ran: in a window at rest no `DispatcherTimer` fired. `TestData` begins and ends every test: it waits until the app of the UI test before is gone, and
  closes the windows a test left (`UiTestApp`; `UiTestAppTests` holds both). Every step that runs tests has `timeout-minutes` and `--blame-hang-timeout`
  (`WorkflowTests`): a test that hangs is named and ends the job.
- **Snapshots:** `dotnet run --project src/ThixScribe -- --snapshot docs/images [--language en]` draws every window headless (light, dark, 1x, natural size)
  from `SampleProjects` ("Der Leuchtturm von Kerrin") with pinned clock 30.11.2026 14:32, version 1.0.0, computer ANNA-PC: `setup-*`,
  `main-{projects,project,manuscript,focus,organizer,element,timeline,board,analysis,goals,export,settings,writing,cloud,cloud-code,about,folded}`,
  `toast`, `tray-icon-{windows,macos}`. A new page: add it to `Snapshot.cs` (and `FileNames`) – and look at the pictures.
- `ThixScribe.exe --self-test <report>` checks the published (trimmed) program: JSON, SQLite, projects and manuscript, the style analysis,
  every export (also the PDF through Skia), the project file, the token store, COM shortcut, every window. CI runs it after every Windows publish.
- **The MatCloud contract** (`src/ThixScribe.Core/MatCloud/`) is a COPY: never edit it here. Change it in MatCloud and copy it again with
  `node ../MatCloud/tools/contract-copy.js src/ThixScribe.Core`; `UiTests.The_copy_of_the_MatCloud_contract_is_unchanged` holds it.
- **Texts: German and English.** Every text a person reads is a pair, German first: `T("Speichern", "Save")` / `F("{0} Szenen", "{0} scenes", n)` in
  `src/ThixScribe` (global static using of `MatDesktop.MatLanguage`; `MatLanguage.T` in a generic class with a type parameter `T`), the same in
  `src/ThixScribe.Core` (`CoreLanguage`), `{mat:T Speichern, Save}` in AXAML. `App.ApplyLanguage` (in `App.Initialize`, from `AppSettings.Language`;
  `App.LanguageForTests` first) sets the cultures of the process; `Program.Main` starts with `MatRestart.WaitForPrevious`; dates and numbers a person
  reads follow the culture (German output as before). Names a program makes once are made in the language in force (template chapters and scenes,
  `Kapitel {n}` / `Chapter {n}`, `TimelineService.MainTrack`). Data stays as it is: the sample project "Der Leuchtturm von Kerrin" (a German manuscript),
  the conflict copy "(Konflikt …)", the **style analysis's word lists and examples** (it reads German prose: filler words, stock phrases, passive,
  Flesch-Amstad), the **exported documents** ("Kapitel 1: …", "ca. 87.500 Wörter" – `TextStatistics.FormatGerman`), names on the disk (`Sicherungen`,
  `Manuskript`, `Projekt`), log lines and problem reports. Never change the German text of a pair without the tests (they read German: `GermanTexts`
  pins German words and de-DE formats; `THIXSCRIBE_TEST_SYSTEM_CULTURE=en-US` plays an English CI runner – run the tests once with it before a push);
  `LanguageTests` opens every page, tab and form in English and fails for a German word. Snapshots: `--language en` draws them in English (German
  without it); the self test runs in German.
- **MatDesktop** (`src/ThixScribe/MatDesktop/`) is a COPY from MatDesign (0.6.8): never edit it here; `UiTests.The_copy_of_MatDesktop_is_unchanged`.
  The menu of the program on macOS (`DisableDefaultApplicationMenuItems` in ThixScribe's own `MacOSPlatformOptions` – never `UseMatAppMenu`, Avalonia
  keeps only the last options of a type –, `MatAppMenu.Install` in `App.Initialize`): "Über ThixScribe" opens Über and "Einstellungen …" (⌘,)
  Einstellungen of the main window (`App.ShowMainWindow`: shown again when it was hidden), "ThixScribe beenden" (⌘Q) is `ExitApplication` like
  "Beenden" of the menu bar icon (the window only hides on closing).
- Icons: `cd tools && npm install && node render-icons.js` renders `branding/*.svg` into `branding/png` and `src/ThixScribe/Assets`
  (see branding/README.md). The logo is also in MatCloud (`src/MatCloud/wwwroot/img/apps/thixscribe*`).
- `THIXSCRIBE_DATA_DIR=<folder>` runs an own instance with its own data (its backups go into `<folder>/Sicherungen`).
- `scripts/package-macos.sh` builds `ThixScribe.app` (Dock icon, Documents usage description for the backups, ad-hoc signature), the update
  zip and the dmg.
- **Linux** (x86-64): `scripts/package-linux.sh` builds `ThixScribe-linux-x64.tar.gz` with its `install.sh` (no root,
  `~/.local/opt/ThixScribe`; the app's own values in `scripts/linux-app.conf`), `scripts/smoke-linux.sh` installs and starts it on an empty
  desktop in the CI job `linux`. The three scripts and `LinuxApp.cs` are COPIES from MatLauncher (`tools/linux`; package, places and
  limits: its docs/LINUX.md): never edit them here, change them there and run `node tools/linux/copy.mjs ../ThixScribe`.

## Map

```
src/ThixScribe.Core     (no UI) models, business layer (static classes), infrastructure, native code
  MatCloud/            COPY of MatCloud's contract 1.10.0 (CloudApps.Scribe, the general sync SyncContract, MatCloudClient, sign-in DTOs, CloudHandoff)
  Models/              ScribeEntity (Id, ProjectId, CreateDate, UpdateDate, SyncState – the base of every row), Project (+ ProjectStatus, ProjectInput),
                       Manuscript (Chapter, Scene, SceneStatus, SceneDetails, SceneSaveResult), StoryElement (ElementKind, ElementInput, ElementFields:
                       which fields a kind has on which tab), Planning (TimelineEvent, BoardCard, BoardLink, WritingDay), DataPalette (the eight data
                       colours), AppSettings (+ CloudSettings; MinimizeToTray = "Anwendung ins Tray minimieren", off by default; the main window WindowX / WindowY /
                       WindowWidth / WindowHeight / WindowMode – MatDesktop's MatWindowPlacement, only SettingsService.Remember writes it), InstallerConfig
                       (SETUP-08: InstallerSwitch, InstallChoices, SetupRequest), BusinessException
  Business/            AccessGuard (every permission check: project exists, archived = read-only, rows only of their own project), ProjectService
                       (+ ProjectTemplates: empty, three acts, hero's journey, seven points, short story), ManuscriptService (outline, chapters and scenes:
                       add, move, split, delete; SaveText with conflict copy when the stored text is not the editor's base; search and replace;
                       ScenesOf / NamesOf an element), ElementService, TimelineService, BoardService, GoalService (WritingDay per device and day,
                       Today, Days, Streak, Progress), TextStatistics (words, sentences, light Markdown: *kursiv*, **fett**, "* * *"), StyleAnalyzer
                       (findings + numbers, Flesch-Amstad readability), Export/ (ManuscriptDocument, DocxWriter, PdfWriter (Skia), EpubWriter,
                       TextWriters, ExportService), BackupService (.thixscribe project files, import as a copy, automatic backups, keep rule),
                       RoutineService (each minute: due backup, the daily-goal reminder), SampleProjects, DataEvents (one event for every change,
                       local or from the cloud), SyncService (sign-in in the browser / password / MatLauncher handoff; loop pull -> push -> long
                       poll), ScribeSyncItems (one collection per kind, data = the record's JSON; a scene changed here and elsewhere keeps both
                       texts), SettingsService, AccessPolicy, AutostartService, InstallService, InstallerOptions (installer.json – embedded, and as "installer" in
                       the update manifest –: desktop shortcut, autostart (off), automatic updates, minimizeToTray (off); --quiet / --update / --configure
                       with --desktop-shortcut / --autostart / --automatic-updates / --minimize-to-tray =yes|no, a wrong value = exit code 2),
                       UpdateService, MacAppBundle
  Infrastructure/      ScribeStore (SQLite scribe.db: one table per EntityKind, all of one shape – SyncId, ProjectSyncId, ParentSyncId, Name, SortOrder,
                       Data = JSON, ClientUpdateDate, SyncState + the audit columns; tombstones for the cloud), SettingsStore, TokenStore (DPAPI /
                       Keychain), CloudClient, AppPaths, AppInfo, AppClock (Stamp: whole milliseconds), Log, ProblemReports
  Platform/            FileSystemActions, WindowActivation, Windows/ShellLink, Mac/ObjC, Mac/MacTrash
src/ThixScribe          (Avalonia app)
  App / Program        start-up, setup mode, single instance, tray, sync, routine (backup, reminder), notifications (TRAY-04), the sample project at
                       the very first start, AvaloniaEdit's styles, the soft selection of the TreeView (App.axaml); MainWindow.ExitRequested ends it
                       like the tray's "Beenden"; a start in the background (--autostart, --tray) stays hidden only with MinimizeToTray on
  TrayBehavior         "Anwendung ins Tray minimieren" (AppSettings.MinimizeToTray, off by default; Title / Description = the words of the setup and
                       Einstellungen): on, the tray icon is shown and closing the window only hides it; off, no tray icon (ApplyTrayIcon at start and on
                       SettingsService.Changed – the TrayIcon object stays, notifications are MatNotification windows) and closing ends ThixScribe.
                       macOS: ShowInDock = !MinimizeToTray at start, ApplyDock(windowShown) switches the activation policy – in the Dock only while
                       the window is shown when on, always when off
  MainWindow           starts where it was (MatWindow.RestorePlacement: off the screens connected now centred in its default size, maximised or full screen again
                       on the screen where it was – else the primary one – with normal bounds that fit; PlacementChanged → SettingsService.Remember, during the
                       focus mode with the state from before it, never its full screen);
                       MatTitleBar (the open project with its words and today's words in the middle), MatNav: Projekte, Manuskript, Figuren & Welt,
                       Zeitstrahl, Denkbrett, Analyse, Ziele, Exportieren, Einstellungen; foot: cloud state, version = About. Opens a project, tells
                       every IProjectPage which one, focus mode (full screen, only the text), saves the text before it hides or ends; the X, Alt+F4 and the
                       title bar's close go through CloseToTrayOrExit (on: save, hide, out of the Dock; off: ExitRequested)
  Pages/               ProjectsPage + ProjectForm (list with toolbar and actions; tabs Allgemein | Beschreibung | Ziele | Vorlage), ManuscriptPage
                       (navigator, ScriptEditor, format bar, status bar, SceneInspector, chapter overview as cards, replace in the whole manuscript),
                       OrganizerPage + ElementForm (tabs from ElementFields + Szenen), TimelinePage + TimelineEventForm (tabs Zeitstrahl | Liste;
                       form Allgemein | Beteiligte | Szenen), BoardPage (toolbar, swatches, zoom), AnalysisPage (scope, tiles; tabs Hinweise | Kapitel |
                       Häufige Wörter | Beim Schreiben markieren), GoalsPage (tiles, 30 days, chapters, scenes by status), ExportPage,
                       SettingsPage (Allgemein | Schreiben | Sicherung | Cloud | Updates | Erweitert), AboutPage
  Controls/            ScriptEditor (AvaloniaEdit: emphasis, names, findings, typewriter scrolling, search), SceneInspector, StatusDot (the status
                       ramp), ElementAvatar, PaletteSwatches, TimelineView (axis, lanes per plot line, chips, zoom), BoardCanvas (cards, lines, in-place
                       editing, connecting, tiles for pan and zoom), BarChart, BarList, SegmentedBar, StatTile, TilePanel, ChartPaint (theme brushes,
                       the ordinal ramp), DataColors (brushes of the data palette), ActionBar, IconLabel, InfoBar, FormErrors
  Tray/ Setup/ Dialogs/  TrayIcon (write on, the projects, new project, back up now, sync), ThixScribeSetup, ConfirmDialog, ProblemReportDialog
  Texts                the words of the model values (statuses, genres, words), German and English
tests/ThixScribe.Tests  CoreTests, SyncTests, UiTests, the page tests, PlatformTests, LanguageTests (English), GermanTexts (German for the others); FakeCloud = MatCloud's general sync in memory
```

## Conventions

- **Microsoft C# coding conventions**, file-scoped namespaces, `_camelCase` fields, human-readable names, early returns, little nesting.
- **Business layer = static classes.** UI never touches ScribeStore, files, registry or HTTP; validation **and permission checks**
  (AccessGuard, AccessPolicy) live in the business layer. Errors are `BusinessException(message, field)`; forms show them at the
  `MatFormField` whose `FormErrors.Field` is that field.
- **Relational rules** (SQLite): PascalCase tables/columns, key `Id` (64 bit), `CreateDate`, `CreateUserId`, `UpdateDate`, `UpdateUserId`,
  `UpdateState` (0 deleted, 1 created, 2 updated); `SyncId` is the GUID in the cloud; tombstones until the cloud has them.
- **Sync rules:** general sync of MatCloud, app `scribe`; one collection per kind; last writer wins by UpdatedAt – except the text of a scene:
  changed here (Pending) and elsewhere, the other version keeps the scene and this text becomes "Titel (Konflikt Gerät)" beside it (the sync
  pulls before it pushes); the editor never overwrites a text changed meanwhile (SaveText compares with its base text). Writing days have one
  row per device (ids by hash). Deleting a project deletes everything in it everywhere. Never log texts, titles, names or tokens.
- **UI rules:** toolbar above lists (search, filter, sort), actions below, left-aligned, positive to negative, delete with a gap; a list page and
  one create/update page with delete; tabs for areas of one item; hide what does not apply (fields of another kind, the time of an event without
  time, the page layout for EPUB); cards keep their distance; About from the version bottom left; no command palette.
  **Chrome colours only from MatDesktop's theme** (`Mat.*` resources, `Themed(...)`); the one value ThixScribe gives is its accent
  `#9A5B13`. The **data colours** (cards, events, elements) are the validated palette in `DataPalette` (Core) through `DataColors`; identity
  never by colour alone. `UiTests.No_window_writes_a_colour_of_its_own` holds the UI project to it. Several instances of a page must work.
- **Platforms:** one code base; differences behind `OperatingSystem.IsWindows()/IsMacOS()`. macOS cannot be checked from Windows: CI builds
  and tests it, the owner tries it on a Mac.
- Edit text files with the editor tools (UTF-8): Windows PowerShell 5.1 `Get-Content`/`Set-Content` double-encode umlauts.

## Versioning, branches, CI

- `Directory.Build.props` holds major/minor. CI sets `Channel`, `BuildNumber` (GitHub run number), `BuildDate`: release
  `0.1.42-20261201` (main), nightly `nightly-43-20261201` (dev), local `local-20261201` (everything else).
- Branches: `main` = release, `dev` = nightly. **Commits are authored by Matthias Schmoldt only – no co-author trailers, no other
  names, no "generated with" lines.**
- `.github/workflows/desktop.yml`: Windows (test, publish win-x64 single file = `ThixScribeSetup.exe`, self test), macOS (test, publish
  osx-arm64 + osx-x64, `package-macos.sh` → dmg/zip), Linux (test, publish linux-x64, `package-linux.sh` → tar.gz, `smoke-linux.sh`), publish (manifest `thixscribe-update.json` with `installer`, rolling releases
  `release-channel` / `nightly-channel`, versioned release `v<version>` on main). GitHub Actions must be enabled for the repository
  (Settings › Actions › General) before the first push builds anything.
- MatCloud knows the app id `scribe` since contract 1.10.0.
