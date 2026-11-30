namespace ThixScribe.Core.Models;

/// <summary>Where a project stands.</summary>
public enum ProjectStatus
{
    Planning = 0,
    Writing = 1,
    Revising = 2,
    Editing = 3,
    Finished = 4,

    /// <summary>Put away: shown, exported and analysed, but not changed any more (the business layer refuses every change).</summary>
    Archived = 5,
}

/// <summary>A book (novel, story, non-fiction …): its manuscript, its world, its timeline, its board and its goals.</summary>
public sealed record Project : ScribeEntity
{
    public string Title { get; init; } = "";

    public string Subtitle { get; init; } = "";

    /// <summary>The name on the title page (also a pen name).</summary>
    public string Author { get; init; } = "";

    public string Genre { get; init; } = "";

    public ProjectStatus Status { get; init; } = ProjectStatus.Planning;

    /// <summary>The blurb / description of the book.</summary>
    public string Description { get; init; } = "";

    /// <summary>The words the manuscript should have (0 = no goal).</summary>
    public int TargetWords { get; init; }

    /// <summary>The words per day the author wants to write (0 = no daily goal).</summary>
    public int DailyGoal { get; init; }

    /// <summary>The day the manuscript is due (null = none).</summary>
    public DateOnly? Deadline { get; init; }

    /// <summary>The structure the project started with (ProjectTemplates); informational.</summary>
    public string Template { get; init; } = "";

    public bool IsArchived => Status == ProjectStatus.Archived;
}

/// <summary>What the project form sends (create or change).</summary>
public sealed record ProjectInput(
    string Title,
    string Subtitle = "",
    string Author = "",
    string Genre = "",
    ProjectStatus Status = ProjectStatus.Planning,
    string Description = "",
    int TargetWords = 0,
    int DailyGoal = 0,
    DateOnly? Deadline = null);
