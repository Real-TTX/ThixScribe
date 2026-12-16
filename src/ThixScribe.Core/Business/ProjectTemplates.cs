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

    private static IReadOnlyList<ProjectTemplate>? _german;
    private static IReadOnlyList<ProjectTemplate>? _english;

    /// <summary>The templates in the language of the program (a new project is created in it); the same objects on every call in one language.</summary>
    public static IReadOnlyList<ProjectTemplate> All => IsGerman ?_german ??= Build() : _english ??= Build();

    private static IReadOnlyList<ProjectTemplate> Build() =>
    [
        new(Empty, T("Leer", "Empty"), T("Ein Kapitel mit einer Szene – du baust die Struktur selbst.", "One chapter with one scene – you build the structure yourself."),
        [
            new(T("Kapitel 1", "Chapter 1"), "", [new(T("Szene 1", "Scene 1"), "")]),
        ]),
        new(ThreeActs, T("Drei Akte", "Three acts"), T("Anfang, Mitte, Ende: die klassische Dramaturgie mit zwei Wendepunkten und Höhepunkt.", "Beginning, middle, end: the classic dramatic structure with two turning points and a climax."),
        [
            new(T("Akt I – Anfang", "Act I – Beginning"), T("Die Welt der Hauptfigur und ihr Problem. Am Ende zwingt ein Ereignis sie zu handeln.", "The world of the main character and their problem. At the end an event forces them to act."),
            [
                new(T("Ausgangslage", "Starting point"), T("Wer ist die Hauptfigur, was fehlt ihr, wie sieht ihr Alltag aus?", "Who is the main character, what do they lack, what does their everyday life look like?")),
                new(T("Auslösendes Ereignis", "Inciting incident"), T("Etwas stört das Gleichgewicht und lässt sich nicht ignorieren.", "Something upsets the balance and cannot be ignored.")),
                new(T("Erster Wendepunkt", "First turning point"), T("Die Hauptfigur trifft eine Entscheidung, hinter die sie nicht zurück kann.", "The main character makes a decision they cannot go back on.")),
            ]),
            new(T("Akt II – Mitte", "Act II – Middle"), T("Hindernisse, Verbündete, Gegner. Die Lage spitzt sich zu.", "Obstacles, allies, enemies. The situation comes to a head."),
            [
                new(T("Neue Welt", "New world"), T("Die Hauptfigur bewegt sich in ungewohntem Gelände und lernt die Regeln.", "The main character moves through unfamiliar ground and learns the rules.")),
                new(T("Mittelpunkt", "Midpoint"), T("Eine Enthüllung oder ein Teilsieg ändert die Richtung.", "A revelation or a partial victory changes the direction.")),
                new(T("Alles verloren", "All is lost"), T("Der tiefste Punkt: Der Plan scheitert, das Ziel scheint unerreichbar.", "The lowest point: the plan fails, the goal seems out of reach.")),
            ]),
            new(T("Akt III – Ende", "Act III – End"), T("Die Hauptfigur stellt sich dem Konflikt und verändert sich.", "The main character faces the conflict and changes."),
            [
                new(T("Zweiter Wendepunkt", "Second turning point"), T("Eine Erkenntnis gibt der Hauptfigur die Kraft für den letzten Versuch.", "An insight gives the main character the strength for the last attempt.")),
                new(T("Höhepunkt", "Climax"), T("Die entscheidende Konfrontation.", "The decisive confrontation.")),
                new(T("Auflösung", "Resolution"), T("Die neue Normalität: Was hat sich verändert?", "The new normal: what has changed?")),
            ]),
        ]),
        new(HerosJourney, T("Heldenreise", "Hero's journey"), T("Die zwölf Stationen der Reise von der gewohnten Welt ins Abenteuer und zurück.", "The twelve stages of the journey from the ordinary world into the adventure and back."),
        [
            new(T("Die gewohnte Welt", "The ordinary world"), "", [new(T("Alltag", "Everyday life"), T("Die Heldin in ihrer vertrauten Umgebung – mit einem Mangel.", "The heroine in her familiar surroundings – with something missing."))]),
            new(T("Der Ruf", "The call"), "", [new(T("Ruf zum Abenteuer", "Call to adventure"), T("Eine Botschaft, ein Ereignis, eine Begegnung lädt zum Aufbruch ein.", "A message, an event, an encounter invites her to set out."))]),
            new(T("Die Weigerung", "The refusal"), "", [new(T("Zögern", "Hesitation"), T("Angst und Zweifel halten sie zurück.", "Fear and doubt hold her back."))]),
            new(T("Die Begegnung mit dem Mentor", "Meeting the mentor"), "", [new(T("Rat und Gabe", "Advice and gift"), T("Jemand gibt Mut, Wissen oder ein Werkzeug.", "Someone gives courage, knowledge or a tool."))]),
            new(T("Das Überschreiten der Schwelle", "Crossing the threshold"), "", [new(T("Aufbruch", "Departure"), T("Sie verlässt die gewohnte Welt.", "She leaves the ordinary world."))]),
            new(T("Bewährungsproben", "Tests"), "", [new(T("Prüfungen", "Trials"), T("Verbündete, Gegner und Regeln der neuen Welt.", "Allies, enemies and the rules of the new world."))]),
            new(T("Das Vordringen", "The approach"), "", [new(T("Annäherung", "Approach"), T("Vorbereitung auf die größte Prüfung.", "Preparing for the greatest ordeal."))]),
            new(T("Die entscheidende Prüfung", "The ordeal"), "", [new(T("Krise", "Crisis"), T("Konfrontation mit der größten Angst; scheinbarer Tod.", "Facing the greatest fear; an apparent death."))]),
            new(T("Die Belohnung", "The reward"), "", [new(T("Lohn", "Reward"), T("Sie gewinnt, was sie gesucht hat – und mehr.", "She wins what she was looking for – and more."))]),
            new(T("Der Rückweg", "The road back"), "", [new(T("Verfolgung", "Pursuit"), T("Die Folgen holen sie ein; der Weg zurück ist gefährlich.", "The consequences catch up with her; the way back is dangerous."))]),
            new(T("Die Auferstehung", "The resurrection"), "", [new(T("Letzte Probe", "Final test"), T("Die verwandelte Heldin besteht eine letzte, größere Prüfung.", "The transformed heroine passes a last, greater test."))]),
            new(T("Die Rückkehr", "The return"), "", [new(T("Heimkehr", "Homecoming"), T("Zurück in der gewohnten Welt – verändert, mit dem Elixier.", "Back in the ordinary world – changed, with the elixir."))]),
        ]),
        new(SevenPoints, T("Sieben Punkte", "Seven-point structure"), T("Vom Anfangszustand zum Gegenteil: Haken, Wendepunkte, Mittelpunkt, Druckpunkte, Auflösung.", "From the starting state to its opposite: hook, turning points, midpoint, pinch points, resolution."),
        [
            new(T("Der Haken", "The hook"), T("Der Anfangszustand – das Gegenteil des Endes.", "The starting state – the opposite of the ending."), [new(T("Haken", "Hook"), T("Wo steht die Hauptfigur am Anfang?", "Where does the main character stand at the beginning?"))]),
            new(T("Erster Wendepunkt", "First turning point"), "", [new(T("Wendepunkt 1", "Turning point 1"), T("Der Konflikt wird eingeführt; die Geschichte kommt in Gang.", "The conflict is introduced; the story gets going."))]),
            new(T("Erster Druckpunkt", "First pinch point"), "", [new(T("Druck 1", "Pinch 1"), T("Der Gegner zeigt seine Stärke; die Hauptfigur muss handeln.", "The enemy shows their strength; the main character has to act."))]),
            new(T("Mittelpunkt", "Midpoint"), "", [new(T("Mittelpunkt", "Midpoint"), T("Von der Reaktion zur Aktion.", "From reaction to action."))]),
            new(T("Zweiter Druckpunkt", "Second pinch point"), "", [new(T("Druck 2", "Pinch 2"), T("Es wird schlimmer: Alles scheint verloren.", "It gets worse: all seems lost."))]),
            new(T("Zweiter Wendepunkt", "Second turning point"), "", [new(T("Wendepunkt 2", "Turning point 2"), T("Das letzte fehlende Teil: Die Hauptfigur hat, was sie braucht.", "The last missing piece: the main character has what they need."))]),
            new(T("Die Auflösung", "The resolution"), "", [new(T("Auflösung", "Resolution"), T("Der Endzustand – das Gegenteil des Hakens.", "The final state – the opposite of the hook."))]),
        ]),
        new(ShortStory, T("Kurzgeschichte", "Short story"), T("Ein Kapitel, drei Szenen: Einstieg mitten im Geschehen, Zuspitzung, offenes oder überraschendes Ende.", "One chapter, three scenes: an opening in the middle of the action, an escalation, an open or surprising ending."),
        [
            new(T("Kurzgeschichte", "Short story"), "",
            [
                new(T("Einstieg", "Opening"), T("Mitten hinein: eine Figur, ein Ort, ein Problem.", "Straight in: a character, a place, a problem.")),
                new(T("Zuspitzung", "Escalation"), T("Der Konflikt wird drängender.", "The conflict becomes more pressing.")),
                new(T("Ende", "Ending"), T("Pointe, Wendung oder offenes Ende.", "Punchline, twist or open ending.")),
            ]),
        ]),
    ];

    public static ProjectTemplate Find(string? id) => All.FirstOrDefault(template => template.Id == id) ?? All[0];
}
