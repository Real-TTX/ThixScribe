using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;
using ThixScribe.Pages;

namespace ThixScribe.Tests;

/// <summary>
/// "Figuren &amp; Welt" driven like a user would: the list of the sample's world with search, kind and sort, the form with only the fields of its
/// kind, creating a character (errors at their field, on their tab), deleting after the question, a card on the board, a picture – and
/// screenshots of list and form in light and dark (THIXSCRIBE_SCREENSHOTS=&lt;folder&gt; keeps them).
/// </summary>
public sealed class OrganizerPageTests
{
    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("THIXSCRIBE_SCREENSHOTS");

    [AvaloniaFact]
    public void Without_a_project_the_page_leads_to_the_projects()
    {
        using var data = new TestData();
        var window = Open();
        window.ShowOrganizer();
        Settle(window);
        var page = Assert.IsType<OrganizerPage>(window.CurrentPage);
        Assert.True(page.IsProjectHintShown);

        var button = Descendants<Button>(page).Single(candidate => candidate.Content is IconLabel { Text: "Zu den Projekten" });
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ProjectsPage>(window.CurrentPage);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_shows_the_world_of_the_sample_and_filters_by_kind_and_search()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenSample();
        var page = window.OrganizerPage;
        Assert.False(page.IsFormShown);
        Assert.Equal(10, page.List.ItemCount);
        Assert.Equal("10 Einträge", page.CountText.Text);
        // by name ("Das Watt", "Der Hafen", "Der Inselrat" …), the first one chosen
        Assert.Equal(SampleProjects.MudflatId, Rows(page)[0].Element.Id);
        Assert.Equal(SampleProjects.MudflatId, ((OrganizerPage.ElementRow)page.List.SelectedItem!).Element.Id);

        // the kind filter (also from the main window) and the search over name, aliases, role, summary and tags
        page.KindFilter.SelectedIndex = 2;
        Settle(window);
        Assert.Equal(3, page.List.ItemCount);
        Assert.All(Rows(page), row => Assert.Equal(ElementKind.Place, row.Element.Kind));
        Assert.Equal("3 von 10 Einträgen", page.CountText.Text);

        window.ShowOrganizer(ElementKind.Character);
        Settle(window);
        Assert.Equal(4, page.List.ItemCount);
        Assert.All(Rows(page), row => Assert.Equal(ElementKind.Character, row.Element.Kind));

        page.KindFilter.SelectedIndex = 0;
        page.SearchBox.Text = "der Alte";
        Settle(window);
        Assert.Equal(SampleProjects.OleId, Assert.Single(Rows(page)).Element.Id);
        page.SearchBox.Text = "antagonist";
        Settle(window);
        Assert.Equal(SampleProjects.TjarkId, Assert.Single(Rows(page)).Element.Id);
        page.SearchBox.Text = "Blinkfolge";
        Settle(window);
        Assert.Equal(SampleProjects.ResearchId, Assert.Single(Rows(page)).Element.Id);
        page.SearchBox.Text = "Niemand heißt so";
        Settle(window);
        Assert.Equal(0, page.List.ItemCount);
        Assert.Equal("0 von 10 Einträgen", page.CountText.Text);
        page.SearchBox.Text = "";
        Settle(window);
        Assert.Equal(10, page.List.ItemCount);

        // the scenes are counted once per refresh; "Häufigkeit im Text" puts the most named first
        WaitUntil(window, () => Rows(page).All(row => row.Stats is not null));
        var mara = Rows(page).Single(row => row.Element.Id == SampleProjects.MaraId);
        Assert.Equal(ManuscriptService.ScenesOf(ElementService.Get(SampleProjects.MaraId)!).Count, mara.Stats!.Scenes);
        Assert.True(mara.Stats.Scenes >= 3);
        page.SortBox.SelectedIndex = 3;
        Settle(window);
        var mentions = Rows(page).Select(row => row.Stats!.Mentions).ToList();
        Assert.Equal(mentions.OrderByDescending(count => count), mentions);
        page.SortBox.SelectedIndex = 1;
        Settle(window);
        var kinds = Rows(page).Select(row => row.Element.Kind).ToList();
        Assert.Equal(kinds.Order(), kinds);

        // a change elsewhere (here: the business layer) reaches the list
        ElementService.Create(SampleProjects.ProjectId, new ElementInput(ElementKind.Item, "Die Laterne", "Lampe"));
        Settle(window);
        Assert.Equal(11, page.List.ItemCount);

        // several pages side by side keep their own state
        var other = new OrganizerPage();
        other.ShowProject(null);
        Assert.True(other.IsProjectHintShown);
        Assert.Equal(11, page.List.ItemCount);
        window.Close();
    }

