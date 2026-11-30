using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>"Denkbrett": the think board of the project (cards and lines on a large surface). PLACEHOLDER – replaced by the real page.</summary>
public sealed class BoardPage : UserControl, IProjectPage
{
    private readonly TextBlock _title = new() { Text = "Denkbrett" };

    public BoardPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 20), Children = { _title } };
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;
}
