using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>The numbers of a project for lists and the title bar.</summary>
public sealed record ProjectSummary(int Words, int Chapters, int Scenes, int Characters, int FinishedScenes);

/// <summary>
/// The projects (books): list, create (from a template), change, delete with everything in them. Every check is here: the fields, and that the
/// project exists. Deleting is final on this computer; with the cloud the deletion travels to every device (tombstones).
/// </summary>
public static class ProjectService
{
    public const int MaxTitleLength = 200;
    public const int MaxTargetWords = 5_000_000;
    public const int MaxDailyGoal = 100_000;

    /// <summary>The projects, by title.</summary>
    public static List<Project> List() => ScribeStore.LoadProjects();

    public static Project? Get(Guid id) => ScribeStore.Find<Project>(id);

    /// <summary>Creates a project with the chapters and scenes of a template (<see cref="ProjectTemplates"/>).</summary>
    public static Project Create(ProjectInput input, string templateId = ProjectTemplates.Empty)
    {
        var clean = Validate(input);
        var template = ProjectTemplates.Find(templateId);
        var now = AppClock.Stamp();
        var id = Guid.NewGuid();
        var project = new Project
        {
            Id = id,
            ProjectId = id,
            Title = clean.Title,
            Subtitle = clean.Subtitle,
            Author = clean.Author,
            Genre = clean.Genre,
            Status = clean.Status,
            Description = clean.Description,
            TargetWords = clean.TargetWords,
            DailyGoal = clean.DailyGoal,
            Deadline = clean.Deadline,
            Template = template.Id,
            CreateDate = now,
            UpdateDate = now,
        };

        ScribeStore.InTransaction(() =>
        {
            ScribeStore.Save(project);
            var chapterOrder = 0;
            foreach (var templateChapter in template.Chapters)
            {
                var chapter = new Chapter
                {
                    ProjectId = id,
                    Title = templateChapter.Title,
                    Synopsis = templateChapter.Synopsis,
                    SortOrder = ++chapterOrder,
                    CreateDate = now,
                    UpdateDate = now,
                };
                ScribeStore.Save(chapter);
                var sceneOrder = 0;
                foreach (var templateScene in templateChapter.Scenes)
                {
                    ScribeStore.Save(new Scene
                    {
                        ProjectId = id,
                        ChapterId = chapter.Id,
                        Title = templateScene.Title,
                        Synopsis = templateScene.Synopsis,
                        SortOrder = ++sceneOrder,
                        CreateDate = now,
                        UpdateDate = now,
                    });
                }
            }
        });

        Log.Info($"Project {id} created from template {template.Id}");
        Changed(id);
        return project;
    }

    /// <summary>Changes the fields of a project (also of an archived one: its status is how it is taken out of the archive).</summary>
    public static Project Update(Guid id, ProjectInput input)
    {
        var current = AccessGuard.EnsureReadable(id);
        var clean = Validate(input);
        var project = current with
        {
            Title = clean.Title,
            Subtitle = clean.Subtitle,
            Author = clean.Author,
            Genre = clean.Genre,
            Status = clean.Status,
            Description = clean.Description,
            TargetWords = clean.TargetWords,
            DailyGoal = clean.DailyGoal,
            Deadline = clean.Deadline,
            UpdateDate = AppClock.Stamp(),
        };
        ScribeStore.Save(project);
        Changed(id);
        return project;
    }

    /// <summary>Deletes a project with its manuscript, world, timeline, board and statistics.</summary>
    public static void Delete(Guid id)
    {
        AccessGuard.EnsureReadable(id);
        var keepTombstones = SyncService.IsConnected;
        var when = AppClock.Stamp();
        ScribeStore.InTransaction(() =>
        {
            foreach (var kind in EntityKinds.All.Where(kind => kind != EntityKind.Project))
            {
                foreach (var rowId in ScribeStore.IdsOf(kind, id))
                {
                    ScribeStore.Delete(kind, rowId, when, keepTombstones);
                }
            }

            ScribeStore.Delete(EntityKind.Project, id, when, keepTombstones);
        });

        Log.Info($"Project {id} deleted");
        DataEvents.Raise(EntityKind.Project, id, id);
        SyncService.Kick();
    }

