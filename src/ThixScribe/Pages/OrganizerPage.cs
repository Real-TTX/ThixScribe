using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>"Figuren & Welt": characters, places, items, groups and notes of the project (list with toolbar, form with tabs per kind). PLACEHOLDER – replaced by the real page.</summary>
public sealed class OrganizerPage : UserControl, IProjectPage
{
    private readonly TextBlock _title = new() { Text = "Figuren & Welt" };

    public OrganizerPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 20), Children = { _title } };
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;

    /// <summary>Shows one element (its form).</summary>
    public void ShowElement(Guid elementId)
    {
    }

    /// <summary>Shows the list filtered to one kind.</summary>
    public void ShowKind(ElementKind kind)
    {
    }
}
