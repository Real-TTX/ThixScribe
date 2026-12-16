using ThixScribe.Core.Models;

namespace ThixScribe;

/// <summary>The words (German and English) the pages show for the values of the models (one place, so every page says the same).</summary>
internal static class Texts
{
    public static string StatusOf(ProjectStatus status) => status switch
    {
        ProjectStatus.Planning => T("Planung", "Planning"),
        ProjectStatus.Writing => T("Schreiben", "Writing"),
        ProjectStatus.Revising => T("Überarbeitung", "Revising"),
        ProjectStatus.Editing => T("Lektorat", "Editing"),
        ProjectStatus.Finished => T("Fertig", "Finished"),
        _ => T("Archiviert", "Archived"),
    };

    public static string StatusOf(SceneStatus status) => status switch
    {
        SceneStatus.Idea => T("Idee", "Idea"),
        SceneStatus.Draft => T("Rohfassung", "Draft"),
        SceneStatus.Revised => T("Überarbeitet", "Revised"),
        _ => T("Fertig", "Done"),
    };

    /// <summary>Genres offered in the project form (free text is allowed too; the chosen word is stored as it was shown).</summary>
    public static IReadOnlyList<string> Genres =>
    [
        T("Roman", "Novel"), T("Gegenwartsroman", "Contemporary fiction"), T("Krimi", "Crime"), T("Thriller", "Thriller"), T("Fantasy", "Fantasy"),
        T("Science-Fiction", "Science fiction"), T("Liebesroman", "Romance"), T("Historischer Roman", "Historical novel"), T("Jugendbuch", "Young adult"),
        T("Kinderbuch", "Children’s book"), T("Kurzgeschichten", "Short stories"), T("Horror", "Horror"), T("Biografie", "Biography"), T("Sachbuch", "Nonfiction"),
        T("Drehbuch", "Screenplay"), T("Lyrik", "Poetry"),
    ];

    /// <summary>"1 Wort", "12.345 Wörter".</summary>
    public static string Words(int count) => count == 1 ? T("1 Wort", "1 word") : F("{0} Wörter", "{0} words", Core.Business.TextStatistics.Format(count));
}