    [AvaloniaFact]
    public void The_form_shows_only_the_fields_of_the_kind()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenSample();
        var page = window.OrganizerPage;

        window.ShowOrganizer(elementId: SampleProjects.LighthouseId);
        Settle(window);
        Assert.True(page.IsFormShown);
        var form = page.Form;
        Assert.Equal(["Allgemein", "Beschreibung", "Notizen"], form.TabHeaders.Take(3));
        Assert.StartsWith("Szenen (", form.TabHeaders[^1]);
        Assert.Null(form.FieldBox("age"));
        Assert.DoesNotContain(form.AllFields, field => FormErrors.GetField(field) == "age" || field.Label == "Alter");
        Assert.NotNull(form.FieldBox("atmosphere"));
        Assert.Contains(form.AllFields, field => field.Label == "Art");
        Assert.Null(form.CharacterRoleBox);

        window.ShowOrganizer(elementId: SampleProjects.MaraId);
        Settle(window);
        Assert.Equal("Mara Jensen", form.NameBox.Text);
        Assert.Equal(["Allgemein", "Aussehen", "Persönlichkeit", "Antrieb", "Hintergrund", "Notizen"], form.TabHeaders.Take(6));
        Assert.NotNull(form.FieldBox("age"));
        Assert.Null(form.FieldBox("atmosphere"));
        Assert.Contains(form.AllFields, field => field.Label == "Rolle");
        Assert.Equal("Protagonist/in", form.CharacterRoleBox!.Text);

        // the scenes she appears in; a double click opens the scene in the manuscript
        form.Tabs.SelectedIndex = form.TabHeaders.Count - 1;
        Settle(window);
        Assert.True(form.Scenes.ItemCount >= 3);
        var first = (ElementForm.SceneRow)form.Scenes.Items[0]!;
        Assert.Equal(SampleProjects.FirstSceneId, first.SceneId);
        Assert.StartsWith("Kapitel 1", first.Chapter);
        form.Scenes.SelectedIndex = 0;
        form.Scenes.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        Settle(window, waitLonger: true);
        Assert.IsType<ManuscriptPage>(window.CurrentPage);

