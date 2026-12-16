using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>
/// The choice of a colour of the data palette (<see cref="DataPalette"/>): a row of round swatches, each with its name as tool tip and for
/// screen readers; the chosen one has a ring and a tick (never the colour alone). Follows light and dark.
/// </summary>
public sealed class PaletteSwatches : WrapPanel
{
    private const double DotSize = 26;
    private readonly List<Swatch> _swatches = [];
    private int _selectedIndex;

    public PaletteSwatches()
    {
        Orientation = Orientation.Horizontal;
        foreach (var color in DataPalette.Colors)
        {
            var ring = new Border
            {
                Width = DotSize + 8,
                Height = DotSize + 8,
                CornerRadius = new CornerRadius((DotSize + 8) / 2),
                BorderThickness = new Thickness(2),
                IsVisible = false,
            }.Use(Border.BorderBrushProperty, "Mat.Text");
            var check = new MatIcon { Icon = "check", Size = 14, StrokeWidth = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            var dot = new Border { Width = DotSize, Height = DotSize, CornerRadius = new CornerRadius(DotSize / 2), Child = check };
            var button = new Button
            {
                Width = DotSize + 12,
                Height = DotSize + 12,
                MinHeight = 0,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius((DotSize + 12) / 2),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Panel { Children = { ring, dot } },
            }.Themed("MatButton.Ghost");
            AutomationProperties.SetName(button, color.Name);
            ToolTip.SetTip(button, color.Name);
            var index = color.Index;
            button.Click += (_, _) => SelectedIndex = index;
            _swatches.Add(new Swatch(button, ring, dot, check));
            Children.Add(button);
        }

        ActualThemeVariantChanged += (_, _) => Apply();
        Apply();
    }

    /// <summary>Another colour was chosen (by the user).</summary>
    public event EventHandler<int>? SelectionChanged;

    /// <summary>The index of the chosen colour in the palette (0..7).</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var index = Math.Clamp(value, 0, _swatches.Count - 1);
            if (index == _selectedIndex)
            {
                return;
            }

            _selectedIndex = index;
            Apply();
            SelectionChanged?.Invoke(this, index);
        }
    }

    /// <summary>The swatches in the order of the palette (tests).</summary>
    public IReadOnlyList<Button> Buttons => _swatches.Select(swatch => swatch.Button).ToList();

    private void Apply()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        for (var index = 0; index < _swatches.Count; index++)
        {
            var swatch = _swatches[index];
            var chosen = index == _selectedIndex;
            swatch.Dot.Background = DataColors.Brush(index, dark);
            swatch.Check.Foreground = DataColors.LabelOnFill(dark);
            swatch.Check.IsVisible = chosen;
            swatch.Ring.IsVisible = chosen;
            AutomationProperties.SetItemStatus(swatch.Button, chosen ? T("gewählt", "selected") : "");
        }
    }

    private sealed record Swatch(Button Button, Border Ring, Border Dot, MatIcon Check);
}
