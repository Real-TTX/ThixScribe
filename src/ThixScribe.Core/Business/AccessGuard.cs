using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// The permission checks on projects. Every service of the business layer calls them before it reads into or changes a project – whatever
/// the UI shows, hides or disables:
///   - the project must exist (and not be deleted, also not on another device meanwhile);
///   - an archived project is read-only (it can be opened, exported and analysed, and un-archived in its form);
///   - a row may only point to rows of its own project (a scene to a chapter, a link to cards, an event to characters of the same book).
/// </summary>
public static class AccessGuard
{
    /// <summary>The project, or a BusinessException when it is not there.</summary>
    public static Project EnsureReadable(Guid projectId) =>
        ScribeStore.Find<Project>(projectId) ?? throw new BusinessException(T("Dieses Projekt gibt es nicht mehr.", "This project no longer exists."));

    /// <summary>The project, when it may be changed (exists, not archived).</summary>
    public static Project EnsureWritable(Guid projectId)
    {
        var project = EnsureReadable(projectId);
        if (project.IsArchived)
        {
            throw new BusinessException(F("„{0}“ ist archiviert und kann nicht geändert werden. Ändere den Status im Projekt, um weiterzuschreiben.",
                "“{0}” is archived (read-only) and cannot be changed. Change the status in the project to keep writing.", project.Title));
        }

        return project;
    }

    /// <summary>The row of <paramref name="id"/>, when it belongs to <paramref name="projectId"/>.</summary>
    public static T EnsureInProject<T>(Guid id, Guid projectId, string what) where T : ScribeEntity
    {
        var entity = ScribeStore.Find<T>(id);
        if (entity is null)
        {
            throw new BusinessException(CoreLanguage.F("{0} gibt es nicht mehr.", "{0} no longer exists.", what));
        }

        if (entity.ProjectId != projectId)
        {
            throw new BusinessException(CoreLanguage.F("{0} gehört zu einem anderen Projekt.", "{0} belongs to another project.", what));
        }

        return entity;
    }

    /// <summary>The row and its project, when the project may be changed.</summary>
    public static (T Entity, Project Project) EnsureWritable<T>(Guid id, string what) where T : ScribeEntity
    {
        var entity = ScribeStore.Find<T>(id) ?? throw new BusinessException(CoreLanguage.F("{0} gibt es nicht mehr.", "{0} no longer exists.", what));
        return (entity, EnsureWritable(entity.ProjectId));
    }

    /// <summary>Keeps only the ids of elements of the project (of one kind when given); unknown ids are left out.</summary>
    public static IReadOnlyList<Guid> ElementsOfProject(IEnumerable<Guid>? ids, Guid projectId, ElementKind? kind = null)
    {
        if (ids is null)
        {
            return [];
        }

        var known = ScribeStore.Load<StoryElement>(projectId).Where(element => kind is null || element.Kind == kind).Select(element => element.Id).ToHashSet();
        return ids.Distinct().Where(known.Contains).ToList();
    }

    /// <summary>The id of an element of the project and kind, or a BusinessException at <paramref name="field"/>.</summary>
    public static Guid? EnsureElement(Guid? id, Guid projectId, ElementKind kind, string field)
    {
        if (id is not { } elementId)
        {
            return null;
        }

        var element = ScribeStore.Find<StoryElement>(elementId);
        if (element is null || element.ProjectId != projectId || element.Kind != kind)
        {
            throw new BusinessException(F("Die Auswahl ({0}) gehört nicht zu diesem Projekt.", "The selection ({0}) does not belong to this project.", ElementFields.NameOf(kind)), field);
        }

        return elementId;
    }
}
