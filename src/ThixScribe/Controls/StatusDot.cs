using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>
/// The dot of a scene's status (Idee, Rohfassung, Überarbeitet, Fertig): the ordinal ramp of the data palette the goals use for the same
/// statuses (<see cref="ChartPaint.OrdinalStep"/>: light for an idea, dark for a finished scene), in light and dark. The status in words is its
/// tooltip and its name for screen readers – never the colour alone.
/// </summary>
public sealed class StatusDot : Ellipse
{
    /// <summary>The hue of the ramp: the same as the scenes by status on the goals page.</summary>
    public const int ColorIndex = 0;

    private readonly SceneStatus _status;

    public StatusDot(SceneStatus status, double size = 8)
    {
        _status = status;
        Width = Height = size;
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(this, Texts.StatusOf(status));
        Avalonia.Automation.AutomationProperties.SetName(this, Texts.StatusOf(status));
        AttachedToVisualTree += (_, _) => Paint();
        ActualThemeVariantChanged += (_, _) => Paint();
    }

    private void Paint() => Fill = ChartPaint.OrdinalStep(this, ColorIndex, (int)_status, Enum.GetValues<SceneStatus>().Length);
}
