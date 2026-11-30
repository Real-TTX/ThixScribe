using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using MatDesktop;
using ThixScribe.Controls;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;
using ThixScribe.Dialogs;

namespace ThixScribe.Pages;

/// <summary>
/// "Denkbrett": the think board of the open project – thoughts, questions and the characters, places … of its world as cards on a large
/// surface, lines between them (<see cref="BoardCanvas"/>). The toolbar above it: Neue Karte, Verbinden, Element hinzufügen, the colour of the
/// selected card … Löschen; at the right the zoom. The business layer checks every change; its message shows in the InfoBar. Changes from
/// elsewhere (the cloud, the world) come in through <see cref="DataEvents"/> without losing zoom or position.
/// </summary>
public sealed class BoardPage : UserControl, IProjectPage
{
    private readonly BoardCanvas _canvas = new();
    private readonly InfoBar _message = new();
    private readonly Button _newButton = new();
    private readonly ToggleButton _connectButton = new();
    private readonly Button _elementButton = new();
    private readonly MenuFlyout _elementMenu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
    private readonly StackPanel _colors = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
    private readonly List<Swatch> _swatches = [];
    private readonly Button _deleteButton = new();
    private readonly Button _zoomOutButton = new();
    private readonly Button _zoomResetButton = new();
    private readonly TextBlock _zoomText = new();
    private readonly Button _zoomInButton = new();
    private readonly Button _fitButton = new();
    private readonly StackPanel _emptyState = new();
    private readonly TextBlock _gestureHint = new();
    private readonly StackPanel _modeHint = new();
    private readonly TextBlock _modeHintText = new();
    private readonly Control _boardView;
    private readonly Control _noProjectView;
    private int _refreshPosted;
    private bool _updatingToolbar;

