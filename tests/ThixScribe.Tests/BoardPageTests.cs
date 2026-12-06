using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;
using ThixScribe.Pages;

namespace ThixScribe.Tests;

/// <summary>
/// The think board driven with the mouse and the keyboard like a user would, rendered headless: the sample's cards and lines are drawn,
/// a double click makes a card, dragging moves one (saved once), the handle and "Verbinden" draw lines, Delete removes a card with its lines,
/// and an archived project shows the business layer's message instead of changing (THIXSCRIBE_SCREENSHOTS keeps the pictures).
/// </summary>
public sealed class BoardPageTests
{
    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("THIXSCRIBE_SCREENSHOTS");

    [AvaloniaFact]
    public void The_sample_board_draws_its_cards_and_lines_in_light_and_dark()
    {
        using var data = new TestData();
        SampleProjects.Create();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        var (window, page) = OpenBoard();
        var board = page.Board;
        Assert.Equal(5, board.CardCount);
        Assert.Equal(4, board.Links.Count);

        // the same window in light, then switched to dark: the board draws itself again in the colours of the theme
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Settle(window);
            Save(window, $"board-sample-{theme}");

            var dark = theme == ThemeVariant.Dark;
            using var frame = Capture(window);
            foreach (var card in board.Cards)
            {
                // the full colour of the card's palette along its top edge
                var bounds = board.BoundsOf(card.Id)!.Value;
                var edge = PixelAt(frame, ToWindow(window, board, new Point(bounds.Center.X, bounds.Y + 2)));
                AssertClose(DataColors.Of(card.ColorIndex, dark), edge, $"top edge of „{card.Text}“");
            }

            var lineColor = ((ISolidColorBrush)window.FindResource(theme, "Mat.TextMuted")!).Color;
            var surface = ((ISolidColorBrush)window.FindResource(theme, "Mat.Bg")!).Color;
            foreach (var link in board.Links)
            {
                // a line runs from the edge of one card to the edge of the other, not from the middles under the cards
                var (start, end) = board.LineOf(link.Id)!.Value;
                var from = board.BoundsOf(link.FromId)!.Value;
                var to = board.BoundsOf(link.ToId)!.Value;
                Assert.False(from.Deflate(2).Contains(start));
                Assert.True(from.Inflate(6).Contains(start));
                Assert.False(to.Deflate(2).Contains(end));
                Assert.True(to.Inflate(6).Contains(end));

                // and it is drawn: a pixel a quarter along it is (antialiased) much nearer the colour of the line than the surface is
                var probe = new Point(start.X + (end.X - start.X) / 4, start.Y + (end.Y - start.Y) / 4);
                var nearest = Around(ToWindow(window, board, probe)).Select(point => PixelAt(frame, point)).MinBy(pixel => Difference(pixel, lineColor));
                Assert.True(Difference(nearest, lineColor) * 2 < Difference(surface, lineColor), $"no line between {from} and {to}: {nearest}");
            }
        }

