using System.Text.Json;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>A backup file of a project.</summary>
public sealed record BackupEntry(string Path, string ProjectTitle, DateTimeOffset Created, long Bytes);

/// <summary>
/// Project files and backups. A project file (.thixscribe) holds one project with everything in it as JSON: to hand a book to another
/// computer without the cloud, or to keep a state. Importing never overwrites: it makes a new project (new ids, the references kept).
/// The automatic backup writes a project file of every project into the backup folder (Documents/ThixScribe/Sicherungen) and keeps the
/// newest few of each.
/// </summary>
public static class BackupService
{
    public const string Extension = ".thixscribe";
    private const string FormatName = "thixscribe-project";
    private const int FormatVersion = 1;

    /// <summary>Raised after an automatic or manual backup (any thread).</summary>
    public static event EventHandler<int>? BackedUp;

    /// <summary>The folder of the backups (the one in the settings, or the default).</summary>
    public static string BackupFolder
    {
        get
        {
            var chosen = SettingsService.Get().BackupFolder;
            return string.IsNullOrWhiteSpace(chosen) ? AppPaths.DefaultBackupDirectory : chosen;
        }
    }

    /// <summary>Writes a project file.</summary>
    public static void SaveProjectFile(Guid projectId, string path)
    {
        var project = AccessGuard.EnsureReadable(projectId);
        var file = new ProjectFile
        {
            Format = FormatName,
            Version = FormatVersion,
            Created = AppClock.UtcNow,
            Application = $"{AppInfo.ProductName} {AppInfo.Version}",
            Project = project,
            Chapters = ScribeStore.Load<Chapter>(projectId),
            Scenes = ScribeStore.Load<Scene>(projectId),
            Elements = ScribeStore.Load<StoryElement>(projectId),
            Events = ScribeStore.Load<TimelineEvent>(projectId),
            Cards = ScribeStore.Load<BoardCard>(projectId),
            Links = ScribeStore.Load<BoardLink>(projectId),
            Days = ScribeStore.Load<WritingDay>(projectId),
        };

        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var temporary = path + ".tmp";
        try
        {
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, file, ScribeStore.Json);
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(F("Die Projektdatei konnte nicht geschrieben werden: {0}", "The project file could not be written: {0}", exception.Message), "Path");
        }
    }

    /// <summary>Reads a project file and makes a new project of it (the title gets "(importiert)" when the name is taken).</summary>
    public static Project ImportProjectFile(string path)
    {
        ProjectFile? file;
        try
        {
            using var stream = File.OpenRead(path);
            file = JsonSerializer.Deserialize<ProjectFile>(stream, ScribeStore.Json);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(F("Die Datei konnte nicht gelesen werden: {0}", "The file could not be read: {0}", exception.Message), "Path");
        }
        catch (JsonException)
        {
            throw new BusinessException(T("Das ist keine Projektdatei von ThixScribe.", "This is not a project file of ThixScribe."), "Path");
        }

        if (file is not { Format: FormatName, Project: not null })
        {
            throw new BusinessException(T("Das ist keine Projektdatei von ThixScribe.", "This is not a project file of ThixScribe."), "Path");
        }

        if (file.Version > FormatVersion)
        {
            throw new BusinessException(T("Diese Projektdatei stammt aus einer neueren Version von ThixScribe. Bitte aktualisiere ThixScribe.", "This project file comes from a newer version of ThixScribe. Please update ThixScribe."), "Path");
        }

        return Import(file);
    }

    /// <summary>Backs every project up now (into <see cref="BackupFolder"/>); returns how many.</summary>
    public static int BackupNow()
    {
        var folder = BackupFolder;
        var count = 0;
        foreach (var project in ProjectService.List())
        {
            var projectFolder = Path.Combine(folder, SafeName(project.Title));
            var file = Path.Combine(projectFolder, $"{SafeName(project.Title)} {AppClock.Now:yyyy-MM-dd HH-mm-ss}{Extension}");
            SaveProjectFile(project.Id, file);
            Prune(projectFolder, SettingsService.Get().KeepBackups);
            count++;
        }

        SettingsService.Remember(settings => settings with { LastBackup = AppClock.UtcNow });
        Log.Info($"Backed up {count} project(s)");
        BackedUp?.Invoke(null, count);
        return count;
    }

    /// <summary>The automatic backup, when it is due (daily / weekly after the last one). Returns whether it ran. Never throws.</summary>
    public static bool RunIfDue()
    {
        var settings = SettingsService.Get();
        var interval = settings.Backup switch
        {
            BackupInterval.Daily => TimeSpan.FromDays(1),
            BackupInterval.Weekly => TimeSpan.FromDays(7),
            _ => (TimeSpan?)null,
        };
        if (interval is null || (settings.LastBackup is { } last && AppClock.UtcNow - last < interval) || ProjectService.List().Count == 0)
        {
            return false;
        }

        try
        {
            BackupNow();
            return true;
        }
        catch (BusinessException exception)
        {
            Log.Warning($"Automatic backup failed: {exception.Message}");
            return false;
        }
    }

    /// <summary>The backups in the backup folder, newest first.</summary>
    public static List<BackupEntry> List()
    {
        var folder = BackupFolder;
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*" + Extension, SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .Select(info => new BackupEntry(info.FullName, Path.GetFileName(info.DirectoryName) ?? "", new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), info.Length))
            .OrderByDescending(entry => entry.Created).ToList();
    }

    /// <summary>A project file name for a title ("Der Leuchtturm von Kerrin.thixscribe").</summary>
    public static string SuggestedFileName(Project project) => SafeName(project.Title) + Extension;

    private static Project Import(ProjectFile file)
    {
        var ids = new Dictionary<Guid, Guid>();
        Guid Map(Guid id) => id == Guid.Empty ? id : ids.TryGetValue(id, out var mapped) ? mapped : ids[id] = Guid.NewGuid();
        Guid? MapOptional(Guid? id) => id is { } value ? Map(value) : null;
        List<Guid> MapAll(IEnumerable<Guid> list) => list.Select(Map).ToList();

        var now = AppClock.Stamp();
        var projectId = Map(file.Project!.Id);
        var titles = ProjectService.List().Select(project => project.Title).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var title = titles.Contains(file.Project.Title) ? F("{0} (importiert)", "{0} (imported)", file.Project.Title) : file.Project.Title;
        var project = file.Project with { Id = projectId, ProjectId = projectId, Title = title.Length > ProjectService.MaxTitleLength ? title[..ProjectService.MaxTitleLength] : title, UpdateDate = now };

        ScribeStore.InTransaction(() =>
        {
            ScribeStore.Save(project);
            foreach (var chapter in file.Chapters ?? [])
            {
                ScribeStore.Save(chapter with { Id = Map(chapter.Id), ProjectId = projectId, UpdateDate = now });
            }

            foreach (var scene in file.Scenes ?? [])
            {
                ScribeStore.Save(scene with
                {
                    Id = Map(scene.Id), ProjectId = projectId, ChapterId = Map(scene.ChapterId), PovId = MapOptional(scene.PovId), PlaceId = MapOptional(scene.PlaceId),
                    CharacterIds = MapAll(scene.CharacterIds), WordCount = TextStatistics.CountWords(scene.Text), UpdateDate = now,
                });
            }

            foreach (var element in file.Elements ?? [])
            {
                ScribeStore.Save(element with { Id = Map(element.Id), ProjectId = projectId, UpdateDate = now });
            }

            foreach (var timelineEvent in file.Events ?? [])
            {
                ScribeStore.Save(timelineEvent with
                {
                    Id = Map(timelineEvent.Id), ProjectId = projectId, ElementIds = MapAll(timelineEvent.ElementIds), SceneIds = MapAll(timelineEvent.SceneIds), UpdateDate = now,
                });
            }

            foreach (var card in file.Cards ?? [])
            {
                ScribeStore.Save(card with { Id = Map(card.Id), ProjectId = projectId, ElementId = MapOptional(card.ElementId), UpdateDate = now });
            }

            foreach (var link in file.Links ?? [])
            {
                ScribeStore.Save(link with { Id = Map(link.Id), ProjectId = projectId, FromId = Map(link.FromId), ToId = Map(link.ToId), UpdateDate = now });
            }

            foreach (var day in file.Days ?? [])
            {
                var id = GoalService.DayId(projectId, day.Date, day.DeviceName);
                ScribeStore.Save(day with { Id = id, ProjectId = projectId, UpdateDate = now });
            }
        });

        Log.Info($"Imported a project file as project {projectId}");
        DataEvents.Raise(EntityKind.Project, projectId, projectId);
        SyncService.Kick();
        return ScribeStore.Find<Project>(projectId)!;
    }

    private static void Prune(string folder, int keep)
    {
        foreach (var old in Directory.EnumerateFiles(folder, "*" + Extension).Select(path => new FileInfo(path)).OrderByDescending(info => info.LastWriteTimeUtc).Skip(Math.Max(1, keep)))
        {
            try
            {
                old.Delete();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"An old backup could not be removed ({exception.Message})");
            }
        }
    }

    private static string SafeName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var name = new string(title.Where(character => !invalid.Contains(character)).ToArray()).Trim().TrimEnd('.');
        return name.Length == 0 ? "Projekt" : name.Length > 80 ? name[..80] : name;
    }

    /// <summary>The JSON of a project file.</summary>
    private sealed record ProjectFile
    {
        public string Format { get; init; } = "";

        public int Version { get; init; }

        public DateTimeOffset Created { get; init; }

        public string Application { get; init; } = "";

        public Project? Project { get; init; }

        public List<Chapter>? Chapters { get; init; }

        public List<Scene>? Scenes { get; init; }

        public List<StoryElement>? Elements { get; init; }

        public List<TimelineEvent>? Events { get; init; }

        public List<BoardCard>? Cards { get; init; }

        public List<BoardLink>? Links { get; init; }

        public List<WritingDay>? Days { get; init; }
    }
}
