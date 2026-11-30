using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>"Ziele": the goals and the statistics of the project (words per day, streak, deadline). PLACEHOLDER – replaced by the real page.</summary>
public sealed class GoalsPage : UserControl, IProjectPage
{
    private readonly TextBlock _title = new() { Text = "Ziele" };

    public GoalsPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 20), Children = { _title } };
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;
}
