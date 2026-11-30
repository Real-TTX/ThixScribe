using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>"Zeitstrahl": the timeline of the project (events on plot lines, list and visual timeline). PLACEHOLDER – replaced by the real page.</summary>
public sealed class TimelinePage : UserControl, IProjectPage
{
    private readonly TextBlock _title = new() { Text = "Zeitstrahl" };

    public TimelinePage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 20), Children = { _title } };
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;
}
