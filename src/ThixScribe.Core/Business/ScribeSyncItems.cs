using MatCloud.Contract;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// ThixScribe's items in the general sync of MatCloud (app "scribe"): one collection per kind of row (projects, chapters, scenes, elements,
/// events, cards, links, days; see <see cref="EntityKinds.Collection"/>), key = the GUID of the row, data = the record as JSON – the same JSON
/// the store keeps. The last writer wins by UpdatedAt (MatCloud's rule) with one exception: the text of a scene that changed here and is
/// not in the cloud yet is never thrown away – when the cloud brings another text for it, this one becomes a conflict copy beside it.
/// </summary>
internal static class ScribeSyncItems
{
    /// <summary>The item for a pending row (null when the row is gone meanwhile or too large for the cloud).</summary>
    public static SyncItemDto? ToItem(PendingRow row)
    {
        var collection = EntityKinds.Collection(row.Kind);
        var key = row.Id.ToString("D");
        if (row.IsDeleted)
        {
            return new SyncItemDto { Collection = collection, Key = key, UpdatedAt = row.ClientUpdateDate, IsDeleted = true };
        }

        var data = ScribeStore.ReadData(row.Kind, row.Id);
        if (data is null || data.Length > SyncContract.MaxDataLength)
        {
            return null;
        }

        return new SyncItemDto { Collection = collection, Key = key, Data = data, UpdatedAt = row.ClientUpdateDate };
    }

    /// <summary>The order items are applied in: projects before their chapters, chapters before their scenes …</summary>
    public static int OrderOf(SyncItemDto item) => EntityKinds.FromCollection(item.Collection) is { } kind ? (int)kind : int.MaxValue;

    /// <summary>Applies an item of the cloud here (when it is newer than what this computer has).</summary>
    public static void Apply(SyncItemDto item)
    {
        if (EntityKinds.FromCollection(item.Collection) is not { } kind || !Guid.TryParse(item.Key, out var id))
        {
            return;
        }

        var local = ScribeStore.StateOf(kind, id);
        var concurrentScene = kind == EntityKind.Scene && local is { State: SyncState.Pending, IsDeleted: false } && !item.IsDeleted && item.Data is not null
                              && !IsFromThisDevice(item);
        if (local is { } known && known.Updated >= item.UpdatedAt && !concurrentScene)
        {
            return;
        }

        if (item.IsDeleted || item.Data is null)
        {
            ApplyDelete(kind, id, local);
            return;
        }

        if (ScribeStore.Deserialize(kind, item.Data) is not { } entity || entity.Id != id)
        {
            Log.Warning($"Sync: item {item.Collection}/{item.Key} could not be read");
            return;
        }

        entity = entity with { UpdateDate = item.UpdatedAt };
        if (kind != EntityKind.Project && ScribeStore.Find<Project>(entity.ProjectId) is null && ScribeStore.StateOf(EntityKind.Project, entity.ProjectId) is { IsDeleted: true })
        {
            return; // the project was deleted here: what still comes for it is not wanted
        }

        // A scene changed here (not in the cloud yet) and on another device: the other device's version takes the scene, this text a copy beside it –
        // whichever was later (the sync pulls before it pushes, so this is where two writers meet).
        Guid? conflictCopy = null;
        if (concurrentScene && entity is Scene remote && ScribeStore.Find<Scene>(id) is { } mine)
        {
            if (mine.Text == remote.Text)
            {
                if (local!.Value.Updated >= item.UpdatedAt)
                {
                    return; // the same text: the newer details of this computer go up as they are
                }
            }
            else
            {
                conflictCopy = KeepAsConflictCopy(mine);
            }
        }

        if (entity is Scene scene)
        {
            entity = scene with { WordCount = TextStatistics.CountWords(scene.Text) };
        }

        ScribeStore.Save(entity, SyncState.Synced);
        DataEvents.Raise(kind, entity.ProjectId, id, isRemote: true);
        if (conflictCopy is { } copy)
        {
            DataEvents.Raise(EntityKind.Scene, entity.ProjectId, copy, isRemote: true);
        }
    }

    private static void ApplyDelete(EntityKind kind, Guid id, (DateTimeOffset Updated, bool IsDeleted, SyncState State)? local)
    {
        if (local is null || local.Value.IsDeleted)
        {
            return;
        }

        if (kind == EntityKind.Project)
        {
            ProjectService.ApplyRemoteDelete(id);
            return;
        }

        var projectId = ProjectOf(kind, id);
        ScribeStore.Delete(kind, id, AppClock.Stamp(), keepTombstone: false);
        if (projectId is { } project)
        {
            DataEvents.Raise(kind, project, id, isRemote: true);
        }
    }

    /// <summary>The cloud names the device that wrote an item last: is it this one (our own change coming back)?</summary>
    private static bool IsFromThisDevice(SyncItemDto item)
    {
        var device = SettingsService.Get().Cloud.DeviceName;
        return item.Source is null || (device.Length > 0 && string.Equals(item.Source, device, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The text written here goes into a new scene "Titel (Konflikt Gerät)" right after the scene; returns its id.</summary>
    private static Guid KeepAsConflictCopy(Scene mine)
    {
        var now = AppClock.Stamp();
        var copy = mine with
        {
            Id = Guid.NewGuid(),
            Title = $"{mine.Title} (Konflikt {AppInfo.MachineName})",
            SortOrder = mine.SortOrder + 0.5,
            CreateDate = now,
            UpdateDate = now,
        };
        ScribeStore.Save(copy);
        Log.Info($"Sync: scene {mine.Id} changed here and elsewhere; the text of this computer became the conflict copy {copy.Id}");
        return copy.Id;
    }

    private static Guid? ProjectOf(EntityKind kind, Guid id) => kind switch
    {
        EntityKind.Chapter => ScribeStore.Find<Chapter>(id)?.ProjectId,
        EntityKind.Scene => ScribeStore.Find<Scene>(id)?.ProjectId,
        EntityKind.Element => ScribeStore.Find<StoryElement>(id)?.ProjectId,
        EntityKind.Event => ScribeStore.Find<TimelineEvent>(id)?.ProjectId,
        EntityKind.Card => ScribeStore.Find<BoardCard>(id)?.ProjectId,
        EntityKind.Link => ScribeStore.Find<BoardLink>(id)?.ProjectId,
        EntityKind.Day => ScribeStore.Find<WritingDay>(id)?.ProjectId,
        _ => id,
    };
}
