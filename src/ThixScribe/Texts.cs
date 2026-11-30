using ThixScribe.Core.Models;

namespace ThixScribe;

/// <summary>The German words the pages show for the values of the models (one place, so every page says the same).</summary>
internal static class Texts
{
    public static string StatusOf(ProjectStatus status) => status switch
    {
        ProjectStatus.Planning => "Planung",
        ProjectStatus.Writing => "Schreiben",
        ProjectStatus.Revising => "Überarbeitung",
        ProjectStatus.Editing => "Lektorat",
        ProjectStatus.Finished => "Fertig",
        _ => "Archiviert",
    };

    public static string StatusOf(SceneStatus status) => status switch
    {
        SceneStatus.Idea => "Idee",
        SceneStatus.Draft => "Rohfassung",
        SceneStatus.Revised => "Überarbeitet",
        _ => "Fertig",
    };

    /// <summary>The state colour of a scene status (a MatDesktop resource): idea faint, draft warning, revised accent, final success.</summary>
    public static string ColorOf(SceneStatus status) => status switch
    {
        SceneStatus.Idea => "Mat.TextFaint",
        SceneStatus.Draft => "Mat.Warning",
        SceneStatus.Revised => "Mat.Accent",
        _ => "Mat.Success",
    };

    /// <summary>Genres offered in the project form (free text is allowed too).</summary>
    public static IReadOnlyList<string> Genres { get; } =
    [
        "Roman", "Gegenwartsroman", "Krimi", "Thriller", "Fantasy", "Science-Fiction", "Liebesroman", "Historischer Roman", "Jugendbuch",
        "Kinderbuch", "Kurzgeschichten", "Horror", "Biografie", "Sachbuch", "Drehbuch", "Lyrik",
    ];

    /// <summary>"1 Wort", "12.345 Wörter".</summary>
    public static string Words(int count) => count == 1 ? "1 Wort" : $"{Core.Business.TextStatistics.Format(count)} Wörter";
}