        window.Close();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    [AvaloniaFact]
    public void An_empty_board_says_how_to_begin_and_the_world_comes_in_through_the_menu()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var other = ProjectService.Create(new ProjectInput("Die Brücke"));
        var window = Open();
        window.OpenProject(other.Id);
        window.ShowBoard();
        Settle(window, waitLonger: true);
        var page = Assert.IsType<BoardPage>(window.CurrentPage);
        var board = page.Board;
        var hint = page.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "Doppelklick auf die Fläche legt eine Karte an.");
        Assert.True(hint.IsEffectivelyVisible);
        Save(window, "board-empty");

        DoubleClick(window, ToWindow(window, board, board.ToWorld(new Point(board.Bounds.Width / 2, board.Bounds.Height / 2))));
        Settle(window);
        window.KeyTextInput("Erste Idee");
        window.KeyPressQwerty(PhysicalKey.Enter, CommandModifier);
        Settle(window);
        Assert.False(hint.IsEffectivelyVisible);
        Assert.Equal("Erste Idee", Assert.Single(BoardService.Cards(other.Id)).Text);

        // the sample: "Element hinzufügen" lists its world; a character becomes a card in its colour, one on the board already is only shown
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowBoard();
        Settle(window, waitLonger: true);
        Assert.Equal(5, board.CardCount);
        var button = page.FindButton("Element hinzufügen");
        button.Flyout!.ShowAt(button);
        Settle(window);
        Save(window, "board-element-menu");
        var items = ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().ToList();
        Assert.Contains(items, item => item.Header as string == "Figuren" && !item.IsEnabled);
        Assert.Contains(items, item => item.Header as string == "Mara Jensen (liegt auf dem Brett)");
        var lene = ElementService.Get(SampleProjects.LeneId)!;
        items.Single(item => item.Header as string == lene.Name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        button.Flyout.Hide();
        Settle(window);
        var card = Assert.Single(BoardService.Cards(SampleProjects.ProjectId), candidate => candidate.ElementId == lene.Id);
        Assert.Equal(lene.ColorIndex, card.ColorIndex);
        Assert.Equal(card.Id, board.SelectedCardId);
        Assert.False(board.IsEditing);

        button.Flyout.ShowAt(button);
        Settle(window);
        ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().Single(item => item.Header as string == $"{lene.Name} (liegt auf dem Brett)")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        button.Flyout.Hide();
        Settle(window);
        Assert.Equal(6, BoardService.Cards(SampleProjects.ProjectId).Count);
        Save(window, "board-element-card");
        window.Close();
    }

    [AvaloniaFact]
    public void A_double_click_on_the_surface_makes_a_card_there_and_edits_its_text()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var (window, page) = OpenBoard();
        var board = page.Board;
        var before = BoardService.Cards(SampleProjects.ProjectId).Select(card => card.Id).ToHashSet();

        var world = EmptySpot(board);
        DoubleClick(window, ToWindow(window, board, world));
        Settle(window);
        var created = Assert.Single(BoardService.Cards(SampleProjects.ProjectId), card => !before.Contains(card.Id));
        Assert.InRange(created.X, world.X - 110, world.X);
        Assert.InRange(created.Y, world.Y - 40, world.Y);
        Assert.True(board.IsEditing);
        Assert.True(board.Editor.IsFocused);
        Assert.Equal(created.Id, board.SelectedCardId);
        Save(window, "board-editing");

        // Ctrl/Cmd+Enter saves the text in place
        window.KeyTextInput("Was weiß Lene?");
        window.KeyPressQwerty(PhysicalKey.Enter, CommandModifier);
        Settle(window);
        Assert.False(board.IsEditing);
        Assert.Equal("Was weiß Lene?", BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == created.Id).Text);
        Assert.Equal(6, board.CardCount);

        // a double click on the card edits it again; Esc leaves the text as it was
        var bounds = board.BoundsOf(created.Id)!.Value;
        DoubleClick(window, ToWindow(window, board, new Point(bounds.X + 30, bounds.Center.Y)));
        Settle(window);
        Assert.True(board.IsEditing);
        window.KeyTextInput(" – und warum schweigt sie?");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.False(board.IsEditing);
        Assert.Equal("Was weiß Lene?", BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == created.Id).Text);

        // "Neue Karte" makes one in the middle of the view; Esc on it while it is still empty takes it away again
        page.FindButton("Neue Karte").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(7, BoardService.Cards(SampleProjects.ProjectId).Count);
        Assert.True(board.IsEditing);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.Equal(6, BoardService.Cards(SampleProjects.ProjectId).Count);
        Assert.Equal(6, board.CardCount);
        window.Close();
    }

    [AvaloniaFact]
    public void Dragging_a_card_moves_it_and_saves_its_place_once()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var (window, page) = OpenBoard();
        var board = page.Board;
        var ole = board.Cards.Single(card => card.ElementId == SampleProjects.OleId);
        var bounds = board.BoundsOf(ole.Id)!.Value;
        var saves = 0;
        void Count(object? sender, DataChange change)
        {
            if (change.Kind == EntityKind.Card)
            {
                saves++;
            }
        }

        DataEvents.Changed += Count;
        try
        {
            var start = ToWindow(window, board, bounds.Center);
            window.MouseDown(start, MouseButton.Left);
            foreach (var step in new[] { 10, 40, 80, 120 })
            {
                window.MouseMove(start + new Vector(step, step / 3.0), RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Equal(0, saves);
            window.MouseUp(start + new Vector(120, 40), MouseButton.Left);
            Settle(window);
            Assert.Equal(1, saves);
        }
        finally
        {
            DataEvents.Changed -= Count;
        }

        var moved = BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == ole.Id);
        Assert.Equal(ole.X + 120, moved.X, 1);
        Assert.Equal(ole.Y + 40, moved.Y, 1);
        Assert.Equal(ole.Id, board.SelectedCardId);

        // the arrow keys nudge the selected card by 10 px
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Settle(window);
        moved = BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == ole.Id);
        Assert.Equal(ole.X + 130, moved.X, 1);
        Assert.Equal(ole.Y + 50, moved.Y, 1);

        // the right edge changes the width
        bounds = board.BoundsOf(ole.Id)!.Value;
        var edge = ToWindow(window, board, new Point(bounds.Right, bounds.Center.Y));
        window.MouseDown(edge, MouseButton.Left);
        window.MouseMove(edge + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(edge + new Vector(60, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(edge + new Vector(60, 0), MouseButton.Left);
        Settle(window);
        Assert.Equal(ole.Width + 60, BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == ole.Id).Width, 1);
        window.Close();
    }

    [AvaloniaFact]
    public void Connecting_two_cards_draws_a_line_and_asks_for_its_label()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var (window, page) = OpenBoard();
        var board = page.Board;
        var question = board.Cards.Single(card => card.Text.StartsWith("Wer hat", StringComparison.Ordinal));
        var ole = board.Cards.Single(card => card.ElementId == SampleProjects.OleId);

        // "Verbinden": one card, then the other
        page.ConnectButton.IsChecked = true;
        Settle(window);
        Assert.True(board.IsConnecting);
        Click(window, ToWindow(window, board, board.BoundsOf(question.Id)!.Value.Center));
        Assert.Equal(question.Id, board.ConnectSourceId);
        window.MouseMove(ToWindow(window, board, board.BoundsOf(ole.Id)!.Value.Center) + new Vector(0, -60));
        Settle(window);
        Save(window, "board-connect-mode");
        Click(window, ToWindow(window, board, board.BoundsOf(ole.Id)!.Value.Center));
        Settle(window);
        var link = Assert.Single(BoardService.Links(SampleProjects.ProjectId), candidate => candidate.FromId == question.Id && candidate.ToId == ole.Id);
        Assert.False(board.IsConnecting);
        Assert.False(page.ConnectButton.IsChecked);
        Assert.Equal(link.Id, board.SelectedLinkId);
        Assert.True(board.IsEditing);
        window.KeyTextInput("weiß es?");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
        Assert.Equal("weiß es?", BoardService.Links(SampleProjects.ProjectId).Single(candidate => candidate.Id == link.Id).Label);

        // the round handle of the selected card, dragged onto another card
        var mara = board.Cards.Single(card => card.ElementId == SampleProjects.MaraId);
        var idea = board.Cards.Single(card => card.Text.StartsWith("Idee", StringComparison.Ordinal));
        var maraBounds = board.BoundsOf(mara.Id)!.Value;
        Click(window, ToWindow(window, board, new Point(maraBounds.X + 40, maraBounds.Center.Y)));
        Assert.Equal(mara.Id, board.SelectedCardId);
        var handle = ToWindow(window, board, new Point(maraBounds.Right + 18, maraBounds.Center.Y));
        var target = ToWindow(window, board, board.BoundsOf(idea.Id)!.Value.Center);
        window.MouseDown(handle, MouseButton.Left);
        window.MouseMove(handle + new Vector(-20, 40), RawInputModifiers.LeftMouseButton);
        window.MouseMove(target, RawInputModifiers.LeftMouseButton);
        Settle(window);
        Save(window, "board-connecting");
        window.MouseUp(target, MouseButton.Left);
        Settle(window);
        Assert.Single(BoardService.Links(SampleProjects.ProjectId), candidate => candidate.FromId == mara.Id && candidate.ToId == idea.Id);
        Assert.True(board.IsEditing);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.Equal(6, board.Links.Count);
        Assert.Equal(6, BoardService.Links(SampleProjects.ProjectId).Count);
        window.Close();
    }

    [AvaloniaFact]
    public void Delete_removes_the_selected_card_with_its_lines_after_asking()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var (window, page) = OpenBoard();
        var board = page.Board;
        var ole = board.Cards.Single(card => card.ElementId == SampleProjects.OleId);
        Assert.Equal(2, board.LinkCountOf(ole.Id));

        Click(window, ToWindow(window, board, board.BoundsOf(ole.Id)!.Value.Center));
        Assert.Equal(ole.Id, board.SelectedCardId);
        Assert.True(page.DeleteButton.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Settle(window);

        // the card has lines: the page asks first
        var dialog = Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>());
        Save(dialog, "board-delete-dialog");
        dialog.FindButton("Löschen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.DoesNotContain(BoardService.Cards(SampleProjects.ProjectId), card => card.Id == ole.Id);
        Assert.Equal(2, BoardService.Links(SampleProjects.ProjectId).Count);
        Assert.DoesNotContain(BoardService.Links(SampleProjects.ProjectId), link => link.FromId == ole.Id || link.ToId == ole.Id);
        Assert.Equal(4, board.CardCount);
        Assert.Null(board.SelectedCardId);
        Assert.False(page.DeleteButton.IsEnabled);

        // a line goes at once (a click on its label selects it)
        var suspicion = board.Links.Single(link => link.Label == "Verdacht");
        var (start, end) = board.LineOf(suspicion.Id)!.Value;
        Click(window, ToWindow(window, board, new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2)));
        Assert.Equal(suspicion.Id, board.SelectedLinkId);
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Settle(window);
        Assert.Empty(window.OwnedWindows);
        Assert.Single(BoardService.Links(SampleProjects.ProjectId));

        // so does a card without lines
        var question = board.Cards.Single(card => card.Text.StartsWith("Wer hat", StringComparison.Ordinal));
        Click(window, ToWindow(window, board, board.BoundsOf(question.Id)!.Value.Center));
        page.DeleteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(3, BoardService.Cards(SampleProjects.ProjectId).Count);
        window.Close();
    }

    [AvaloniaFact]
    public void An_archived_project_shows_the_message_of_the_business_layer_instead_of_changing()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var project = ProjectService.Get(SampleProjects.ProjectId)!;
        ProjectService.Update(project.Id, new ProjectInput(project.Title, project.Subtitle, project.Author, project.Genre, ProjectStatus.Archived,
            project.Description, project.TargetWords, project.DailyGoal, project.Deadline));
        var (window, page) = OpenBoard();
        var board = page.Board;
        Assert.False(page.Message.IsVisible);

        DoubleClick(window, ToWindow(window, board, EmptySpot(board)));
        Settle(window);
        Assert.True(page.Message.IsVisible);
        Assert.Contains("archiviert", page.Message.Text, StringComparison.Ordinal);
        Assert.Equal(5, BoardService.Cards(SampleProjects.ProjectId).Count);
        Assert.False(board.IsEditing);

        // a dragged card goes back to where it is stored
        var ole = board.Cards.Single(card => card.ElementId == SampleProjects.OleId);
        var bounds = board.BoundsOf(ole.Id)!.Value;
        var start = ToWindow(window, board, bounds.Center);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Vector(40, 10), RawInputModifiers.LeftMouseButton);
        window.MouseMove(start + new Vector(90, 30), RawInputModifiers.LeftMouseButton);
        window.MouseUp(start + new Vector(90, 30), MouseButton.Left);
        Settle(window);
        Assert.Equal(ole.X, BoardService.Cards(SampleProjects.ProjectId).Single(card => card.Id == ole.Id).X);
        Assert.Equal(bounds, board.BoundsOf(ole.Id));
        Assert.Contains("archiviert", page.Message.Text, StringComparison.Ordinal);
        Save(window, "board-archived");
        window.Close();
    }

    [AvaloniaFact]
    public void Changes_from_elsewhere_come_in_without_losing_zoom_or_position()
    {
        using var data = new TestData();
        SampleProjects.Create();
        var (window, page) = OpenBoard();
        var board = page.Board;

        // Ctrl/Cmd + wheel zooms around the pointer: the point under it stays
        var pointer = new Point(300, 200);
        var under = board.ToWorld(pointer);
        window.MouseWheel(ToWindow(window, board, under), new Vector(0, 3), CommandModifier);
        Settle(window);
        Assert.True(board.Zoom > 1.2);
        Assert.Equal(pointer.X, board.ToLocal(under).X, 1);
        Assert.Equal(pointer.Y, board.ToLocal(under).Y, 1);
        var zoom = board.Zoom;
        var origin = board.ToLocal(default);

        BoardService.AddCard(SampleProjects.ProjectId, 900, 700, "Aus der Cloud");
        BoardService.Link(board.Cards[0].Id, board.Cards[1].Id, "neu");
        Settle(window);
        Assert.Equal(6, board.CardCount);
        Assert.Contains(board.Links, link => link.Label == "neu");
        Assert.Equal(zoom, board.Zoom);
        Assert.Equal(origin, board.ToLocal(default));

        // the zoom buttons go in steps between 25 and 200 %
        board.ZoomTo(1);
        page.FindButton("Vergrößern").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1.1, board.Zoom, 3);
        for (var press = 0; press < 20; press++)
        {
            page.FindButton("Verkleinern").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        Assert.Equal(BoardCanvas.MinZoom, board.Zoom, 3);
        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_project_the_board_points_to_the_projects()
    {
        using var data = new TestData();
        var window = Open();
        window.ShowBoard();
        Settle(window);
        var page = Assert.IsType<BoardPage>(window.CurrentPage);
        Assert.Null(page.ProjectId);
        Assert.Contains(page.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.StartsWith("Öffne zuerst ein Projekt", StringComparison.Ordinal) == true);
        page.FindButton("Zu den Projekten").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.IsType<ProjectsPage>(window.CurrentPage);
        window.Close();
    }

    private static (MainWindow Window, BoardPage Page) OpenBoard()
    {
        var window = Open();
        window.OpenProject(SampleProjects.ProjectId);
        window.ShowBoard();
        Settle(window, waitLonger: true);
        var page = Assert.IsType<BoardPage>(window.CurrentPage);
        page.Board.ZoomTo(1);
        Settle(window);
        return (window, page);
    }

    /// <summary>A point of the board (board coordinates) in view and far from every card and line.</summary>
    private static Point EmptySpot(BoardCanvas board)
    {
        var size = board.Bounds.Size;
        for (var y = size.Height - 50; y > 40; y -= 20)
        {
            for (var x = size.Width - 60; x > 40; x -= 20)
            {
                var world = board.ToWorld(new Point(x, y));
                var nearCard = board.Cards.Any(card => board.BoundsOf(card.Id)!.Value.Inflate(40).Contains(world));
                var nearLine = board.Links.Any(link => board.LineOf(link.Id) is var (start, end) && DistanceToSegment(world, start, end) < 40);
                if (!nearCard && !nearLine)
                {
                    return world;
                }
            }
        }

        throw new InvalidOperationException("The board has no empty spot.");
    }

    private static double DistanceToSegment(Point point, Point start, Point end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;
        var t = lengthSquared < 0.0001 ? 0 : Math.Clamp(((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared, 0, 1);
        var x = start.X + t * dx - point.X;
        var y = start.Y + t * dy - point.Y;
        return Math.Sqrt(x * x + y * y);
    }

    private static Point ToWindow(Window window, BoardCanvas board, Point world) => board.TranslatePoint(board.ToLocal(world), window)!.Value;

    private static void Click(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
    }

    private static void DoubleClick(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static IEnumerable<Point> Around(Point point)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                yield return new Point(point.X + dx, point.Y + dy);
            }
        }
    }

    private static WriteableBitmap Capture(Window window)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        return frame;
    }

    private static Color PixelAt(WriteableBitmap frame, Point point)
    {
        using var buffer = frame.Lock();
        var x = Math.Clamp((int)point.X, 0, buffer.Size.Width - 1);
        var y = Math.Clamp((int)point.Y, 0, buffer.Size.Height - 1);
        var bytes = BitConverter.GetBytes(Marshal.ReadInt32(buffer.Address, y * buffer.RowBytes + x * 4));
        return buffer.Format == PixelFormat.Rgba8888
            ? Color.FromArgb(bytes[3], bytes[0], bytes[1], bytes[2])
            : Color.FromArgb(bytes[3], bytes[2], bytes[1], bytes[0]);
    }

    private static int Difference(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    private static void AssertClose(Color expected, Color actual, string what) =>
        Assert.True(Difference(expected, actual) <= 24, $"{what}: expected {expected}, drawn {actual}");

    private static RawInputModifiers CommandModifier => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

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

/// <summary>Finding things in the visual tree of the tests.</summary>
internal static class BoardTestExtensions
{
    /// <summary>The button whose label (text, IconLabel or tool tip / automation name) is <paramref name="label"/>.</summary>
    public static Button FindButton(this Visual root, string label) =>
        root.GetVisualDescendants().OfType<Button>().First(button =>
            button.Content is IconLabel icon && icon.Text == label
            || button.Content is string text && text == label
            || Avalonia.Automation.AutomationProperties.GetName(button) == label
            || button.GetVisualDescendants().OfType<IconLabel>().Any(inner => inner.Text == label));
}
