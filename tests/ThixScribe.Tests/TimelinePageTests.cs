using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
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
/// The page "Zeitstrahl" driven like a user would: the sample's events in the visual timeline and in the list, the list's search and filter,
/// the event form (time only with "mit Uhrzeit", errors at their field, a new event on the timeline) and deleting with a question first.
/// THIXSCRIBE_SCREENSHOTS=&lt;folder&gt; keeps pictures of the page in light, dark and a narrow window.
/// </summary>
public sealed class TimelinePageTests
{
    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("THIXSCRIBE_SCREENSHOTS");

    [AvaloniaFact]
    public void The_sample_shows_its_six_events_on_their_plot_lines_in_both_views()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        var events = TimelineService.List(SampleProjects.ProjectId);
        Assert.Equal(6, events.Count);

        // the timeline: one lane per plot line, the main one first, every event a chip in its lane, all in sight after fitting
        Assert.Equal(0, page.Tabs.SelectedIndex);
        Assert.Equal([TimelineService.MainTrack, "Inselpolitik", "Rückblende"], page.View.Lanes);
        var plot = new Rect(page.View.Bounds.Size);
        foreach (var item in events)
        {
            Assert.Equal(TimelineService.TrackOf(item), page.View.LaneOf(item.Id));
            var chip = page.View.ChipBounds(item.Id);
            Assert.NotNull(chip);
            Assert.True(plot.Contains(chip.Value), $"{item.Title} is out of sight: {chip}");
        }

        // two events of the main plot line on the same evening would overlap: they stack into a second row
        var arrival = events.Single(item => item.Title == "Mara kommt auf Kerrin an");
        var logbook = events.Single(item => item.Title == "Mara findet das Logbuch");
        Assert.False(page.View.ChipBounds(arrival.Id)!.Value.Intersects(page.View.ChipBounds(logbook.Id)!.Value));

        // the sample spans eleven days: days on the axis, the month above them
        var (ticks, context) = page.View.AxisLabels();
        Assert.All(ticks, label => Assert.Matches(@"^\d\d\.\d\d\.$", label));
        Assert.NotEmpty(context);
        Assert.All(context, label => Assert.Matches(@"^\p{L}+ \d{4}$", label));
        Assert.Equal("6 Ereignisse · 3 Handlungsstränge", page.Count.Text);

        // the list shows the same six in the order of the story
        page.Tabs.SelectedIndex = 1;
        Settle(window);
        Assert.Equal(6, page.List.ItemCount);
        Assert.Equal(events.Select(item => item.Id), Rows(page).Select(row => row.Event.Id));
        Assert.Equal("Rückblende", Rows(page)[0].Track);
        Assert.Equal("6 Ereignisse", page.Count.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_filters_by_plot_line_and_search_and_both_views_share_the_choice()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        page.Tabs.SelectedIndex = 1;
        Settle(window);

        page.TrackFilter.SelectedItem = "Rückblende";
        Settle(window);
        Assert.Equal(["Ole geht ins Watt"], Rows(page).Select(row => row.Event.Title));
        Assert.Equal("1 von 6 Ereignissen", page.Count.Text);

        page.TrackFilter.SelectedIndex = 0;
        page.SearchBox.Text = "mara";
        Settle(window);
        Assert.Equal(["Mara kommt auf Kerrin an", "Mara findet das Logbuch"], Rows(page).Select(row => row.Event.Title));

        page.SearchBox.Text = "nichts davon";
        Settle(window);
        Assert.Equal(0, page.List.ItemCount);
        Assert.Equal("0 von 6 Ereignissen", page.Count.Text);

        // sorted by title; a row chosen in the list is chosen on the timeline, and the actions follow it
        page.SearchBox.Text = "";
        page.Sort.SelectedIndex = 1;
        Settle(window);
        Assert.Equal("Die Sturmnacht", Rows(page)[0].Event.Title);
        Assert.False(page.EditButton.IsEnabled);
        page.List.SelectedIndex = 0;
        Settle(window);
        Assert.Equal(Rows(page)[0].Event.Id, page.View.SelectedId);
        Assert.True(page.EditButton.IsEnabled);
        Assert.False(page.SceneButton.IsVisible);

        // on the timeline Right goes to the next event of the story, and the list follows
        page.Tabs.SelectedIndex = 0;
        Settle(window);
        page.View.Focus();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Settle(window);
        Assert.Equal("Mara kommt auf Kerrin an", TimelineService.Get(page.SelectedId!.Value)!.Title);
        Assert.Equal(page.SelectedId, ((TimelinePage.EventRow)page.List.SelectedItem!).Event.Id);
        window.Close();
    }

    [AvaloniaFact]
    public void The_time_field_shows_only_with_a_time_and_a_title_is_needed()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        page.ShowNew();
        Settle(window);
        var form = page.Form;
        Assert.Same(form, page.Content);
        Assert.False(form.TimeSwitch.IsChecked);
        Assert.False(form.TimePicker.IsVisible);
        Assert.False(form.DeleteButton.IsVisible);
        Assert.Equal(TimelineService.List(SampleProjects.ProjectId)[^1].Start.Date, form.DatePicker.SelectedDate);

