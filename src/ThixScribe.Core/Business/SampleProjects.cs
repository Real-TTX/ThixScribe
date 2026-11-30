using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// The sample project "Der Leuchtturm von Kerrin" (a novel in its beginnings by Anna Berger): chapters and scenes with text, characters, places,
/// an item, a group and a research note, a timeline, a think board and thirty days of writing. Offered at the first start, drawn by the
/// snapshots and used by the tests. Its ids are fixed, its dates follow the clock (AppClock).
/// </summary>
public static class SampleProjects
{
    public static readonly Guid ProjectId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e01");
    public static readonly Guid MaraId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e11");
    public static readonly Guid OleId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e12");
    public static readonly Guid TjarkId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e13");
    public static readonly Guid LeneId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e14");
    public static readonly Guid LighthouseId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e21");
    public static readonly Guid HarbourId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e22");
    public static readonly Guid MudflatId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e23");
    public static readonly Guid LogbookId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e31");
    public static readonly Guid CouncilId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e32");
    public static readonly Guid ResearchId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e33");
    public static readonly Guid FirstSceneId = new("5c0e7f1a-2b6d-4c1e-9a77-0d1b2c3d4e41");

    /// <summary>Creates the sample project (again, when it was there). Returns its id.</summary>
    public static Guid Create()
    {
        var now = AppClock.Stamp();
        var today = DateOnly.FromDateTime(AppClock.Today);
        ScribeStore.InTransaction(() =>
        {
            ScribeStore.Save(new Project
            {
                Id = ProjectId,
                ProjectId = ProjectId,
                Title = "Der Leuchtturm von Kerrin",
                Subtitle = "Roman",
                Author = "Anna Berger",
                Genre = "Gegenwartsroman",
                Status = ProjectStatus.Writing,
                Description = "Als ihr Großvater, der letzte Leuchtturmwärter der Insel Kerrin, spurlos verschwindet, kehrt die Meeresbiologin Mara Jensen nach zwölf Jahren zurück – " +
                              "auf eine Insel, die ihren Leuchtturm verkaufen will und ihre Geheimnisse lieber für sich behält.",
                TargetWords = 80_000,
                DailyGoal = 600,
                Deadline = today.AddDays(120),
                Template = ProjectTemplates.ThreeActs,
                CreateDate = now.AddDays(-40),
                UpdateDate = now,
            });

            Element(MaraId, ElementKind.Character, "Mara Jensen", "Protagonist/in", "Meeresbiologin aus Kiel, 29, kehrt nach zwölf Jahren auf die Insel zurück.", 0, ["Mara"],
                ("age", "29"), ("occupation", "Meeresbiologin"), ("hair", "dunkelblond, meist zum Zopf gebunden"), ("traits", "neugierig, stur, schwer zu trösten"),
                ("goal", "Herausfinden, was mit ihrem Großvater geschehen ist."), ("motivation", "Sie hat ihn zwölf Jahre lang nicht besucht."),
                ("conflict", "Sie will nicht zurück – und weiß, dass sie es muss."), ("arc", "Von der Flucht zur Verantwortung für den Turm."));
            Element(OleId, ElementKind.Character, "Ole Jensen", "Mentor/in", "Maras Großvater, der letzte Leuchtturmwärter von Kerrin.", 1, ["Ole", "der Alte"],
                ("age", "81"), ("occupation", "Leuchtturmwärter im Ruhestand"), ("traits", "wortkarg, genau, humorvoll in kleinen Dosen"),
                ("backstory", "Hat den Turm 41 Jahre lang betreut, auch nachdem das Feuer automatisiert wurde."));
            Element(TjarkId, ElementKind.Character, "Tjark Hansen", "Antagonist/in", "Hafenmeister und Vorsitzender des Inselrats; will den Turm an einen Investor verkaufen.", 3, ["Tjark", "Hansen"],
                ("age", "54"), ("occupation", "Hafenmeister"), ("goal", "Die Insel retten – auf seine Weise."), ("speech", "Freundlich, solange man ihm zustimmt."));
            Element(LeneId, ElementKind.Character, "Lene Brodersen", "Verbündete/r", "Inselärztin, Maras Freundin aus Kindertagen.", 2, ["Lene"],
                ("age", "30"), ("occupation", "Ärztin"), ("traits", "pragmatisch, warmherzig, direkt"));
            Element(LighthouseId, ElementKind.Place, "Leuchtturm Kerrin", "Leuchtturm", "Rot-weißer Turm auf der Westspitze der Insel, 1897 erbaut.", 4, ["Turm", "Leuchtturm"],
                ("location", "Westspitze, auf der Düne"), ("atmosphere", "Wind, Salz, das Knarren der Wendeltreppe"), ("senses", "Petroleumgeruch, der noch immer in den Wänden hängt"));
            Element(HarbourId, ElementKind.Place, "Der Hafen", "Hafen", "Kleiner Fährhafen im Osten, Treffpunkt der Insel.", 5, ["Hafen"],
                ("atmosphere", "Möwen, Dieselgeruch, Gespräche, die verstummen, wenn Fremde kommen"));
            Element(MudflatId, ElementKind.Place, "Das Watt", "Landschaft", "Bei Ebbe der Weg zur Hallig – und eine Falle für alle, die die Zeiten nicht kennen.", 6, ["Watt"]);
            Element(LogbookId, ElementKind.Item, "Oles Logbuch", "Buch", "In Leder gebundenes Logbuch, in das Ole jede Nacht das Wetter und das Licht schrieb.", 7, ["Logbuch"],
                ("owner", "Ole Jensen"), ("meaning", "Die letzten Seiten fehlen – herausgerissen."));
            Element(CouncilId, ElementKind.Group, "Der Inselrat", "Gremium", "Sieben gewählte Insulaner, die über alles entscheiden, was die Insel angeht.", 3, [],
                ("members", "Tjark Hansen (Vorsitz), sechs weitere"));
            Element(ResearchId, ElementKind.Note, "Kennung von Leuchtfeuern", "Recherche", "Wie Leuchtfeuer sich durch ihre Blinkfolge unterscheiden.", 0, [],
                ("source", "Seehandbuch, Gespräch mit einem Lotsen"),
                ("content", "Jedes Feuer hat eine Kennung, z. B. „Blz. (3) 15 s“: drei Blitze in 15 Sekunden. Kerrin: Fl. (2) 10 s – zwei Blitze, Pause."));

            var chapterOne = Chapter("Ankunft", 1, "Mara kommt auf die Insel und findet den Turm leer.");
            Scene(FirstSceneId, chapterOne, "Die Fähre", 1, SceneStatus.Revised, MaraId, [MaraId], HarbourId, "Tag 1, früher Nachmittag",
                "Mara kommt mit der Fähre an; niemand holt sie ab.",
                """
                Die Fähre legte an, als hätte sie es nicht eilig. Mara stand an der Reling und sah zu, wie der Hafen von Kerrin näher kam, dieselben roten Dächer, dieselben Möwen, dieselbe Bank vor dem Kiosk, auf der früher ihr Großvater gesessen und auf sie gewartet hatte.

                Heute saß dort niemand.

                Sie nahm ihre Tasche und ging als Letzte von Bord. Der Wind roch nach Tang und Diesel, und für einen Moment war sie wieder elf Jahre alt und wusste genau, wohin sie gehörte. Dann sah sie Tjark Hansen am Kai, die Hände in den Taschen seiner Jacke, und der Moment war vorbei.

                „Mara Jensen“, sagte er, als lese er ihren Namen von einer Liste ab. „Wir haben dich nicht erwartet.“

                „Das glaube ich“, sagte sie.
                """);
            Scene(Guid.NewGuid(), chapterOne, "Der leere Turm", 2, SceneStatus.Draft, MaraId, [MaraId], LighthouseId, "Tag 1, Abend",
                "Der Turm ist verschlossen, das Logbuch liegt auf dem Tisch – die letzten Seiten fehlen.",
                """
                Der Schlüssel lag noch immer unter dem dritten Stein links von der Tür. Mara musste lachen, obwohl ihr nicht danach war.

                Drinnen war es kalt. Auf dem Tisch stand eine Tasse mit einem eingetrockneten Rest Tee, daneben lag das Logbuch, aufgeschlagen, als hätte ihr Großvater nur kurz das Zimmer verlassen. Sie blätterte zurück. Wetter, Windstärke, Sicht. Jede Nacht, in derselben engen Schrift.

                Die letzten drei Seiten waren herausgerissen.

                ***

                Oben, in der Laterne, drehte sich das Licht, gleichmäßig und gleichgültig. Zwei Blitze, Pause. Zwei Blitze, Pause.
                """);
            var chapterTwo = Chapter("Fragen", 2, "Die Insel schweigt. Lene hilft.");
            Scene(Guid.NewGuid(), chapterTwo, "Lene", 1, SceneStatus.Draft, MaraId, [MaraId, LeneId], HarbourId, "Tag 2, Morgen",
                "Mara trifft Lene; erste Spur: Ole war in der Nacht im Watt.",
                """
                Lene erkannte sie sofort. Sie stellte ihre Arzttasche auf den Boden und umarmte Mara so fest, dass die Brille verrutschte.

                „Du bist wegen Ole hier.“ Es war keine Frage.

                „Weißt du, wo er ist?“

                Lene sah zum Fenster, hinaus aufs Watt, das bei Ebbe grau und glänzend bis zum Horizont lag. „Jemand hat ihn in der Nacht vor dem Sturm draußen gesehen. Mit einer Lampe. Er ist nie wieder hereingekommen.“
                """);
            Scene(Guid.NewGuid(), chapterTwo, "Der Inselrat", 2, SceneStatus.Idea, TjarkId, [TjarkId, MaraId], HarbourId, "Tag 2, Abend",
                "Tjark erklärt, warum der Turm verkauft werden muss.", "");
            var chapterThree = Chapter("Die Sturmnacht", 3, "Rückblende: Was in der Nacht geschah.");
            Scene(Guid.NewGuid(), chapterThree, "Ole", 1, SceneStatus.Idea, OleId, [OleId], MudflatId, "Zehn Tage vorher, Nacht", "Ole geht mit der Lampe ins Watt.", "");
            Chapter("Das Licht", 4, "Mara entscheidet sich zu bleiben.");

            Event("Ole geht ins Watt", today.AddDays(-200).ToDateTime(new TimeOnly(23, 10)), true, "Rückblende", [OleId], 1);
            Event("Die Sturmnacht", today.AddDays(-199).ToDateTime(new TimeOnly(2, 0)), true, "", [OleId], 3);
            Event("Mara kommt auf Kerrin an", today.AddDays(-190).ToDateTime(new TimeOnly(14, 30)), true, "", [MaraId, TjarkId], 0);
            Event("Mara findet das Logbuch", today.AddDays(-190).ToDateTime(new TimeOnly(19, 0)), true, "", [MaraId], 0);
            Event("Gespräch mit Lene", today.AddDays(-189).ToDateTime(new TimeOnly(8, 30)), true, "", [MaraId, LeneId], 2);
            Event("Sitzung des Inselrats", today.AddDays(-189).ToDateTime(new TimeOnly(19, 0)), true, "Inselpolitik", [TjarkId, MaraId], 3);

            var question = Card("Wer hat die Seiten aus dem Logbuch gerissen?", 120, 90, 3);
            var tjark = Card("Tjark Hansen", 470, 70, 3, TjarkId);
            var ole = Card("Ole Jensen", 260, 300, 1, OleId);
            var mara = Card("Mara Jensen", 640, 300, 0, MaraId);
            var idea = Card("Idee: Das Lichtsignal ist eine Nachricht – Ole hat die Kennung geändert.", 420, 520, 5);
            Link(question, tjark, "Verdacht");
            Link(ole, mara, "Großvater");
            Link(ole, idea, "");
            Link(tjark, mara, "Gegenspieler");

            // thirty days of writing on this computer: about what the scenes have
            var pattern = new[] { 0, 0, 120, 0, 180, 240, 0, 0, 90, 160, 0, 210, 0, 0, 130, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 140 };
            for (var offset = 0; offset < pattern.Length; offset++)
            {
                var date = today.AddDays(offset - pattern.Length + 1);
                if (pattern[offset] == 0)
                {
                    continue;
                }

                ScribeStore.Save(new WritingDay
                {
                    Id = GoalService.DayId(ProjectId, date, AppInfo.MachineName),
                    ProjectId = ProjectId,
                    Date = date,
                    DeviceName = AppInfo.MachineName,
                    Words = pattern[offset],
                    Minutes = pattern[offset] / 12,
                    CreateDate = now,
                    UpdateDate = now,
                });
            }
        });

        DataEvents.Raise(EntityKind.Project, ProjectId, ProjectId);
        SyncService.Kick();
        return ProjectId;

        void Element(Guid id, ElementKind kind, string name, string role, string summary, int color, string[] aliases, params (string Key, string Value)[] fields) =>
            ScribeStore.Save(new StoryElement
            {
                Id = id,
                ProjectId = ProjectId,
                Kind = kind,
                Name = name,
                Role = role,
                Summary = summary,
                Aliases = aliases,
                ColorIndex = color,
                Fields = fields.ToDictionary(field => field.Key, field => field.Value),
                CreateDate = now,
                UpdateDate = now,
            });

        Guid Chapter(string title, int order, string synopsis)
        {
            var chapter = new Chapter { ProjectId = ProjectId, Title = title, SortOrder = order, Synopsis = synopsis, CreateDate = now, UpdateDate = now };
            ScribeStore.Save(chapter);
            return chapter.Id;
        }

        void Scene(Guid id, Guid chapterId, string title, int order, SceneStatus status, Guid pov, Guid[] characters, Guid place, string time, string synopsis, string text)
        {
            var clean = text.Replace("\r\n", "\n").Trim();
            ScribeStore.Save(new Scene
            {
                Id = id,
                ProjectId = ProjectId,
                ChapterId = chapterId,
                Title = title,
                SortOrder = order,
                Status = status,
                PovId = pov,
                CharacterIds = characters,
                PlaceId = place,
                StoryTime = time,
                Synopsis = synopsis,
                Text = clean,
                WordCount = TextStatistics.CountWords(clean),
                CreateDate = now,
                UpdateDate = now,
            });
        }

        void Event(string title, DateTime start, bool hasTime, string track, Guid[] elements, int color) =>
            ScribeStore.Save(new TimelineEvent
            {
                ProjectId = ProjectId,
                Title = title,
                Start = start,
                HasTime = hasTime,
                Track = track,
                ElementIds = elements,
                ColorIndex = color,
                CreateDate = now,
                UpdateDate = now,
            });

        Guid Card(string text, double x, double y, int color, Guid? element = null)
        {
            var card = new BoardCard { ProjectId = ProjectId, Text = text, X = x, Y = y, ColorIndex = color, ElementId = element, CreateDate = now, UpdateDate = now };
            ScribeStore.Save(card);
            return card.Id;
        }

        void Link(Guid from, Guid to, string label) =>
            ScribeStore.Save(new BoardLink { ProjectId = ProjectId, FromId = from, ToId = to, Label = label, CreateDate = now, UpdateDate = now });
    }
}
