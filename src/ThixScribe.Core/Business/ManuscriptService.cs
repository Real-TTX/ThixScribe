using System.Text.RegularExpressions;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>A chapter with its scenes, in order.</summary>
public sealed record ChapterOutline(Chapter Chapter, IReadOnlyList<Scene> Scenes)
{
    public int WordCount => Scenes.Sum(scene => scene.WordCount);
}

/// <summary>A place in the manuscript where a search found something.</summary>
public sealed record ManuscriptHit(Scene Scene, string ChapterTitle, int Start, int Length, string Snippet);

/// <summary>
/// The manuscript of a project: chapters and their scenes – add, rename, move (also a scene into another chapter), split, delete – and the
/// text of a scene. Saving the text counts its words and books the difference on today's writing day (GoalService). A text that changed
/// elsewhere meanwhile (another device, through the cloud) is never overwritten: the text of this editor becomes a conflict copy beside it.
/// Every change checks the project first (AccessGuard: exists, not archived).
/// </summary>
public static class ManuscriptService
{
    public const int MaxTitleLength = 200;

    /// <summary>The longest text of one scene (the general sync carries at most 2 MB per item).</summary>
    public const int MaxTextLength = 1_500_000;

    // ---- Reading ---------------------------------------------------------------------------------------------------

    /// <summary>The chapters of a project with their scenes, in order.</summary>
    public static List<ChapterOutline> Outline(Guid projectId)
    {
        var chapters = ScribeStore.Load<Chapter>(projectId);
        var scenes = ScribeStore.Load<Scene>(projectId).ToLookup(scene => scene.ChapterId);
        var outline = chapters.Select(chapter => new ChapterOutline(chapter, scenes[chapter.Id].OrderBy(scene => scene.SortOrder).ToList())).ToList();

        // a scene whose chapter is gone (deleted on another device while the scene moved here): it is not lost, it shows in its own chapter
        var known = chapters.Select(chapter => chapter.Id).ToHashSet();
        var orphans = scenes.Where(group => !known.Contains(group.Key)).SelectMany(group => group).ToList();
        if (orphans.Count > 0)
        {
            outline.Add(new ChapterOutline(new Chapter { Id = Guid.Empty, ProjectId = projectId, Title = T("Ohne Kapitel", "Without chapter"), SortOrder = double.MaxValue }, orphans));
        }

        return outline;
    }

    /// <summary>All scenes of a project in the order of the manuscript.</summary>
    public static List<Scene> ScenesInOrder(Guid projectId) => Outline(projectId).SelectMany(chapter => chapter.Scenes).ToList();

    public static Chapter? GetChapter(Guid id) => ScribeStore.Find<Chapter>(id);

    public static Scene? GetScene(Guid id) => ScribeStore.Find<Scene>(id);

    /// <summary>The words of the whole manuscript.</summary>
    public static int WordCount(Guid projectId) => ScribeStore.Load<Scene>(projectId).Sum(scene => scene.WordCount);