    public BoardPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _canvas.SelectionChanged += (_, _) => UpdateToolbar();
        _canvas.ContentChanged += (_, _) => UpdateToolbar();
        _canvas.ConnectingChanged += (_, _) => UpdateToolbar();
        _canvas.ZoomChanged += (_, _) => UpdateZoom();
        _canvas.Saved += (_, _) => _message.Hide();
        _canvas.Failed += (_, message) => _message.Show(message, InfoSeverity.Error);
        _canvas.DeleteRequested += async (_, _) => await DeleteSelectionAsync();
        ActualThemeVariantChanged += (_, _) => UpdateSwatchColors();
        _boardView = BuildBoard();
        _noProjectView = BuildNoProject();
        Content = _noProjectView;
    }

    public Guid? ProjectId { get; private set; }

    /// <summary>The surface with the cards (tests).</summary>
    public BoardCanvas Board => _canvas;

    public InfoBar Message => _message;

    public ToggleButton ConnectButton => _connectButton;

    public Button DeleteButton => _deleteButton;

    public void ShowProject(Guid? projectId)
    {
        if (projectId != ProjectId)
        {
            _message.Hide();
        }

        ProjectId = projectId;
        Content = projectId is null ? _noProjectView : _boardView;
        _canvas.Show(projectId);
        UpdateToolbar();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DataEvents.Changed += OnDataChanged;
        UpdateSwatchColors();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DataEvents.Changed -= OnDataChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private Control BuildBoard()
    {
        _newButton.Content = new IconLabel { Icon = "plus", Text = "Neue Karte" };
        _newButton.Themed("MatButton.Primary");
        ToolTip.SetTip(_newButton, "Eine Karte in der Mitte der Ansicht anlegen");
        _newButton.Click += (_, _) => _canvas.AddCardInView();

        _connectButton.Content = new IconLabel { Icon = "link", Text = "Verbinden" };
        if (Application.Current?.TryGetResource(typeof(Button), null, out var buttonTheme) == true && buttonTheme is ControlTheme theme)
        {
            _connectButton.Theme = theme;
        }

        ToolTip.SetTip(_connectButton, "Zwei Karten mit einer Linie verbinden: erst die eine, dann die andere anklicken");
        _connectButton.IsCheckedChanged += (_, _) => OnConnectToggled();

        _elementButton.Content = new IconLabel { Icon = "users", Text = "Element hinzufügen" };
        ToolTip.SetTip(_elementButton, "Eine Figur, einen Ort, einen Gegenstand … der Welt als Karte dazulegen");
        _elementButton.Flyout = _elementMenu;
        _elementMenu.Opening += (_, _) => BuildElementMenu();

        foreach (var color in DataPalette.Colors)
        {
            AddSwatch(color);
        }

        _deleteButton.Content = new IconLabel { Icon = "trash", Text = "Löschen" };
        _deleteButton.Themed("MatButton.Danger");
        ToolTip.SetTip(_deleteButton, "Die ausgewählte Karte (mit ihren Linien) oder Linie löschen – Entf");
        ActionBar.SetSeparated(_deleteButton, true);
        _deleteButton.Click += async (_, _) => await DeleteSelectionAsync();

        var actions = new ActionBar { Children = { _newButton, _connectButton, _elementButton, _colors, _deleteButton } };
        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
        toolbar.Children.Add(actions);
        var zoom = BuildZoom();
        Grid.SetColumn(zoom, 1);
        toolbar.Children.Add(zoom);

        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = new Panel { Children = { _canvas, BuildEmptyState() } },
        };
        frame.Use(Border.BackgroundProperty, "Mat.Bg");
        frame.Use(Border.BorderBrushProperty, "Mat.Border");
        frame.Use(Border.CornerRadiusProperty, "Mat.RadiusLg");

        // the gestures; while connecting the instruction of that mode takes their place (they keep their room, so the board does not jump)
        var command = Ui.CommandKey.Name;
        _gestureHint.Text = $"Doppelklick auf die Fläche: neue Karte · auf eine Karte: Text bearbeiten ({command}+Enter speichert, Esc verwirft) · Karte ziehen: " +
                            $"verschieben · rechte Kante: Breite · runder Griff: verbinden · Fläche ziehen, Mausrad: Ansicht · {command}+Mausrad: Zoom · Pfeiltasten: rücken · Entf: löschen";
        _gestureHint.TextWrapping = TextWrapping.Wrap;
        _gestureHint.FontSize = MatTokens.Type.FsXs;
        _gestureHint.Themed("MatText.Muted");
        var hint = new Panel { Margin = new Thickness(0, 8, 0, 0), Children = { _gestureHint, BuildModeHint() } };

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 20) };
        page.Children.Add(new TextBlock { Text = "Denkbrett", Margin = new Thickness(0, 0, 0, 4) }.Themed("MatText.PageTitle"));
        var intro = new TextBlock
        {
            Text = "Ein Brett für Gedanken: Ideen, Fragen und offene Fäden als Karten, Linien zeigen, was zusammenhängt. Figuren, Orte und Gegenstände der Welt lassen sich dazulegen.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left,
        }.Themed("MatText.Muted");
        Grid.SetRow(intro, 1);
        page.Children.Add(intro);
        Grid.SetRow(toolbar, 2);
        page.Children.Add(toolbar);
        Grid.SetRow(_message, 3);
        page.Children.Add(_message);
        Grid.SetRow(frame, 4);
        page.Children.Add(frame);
        Grid.SetRow(hint, 5);
        page.Children.Add(hint);
        return page;
    }

    private Control BuildZoom()
    {
        _zoomOutButton.Content = new MatIcon { Icon = "zoom-out", Size = 18 };
        _zoomOutButton.Themed("MatButton.Icon");
        ToolTip.SetTip(_zoomOutButton, "Verkleinern");
        AutomationProperties.SetName(_zoomOutButton, "Verkleinern");
        _zoomOutButton.Click += (_, _) => _canvas.ZoomOut();

        _zoomText.Text = "100 %";
        _zoomText.TextAlignment = TextAlignment.Center;
        _zoomResetButton.Content = _zoomText;
        _zoomResetButton.Themed("MatButton.Ghost");
        _zoomResetButton.MinWidth = 52;
        _zoomResetButton.Padding = new Thickness(6, 0);
        ToolTip.SetTip(_zoomResetButton, "Auf 100 % zurücksetzen");
        AutomationProperties.SetName(_zoomResetButton, "Zoom auf 100 %");
        _zoomResetButton.Click += (_, _) => _canvas.ZoomTo(1);

        _zoomInButton.Content = new MatIcon { Icon = "zoom-in", Size = 18 };
        _zoomInButton.Themed("MatButton.Icon");
        ToolTip.SetTip(_zoomInButton, "Vergrößern");
        AutomationProperties.SetName(_zoomInButton, "Vergrößern");
        _zoomInButton.Click += (_, _) => _canvas.ZoomIn();

        _fitButton.Content = "Einpassen";
        _fitButton.Margin = new Thickness(6, 0, 0, 0);
        ToolTip.SetTip(_fitButton, "Alle Karten in die Ansicht holen");
        _fitButton.Click += (_, _) => _canvas.FitToCards();

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(12, 0, 0, 0),
            Children = { _zoomOutButton, _zoomResetButton, _zoomInButton, _fitButton },
        };
    }

    private void AddSwatch(PaletteColor color)
    {
        var fill = new Ellipse { Width = 14, Height = 14 };
        var ring = new Ellipse { Width = 21, Height = 21, StrokeThickness = 2, IsVisible = false }.Use(Shape.StrokeProperty, "Mat.Text");
        var button = new Button
        {
            Width = 22,
            Content = new Panel { Children = { ring, fill } },
        }.Themed("MatButton.Icon");
        ToolTip.SetTip(button, color.Name);
        AutomationProperties.SetName(button, $"Farbe {color.Name}");
        button.Click += (_, _) => _canvas.SetColor(color.Index);
        _swatches.Add(new Swatch(color.Index, fill, ring));
        _colors.Children.Add(button);
    }

    private Control BuildEmptyState()
    {
        _emptyState.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyState.VerticalAlignment = VerticalAlignment.Center;
        _emptyState.Spacing = 6;
        _emptyState.IsHitTestVisible = false;
        _emptyState.Children.Add(new MatIcon { Icon = "layers", Size = 32, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) }
            .Use(MatIcon.ForegroundProperty, "Mat.TextFaint"));
        _emptyState.Children.Add(new TextBlock { Text = "Noch keine Karten", FontSize = MatTokens.Type.FsLg, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        _emptyState.Children.Add(new TextBlock { Text = "Doppelklick auf die Fläche legt eine Karte an.", HorizontalAlignment = HorizontalAlignment.Center }.Themed("MatText.Muted"));
        _emptyState.Children.Add(new TextBlock { Text = "Figuren, Orte und Gegenstände kommen über „Element hinzufügen“ dazu.", HorizontalAlignment = HorizontalAlignment.Center }
            .Themed("MatText.Muted"));
        return _emptyState;
    }

    private Control BuildModeHint()
    {
        _modeHint.Orientation = Orientation.Horizontal;
        _modeHint.Spacing = 8;
        _modeHint.VerticalAlignment = VerticalAlignment.Top;
        _modeHint.IsVisible = false;
        _modeHintText.FontSize = MatTokens.Type.FsSm;
        _modeHintText.FontWeight = FontWeight.SemiBold;
        _modeHintText.Use(TextBlock.ForegroundProperty, "Mat.AccentText");
        _modeHint.Children.Add(new MatIcon { Icon = "link", Size = 16 }.Use(MatIcon.ForegroundProperty, "Mat.AccentText"));
        _modeHint.Children.Add(_modeHintText);
        return _modeHint;
    }

    private Control BuildNoProject()
    {
        var open = new Button { Content = new IconLabel { Icon = "book", Text = "Zu den Projekten" } }.Themed("MatButton.Primary");
        open.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowProjects();
        return new StackPanel
        {
            Margin = new Thickness(28, 22, 28, 20),
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Denkbrett" }.Themed("MatText.PageTitle"),
                new TextBlock
                {
                    Text = "Öffne zuerst ein Projekt – das Denkbrett mit seinen Karten und Linien gehört zum geöffneten Projekt.",
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 860,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 14),
                }.Themed("MatText.Muted"),
                new ActionBar { Children = { open } },
            },
        };
    }

    /// <summary>The project's characters, places, items … (by kind); an element that lies on the board already is shown there instead.</summary>
    private void BuildElementMenu()
    {
        _elementMenu.Items.Clear();
        if (ProjectId is not { } projectId)
        {
            return;
        }

        var elements = ElementService.List(projectId);
        if (elements.Count == 0)
        {
            _elementMenu.Items.Add(new MenuItem { Header = "Noch keine Figuren, Orte oder Gegenstände", IsEnabled = false });
            var organizer = new MenuItem { Header = "Figuren & Welt öffnen", Icon = new MatIcon { Icon = "users" } };
            organizer.Click += (_, _) => (Ui.WindowOf(this) as MainWindow)?.ShowOrganizer();
            _elementMenu.Items.Add(organizer);
            return;
        }

        var onBoard = _canvas.Cards.Where(card => card.ElementId is not null).Select(card => card.ElementId!.Value).ToHashSet();
        foreach (var kind in elements.GroupBy(element => element.Kind).OrderBy(group => group.Key))
        {
            if (_elementMenu.Items.Count > 0)
            {
                _elementMenu.Items.Add(new Separator());
            }

            _elementMenu.Items.Add(new MenuItem { Header = ElementFields.PluralOf(kind.Key), IsEnabled = false });
            foreach (var element in kind)
            {
                var item = new MenuItem
                {
                    Header = onBoard.Contains(element.Id) ? $"{element.Name} (liegt auf dem Brett)" : element.Name,
                    Icon = new MatIcon { Icon = ElementFields.IconOf(element.Kind) },
                };
                item.Click += (_, _) => _canvas.AddElementCard(element);
                _elementMenu.Items.Add(item);
            }
        }
    }

    private void OnConnectToggled()
    {
        if (_connectButton.IsChecked == true)
        {
            _connectButton.Use(BackgroundProperty, "Mat.AccentSoftStrong");
            _connectButton.Use(BorderBrushProperty, "Mat.Accent");
            _connectButton.Use(ForegroundProperty, "Mat.AccentText");
        }
        else
        {
            _connectButton.ClearValue(BackgroundProperty);
            _connectButton.ClearValue(BorderBrushProperty);
            _connectButton.ClearValue(ForegroundProperty);
        }

        if (!_updatingToolbar)
        {
            _canvas.IsConnecting = _connectButton.IsChecked == true;
            _canvas.Focus();
        }
    }

    private void UpdateToolbar()
    {
        _updatingToolbar = true;
        try
        {
            var card = _canvas.SelectedCard;
            _deleteButton.IsEnabled = card is not null || _canvas.SelectedLinkId is not null;
            _colors.IsEnabled = card is not null;
            foreach (var swatch in _swatches)
            {
                swatch.Ring.IsVisible = card?.ColorIndex == swatch.Index;
            }

            _connectButton.IsChecked = _canvas.IsConnecting;
            _emptyState.IsVisible = _canvas.CardCount == 0;
            _modeHint.IsVisible = _canvas.IsConnecting;
            _gestureHint.Opacity = _canvas.IsConnecting ? 0 : 1;
            _modeHintText.Text = _canvas.ConnectSourceId is null
                ? "Verbinden: Klicke die Karte an, von der die Linie ausgeht. Esc bricht ab."
                : "Verbinden: Jetzt die Karte anklicken, zu der die Linie führen soll. Esc bricht ab.";
            UpdateZoom();
        }
        finally
        {
            _updatingToolbar = false;
        }
    }

    private void UpdateZoom()
    {
        _zoomText.Text = $"{Math.Round(_canvas.Zoom * 100)} %";
        _zoomOutButton.IsEnabled = _canvas.Zoom > BoardCanvas.MinZoom + 0.001;
        _zoomInButton.IsEnabled = _canvas.Zoom < BoardCanvas.MaxZoom - 0.001;
    }

    private void UpdateSwatchColors()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        foreach (var swatch in _swatches)
        {
            swatch.Fill.Fill = DataColors.Brush(swatch.Index, dark);
        }
    }

    /// <summary>Deletes the selected line, or the selected card with its lines – asking first when it has any.</summary>
    private async Task DeleteSelectionAsync()
    {
        if (_canvas.SelectedLinkId is { } linkId)
        {
            Change(() => BoardService.Unlink(linkId));
            return;
        }

        if (_canvas.SelectedCard is not { } card)
        {
            return;
        }

        var lines = _canvas.LinkCountOf(card.Id);
        if (lines > 0)
        {
            var others = lines == 1 ? "einer anderen Karte" : $"{lines} anderen Karten";
            var confirmed = await ConfirmDialog.AskAsync(Ui.WindowOf(this), "Karte löschen?",
                $"„{_canvas.TitleOf(card)}“ ist mit {others} verbunden. Die Karte wird mit {(lines == 1 ? "ihrer Linie" : "ihren Linien")} gelöscht.",
                "Löschen", isDestructive: true);
            if (!confirmed)
            {
                return;
            }
        }

        Change(() => BoardService.DeleteCard(card.Id));
    }

    private void Change(Action change)
    {
        try
        {
            change();
            _message.Hide();
            _canvas.Reload();
            _canvas.Focus();
        }
        catch (BusinessException exception)
        {
            _message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    /// <summary>Cards, lines and elements of the open project changed (here or from the cloud): load again once, on the UI thread.</summary>
    private void OnDataChanged(object? sender, DataChange change)
    {
        if (change.Kind is not (EntityKind.Card or EntityKind.Link or EntityKind.Element) || change.ProjectId != ProjectId)
        {
            return;
        }

        if (Interlocked.Exchange(ref _refreshPosted, 1) == 1)
        {
            return;
        }

        Ui.Post(() =>
        {
            Interlocked.Exchange(ref _refreshPosted, 0);
            if (ProjectId is not null)
            {
                _canvas.Reload();
            }
        });
    }

    private sealed record Swatch(int Index, Ellipse Fill, Ellipse Ring);
}
