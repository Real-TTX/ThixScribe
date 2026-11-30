namespace ThixScribe.Core.Models;

/// <summary>
/// An event on the timeline of the story: when it happens in the story (a date, with a time when <see cref="HasTime"/>), on which plot
/// line (<see cref="Track"/>), who takes part, which scenes tell it.
/// </summary>
public sealed record TimelineEvent : ScribeEntity
{
    public string Title { get; init; } = "";

    /// <summary>When it happens in the story (local, without a time zone).</summary>
    public DateTime Start { get; init; }

    public bool HasTime { get; init; }

    /// <summary>How long it lasts in minutes (0 = a moment).</summary>
    public int DurationMinutes { get; init; }

    /// <summary>The plot line ("Haupthandlung", "Rückblende" …); empty = the main one.</summary>
    public string Track { get; init; } = "";

    public string Description { get; init; } = "";

    public IReadOnlyList<Guid> ElementIds { get; init; } = [];

    public IReadOnlyList<Guid> SceneIds { get; init; } = [];

    public int ColorIndex { get; init; }
}

/// <summary>What the event form sends.</summary>
public sealed record TimelineEventInput(
    string Title,
    DateTime Start,
    bool HasTime = false,
    int DurationMinutes = 0,
    string Track = "",
    string Description = "",
    IReadOnlyList<Guid>? ElementIds = null,
    IReadOnlyList<Guid>? SceneIds = null,
    int ColorIndex = 0);

/// <summary>A card on the think board: a thought, a question, a plot idea – where it lies and in which colour.</summary>
public sealed record BoardCard : ScribeEntity
{
    public string Text { get; init; } = "";

    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; } = 200;

    public int ColorIndex { get; init; }

    /// <summary>The element the card stands for (a character, a place …), or null.</summary>
    public Guid? ElementId { get; init; }
}

/// <summary>A line between two cards of the board, with an optional word on it ("liebt", "verrät", "führt zu").</summary>
public sealed record BoardLink : ScribeEntity
{
    public Guid FromId { get; init; }

    public Guid ToId { get; init; }

    public string Label { get; init; } = "";
}

/// <summary>
/// What one device wrote on one day for one project (net words: written minus deleted). Every device keeps its own row, so two computers
/// on the same day never overwrite each other; the statistics add them up.
/// </summary>
public sealed record WritingDay : ScribeEntity
{
    public DateOnly Date { get; init; }

    public string DeviceName { get; init; } = "";

    public int Words { get; init; }

    /// <summary>Minutes with the manuscript open and typing (a minute counts when there was input in it).</summary>
    public int Minutes { get; init; }
}