        // back to the world: the form of Mara is still open; "Zurück" leads to the list
        window.ShowOrganizer();
        Settle(window);
        Assert.True(page.IsFormShown);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.False(page.IsFormShown);
        window.Close();
    }

    [AvaloniaFact]
    public void Creating_a_character_through_the_form_saves_it_and_shows_errors_at_their_field()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenSample();
        var page = window.OrganizerPage;
        page.ShowNew(ElementKind.Character);
        Settle(window);
        var form = page.Form;
        Assert.Null(form.Element);
        Assert.DoesNotContain(form.TabHeaders, header => header.StartsWith("Szenen", StringComparison.Ordinal));
        Assert.False(form.DeleteButton.IsVisible);

        // without a name the error is at the name field and nothing is created
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
        Assert.Equal("Bitte gib einen Namen an.", FieldError(form, nameof(ElementInput.Name)));
        Assert.Equal(10, ElementService.List(SampleProjects.ProjectId).Count);

        // an error of a field on another tab opens that tab
        form.NameBox.Text = "Jasper Holm";
        form.CharacterRoleBox!.Text = "Nebenfigur";
        form.FieldBox("age")!.Text = "41";
        form.FieldBox("traits")!.Text = new string('x', ElementService.MaxFieldLength + 1);
        form.ColorChoice.Buttons[6].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(form.SaveButton);
        Settle(window);
        Assert.Equal("Persönlichkeit", form.TabHeaders[form.Tabs.SelectedIndex]);
        Assert.Contains("zu lang", FieldError(form, "traits"));
        Assert.Equal(10, ElementService.List(SampleProjects.ProjectId).Count);

        form.FieldBox("traits")!.Text = "neugierig, laut";
        Click(form.SaveButton);
        Settle(window);
        Assert.False(page.IsFormShown);
        var jasper = Assert.Single(ElementService.List(SampleProjects.ProjectId, ElementKind.Character), element => element.Name == "Jasper Holm");
        Assert.Equal("Nebenfigur", jasper.Role);
        Assert.Equal("41", jasper.Field("age"));
        Assert.Equal("neugierig, laut", jasper.Field("traits"));
        Assert.Equal(6, jasper.ColorIndex);
        Assert.Equal(11, page.List.ItemCount);
        Assert.Equal(jasper.Id, ((OrganizerPage.ElementRow)page.List.SelectedItem!).Element.Id);

        // a duplicate name is refused at the name field
        page.ShowNew(ElementKind.Character);
        Settle(window);
        form.NameBox.Text = "jasper holm";
        Click(form.SaveButton);
        Settle(window);
        Assert.Equal("„jasper holm“ gibt es in diesem Projekt schon.", FieldError(form, nameof(ElementInput.Name)));
        window.Close();
    }

    [AvaloniaFact]
    public void Deleting_asks_first_and_takes_the_element_out_of_its_scenes()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenSample();
        var page = window.OrganizerPage;
        page.List.SelectedItem = Rows(page).Single(row => row.Element.Id == SampleProjects.OleId);

        // "Abbrechen" keeps it
        Click(page.DeleteButton);
        Settle(window);
        var dialog = Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>());
        Assert.Equal("Figur löschen?", dialog.Title);
        Click(DialogButton(dialog, "Abbrechen"));
        Settle(window);
        Assert.NotNull(ElementService.Get(SampleProjects.OleId));

        // "Löschen" deletes it and takes it out of the scenes
        Click(page.DeleteButton);
        Settle(window);
        Click(DialogButton(Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>()), "Löschen"));
        Settle(window);
        Assert.Null(ElementService.Get(SampleProjects.OleId));
        Assert.Equal(9, page.List.ItemCount);
        Assert.Equal("„Ole Jensen“ wurde gelöscht.", page.Message.Text);
        Assert.DoesNotContain(ManuscriptService.ScenesInOrder(SampleProjects.ProjectId), scene => scene.PovId == SampleProjects.OleId || scene.CharacterIds.Contains(SampleProjects.OleId));

        // from the form as well
        window.ShowOrganizer(elementId: SampleProjects.LogbookId);
        Settle(window);
        Click(page.Form.DeleteButton);
        Settle(window);
        Click(DialogButton(Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>()), "Löschen"));
        Settle(window);
        Assert.Null(ElementService.Get(SampleProjects.LogbookId));
        Assert.False(page.IsFormShown);
        Assert.Equal(8, page.List.ItemCount);
        window.Close();
    }

    [AvaloniaFact]
    public void An_element_goes_on_the_board_once_at_a_free_place()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var window = OpenSample();
        var page = window.OrganizerPage;
        page.List.SelectedItem = Rows(page).Single(row => row.Element.Id == SampleProjects.LeneId);
        var before = BoardService.Cards(SampleProjects.ProjectId);

        Click(page.BoardButton);
        Settle(window);
        var card = Assert.Single(BoardService.Cards(SampleProjects.ProjectId), candidate => candidate.ElementId == SampleProjects.LeneId);
        Assert.Equal("Lene Brodersen", card.Text);
        Assert.Equal(ElementService.Get(SampleProjects.LeneId)!.ColorIndex, card.ColorIndex);
        Assert.DoesNotContain(before, other => Math.Abs(other.X - card.X) < 200 && Math.Abs(other.Y - card.Y) < 120);
        Assert.Equal("„Lene Brodersen“ liegt jetzt als Karte auf dem Denkbrett.", page.Message.Text);

        Click(page.BoardButton);
        Settle(window);
        Assert.Single(BoardService.Cards(SampleProjects.ProjectId), candidate => candidate.ElementId == SampleProjects.LeneId);
        Assert.Equal("„Lene Brodersen“ liegt schon auf dem Denkbrett.", page.Message.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void A_picture_is_scaled_to_512_pixels_and_shows_in_the_list_and_the_form()
    {
        using var data = new TestData();
        SampleProjects.Create();
        // a picture of 1200 x 800 as it comes from a file
        using var file = new MemoryStream();
        using (var drawn = new WriteableBitmap(new PixelSize(1200, 800), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
        {
            drawn.Save(file);
        }

        file.Position = 0;
        using var source = new Bitmap(file);
        var png = ElementForm.EncodePicture(source);
        using (var decoded = new Bitmap(new MemoryStream(png)))
        {
            Assert.Equal(new PixelSize(512, 341), decoded.PixelSize);
        }

        ElementService.SetPicture(SampleProjects.MaraId, png);
        var window = OpenSample();
        var page = window.OrganizerPage;
        Assert.True(AvatarOf(window, page, SampleProjects.MaraId).HasPicture);
        var initials = AvatarOf(window, page, SampleProjects.LeneId);
        Assert.False(initials.HasPicture);
        Assert.Equal("LB", initials.Initials);

        window.ShowOrganizer(elementId: SampleProjects.MaraId);
        Settle(window);
        Assert.True(page.Form.Picture.HasPicture);
        Assert.Equal("?", ElementAvatar.InitialsOf("  "));
        Assert.Equal("W", ElementAvatar.InitialsOf("Watt"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_and_the_forms_render_in_light_and_dark()
    {
        using var data = new TestData();
        SampleProjects.Create();
        foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            var window = OpenSample();
            var page = window.OrganizerPage;
            WaitUntil(window, () => Rows(page).All(row => row.Stats is not null));
            Save(window, $"organizer-list-{theme}");

            window.ShowOrganizer(elementId: SampleProjects.MaraId);
            Settle(window, waitLonger: true);
            Save(window, $"organizer-character-{theme}");
            page.Form.Tabs.SelectedIndex = page.Form.TabHeaders.Count - 1;
            Settle(window);
            Save(window, $"organizer-character-scenes-{theme}");
            page.Form.Tabs.SelectedIndex = 2;
            Settle(window);
            Save(window, $"organizer-character-personality-{theme}");

            window.ShowOrganizer(elementId: SampleProjects.LighthouseId);
            Settle(window, waitLonger: true);
            Save(window, $"organizer-place-{theme}");

            page.ShowNew(ElementKind.Note);
            Settle(window);
            Click(page.Form.SaveButton);
            Settle(window);
            Save(window, $"organizer-new-note-{theme}");

            page.ShowList();
            page.KindFilter.SelectedIndex = 3;
            page.SearchBox.Text = "nichts";
            Settle(window);
            Save(window, $"organizer-empty-{theme}");

            window.Width = 900;
            window.Height = 600;
            page.SearchBox.Text = "";
            page.KindFilter.SelectedIndex = 0;
            Settle(window, waitLonger: true);
            Save(window, $"organizer-narrow-{theme}");
            window.ShowOrganizer(elementId: SampleProjects.OleId);
            Settle(window, waitLonger: true);
            Save(window, $"organizer-narrow-form-{theme}");
            window.Close();
        }

        Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
    }

    private static List<OrganizerPage.ElementRow> Rows(OrganizerPage page) =>
        ((IEnumerable<OrganizerPage.ElementRow>)page.List.ItemsSource!).ToList();

    private static IEnumerable<T> Descendants<T>(Visual root) => root.GetVisualDescendants().OfType<T>();

    private static Button DialogButton(Window dialog, string text) =>
        Descendants<Button>(dialog).Single(button => button.Content is IconLabel label && label.Text == text);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string? FieldError(Control root, string field) =>
        root.GetVisualDescendants().OfType<MatFormField>().First(candidate => FormErrors.GetField(candidate) == field).Error;

    /// <summary>The main window with the sample project open and "Figuren &amp; Welt" shown.</summary>
    private static MainWindow OpenSample()
    {
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowOrganizer();
        Settle(window, waitLonger: true);
        Assert.IsType<OrganizerPage>(window.CurrentPage);
        return window;
    }

    private static MainWindow Open(double width = 1360, double height = 860)
    {
        SettingsService.Remember(settings => settings with { WindowWidth = width, WindowHeight = height });
        var window = new MainWindow { Width = width, Height = height }.HiddenOnExit();
        window.ShowFromTray();
        window.Width = width;
        window.Height = height;
        Settle(window);
        return window;
    }

    /// <summary>Runs the dispatcher until the condition holds (background work), at most five seconds.</summary>
    private static void WaitUntil(Window window, Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Settle(window);
        }

        Assert.True(condition(), "the condition did not hold within five seconds");
    }

    private static void Settle(Window window, bool waitLonger = false)
    {
        for (var round = 0; round < (waitLonger ? 30 : 8); round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(waitLonger ? 30 : 15);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Save(Window window, string name)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (ShotFolder is null)
        {
            return;
        }

        Directory.CreateDirectory(ShotFolder);
        frame.Save(Path.Combine(ShotFolder, $"{name}.png"));
    }

    /// <summary>The avatar in the row of an element, once the list has settled (the counts of the scenes refresh the rows in the background).</summary>
    private static ElementAvatar AvatarOf(Window window, OrganizerPage page, Guid elementId)
    {
        for (var round = 0; round < 50; round++)
        {
            Settle(window);
            var row = Rows(page).SingleOrDefault(candidate => candidate.Element.Id == elementId);
            if (row is null)
            {
                continue;
            }

            page.List.ScrollIntoView(row);
            Settle(window);
            try
            {
                if (page.List.ContainerFromItem(row) is { } container && Descendants<ElementAvatar>(container).SingleOrDefault() is { } avatar)
                {
                    return avatar;
                }
            }
            catch (NullReferenceException)
            {
                // the row was being rebuilt (the counts came in): the next round sees the new one
            }
        }

        throw new InvalidOperationException("The row of the element was not shown.");
    }
}
