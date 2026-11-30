namespace ThixScribe.Core.Models;

/// <summary>The kinds of things in the world of a story (the organizer).</summary>
public enum ElementKind
{
    Character = 0,
    Place = 1,
    Item = 2,

    /// <summary>A group, family, company, order …</summary>
    Group = 3,

    /// <summary>Research and notes: a source, an idea, facts.</summary>
    Note = 4,
}

/// <summary>
/// A character, place, item, group or note of a project. The fields that depend on the kind (age, appearance, atmosphere …) are in
/// <see cref="Fields"/>, keyed by <see cref="ElementField.Key"/>; <see cref="ElementFields"/> says which a kind has.
/// </summary>
public sealed record StoryElement : ScribeEntity
{
    public ElementKind Kind { get; init; }

    public string Name { get; init; } = "";

    /// <summary>Other names the text uses ("Mara", "die Wärterin"): the editor finds the element by them and by <see cref="Name"/>.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>The role in the story (characters: Protagonist, Antagonist …; others: the type, e.g. "Stadt", "Waffe").</summary>
    public string Role { get; init; } = "";

    /// <summary>One or two sentences: who or what this is.</summary>
    public string Summary { get; init; } = "";

    public IReadOnlyDictionary<string, string> Fields { get; init; } = new Dictionary<string, string>();

    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>A picture (PNG, at most 512 px), or null.</summary>
    public byte[]? Picture { get; init; }

    /// <summary>The colour of the element on the board and the timeline (an index into the data palette, 0..7).</summary>
    public int ColorIndex { get; init; }

    public string Field(string key) => Fields.TryGetValue(key, out var value) ? value : "";
}

/// <summary>What the element form sends.</summary>
public sealed record ElementInput(
    ElementKind Kind,
    string Name,
    string Role = "",
    string Summary = "",
    IReadOnlyDictionary<string, string>? Fields = null,
    IReadOnlyList<string>? Tags = null,
    int ColorIndex = 0,
    IReadOnlyList<string>? Aliases = null);

/// <summary>One field of an element form: a key, a German label, the tab it is on, and whether it takes several lines.</summary>
public sealed record ElementField(string Key, string Label, string Tab, bool IsMultiline = false, string Hint = "");

/// <summary>
/// Which fields each kind of element has, on which tab (the form shows only these: a place has no age, a character no atmosphere).
/// The general fields (name, role, summary, tags, colour, picture) every kind has; they are on the tab "Allgemein".
/// </summary>
public static class ElementFields
{
    public const string GeneralTab = "Allgemein";
    public const string NotesKey = "notes";

