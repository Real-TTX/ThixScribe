using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixScribe.Core.Models;

namespace ThixScribe.Pages;

/// <summary>"Analyse": the style analysis of the manuscript (numbers, findings, frequent words). PLACEHOLDER – replaced by the real page.</summary>
public sealed class AnalysisPage : UserControl, IProjectPage
{
    private readonly TextBlock _title = new() { Text = "Analyse" };

    public AnalysisPage()
    {
        this.Use(BackgroundProperty, "Mat.Surface");
        _title.Themed("MatText.PageTitle");
        Content = new StackPanel { Margin = new Thickness(28, 22, 28, 20), Children = { _title } };
    }

    public Guid? ProjectId { get; private set; }

    public void ShowProject(Guid? projectId) => ProjectId = projectId;
}
