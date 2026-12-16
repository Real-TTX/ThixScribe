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
    /// <summary>The name of the tab of the general fields, in the language of the program.</summary>
    public static string GeneralTab => T("Allgemein", "General");
    public const string NotesKey = "notes";

    private static IReadOnlyDictionary<ElementKind, IReadOnlyList<ElementField>>? _german;
    private static IReadOnlyDictionary<ElementKind, IReadOnlyList<ElementField>>? _english;

    /// <summary>The fields of every kind, with labels, tabs and hints in the language of the program (the keys are the same in both).</summary>
    private static IReadOnlyDictionary<ElementKind, IReadOnlyList<ElementField>> ByKind => IsGerman ? _german ??= Build() : _english ??= Build();

    private static IReadOnlyDictionary<ElementKind, IReadOnlyList<ElementField>> Build()
    {
        var general = GeneralTab;
        var looks = T("Aussehen", "Appearance");
        var personality = T("Persönlichkeit", "Personality");
        var drive = T("Antrieb", "Drive");
        var background = T("Hintergrund", "Background");
        var notes = T("Notizen", "Notes");
        var description = T("Beschreibung", "Description");
        var details = T("Details", "Details");
        return new Dictionary<ElementKind, IReadOnlyList<ElementField>>
        {
            [ElementKind.Character] =
            [
                new("fullName", T("Vollständiger Name", "Full name"), general),
                new("age", T("Alter", "Age"), general, Hint: T("z. B. 34 oder „Mitte dreißig“", "e.g. 34 or “mid-thirties”")),
                new("birthday", T("Geburtstag", "Birthday"), general),
                new("gender", T("Geschlecht", "Gender"), general),
                new("occupation", T("Beruf", "Occupation"), general),
                new("height", T("Größe und Statur", "Height and build"), looks),
                new("hair", T("Haare", "Hair"), looks),
                new("eyes", T("Augen", "Eyes"), looks),
                new("features", T("Besondere Merkmale", "Distinguishing features"), looks, true),
                new("clothing", T("Kleidung", "Clothing"), looks, true),
                new("traits", T("Charakterzüge", "Character traits"), personality, true),
                new("strengths", T("Stärken", "Strengths"), personality, true),
                new("weaknesses", T("Schwächen", "Weaknesses"), personality, true),
                new("fears", T("Ängste", "Fears"), personality, true),
                new("speech", T("Sprechweise", "Way of speaking"), personality, true, T("Wortwahl, Tonfall, typische Sätze", "Choice of words, tone, typical sentences")),
                new("goal", T("Ziel", "Goal"), drive, true, T("Was will die Figur erreichen?", "What does the character want to achieve?")),
                new("motivation", T("Motivation", "Motivation"), drive, true, T("Warum will sie es?", "Why do they want it?")),
                new("conflict", T("Innerer Konflikt", "Inner conflict"), drive, true),
                new("arc", T("Entwicklung", "Arc"), drive, true, T("Wie verändert sich die Figur im Laufe der Geschichte?", "How does the character change over the course of the story?")),
                new("origin", T("Herkunft", "Origin"), background, true),
                new("family", T("Familie und Beziehungen", "Family and relationships"), background, true),
                new("backstory", T("Vorgeschichte", "Backstory"), background, true),
                new(NotesKey, notes, notes, true),
            ],
            [ElementKind.Place] =
            [
                new("location", T("Lage", "Location"), general, Hint: T("Wo liegt der Ort? z. B. „Nordküste der Insel“", "Where is the place? e.g. “north coast of the island”")),
                new("era", T("Zeit", "Time"), general, Hint: T("Epoche oder Jahr, falls wichtig", "Era or year, if it matters")),
                new("look", T("Aussehen", "Appearance"), description, true),
                new("atmosphere", T("Atmosphäre", "Atmosphere"), description, true),
                new("senses", T("Geräusche, Gerüche, Licht", "Sounds, smells, light"), description, true),
                new("people", T("Wer lebt oder arbeitet hier?", "Who lives or works here?"), description, true),
                new("history", T("Geschichte des Ortes", "History of the place"), description, true),
                new(NotesKey, notes, notes, true),
            ],
            [ElementKind.Item] =
            [
                new("owner", T("Besitzer", "Owner"), general),
                new("look", T("Aussehen", "Appearance"), details, true),
                new("origin", T("Herkunft", "Origin"), details, true),
                new("meaning", T("Bedeutung für die Geschichte", "Meaning for the story"), details, true),
                new(NotesKey, notes, notes, true),
            ],
            [ElementKind.Group] =
            [
                new("members", T("Mitglieder", "Members"), general, true),
                new("goal", T("Ziel", "Goal"), details, true),
                new("structure", T("Aufbau und Rangordnung", "Structure and hierarchy"), details, true),
                new("history", T("Geschichte", "History"), details, true),
                new(NotesKey, notes, notes, true),
            ],
            [ElementKind.Note] =
            [
                new("source", T("Quelle", "Source"), general, Hint: T("Buch, Webseite oder Gespräch", "Book, website or conversation")),
                new("content", T("Inhalt", "Content"), T("Inhalt", "Content"), true),
            ],
        };
    }

    /// <summary>The fields of a kind (without the general ones).</summary>
    public static IReadOnlyList<ElementField> For(ElementKind kind) => ByKind.TryGetValue(kind, out var fields) ? fields : [];

    /// <summary>The tabs of a kind, "Allgemein" first.</summary>
    public static IReadOnlyList<string> TabsOf(ElementKind kind) =>
        [GeneralTab, .. For(kind).Select(field => field.Tab).Where(tab => tab != GeneralTab).Distinct()];

    /// <summary>"Figur", "Ort" …</summary>
    public static string NameOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => T("Figur", "Character"),
        ElementKind.Place => T("Ort", "Place"),
        ElementKind.Item => T("Gegenstand", "Item"),
        ElementKind.Group => T("Gruppe", "Group"),
        _ => T("Notiz", "Note"),
    };

    /// <summary>"Figuren", "Orte" …</summary>
    public static string PluralOf(ElementKind kind) => kind switch
    {
        ElementKind.Character => T("Figuren", "Characters"),
        ElementKind.Place => T("Orte", "Places"),
        ElementKind.Item => T("Gegenstände", "Items"),
        ElementKind.Group => T("Gruppen", "Groups"),
        _ => T("Notizen und Recherche", "Notes and research"),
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
    public static string RoleLabelOf(ElementKind kind) => kind == ElementKind.Character ? T("Rolle", "Role") : kind == ElementKind.Note ? T("Thema", "Topic") : T("Art", "Type");

    /// <summary>The roles offered for characters (free text is allowed too), in the language of the program.</summary>
    public static IReadOnlyList<string> CharacterRoles => IsGerman
        ? ["Protagonist/in", "Antagonist/in", "Mentor/in", "Verbündete/r", "Liebesinteresse", "Nebenfigur", "Erzähler/in"]
        : ["Protagonist", "Antagonist", "Mentor", "Ally", "Love interest", "Supporting character", "Narrator"];
}
