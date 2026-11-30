namespace ThixScribe.Pages;

/// <summary>
/// A page that shows one project (manuscript, world, timeline, board, analysis, goals, export). The main window tells it which project is
/// open – also null, when none is (then the page shows how to open one) – every time it is shown and when another project is opened.
/// A page keeps no static state: several pages of a kind could live side by side.
/// </summary>
public interface IProjectPage
{
    void ShowProject(Guid? projectId);
}