    /// <summary>The words, chapters, scenes and characters of a project.</summary>
    public static ProjectSummary Summarize(Guid id)
    {
        var scenes = ScribeStore.Load<Scene>(id);
        var chapters = ScribeStore.IdsOf(EntityKind.Chapter, id).Count;
        var characters = ScribeStore.Load<StoryElement>(id).Count(element => element.Kind == ElementKind.Character);
        return new ProjectSummary(scenes.Sum(scene => scene.WordCount), chapters, scenes.Count, characters, scenes.Count(scene => scene.Status == SceneStatus.Final));
    }

    /// <summary>The cloud deleted a project: it goes here too, without tombstones (the other device sent them).</summary>
    internal static void ApplyRemoteDelete(Guid id)
    {
        ScribeStore.InTransaction(() =>
        {
            foreach (var kind in EntityKinds.All)
            {
                foreach (var rowId in ScribeStore.IdsOf(kind, id))
                {
                    ScribeStore.Delete(kind, rowId, AppClock.Stamp(), keepTombstone: false);
                }
            }
        });
        DataEvents.Raise(EntityKind.Project, id, id, isRemote: true);
    }

    private static ProjectInput Validate(ProjectInput input)
    {
        var title = (input.Title ?? "").Trim();
        if (title.Length == 0)
        {
            throw new BusinessException(T("Bitte gib dem Projekt einen Titel.", "Please give the project a title."), nameof(ProjectInput.Title));
        }

        if (title.Length > MaxTitleLength)
        {
            throw new BusinessException(F("Der Titel ist zu lang (höchstens {0} Zeichen).", "The title is too long (at most {0} characters).", MaxTitleLength), nameof(ProjectInput.Title));
        }

        var subtitle = (input.Subtitle ?? "").Trim();
        if (subtitle.Length > MaxTitleLength)
        {
            throw new BusinessException(F("Der Untertitel ist zu lang (höchstens {0} Zeichen).", "The subtitle is too long (at most {0} characters).", MaxTitleLength), nameof(ProjectInput.Subtitle));
        }

        var author = (input.Author ?? "").Trim();
        if (author.Length > 120)
        {
            throw new BusinessException(T("Der Name ist zu lang (höchstens 120 Zeichen).", "The name is too long (at most 120 characters)."), nameof(ProjectInput.Author));
        }

        var genre = (input.Genre ?? "").Trim();
        if (genre.Length > 80)
        {
            throw new BusinessException(T("Das Genre ist zu lang (höchstens 80 Zeichen).", "The genre is too long (at most 80 characters)."), nameof(ProjectInput.Genre));
        }

        if (!Enum.IsDefined(input.Status))
        {
            throw new BusinessException(T("Diesen Status gibt es nicht.", "This status does not exist."), nameof(ProjectInput.Status));
        }

        if (input.TargetWords is < 0 or > MaxTargetWords)
        {
            throw new BusinessException(F("Das Wortziel muss zwischen 0 und {0:N0} liegen.", "The word goal must be between 0 and {0:N0}.", MaxTargetWords), nameof(ProjectInput.TargetWords));
        }

        if (input.DailyGoal is < 0 or > MaxDailyGoal)
        {
            throw new BusinessException(F("Das Tagesziel muss zwischen 0 und {0:N0} Wörtern liegen.", "The daily goal must be between 0 and {0:N0} words.", MaxDailyGoal), nameof(ProjectInput.DailyGoal));
        }

        if (input.Deadline is { Year: < 2000 or > 2200 })
        {
            throw new BusinessException(T("Bitte ein Datum zwischen 2000 und 2200 wählen.", "Please choose a date between 2000 and 2200."), nameof(ProjectInput.Deadline));
        }

        var description = input.Description ?? "";
        if (description.Length > 20_000)
        {
            throw new BusinessException(T("Die Beschreibung ist zu lang (höchstens 20 000 Zeichen).", "The description is too long (at most 20,000 characters)."), nameof(ProjectInput.Description));
        }

        return input with { Title = title, Subtitle = subtitle, Author = author, Genre = genre, Description = description.Trim() };
    }

    private static void Changed(Guid id)
    {
        DataEvents.Raise(EntityKind.Project, id, id);
        SyncService.Kick();
    }
}
