namespace ThixScribe.Core.Business;

/// <summary>A scene of a template: its title and what it is for.</summary>
public sealed record TemplateScene(string Title, string Synopsis);

/// <summary>A chapter of a template with its scenes.</summary>
public sealed record TemplateChapter(string Title, string Synopsis, IReadOnlyList<TemplateScene> Scenes);

/// <summary>A structure a new project can start with.</summary>
public sealed record ProjectTemplate(string Id, string Name, string Description, IReadOnlyList<TemplateChapter> Chapters);

/// <summary>
/// The structures a new project can start with: empty, three acts, the hero's journey in twelve stations, the seven-point structure and a short
/// story. Each makes chapters and scenes whose synopsis says what the part is for; the author renames, moves and deletes as they like.
/// </summary>
public static class ProjectTemplates
{
    public const string Empty = "empty";
    public const string ThreeActs = "three-acts";
    public const string HerosJourney = "heros-journey";
    public const string SevenPoints = "seven-points";
    public const string ShortStory = "short-story";

    public static IReadOnlyList<ProjectTemplate> All { get; } =
    [
        new(Empty, "Leer", "Ein Kapitel mit einer Szene – du baust die Struktur selbst.",
        [
            new("Kapitel 1", "", [new("Szene 1", "")]),
        ]),
        new(ThreeActs, "Drei Akte", "Anfang, Mitte, Ende: die klassische Dramaturgie mit zwei Wendepunkten und Höhepunkt.",
        [
            new("Akt I – Anfang", "Die Welt der Hauptfigur und ihr Problem. Am Ende zwingt ein Ereignis sie zu handeln.",
            [
                new("Ausgangslage", "Wer ist die Hauptfigur, was fehlt ihr, wie sieht ihr Alltag aus?"),
                new("Auslösendes Ereignis", "Etwas stört das Gleichgewicht und lässt sich nicht ignorieren."),
                new("Erster Wendepunkt", "Die Hauptfigur trifft eine Entscheidung, hinter die sie nicht zurück kann."),
            ]),
            new("Akt II – Mitte", "Hindernisse, Verbündete, Gegner. Die Lage spitzt sich zu.",
            [
                new("Neue Welt", "Die Hauptfigur bewegt sich in ungewohntem Gelände und lernt die Regeln."),
                new("Mittelpunkt", "Eine Enthüllung oder ein Teilsieg ändert die Richtung."),
                new("Alles verloren", "Der tiefste Punkt: Der Plan scheitert, das Ziel scheint unerreichbar."),
            ]),
            new("Akt III – Ende", "Die Hauptfigur stellt sich dem Konflikt und verändert sich.",
            [
                new("Zweiter Wendepunkt", "Eine Erkenntnis gibt der Hauptfigur die Kraft für den letzten Versuch."),
                new("Höhepunkt", "Die entscheidende Konfrontation."),
                new("Auflösung", "Die neue Normalität: Was hat sich verändert?"),
            ]),
        ]),
        new(HerosJourney, "Heldenreise", "Die zwölf Stationen der Reise von der gewohnten Welt ins Abenteuer und zurück.",
        [
            new("Die gewohnte Welt", "", [new("Alltag", "Die Heldin in ihrer vertrauten Umgebung – mit einem Mangel.")]),
            new("Der Ruf", "", [new("Ruf zum Abenteuer", "Eine Botschaft, ein Ereignis, eine Begegnung lädt zum Aufbruch ein.")]),
            new("Die Weigerung", "", [new("Zögern", "Angst und Zweifel halten sie zurück.")]),
            new("Die Begegnung mit dem Mentor", "", [new("Rat und Gabe", "Jemand gibt Mut, Wissen oder ein Werkzeug.")]),
            new("Das Überschreiten der Schwelle", "", [new("Aufbruch", "Sie verlässt die gewohnte Welt.")]),
            new("Bewährungsproben", "", [new("Prüfungen", "Verbündete, Gegner und Regeln der neuen Welt.")]),
            new("Das Vordringen", "", [new("Annäherung", "Vorbereitung auf die größte Prüfung.")]),
            new("Die entscheidende Prüfung", "", [new("Krise", "Konfrontation mit der größten Angst; scheinbarer Tod.")]),
            new("Die Belohnung", "", [new("Lohn", "Sie gewinnt, was sie gesucht hat – und mehr.")]),
            new("Der Rückweg", "", [new("Verfolgung", "Die Folgen holen sie ein; der Weg zurück ist gefährlich.")]),
            new("Die Auferstehung", "", [new("Letzte Probe", "Die verwandelte Heldin besteht eine letzte, größere Prüfung.")]),
            new("Die Rückkehr", "", [new("Heimkehr", "Zurück in der gewohnten Welt – verändert, mit dem Elixier.")]),
        ]),
        new(SevenPoints, "Sieben Punkte", "Vom Anfangszustand zum Gegenteil: Haken, Wendepunkte, Mittelpunkt, Druckpunkte, Auflösung.",
        [
            new("Der Haken", "Der Anfangszustand – das Gegenteil des Endes.", [new("Haken", "Wo steht die Hauptfigur am Anfang?")]),
            new("Erster Wendepunkt", "", [new("Wendepunkt 1", "Der Konflikt wird eingeführt; die Geschichte kommt in Gang.")]),
            new("Erster Druckpunkt", "", [new("Druck 1", "Der Gegner zeigt seine Stärke; die Hauptfigur muss handeln.")]),
            new("Mittelpunkt", "", [new("Mittelpunkt", "Von der Reaktion zur Aktion.")]),
            new("Zweiter Druckpunkt", "", [new("Druck 2", "Es wird schlimmer: Alles scheint verloren.")]),
            new("Zweiter Wendepunkt", "", [new("Wendepunkt 2", "Das letzte fehlende Teil: Die Hauptfigur hat, was sie braucht.")]),
            new("Die Auflösung", "", [new("Auflösung", "Der Endzustand – das Gegenteil des Hakens.")]),
        ]),
        new(ShortStory, "Kurzgeschichte", "Ein Kapitel, drei Szenen: Einstieg mitten im Geschehen, Zuspitzung, offenes oder überraschendes Ende.",
        [
            new("Kurzgeschichte", "",
            [
                new("Einstieg", "Mitten hinein: eine Figur, ein Ort, ein Problem."),
                new("Zuspitzung", "Der Konflikt wird drängender."),
                new("Ende", "Pointe, Wendung oder offenes Ende."),
            ]),
        ]),
    ];

    public static ProjectTemplate Find(string? id) => All.FirstOrDefault(template => template.Id == id) ?? All[0];
}
