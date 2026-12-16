using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// The world of a project (the organizer): characters, places, items, groups and notes – list, create, change, picture, delete. Only the
/// fields of the element's kind are kept (<see cref="ElementFields"/>); deleting takes the element out of the scenes, events and cards that
/// point to it. Every change checks the project first (AccessGuard).
/// </summary>
public static class ElementService
{
    public const int MaxNameLength = 150;
    public const int MaxFieldLength = 20_000;
    public const int MaxPictureBytes = 1_000_000;

    /// <summary>The elements of a project (of one kind when given), by name.</summary>
    public static List<StoryElement> List(Guid projectId, ElementKind? kind = null) =>
        ScribeStore.Load<StoryElement>(projectId).Where(element => kind is null || element.Kind == kind)
            .OrderBy(element => element.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static StoryElement? Get(Guid id) => ScribeStore.Find<StoryElement>(id);

    public static StoryElement Create(Guid projectId, ElementInput input)
    {
        AccessGuard.EnsureWritable(projectId);
        var now = AppClock.Stamp();
        var element = Apply(new StoryElement { ProjectId = projectId, CreateDate = now }, input, projectId) with { UpdateDate = now };
        ScribeStore.Save(element);
        Changed(projectId, element.Id);
        return element;
    }

    public static StoryElement Update(Guid id, ElementInput input)
    {
        var (element, project) = AccessGuard.EnsureWritable<StoryElement>(id, T("Dieser Eintrag", "This entry"));
        if (input.Kind != element.Kind)
        {
            throw new BusinessException(T("Die Art eines Eintrags lässt sich nicht ändern. Lege einen neuen an.", "The kind of an entry cannot be changed. Create a new one."), nameof(ElementInput.Kind));
        }

        var updated = Apply(element, input, project.Id) with { UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(project.Id, id);
        return updated;
    }

    /// <summary>Sets the picture (PNG bytes, already scaled by the UI to at most 512 px) or removes it (null).</summary>
    public static StoryElement SetPicture(Guid id, byte[]? png)
    {
        var (element, project) = AccessGuard.EnsureWritable<StoryElement>(id, T("Dieser Eintrag", "This entry"));
        if (png is { Length: > MaxPictureBytes })
        {
            throw new BusinessException(T("Das Bild ist zu groß (höchstens 1 MB).", "The picture is too large (at most 1 MB)."), nameof(StoryElement.Picture));
        }

        if (png is not null && !IsPng(png))
        {
            throw new BusinessException(T("Das Bild konnte nicht gelesen werden.", "The picture could not be read."), nameof(StoryElement.Picture));
        }

        var updated = element with { Picture = png, UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(project.Id, id);
        return updated;
    }

    /// <summary>Deletes an element and takes it out of the scenes, events and cards of its project.</summary>
    public static void Delete(Guid id)
    {
        var (element, project) = AccessGuard.EnsureWritable<StoryElement>(id, T("Dieser Eintrag", "This entry"));
        var now = AppClock.Stamp();
        ScribeStore.InTransaction(() =>
        {
            foreach (var scene in ScribeStore.Load<Scene>(project.Id).Where(scene => scene.PovId == id || scene.PlaceId == id || scene.CharacterIds.Contains(id)))
            {
                ScribeStore.Save(scene with
                {
                    PovId = scene.PovId == id ? null : scene.PovId,
                    PlaceId = scene.PlaceId == id ? null : scene.PlaceId,
                    CharacterIds = scene.CharacterIds.Where(other => other != id).ToList(),
                    UpdateDate = now,
                });
            }

            foreach (var timelineEvent in ScribeStore.Load<TimelineEvent>(project.Id).Where(candidate => candidate.ElementIds.Contains(id)))
            {
                ScribeStore.Save(timelineEvent with { ElementIds = timelineEvent.ElementIds.Where(other => other != id).ToList(), UpdateDate = now });
            }

            foreach (var card in ScribeStore.Load<BoardCard>(project.Id).Where(card => card.ElementId == id))
            {
                ScribeStore.Save(card with { ElementId = null, UpdateDate = now });
            }

            ScribeStore.Delete(EntityKind.Element, element.Id, now, SyncService.IsConnected);
        });

        DataEvents.Raise(EntityKind.Scene, project.Id);
        Changed(project.Id, null);
    }

    /// <summary>The element a name in the text stands for (its name, first name or an alias), or null.</summary>
    public static StoryElement? FindByName(Guid projectId, string name) =>
        List(projectId).FirstOrDefault(element => ManuscriptService.NamesOf(element).Contains(name, StringComparer.Ordinal));

    private static StoryElement Apply(StoryElement element, ElementInput input, Guid projectId)
    {
        if (!Enum.IsDefined(input.Kind))
        {
            throw new BusinessException(T("Diese Art gibt es nicht.", "This kind does not exist."), nameof(ElementInput.Kind));
        }

        var name = (input.Name ?? "").Trim();
        if (name.Length == 0)
        {
            throw new BusinessException(input.Kind == ElementKind.Note ? T("Bitte gib einen Titel an.", "Please enter a title.") : T("Bitte gib einen Namen an.", "Please enter a name."), nameof(ElementInput.Name));
        }

        if (name.Length > MaxNameLength)
        {
            throw new BusinessException(F("Der Name ist zu lang (höchstens {0} Zeichen).", "The name is too long (at most {0} characters).", MaxNameLength), nameof(ElementInput.Name));
        }

        var duplicate = List(projectId, input.Kind).FirstOrDefault(other => other.Id != element.Id && string.Equals(other.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (duplicate is not null && input.Kind != ElementKind.Note)
        {
            throw new BusinessException(F("„{0}“ gibt es in diesem Projekt schon.", "“{0}” already exists in this project.", name), nameof(ElementInput.Name));
        }

        var allowed = ElementFields.For(input.Kind).Select(field => field.Key).ToHashSet();
        var fields = new Dictionary<string, string>();
        foreach (var (key, value) in input.Fields ?? new Dictionary<string, string>())
        {
            if (!allowed.Contains(key) || string.IsNullOrWhiteSpace(value))
            {
                continue; // fields of another kind (a place has no age) are not kept
            }

            if (value.Length > MaxFieldLength)
            {
                throw new BusinessException(F("Der Text ist zu lang (höchstens {0} Zeichen).", "The text is too long (at most {0} characters).", MaxFieldLength), key);
            }

            fields[key] = value.TrimEnd();
        }

        if (input.ColorIndex is < 0 or > 7)
        {
            throw new BusinessException(T("Diese Farbe gibt es nicht.", "This color does not exist."), nameof(ElementInput.ColorIndex));
        }

        return element with
        {
            Kind = input.Kind,
            Name = name,
            Role = (input.Role ?? "").Trim(),
            Summary = (input.Summary ?? "").Trim(),
            Fields = fields,
            Tags = Clean(input.Tags, 40),
            Aliases = Clean(input.Aliases, 80).Where(alias => !string.Equals(alias, name, StringComparison.Ordinal)).ToList(),
            ColorIndex = input.ColorIndex,
        };
    }

    /// <summary>Trimmed, without empty ones and doubles, each at most <paramref name="maxLength"/> characters.</summary>
    private static List<string> Clean(IEnumerable<string>? values, int maxLength) =>
        (values ?? []).Select(value => value.Trim()).Where(value => value.Length > 0)
            .Select(value => value.Length > maxLength ? value[..maxLength] : value).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(50).ToList();

    private static bool IsPng(byte[] bytes) =>
        bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' && bytes[3] == (byte)'G';

    private static void Changed(Guid projectId, Guid? id)
    {
        DataEvents.Raise(EntityKind.Element, projectId, id);
        SyncService.Kick();
    }
}