    /// <summary>The plot lines the scenes of a project use (for the choice in the inspector and the filter).</summary>
    public static List<string> PlotLines(Guid projectId) =>
        ScribeStore.Load<Scene>(projectId).Select(scene => scene.PlotLine).Where(line => line.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    // ---- Chapters --------------------------------------------------------------------------------------------------

    /// <summary>A new chapter (with one empty scene) after <paramref name="afterChapterId"/>, or at the end.</summary>
    public static (Chapter Chapter, Scene Scene) AddChapter(Guid projectId, string? title = null, Guid? afterChapterId = null)
    {
        AccessGuard.EnsureWritable(projectId);
        var chapters = ScribeStore.Load<Chapter>(projectId);
        var name = CheckTitle(string.IsNullOrWhiteSpace(title) ? F("Kapitel {0}", "Chapter {0}", chapters.Count + 1) : title, "Title");
        var now = AppClock.Stamp();
        var chapter = new Chapter { ProjectId = projectId, Title = name, CreateDate = now, UpdateDate = now };
        var scene = new Scene { ProjectId = projectId, ChapterId = chapter.Id, Title = T("Szene 1", "Scene 1"), SortOrder = 1, CreateDate = now, UpdateDate = now };
        ScribeStore.InTransaction(() =>
        {
            var index = afterChapterId is { } after ? chapters.FindIndex(candidate => candidate.Id == after) + 1 : chapters.Count;
            if (index <= 0)
            {
                index = chapters.Count;
            }

            chapters.Insert(index, chapter);
            Renumber(chapters, now, chapter.Id);
            ScribeStore.Save(scene);
        });

        Changed(EntityKind.Chapter, projectId, chapter.Id);
        return (ScribeStore.Find<Chapter>(chapter.Id)!, scene);
    }

    public static Chapter UpdateChapter(Guid id, string title, string synopsis)
    {
        var (chapter, project) = AccessGuard.EnsureWritable<Chapter>(id, T("Dieses Kapitel", "This chapter"));
        var updated = chapter with { Title = CheckTitle(title, "Title"), Synopsis = (synopsis ?? "").Trim(), UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(EntityKind.Chapter, project.Id, id);
        return updated;
    }

    /// <summary>Deletes a chapter with its scenes (their words leave the statistics of today).</summary>
    public static void DeleteChapter(Guid id)
    {
        var (chapter, project) = AccessGuard.EnsureWritable<Chapter>(id, T("Dieses Kapitel", "This chapter"));
        var scenes = ScribeStore.Load<Scene>(project.Id).Where(scene => scene.ChapterId == id).ToList();
        var keep = SyncService.IsConnected;
        var now = AppClock.Stamp();
        ScribeStore.InTransaction(() =>
        {
            foreach (var scene in scenes)
            {
                DetachScene(project.Id, scene.Id, now);
                ScribeStore.Delete(EntityKind.Scene, scene.Id, now, keep);
            }

            ScribeStore.Delete(EntityKind.Chapter, chapter.Id, now, keep);
        });

        Changed(EntityKind.Chapter, project.Id, null);
    }

    /// <summary>Moves a chapter to <paramref name="index"/> (0 = first).</summary>
    public static void MoveChapter(Guid id, int index)
    {
        var (chapter, project) = AccessGuard.EnsureWritable<Chapter>(id, T("Dieses Kapitel", "This chapter"));
        var chapters = ScribeStore.Load<Chapter>(project.Id);
        chapters.RemoveAll(candidate => candidate.Id == id);
        chapters.Insert(Math.Clamp(index, 0, chapters.Count), chapter);
        ScribeStore.InTransaction(() => Renumber(chapters, AppClock.Stamp()));
        Changed(EntityKind.Chapter, project.Id, null);
    }

    // ---- Scenes ----------------------------------------------------------------------------------------------------

    /// <summary>A new, empty scene in a chapter, after <paramref name="afterSceneId"/> or at its end.</summary>
    public static Scene AddScene(Guid chapterId, string? title = null, Guid? afterSceneId = null)
    {
        var (chapter, project) = AccessGuard.EnsureWritable<Chapter>(chapterId, T("Dieses Kapitel", "This chapter"));
        var scenes = SiblingScenes(project.Id, chapterId);
        var now = AppClock.Stamp();
        var scene = new Scene
        {
            ProjectId = project.Id,
            ChapterId = chapter.Id,
            Title = CheckTitle(string.IsNullOrWhiteSpace(title) ? F("Szene {0}", "Scene {0}", scenes.Count + 1) : title, "Title"),
            CreateDate = now,
            UpdateDate = now,
        };
        var index = afterSceneId is { } after ? scenes.FindIndex(candidate => candidate.Id == after) + 1 : scenes.Count;
        scenes.Insert(index <= 0 ? scenes.Count : index, scene);
        ScribeStore.InTransaction(() => Renumber(scenes, now, scene.Id));
        Changed(EntityKind.Scene, project.Id, scene.Id);
        return ScribeStore.Find<Scene>(scene.Id)!;
    }

    /// <summary>Changes what the inspector shows: title, status, point of view, characters, place, time, plot line, synopsis, notes, goal.</summary>
    public static Scene UpdateDetails(Guid id, SceneDetails details)
    {
        var (scene, project) = AccessGuard.EnsureWritable<Scene>(id, T("Diese Szene", "This scene"));
        if (!Enum.IsDefined(details.Status))
        {
            throw new BusinessException(T("Diesen Status gibt es nicht.", "This status does not exist."), nameof(SceneDetails.Status));
        }

        if (details.TargetWords is < 0 or > ProjectService.MaxTargetWords)
        {
            throw new BusinessException(T("Das Wortziel der Szene ist nicht möglich.", "This word goal of the scene is not possible."), nameof(SceneDetails.TargetWords));
        }

        var storyTime = (details.StoryTime ?? "").Trim();
        var plotLine = (details.PlotLine ?? "").Trim();
        if (storyTime.Length > 120 || plotLine.Length > 80)
        {
            throw new BusinessException(T("Zeit und Handlungsstrang dürfen höchstens 120 bzw. 80 Zeichen haben.", "The time can have at most 120 characters, the plot line at most 80."), storyTime.Length > 120 ? nameof(SceneDetails.StoryTime) : nameof(SceneDetails.PlotLine));
        }

        var updated = scene with
        {
            Title = CheckTitle(details.Title, nameof(SceneDetails.Title)),
            Status = details.Status,
            PovId = AccessGuard.EnsureElement(details.PovId, project.Id, ElementKind.Character, nameof(SceneDetails.PovId)),
            CharacterIds = AccessGuard.ElementsOfProject(details.CharacterIds, project.Id, ElementKind.Character),
            PlaceId = AccessGuard.EnsureElement(details.PlaceId, project.Id, ElementKind.Place, nameof(SceneDetails.PlaceId)),
            StoryTime = storyTime,
            PlotLine = plotLine,
            Synopsis = (details.Synopsis ?? "").Trim(),
            Notes = details.Notes ?? "",
            TargetWords = details.TargetWords,
            UpdateDate = AppClock.Stamp(),
        };
        ScribeStore.Save(updated);
        Changed(EntityKind.Scene, project.Id, id);
        return updated;
    }

    /// <summary>
    /// Saves the text of a scene. <paramref name="baseText"/> is the text the editor started from: when the stored text is no longer that one
    /// (it changed on another device meanwhile), the stored text stays and this text becomes a new scene "Titel (Konflikt Gerät)" right after it.
    /// </summary>
    public static SceneSaveResult SaveText(Guid id, string text, string baseText)
    {
        var (scene, project) = AccessGuard.EnsureWritable<Scene>(id, T("Diese Szene", "This scene"));
        text = (text ?? "").Replace("\r\n", "\n");
        if (text.Length > MaxTextLength)
        {
            throw new BusinessException(F("Diese Szene ist zu lang (höchstens {0} Zeichen). Teile sie in mehrere Szenen.", "This scene is too long (at most {0} characters). Split it into several scenes.", TextStatistics.Format(MaxTextLength)));
        }

        if (text == scene.Text)
        {
            return new SceneSaveResult(scene, 0);
        }

        var now = AppClock.Stamp();
        if (scene.Text != (baseText ?? "").Replace("\r\n", "\n"))
        {
            var copy = CopyAfter(scene, text, $"{scene.Title} (Konflikt {AppInfo.MachineName})", now);
            GoalService.RecordWords(project.Id, copy.WordCount);
            Log.Info($"Scene {id} changed elsewhere meanwhile: the text of this editor became the conflict copy {copy.Id}");
            Changed(EntityKind.Scene, project.Id, copy.Id);
            return new SceneSaveResult(scene, copy.WordCount, copy);
        }

        var words = TextStatistics.CountWords(text);
        var updated = scene with
        {
            Text = text,
            WordCount = words,
            Status = scene.Status == SceneStatus.Idea && words > 0 ? SceneStatus.Draft : scene.Status,
            UpdateDate = now,
        };
        ScribeStore.Save(updated);
        var delta = words - scene.WordCount;
        GoalService.RecordWords(project.Id, delta);
        Changed(EntityKind.Scene, project.Id, id);
        return new SceneSaveResult(updated, delta);
    }

    /// <summary>Moves a scene into a chapter (also another one of the same project) at <paramref name="index"/>.</summary>
    public static void MoveScene(Guid id, Guid chapterId, int index)
    {
        var (scene, project) = AccessGuard.EnsureWritable<Scene>(id, T("Diese Szene", "This scene"));
        AccessGuard.EnsureInProject<Chapter>(chapterId, project.Id, T("Dieses Kapitel", "This chapter"));
        var now = AppClock.Stamp();
        var scenes = SiblingScenes(project.Id, chapterId);
        scenes.RemoveAll(candidate => candidate.Id == id);
        scenes.Insert(Math.Clamp(index, 0, scenes.Count), scene with { ChapterId = chapterId });
        ScribeStore.InTransaction(() =>
        {
            Renumber(scenes, now, id);
            if (scene.ChapterId != chapterId)
            {
                Renumber(SiblingScenes(project.Id, scene.ChapterId), now);
            }
        });
        Changed(EntityKind.Scene, project.Id, id);
    }

    /// <summary>Splits a scene at <paramref name="position"/>: the text after it becomes a new scene right after. Returns the new scene.</summary>
    public static Scene SplitScene(Guid id, int position, string? newTitle = null)
    {
        var (scene, project) = AccessGuard.EnsureWritable<Scene>(id, T("Diese Szene", "This scene"));
        if (position <= 0 || position >= scene.Text.Length)
        {
            throw new BusinessException(T("Setze den Cursor in den Text, dort wo die neue Szene beginnen soll.", "Put the cursor in the text where the new scene should begin."));
        }

        var now = AppClock.Stamp();
        var first = scene.Text[..position].TrimEnd();
        var second = scene.Text[position..].TrimStart();
        Scene copy = null!;
        ScribeStore.InTransaction(() =>
        {
            ScribeStore.Save(scene with { Text = first, WordCount = TextStatistics.CountWords(first), UpdateDate = now });
            copy = CopyAfter(scene, second, string.IsNullOrWhiteSpace(newTitle) ? F("{0} (Teil 2)", "{0} (part 2)", scene.Title) : CheckTitle(newTitle, "Title"), now);
        });
        Changed(EntityKind.Scene, project.Id, copy.Id);
        return copy;
    }

    public static void DeleteScene(Guid id)
    {
        var (scene, project) = AccessGuard.EnsureWritable<Scene>(id, T("Diese Szene", "This scene"));
        var now = AppClock.Stamp();
        ScribeStore.InTransaction(() =>
        {
            DetachScene(project.Id, id, now);
            ScribeStore.Delete(EntityKind.Scene, scene.Id, now, SyncService.IsConnected);
        });
        Changed(EntityKind.Scene, project.Id, null);
    }

    // ---- Search ----------------------------------------------------------------------------------------------------

    /// <summary>Every place of <paramref name="query"/> in the manuscript (at most <paramref name="limit"/>), in the order of the manuscript.</summary>
    public static List<ManuscriptHit> Search(Guid projectId, string query, bool matchCase = false, bool wholeWord = false, int limit = 500)
    {
        AccessGuard.EnsureReadable(projectId);
        var hits = new List<ManuscriptHit>();
        if (string.IsNullOrWhiteSpace(query))
        {
            return hits;
        }

        var pattern = SearchPattern(query, matchCase, wholeWord);
        foreach (var chapter in Outline(projectId))
        {
            foreach (var scene in chapter.Scenes)
            {
                foreach (Match match in pattern.Matches(scene.Text))
                {
                    hits.Add(new ManuscriptHit(scene, chapter.Chapter.Title, match.Index, match.Length, Snippet(scene.Text, match.Index, match.Length)));
                    if (hits.Count >= limit)
                    {
                        return hits;
                    }
                }
            }
        }

        return hits;
    }

    /// <summary>Replaces every place of <paramref name="query"/> in the whole manuscript. Returns how many were replaced.</summary>
    public static int ReplaceAll(Guid projectId, string query, string replacement, bool matchCase = false, bool wholeWord = false)
    {
        AccessGuard.EnsureWritable(projectId);
        if (string.IsNullOrEmpty(query))
        {
            throw new BusinessException(T("Bitte gib an, was ersetzt werden soll.", "Please enter what should be replaced."), "Query");
        }

        var pattern = SearchPattern(query, matchCase, wholeWord);
        var count = 0;
        var now = AppClock.Stamp();
        var delta = 0;
        ScribeStore.InTransaction(() =>
        {
            foreach (var scene in ScribeStore.Load<Scene>(projectId))
            {
                var found = pattern.Matches(scene.Text).Count;
                if (found == 0)
                {
                    continue;
                }

                var text = pattern.Replace(scene.Text, (replacement ?? "").Replace("$", "$$"));
                var words = TextStatistics.CountWords(text);
                delta += words - scene.WordCount;
                ScribeStore.Save(scene with { Text = text, WordCount = words, UpdateDate = now });
                count += found;
            }
        });

        if (count > 0)
        {
            GoalService.RecordWords(projectId, delta);
            Changed(EntityKind.Scene, projectId, null);
        }

        return count;
    }

    /// <summary>The scenes an element appears in: as point of view, among the characters, as the place – or by name in the text.</summary>
    public static List<(Scene Scene, int Mentions)> ScenesOf(StoryElement element) => ScenesOf(element, ScenesInOrder(element.ProjectId));

    /// <summary>The scenes of many elements of one project at once (the manuscript is read once, not once per element).</summary>
    public static Dictionary<Guid, List<(Scene Scene, int Mentions)>> ScenesOf(IReadOnlyCollection<StoryElement> elements)
    {
        var scenesByProject = elements.Select(element => element.ProjectId).Distinct().ToDictionary(id => id, ScenesInOrder);
        return elements.ToDictionary(element => element.Id, element => ScenesOf(element, scenesByProject[element.ProjectId]));
    }

    private static List<(Scene Scene, int Mentions)> ScenesOf(StoryElement element, IReadOnlyList<Scene> scenes)
    {
        var names = NamesOf(element);
        var result = new List<(Scene, int)>();
        foreach (var scene in scenes)
        {
            var mentions = names.Count == 0 ? 0 : names.Sum(name => CountName(scene.Text, name));
            var linked = scene.PovId == element.Id || scene.PlaceId == element.Id || scene.CharacterIds.Contains(element.Id);
            if (linked || mentions > 0)
            {
                result.Add((scene, mentions));
            }
        }

        return result;
    }

    /// <summary>The names an element is found by in the text: its name, its first name (characters) and its aliases.</summary>
    public static List<string> NamesOf(StoryElement element)
    {
        var names = new List<string>();
        void Add(string? name)
        {
            name = name?.Trim();
            if (!string.IsNullOrEmpty(name) && name.Length >= 2 && !names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        Add(element.Name);
        if (element.Kind == ElementKind.Character && element.Name.Contains(' '))
        {
            Add(element.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
        }

        foreach (var alias in element.Aliases)
        {
            Add(alias);
        }

        return names;
    }

    private static int CountName(string text, string name) =>
        Regex.Matches(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])").Count;

    // ---- Plumbing --------------------------------------------------------------------------------------------------

    private static Regex SearchPattern(string query, bool matchCase, bool wholeWord)
    {
        var escaped = Regex.Escape(query);
        var pattern = wholeWord ? $@"(?<![\p{{L}}\p{{N}}]){escaped}(?![\p{{L}}\p{{N}}])" : escaped;
        return new Regex(pattern, matchCase ? RegexOptions.None : RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string Snippet(string text, int start, int length)
    {
        var from = Math.Max(0, start - 40);
        var to = Math.Min(text.Length, start + length + 60);
        var snippet = text[from..to].Replace('\n', ' ');
        return (from > 0 ? "…" : "") + snippet + (to < text.Length ? "…" : "");
    }

    /// <summary>A new scene right after <paramref name="scene"/> with the same details and <paramref name="text"/>.</summary>
    private static Scene CopyAfter(Scene scene, string text, string title, DateTimeOffset now)
    {
        var siblings = SiblingScenes(scene.ProjectId, scene.ChapterId);
        var copy = scene with
        {
            Id = Guid.NewGuid(),
            Title = title.Length > MaxTitleLength ? title[..MaxTitleLength] : title,
            Text = text,
            WordCount = TextStatistics.CountWords(text),
            CreateDate = now,
            UpdateDate = now,
        };
        var index = siblings.FindIndex(candidate => candidate.Id == scene.Id);
        siblings.Insert(index + 1, copy);
        Renumber(siblings, now, copy.Id);
        return copy;
    }

    /// <summary>Takes a deleted scene out of the events that tell it.</summary>
    private static void DetachScene(Guid projectId, Guid sceneId, DateTimeOffset now)
    {
        foreach (var timelineEvent in ScribeStore.Load<TimelineEvent>(projectId).Where(candidate => candidate.SceneIds.Contains(sceneId)))
        {
            ScribeStore.Save(timelineEvent with { SceneIds = timelineEvent.SceneIds.Where(other => other != sceneId).ToList(), UpdateDate = now });
        }
    }

    private static List<Scene> SiblingScenes(Guid projectId, Guid chapterId) =>
        ScribeStore.Load<Scene>(projectId).Where(scene => scene.ChapterId == chapterId).OrderBy(scene => scene.SortOrder).ToList();

    /// <summary>Gives the chapters 1, 2, 3 … in this order; only what changed is saved (and <paramref name="always"/>, the new one).</summary>
    private static void Renumber(List<Chapter> chapters, DateTimeOffset now, Guid? always = null)
    {
        for (var index = 0; index < chapters.Count; index++)
        {
            if (chapters[index].SortOrder != index + 1 || chapters[index].Id == always)
            {
                ScribeStore.Save(chapters[index] with { SortOrder = index + 1, UpdateDate = now });
            }
        }
    }

    private static void Renumber(List<Scene> scenes, DateTimeOffset now, Guid? always = null)
    {
        for (var index = 0; index < scenes.Count; index++)
        {
            var stored = ScribeStore.Find<Scene>(scenes[index].Id);
            if (scenes[index].SortOrder != index + 1 || scenes[index].Id == always || stored?.ChapterId != scenes[index].ChapterId)
            {
                ScribeStore.Save(scenes[index] with { SortOrder = index + 1, UpdateDate = now });
            }
        }
    }

    private static string CheckTitle(string? title, string field)
    {
        var trimmed = (title ?? "").Trim();
        if (trimmed.Length == 0)
        {
            throw new BusinessException(T("Bitte gib einen Titel an.", "Please enter a title."), field);
        }

        if (trimmed.Length > MaxTitleLength)
        {
            throw new BusinessException(F("Der Titel ist zu lang (höchstens {0} Zeichen).", "The title is too long (at most {0} characters).", MaxTitleLength), field);
        }

        return trimmed;
    }

    private static void Changed(EntityKind kind, Guid projectId, Guid? id)
    {
        DataEvents.Raise(kind, projectId, id);
        SyncService.Kick();
    }
}
