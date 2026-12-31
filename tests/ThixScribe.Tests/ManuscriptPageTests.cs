using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Pages;
using static ThixScribe.Tests.UiLoop;

namespace ThixScribe.Tests;

/// <summary>
/// The manuscript page driven like an author: typing saves and books today's words, Ctrl/Cmd+B makes bold, a chapter shows its scenes as cards,
/// the search of the navigator narrows the scenes, a text changed on another device is taken over or – with own changes – kept as a conflict
/// copy, and an archived project is read-only.
/// </summary>
public sealed class ManuscriptPageTests
{
    [AvaloniaFact]
    public void Typing_saves_the_scene_and_books_the_words_of_today()
    {
        using var data = new TestData();
        var project = ProjectService.Create(new ProjectInput("Tippen", DailyGoal: 100));
        var window = OpenWith(project.Id);
        var page = window.ManuscriptPage;
        var scene = page.CurrentScene!;

        page.Editor.Editor.Document.Insert(0, "Es war einmal ein Leuchtturm.");
        Assert.True(page.IsDirty); // before anything settles: the page saves by itself after 1.5 seconds, and a busy computer can need longer than that
        Assert.Equal("", ManuscriptService.GetScene(scene.Id)!.Text);

        Settle(window);
        window.ShowProjects(); // leaving the page saves
        Settle(window);
        Assert.Equal("Es war einmal ein Leuchtturm.", ManuscriptService.GetScene(scene.Id)!.Text);
        Assert.Equal(5, GoalService.Today(project.Id));
        Assert.Equal(SceneStatus.Draft, ManuscriptService.GetScene(scene.Id)!.Status);
        window.Close();
    }

    [AvaloniaFact]
    public void The_command_key_with_b_and_i_marks_the_selection_bold_and_italic()
    {
        using var data = new TestData();
        var project = ProjectService.Create(new ProjectInput("Format"));
        var window = OpenWith(project.Id);
        var editor = window.ManuscriptPage.Editor;
        editor.Editor.Document.Text = "ein Wort hier";
        editor.Editor.Select(4, 4);
        editor.FocusText();
        window.KeyPressQwerty(PhysicalKey.B, CommandModifier);
        Settle(window);
        Assert.Equal("ein **Wort** hier", editor.Text);
        window.KeyPressQwerty(PhysicalKey.B, CommandModifier);
        Settle(window);
        Assert.Equal("ein Wort hier", editor.Text);
        editor.Editor.Select(4, 4);
        window.KeyPressQwerty(PhysicalKey.I, CommandModifier);
        Settle(window);
        Assert.Equal("ein *Wort* hier", editor.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void A_chapter_shows_its_scenes_and_the_search_narrows_the_navigator()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenWith(SampleProjects.ProjectId);
        var page = window.ManuscriptPage;
        Assert.Equal(SampleProjects.FirstSceneId, page.CurrentScene!.Id);

        var chapter = ManuscriptService.Outline(SampleProjects.ProjectId)[1];
        page.OpenChapter(chapter.Chapter.Id);
        Settle(window);
        Assert.Null(page.CurrentScene);
        Assert.False(page.Editor.IsVisible);

        var search = Find<TextBox>(page, box => box.Watermark?.ToString() == "Szenen und Text durchsuchen");
        search.Text = "Logbuch";
        Settle(window);
        var scenes = SceneItems(page).ToList();
        Assert.Equal(["Der leere Turm"], scenes.Select(scene => scene.Title));
        search.Text = "";
        Settle(window);
        Assert.Equal(5, SceneItems(page).Count());
        window.Close();
    }

    [AvaloniaFact]
    public void A_text_changed_elsewhere_is_taken_over_or_kept_beside_the_own_one()
    {
        using var data = new TestData();
        var project = ProjectService.Create(new ProjectInput("Zwei Geräte"));
        var window = OpenWith(project.Id);
        var page = window.ManuscriptPage;
        var scene = page.CurrentScene!;

        // no own changes: the text of the other device shows
        ManuscriptService.SaveText(scene.Id, "Vom anderen Gerät.", "");
        Settle(window);
        page.ShowProject(project.Id);
        page.OpenScene(scene.Id);
        Settle(window);

        // own changes while the stored text changes again: saving keeps both
        page.Editor.Editor.Document.Text = "Meine Fassung.";
        Settle(window);
        ManuscriptService.SaveText(scene.Id, "Wieder anders vom anderen Gerät.", ManuscriptService.GetScene(scene.Id)!.Text);
        page.SaveNow();
        Settle(window);
        Assert.Equal("Wieder anders vom anderen Gerät.", ManuscriptService.GetScene(scene.Id)!.Text);
        Assert.Contains(ManuscriptService.ScenesInOrder(project.Id), candidate => candidate.Text == "Meine Fassung." && candidate.Title.Contains("Konflikt"));
        Assert.Contains("nicht verloren", page.Message.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void An_archived_project_is_shown_read_only()
    {
        using var data = new TestData();
        var project = ProjectService.Create(new ProjectInput("Archiv"));
        ProjectService.Update(project.Id, new ProjectInput("Archiv", Status: ProjectStatus.Archived));
        var window = OpenWith(project.Id);
        Assert.True(window.ManuscriptPage.Editor.IsReadOnly);
        Assert.Contains("archiviert", window.ManuscriptPage.Message.Text);
        window.Close();
    }

    private static IEnumerable<Scene> SceneItems(ManuscriptPage page) =>
        (page.Navigator.ItemsSource as IEnumerable<TreeViewItem> ?? [])
        .SelectMany(chapter => chapter.ItemsSource as IEnumerable<TreeViewItem> ?? [])
        .Select(item => (Scene)item.Tag!);

    private static T Find<T>(Control root, Func<T, bool> match) where T : Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>().First(match);

    private static RawInputModifiers CommandModifier => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static MainWindow OpenWith(Guid projectId)
    {
        SettingsService.Remember(settings => settings with { WindowWidth = 1360, WindowHeight = 860, LastProjectId = projectId });
        var window = new MainWindow { Width = 1360, Height = 860 }.HiddenOnExit();
        window.ShowFromTray();
        Settle(window);
        Assert.IsType<ManuscriptPage>(window.CurrentPage);
        return window;
    }

    private static void Settle(Window window)
    {
        for (var round = 0; round < 10; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            RunFor(TimeSpan.FromMilliseconds(15));
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
