using Avalonia;
using Avalonia.Controls;
using MatDesktop;

namespace ThixScribe.Pages;

/// <summary>"Exportieren". PLACEHOLDER – replaced by the real page.</summary>
public sealed class ExportPage : UserControl, IProjectPage
{
    public ExportPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        Content = new TextBlock { Text = "Exportieren", Margin = new Thickness(28, 22) }.Themed("MatText.PageTitle");
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;
}