        form.TimeSwitch.IsChecked = true;
        Settle(window);
        Assert.True(form.TimePicker.IsVisible);
        form.TimeSwitch.IsChecked = false;
        Settle(window);
        Assert.False(form.TimePicker.IsVisible);

        // without a title the error is at the title field (also from another tab) and nothing is saved
        form.Tabs.SelectedIndex = 2;
        Settle(window);
        form.Save();
        Settle(window);
        Assert.Equal(0, form.Tabs.SelectedIndex);
        Assert.Equal("Bitte gib dem Ereignis einen Titel.", FieldError(form, nameof(TimelineEventInput.Title)));
        Assert.Equal(6, TimelineService.List(SampleProjects.ProjectId).Count);

        // an event with a time shows it; the characters come first among the elements
        form.Load(SampleProjects.ProjectId, TimelineService.List(SampleProjects.ProjectId).Single(item => item.Title == "Mara kommt auf Kerrin an"));
        Settle(window);
        Assert.True(form.TimeSwitch.IsChecked);
        Assert.True(form.TimePicker.IsVisible);
        Assert.Equal(new TimeSpan(14, 30, 0), form.TimePicker.SelectedTime);
        Assert.True(form.DeleteButton.IsVisible);
        Assert.Equal(SampleProjects.MaraId, form.ElementChecks.First(box => box.IsChecked == true).Tag);
        Assert.Equal(ElementKind.Character, ElementService.Get((Guid)form.ElementChecks[0].Tag!)!.Kind);
        window.Close();
    }

    [AvaloniaFact]
    public void A_new_event_appears_on_its_plot_line_and_opens_its_scene()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        var scene = ManuscriptService.ScenesInOrder(SampleProjects.ProjectId)[0];
        page.NewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var form = page.Form;
        form.TitleBox.Text = "Das Licht geht aus";
        form.DatePicker.SelectedDate = new DateTime(1912, 3, 14);
        form.TimeSwitch.IsChecked = true;
        form.TimePicker.SelectedTime = new TimeSpan(21, 45, 0);
        form.Duration.Value = 2;
        form.DurationUnit.SelectedIndex = 1;
        form.TrackBox.Text = "Vorgeschichte";
        form.ColorIndex = 6;
        form.SceneChecks.Single(box => (Guid)box.Tag! == scene.Id).IsChecked = true;
        form.Save();
        Settle(window, waitLonger: true);

        var created = Assert.Single(TimelineService.List(SampleProjects.ProjectId), item => item.Title == "Das Licht geht aus");
        Assert.Equal(new DateTime(1912, 3, 14, 21, 45, 0), created.Start);
        Assert.Equal(120, created.DurationMinutes);
        Assert.Equal(6, created.ColorIndex);
        Assert.NotSame(form, page.Content);
        Assert.Contains("Vorgeschichte", page.View.Lanes);
        Assert.Equal("Vorgeschichte", page.View.LaneOf(created.Id));
        Assert.Equal(created.Id, page.View.SelectedId);
        Assert.Equal(created.Id, page.SelectedId);
        Assert.True(new Rect(page.View.Bounds.Size).Intersects(page.View.ChipBounds(created.Id)!.Value));
        Assert.Equal("7 Ereignisse · 4 Handlungsstränge", page.Count.Text);

        // the linked scene opens in the manuscript
        Assert.True(page.SceneButton.IsVisible);
        page.SceneButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ManuscriptPage>(window.CurrentPage);
        window.Close();
    }

    [AvaloniaFact]
    public void Deleting_asks_first()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        var storm = TimelineService.List(SampleProjects.ProjectId).Single(item => item.Title == "Die Sturmnacht");
        page.Select(storm.Id);
        Settle(window);

        // "Abbrechen" keeps it
        page.DeleteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var dialog = Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows));
        Assert.Equal("Ereignis löschen?", dialog.Title);
        dialog.Close();
        Settle(window);
        Assert.Equal(6, TimelineService.List(SampleProjects.ProjectId).Count);

        // "Löschen" deletes it; the next event of the story is chosen
        page.DeleteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        dialog = Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows));
        DialogButton(dialog, "Löschen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var left = TimelineService.List(SampleProjects.ProjectId);
        Assert.Equal(5, left.Count);
        Assert.DoesNotContain(left, item => item.Id == storm.Id);
        Assert.Null(page.View.LaneOf(storm.Id));
        Assert.Equal("Mara kommt auf Kerrin an", TimelineService.Get(page.SelectedId!.Value)!.Title);
        Assert.Equal("„Die Sturmnacht“ wurde gelöscht.", page.Message.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_project_or_events_the_page_says_what_to_do()
    {
        using var data = new TestData();
        var window = Open();
        window.ShowTimeline();
        Settle(window);
        var page = window.TimelinePage;
        Assert.Null(page.ProjectId);
        Assert.False(page.Tabs.IsVisible);
        Assert.Contains(Texts(page), text => text.StartsWith("Öffne zuerst ein Projekt", StringComparison.Ordinal));
        VisibleButton(page, "Zu den Projekten").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ProjectsPage>(window.CurrentPage);

        var project = ProjectService.Create(new ProjectInput("Leeres Buch"));
        window.OpenProject(project.Id);
        window.ShowTimeline();
        Settle(window);
        Assert.False(page.Tabs.IsVisible);
        Assert.Contains("Noch keine Ereignisse", Texts(page));
        VisibleButton(page, "Neues Ereignis").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Same(page.Form, page.Content);

        // an event made elsewhere (another device, through the cloud) shows at once
        page.ShowList();
        TimelineService.Create(project.Id, new TimelineEventInput("Prolog", new DateTime(1066, 10, 14)));
        Settle(window);
        Assert.True(page.Tabs.IsVisible);
        Assert.Equal([TimelineService.MainTrack], page.View.Lanes);
        Assert.Equal("1 Ereignis · 1 Handlungsstrang", page.Count.Text);

        // a story without times of day shows days, never hours – also in a year long ago
        var (ticks, context) = page.View.AxisLabels();
        Assert.All(ticks, label => Assert.Matches(@"^\d\d\.\d\d\.$", label));
        Assert.Contains("14.10.", ticks);
        Assert.Equal(["Oktober 1066"], context);
        window.Close();
    }

    [AvaloniaFact]
    public void Zooming_changes_the_units_of_the_axis()
    {
        using var data = new TestData();
        var (window, page) = OpenSample();
        var view = page.View;
        var before = view.PixelsPerMinute;
        for (var step = 0; step < 6; step++)
        {
            view.ZoomIn();
        }

        Settle(window);
        Assert.True(view.PixelsPerMinute > before);
        Assert.All(view.AxisLabels().Ticks, label => Assert.Matches(@"^\d\d:\d\d$", label));
        Assert.All(view.AxisLabels().Context, label => Assert.Matches(@"^\d{1,2}\. \p{L}+ \d{4}$", label));

        for (var step = 0; step < 24; step++)
        {
            view.ZoomOut();
        }

        Settle(window);
        Assert.All(view.AxisLabels().Ticks, label => Assert.Matches(@"^\d{1,4}$", label));
        view.FitAll();
        Settle(window);
        Assert.Equal(before, view.PixelsPerMinute, 6);
        window.Close();
    }

    [AvaloniaFact]
    public void The_page_renders_in_light_and_dark_and_in_a_narrow_window()
    {
        using var data = new TestData();
        SampleProjects.Create();
        foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            foreach (var width in new[] { 1360, 1000 })
            {
                var window = Open(width);
                window.OpenProject(SampleProjects.ProjectId);
                window.ShowTimeline();
                Settle(window, waitLonger: true);
                var page = window.TimelinePage;
                Save(window, $"timeline-{width}-{theme}");
                page.Tabs.SelectedIndex = 1;
                Settle(window, waitLonger: true);
                Save(window, $"timeline-list-{width}-{theme}");
                page.ShowEdit(TimelineService.List(SampleProjects.ProjectId)[2].Id);
                Settle(window, waitLonger: true);
                Save(window, $"timeline-form-{width}-{theme}");
                page.Form.Tabs.SelectedIndex = 1;
                Settle(window, waitLonger: true);
                Save(window, $"timeline-form-elements-{width}-{theme}");
                page.Form.Tabs.SelectedIndex = 2;
                Settle(window, waitLonger: true);
                Save(window, $"timeline-form-scenes-{width}-{theme}");
                window.Close();
            }
        }

        Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
    }

    private static (MainWindow Window, TimelinePage Page) OpenSample()
    {
        SampleProjects.Create();
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowTimeline();
        Settle(window, waitLonger: true);
        return (window, window.TimelinePage);
    }

    private static List<TimelinePage.EventRow> Rows(TimelinePage page) => ((IEnumerable<TimelinePage.EventRow>)page.List.ItemsSource!).ToList();

    private static Button DialogButton(Window dialog, string text) =>
        dialog.GetVisualDescendants().OfType<Button>().First(button => button.Content is IconLabel label && label.Text == text);

    private static Button VisibleButton(Control root, string text) =>
        root.GetVisualDescendants().OfType<Button>().First(button => button.IsEffectivelyVisible && button.Content is IconLabel label && label.Text == text);

    private static List<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible).Select(block => block.Text ?? "").ToList();

    private static string? FieldError(Control root, string field) =>
        root.GetVisualDescendants().OfType<MatFormField>().First(candidate => FormErrors.GetField(candidate) == field).Error;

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
}
