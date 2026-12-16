using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business.Export;

/// <summary>The file formats of the export.</summary>
public enum ExportFormat
{
    Docx,
    Pdf,
    Epub,
    Markdown,
    Text,
    Html,
}

/// <summary>How the pages of a PDF or DOCX look.</summary>
public enum PageLayout
{
    /// <summary>Normseite: Courier 12 pt, 30 lines of at most 60 characters, wide margins – what publishers and agencies ask for.</summary>
    StandardManuscript,

    /// <summary>A book page: a serif face, justified, indented paragraphs.</summary>
    Book,
}

/// <summary>What the export writes.</summary>
public sealed record ExportOptions
{
    public ExportFormat Format { get; init; } = ExportFormat.Docx;

    public PageLayout Layout { get; init; } = PageLayout.StandardManuscript;

    public bool IncludeTitlePage { get; init; } = true;

    /// <summary>"Kapitel 1: Titel" instead of the title alone.</summary>
    public bool NumberChapters { get; init; } = true;

    /// <summary>The titles of the scenes as small headings (otherwise scenes are separated by "* * *").</summary>
    public bool IncludeSceneTitles { get; init; }

    /// <summary>Only the scenes with at least this status (Idea = all).</summary>
    public SceneStatus MinimumStatus { get; init; } = SceneStatus.Idea;

    /// <summary>Only these chapters (null = all).</summary>
    public IReadOnlyList<Guid>? ChapterIds { get; init; }
}

/// <summary>A paragraph of the export: its runs, and whether it is a separator between parts of a scene.</summary>
public sealed record ExportParagraph(IReadOnlyList<TextRun> Runs, bool IsSeparator = false)
{
    public string PlainText => string.Concat(Runs.Select(run => run.Text));
}

/// <summary>A scene of the export (its title is used only when the options ask for it).</summary>
public sealed record ExportScene(string Title, IReadOnlyList<ExportParagraph> Paragraphs);

public sealed record ExportChapter(string Heading, IReadOnlyList<ExportScene> Scenes);

/// <summary>The manuscript as the writers see it: title page data and chapters with scenes made of paragraphs with runs.</summary>
public sealed record ManuscriptDocument(string Title, string Subtitle, string Author, string Genre, int Words, IReadOnlyList<ExportChapter> Chapters, ExportOptions Options)
{
    /// <summary>Builds the document of a project with the options (the chapters and scenes they choose).</summary>
    public static ManuscriptDocument From(Project project, IReadOnlyList<ChapterOutline> outline, ExportOptions options)
    {
        var chapters = new List<ExportChapter>();
        var number = 0;
        var words = 0;
        foreach (var chapter in outline)
        {
            if (options.ChapterIds is { } chosen && !chosen.Contains(chapter.Chapter.Id))
            {
                continue;
            }

            var scenes = chapter.Scenes.Where(scene => scene.Status >= options.MinimumStatus).ToList();
            number++;
            var heading = options.NumberChapters ? $"Kapitel {number}: {chapter.Chapter.Title}" : chapter.Chapter.Title;
            chapters.Add(new ExportChapter(heading, scenes.Select(scene => new ExportScene(scene.Title, Paragraphs(scene.Text))).ToList()));
            words += scenes.Sum(scene => scene.WordCount);
        }

        return new ManuscriptDocument(project.Title, project.Subtitle, project.Author, project.Genre, words, chapters, options);
    }

    /// <summary>The paragraphs of a text: one per line that is not empty, a separator line becomes a separator.</summary>
    public static List<ExportParagraph> Paragraphs(string text)
    {
        var paragraphs = new List<ExportParagraph>();
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (TextStatistics.IsSeparator(line))
            {
                paragraphs.Add(new ExportParagraph([], IsSeparator: true));
                continue;
            }

            if (line.Trim().Length == 0)
            {
                continue;
            }

            paragraphs.Add(new ExportParagraph(TextStatistics.Runs(line.Trim())));
        }

        return paragraphs;
    }

    /// <summary>The words rounded as publishers like them on a title page: "ca. 87.500 Wörter".</summary>
    public string RoundedWords => Words < 1000 ? $"{Words} Wörter" : $"ca. {TextStatistics.FormatGerman((int)(Math.Round(Words / 500.0) * 500))} Wörter";
}