    private static readonly IReadOnlyDictionary<ElementKind, IReadOnlyList<ElementField>> ByKind = new Dictionary<ElementKind, IReadOnlyList<ElementField>>
    {
        [ElementKind.Character] =
        [
            new("fullName", "Vollständiger Name", GeneralTab),
            new("age", "Alter", GeneralTab, Hint: "z. B. 34 oder „Mitte dreißig“"),
            new("birthday", "Geburtstag", GeneralTab),
            new("gender", "Geschlecht", GeneralTab),
            new("occupation", "Beruf", GeneralTab),
            new("height", "Größe und Statur", "Aussehen"),
            new("hair", "Haare", "Aussehen"),
            new("eyes", "Augen", "Aussehen"),
            new("features", "Besondere Merkmale", "Aussehen", true),
            new("clothing", "Kleidung", "Aussehen", true),
            new("traits", "Charakterzüge", "Persönlichkeit", true),
            new("strengths", "Stärken", "Persönlichkeit", true),
            new("weaknesses", "Schwächen", "Persönlichkeit", true),
            new("fears", "Ängste", "Persönlichkeit", true),
            new("speech", "Sprechweise", "Persönlichkeit", true, "Wortwahl, Tonfall, typische Sätze"),
            new("goal", "Ziel", "Antrieb", true, "Was will die Figur erreichen?"),
            new("motivation", "Motivation", "Antrieb", true, "Warum will sie es?"),
            new("conflict", "Innerer Konflikt", "Antrieb", true),
            new("arc", "Entwicklung", "Antrieb", true, "Wie verändert sich die Figur im Laufe der Geschichte?"),
            new("origin", "Herkunft", "Hintergrund", true),
            new("family", "Familie und Beziehungen", "Hintergrund", true),
            new("backstory", "Vorgeschichte", "Hintergrund", true),
            new(NotesKey, "Notizen", "Notizen", true),
        ],
        [ElementKind.Place] =
        [
            new("location", "Lage", GeneralTab, Hint: "Wo liegt der Ort? z. B. „Nordküste der Insel“"),
            new("era", "Zeit", GeneralTab, Hint: "Epoche oder Jahr, falls wichtig"),
            new("look", "Aussehen", "Beschreibung", true),
            new("atmosphere", "Atmosphäre", "Beschreibung", true),
            new("senses", "Geräusche, Gerüche, Licht", "Beschreibung", true),
            new("people", "Wer lebt oder arbeitet hier?", "Beschreibung", true),
            new("history", "Geschichte des Ortes", "Beschreibung", true),
            new(NotesKey, "Notizen", "Notizen", true),
        ],
        [ElementKind.Item] =
        [
            new("owner", "Besitzer", GeneralTab),
            new("look", "Aussehen", "Details", true),
            new("origin", "Herkunft", "Details", true),
            new("meaning", "Bedeutung für die Geschichte", "Details", true),
            new(NotesKey, "Notizen", "Notizen", true),
        ],
        [ElementKind.Group] =
        [
            new("members", "Mitglieder", GeneralTab, true),
            new("goal", "Ziel", "Details", true),
            new("structure", "Aufbau und Rangordnung", "Details", true),
            new("history", "Geschichte", "Details", true),
            new(NotesKey, "Notizen", "Notizen", true),
        ],
        [ElementKind.Note] =
        [
            new("source", "Quelle", GeneralTab, Hint: "Buch, Webseite oder Gespräch"),
            new("content", "Inhalt", "Inhalt", true),
        ],
    };

    /// <summary>The fields of a kind (without the general ones).</summary>
    public static IReadOnlyList<ElementField> For(ElementKind kind) => ByKind.TryGetValue(kind, out var fields) ? fields : [];

    /// <summary>The tabs of a kind, "Allgemein" first.</summary>
    public static IReadOnlyList<string> TabsOf(ElementKind kind) =>
        [GeneralTab, .. For(kind).Select(field => field.Tab).Where(tab => tab != GeneralTab).Distinct()];

    /// <summary>"Figur", "Ort" …</summary>
    public static string NameOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => "Figur",
        ElementKind.Place => "Ort",
        ElementKind.Item => "Gegenstand",
        ElementKind.Group => "Gruppe",
        _ => "Notiz",
    };

    /// <summary>"Figuren", "Orte" …</summary>
    public static string PluralOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => "Figuren",
        ElementKind.Place => "Orte",
        ElementKind.Item => "Gegenstände",
        ElementKind.Group => "Gruppen",
        _ => "Notizen und Recherche",
    };

    /// <summary>The icon of the sprite of MatDesktop for a kind.</summary>
    public static string IconOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => "user",
        ElementKind.Place => "compass",
        ElementKind.Item => "box",
        ElementKind.Group => "users",
        _ => "file-text",
    };

    /// <summary>What the field "Rolle" is called for a kind.</summary>
    public static string RoleLabelOf(ElementKind kind) => kind == ElementKind.Character ? "Rolle" : kind == ElementKind.Note ? "Thema" : "Art";

    /// <summary>The roles offered for characters (free text is allowed too).</summary>
    public static IReadOnlyList<string> CharacterRoles { get; } =
        ["Protagonist/in", "Antagonist/in", "Mentor/in", "Verbündete/r", "Liebesinteresse", "Nebenfigur", "Erzähler/in"];
}
