using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// The timeline of a project: events with their time in the story, their plot line, who takes part and which scenes tell them. Every change
/// checks the project first (AccessGuard); the characters and scenes of an event must be of the same project.
/// </summary>
public static class TimelineService
{
    public static string MainTrack => T("Haupthandlung", "Main plot");

    /// <summary>The events of a project in the order of the story.</summary>
    public static List<TimelineEvent> List(Guid projectId) =>
        ScribeStore.Load<TimelineEvent>(projectId).OrderBy(item => item.Start).ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static TimelineEvent? Get(Guid id) => ScribeStore.Find<TimelineEvent>(id);

    /// <summary>The plot lines of a project: the main one first, then those of the events and scenes.</summary>
    public static List<string> Tracks(Guid projectId)
    {
        var tracks = List(projectId).Select(item => TrackOf(item)).Concat(ManuscriptService.PlotLines(projectId))
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Where(track => track != MainTrack).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        tracks.Insert(0, MainTrack);
        return tracks;
    }

    /// <summary>The plot line of an event ("Haupthandlung" when it has none).</summary>
    public static string TrackOf(TimelineEvent item) => item.Track.Length > 0 ? item.Track : MainTrack;

    public static TimelineEvent Create(Guid projectId, TimelineEventInput input)
    {
        AccessGuard.EnsureWritable(projectId);
        var now = AppClock.Stamp();
        var item = Apply(new TimelineEvent { ProjectId = projectId, CreateDate = now }, input, projectId) with { UpdateDate = now };
        ScribeStore.Save(item);
        Changed(projectId, item.Id);
        return item;
    }

    public static TimelineEvent Update(Guid id, TimelineEventInput input)
    {
        var (item, project) = AccessGuard.EnsureWritable<TimelineEvent>(id, T("Dieses Ereignis", "This event"));
        var updated = Apply(item, input, project.Id) with { UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(project.Id, id);
        return updated;
    }

    public static void Delete(Guid id)
    {
        var (item, project) = AccessGuard.EnsureWritable<TimelineEvent>(id, T("Dieses Ereignis", "This event"));
        ScribeStore.Delete(EntityKind.Event, item.Id, AppClock.Stamp(), SyncService.IsConnected);
        Changed(project.Id, null);
    }

    private static TimelineEvent Apply(TimelineEvent item, TimelineEventInput input, Guid projectId)
    {
        var title = (input.Title ?? "").Trim();
        if (title.Length == 0)
        {
            throw new BusinessException(T("Bitte gib dem Ereignis einen Titel.", "Please give the event a title."), nameof(TimelineEventInput.Title));
        }

        if (title.Length > ManuscriptService.MaxTitleLength)
        {
            throw new BusinessException(T("Der Titel ist zu lang (höchstens 200 Zeichen).", "The title is too long (at most 200 characters)."), nameof(TimelineEventInput.Title));
        }

        if (input.Start.Year is < 1 or > 9999)
        {
            throw new BusinessException(T("Bitte ein gültiges Datum angeben.", "Please enter a valid date."), nameof(TimelineEventInput.Start));
        }

        if (input.DurationMinutes is < 0 or > 60 * 24 * 365 * 100)
        {
            throw new BusinessException(T("Diese Dauer ist nicht möglich.", "This duration is not possible."), nameof(TimelineEventInput.DurationMinutes));
        }

        var track = (input.Track ?? "").Trim();
        if (track.Length > 80)
        {
            throw new BusinessException(T("Der Handlungsstrang darf höchstens 80 Zeichen haben.", "A plot line can have at most 80 characters."), nameof(TimelineEventInput.Track));
        }

        if (input.ColorIndex is < 0 or > 7)
        {
            throw new BusinessException(T("Diese Farbe gibt es nicht.", "This color does not exist."), nameof(TimelineEventInput.ColorIndex));
        }

        var scenes = ScribeStore.Load<Scene>(projectId).Select(scene => scene.Id).ToHashSet();
        return item with
        {
            Title = title,
            Start = input.HasTime ? input.Start : input.Start.Date,
            HasTime = input.HasTime,
            DurationMinutes = input.DurationMinutes,
            Track = string.Equals(track, MainTrack, StringComparison.CurrentCultureIgnoreCase) ? "" : track,
            Description = (input.Description ?? "").Trim(),
            ElementIds = AccessGuard.ElementsOfProject(input.ElementIds, projectId),
            SceneIds = (input.SceneIds ?? []).Distinct().Where(scenes.Contains).ToList(),
            ColorIndex = input.ColorIndex,
        };
    }

    private static void Changed(Guid projectId, Guid? id)
    {
        DataEvents.Raise(EntityKind.Event, projectId, id);
        SyncService.Kick();
    }
}
