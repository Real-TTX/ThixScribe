namespace ThixScribe.Core.Models;

/// <summary>How far a scene is.</summary>
public enum SceneStatus
{
    Idea = 0,
    Draft = 1,
    Revised = 2,
    Final = 3,
}

/// <summary>A chapter of the manuscript: a title and its scenes (ordered by <see cref="SortOrder"/>).</summary>
public sealed record Chapter : ScribeEntity
{
    public string Title { get; init; } = "";

    public double SortOrder { get; init; }

    /// <summary>What happens in the chapter (planning).</summary>
    public string Synopsis { get; init; } = "";
}

/// <summary>
/// A scene: the text the author writes (light Markdown: *kursiv*, **fett**, a line "***" separates), and what the author knows about it –
/// status, point of view, the characters and the place, the story time, a synopsis and notes.
/// </summary>
public sealed record Scene : ScribeEntity
{
    public Guid ChapterId { get; init; }

    public string Title { get; init; } = "";

    public double SortOrder { get; init; }

    public string Text { get; init; } = "";

    /// <summary>The words of <see cref="Text"/> (kept with the text, lists do not count again).</summary>
    public int WordCount { get; init; }

    public SceneStatus Status { get; init; } = SceneStatus.Idea;

    /// <summary>The point-of-view character (a <see cref="StoryElement"/> of kind Character), or null.</summary>
    public Guid? PovId { get; init; }

    /// <summary>The characters who appear.</summary>
    public IReadOnlyList<Guid> CharacterIds { get; init; } = [];

    /// <summary>Where it plays (a StoryElement of kind Place), or null.</summary>
    public Guid? PlaceId { get; init; }

    /// <summary>When it plays in the story, free text ("Tag 3, abends", "14. März 1912").</summary>
    public string StoryTime { get; init; } = "";

    /// <summary>The plot line the scene carries ("Haupthandlung", "Liebesgeschichte" …); empty = the main one.</summary>
    public string PlotLine { get; init; } = "";

    public string Synopsis { get; init; } = "";

    public string Notes { get; init; } = "";

    /// <summary>The words this scene should have (0 = none).</summary>
    public int TargetWords { get; init; }
}

/// <summary>What the scene inspector sends (everything but the text).</summary>
public sealed record SceneDetails(
    string Title,
    SceneStatus Status = SceneStatus.Idea,
    Guid? PovId = null,
    IReadOnlyList<Guid>? CharacterIds = null,
    Guid? PlaceId = null,
    string StoryTime = "",
    string PlotLine = "",
    string Synopsis = "",
    string Notes = "",
    int TargetWords = 0);

/// <summary>What saving the text of a scene did.</summary>
public sealed record SceneSaveResult(Scene Scene, int WordDelta, Scene? ConflictCopy = null);
