using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;

namespace ThixScribe.Controls;

/// <summary>A row of a <see cref="BarList"/>: the name, the value (bar length), the figure at the right and an optional tooltip.</summary>
public sealed record ListBar(string Label, double Value, string ValueText, string? Tip = null);

/// <summary>
/// Horizontal bars, one per named row (words per chapter, frequent words, readability): the name at the left, the bars aligned on one
/// baseline, square there and rounded at their value, the figure at the right in a column. One series: one colour of the data palette
/// (<see cref="DataColors"/>, by <see cref="ColorIndex"/>), given again when the theme changes. The scale is the largest value or
/// <see cref="Maximum"/> (a fixed scale such as 0–100).
/// </summary>
public sealed class BarList : UserControl
{
    private const double BarHeight = 12;
    private readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
    private readonly List<Border> _bars = [];

    public BarList()
    {
        Content = _grid;
        ActualThemeVariantChanged += (_, _) => Paint();
    }

    /// <summary>The palette index of the bars.</summary>
    public int ColorIndex { get; set; }

    /// <summary>The value of a full bar (null: the largest value).</summary>
    public double? Maximum { get; set; }

    /// <summary>The widest a name may be (longer ones end in …).</summary>
    public double MaxLabelWidth { get; set; } = 180;

    /// <summary>The rows shown.</summary>
    public IReadOnlyList<ListBar> Rows { get; private set; } = [];

    public void Show(IReadOnlyList<ListBar> rows)
    {
        Rows = rows;
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _bars.Clear();
        var maximum = Maximum ?? (rows.Count == 0 ? 1 : Math.Max(1, rows.Max(row => row.Value)));
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock
            {
                Text = row.Label,
                MaxWidth = MaxLabelWidth,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 12, 4),
                FontSize = MatTokens.Type.FsSm,
            }.Use(TextBlock.ForegroundProperty, "Mat.Text");
            var share = Math.Clamp(row.Value / maximum, 0, 1);
            var bar = new Border { Height = BarHeight, CornerRadius = new CornerRadius(0, 4, 4, 0), IsVisible = share > 0 };
            _bars.Add(bar);
            var track = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(share, GridUnitType.Star), new ColumnDefinition(1 - share, GridUnitType.Star) },
                VerticalAlignment = VerticalAlignment.Center,
                Background = null,
                Children = { bar },
            };
            var figure = new TextBlock
            {
                Text = row.ValueText,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12, 4, 0, 4),
                FontSize = MatTokens.Type.FsSm,
            }.Use(TextBlock.ForegroundProperty, "Mat.Text");
            var tip = row.Tip ?? $"{row.Label}: {row.ValueText}";
            foreach (var (control, column) in new (Control, int)[] { (label, 0), (track, 1), (figure, 2) })
            {
                Grid.SetRow(control, index);
                Grid.SetColumn(control, column);
                ToolTip.SetTip(control, tip);
                _grid.Children.Add(control);
            }

            AutomationProperties.SetName(track, tip);
        }

        Paint();
    }

    private void Paint()
    {
        var brush = DataColors.Brush(ColorIndex, ChartPaint.IsDark(this));
        foreach (var bar in _bars)
        {
            bar.Background = brush;
        }
    }
}
