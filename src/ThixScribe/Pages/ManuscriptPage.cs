using Avalonia;
using Avalonia.Controls;
using MatDesktop;

namespace ThixScribe.Pages;

/// <summary>"Manuskript". PLACEHOLDER – replaced by the real page.</summary>
public sealed class ManuscriptPage : UserControl, IProjectPage
{
    public ManuscriptPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        Content = new TextBlock { Text = "Manuskript", Margin = new Thickness(28, 22) }.Themed("MatText.PageTitle");
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;

    public void SaveNow()
    {
    }

    public void OpenScene(Guid sceneId, int? start = null, int length = 0)
    {
    }

    public void SetFocusMode(bool on)
    {
    }
}
