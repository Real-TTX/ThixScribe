using System.Text;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business.Export;

/// <summary>What an export wrote.</summary>
public sealed record ExportResult(string Path, int Words, int Chapters, long Bytes);

/// <summary>
/// The export of a manuscript: Word (.docx), PDF (Normseite or book page), EPUB, Markdown, plain text and HTML. The project must exist and
/// have something to export; the file is written next to its place first and moved there at the end, so a failed export leaves no half file.
/// </summary>
public static class ExportService
{
    public static string ExtensionOf(ExportFormat format) => format switch
    {
        ExportFormat.Docx => ".docx",
        ExportFormat.Pdf => ".pdf",
        ExportFormat.Epub => ".epub",
        ExportFormat.Markdown => ".md",
        ExportFormat.Html => ".html",
        _ => ".txt",
    };

    public static string NameOf(ExportFormat format) => format switch
    {
        ExportFormat.Docx => "Word-Dokument (.docx)",
        ExportFormat.Pdf => "PDF",
        ExportFormat.Epub => "E-Book (EPUB)",
        ExportFormat.Markdown => "Markdown (.md)",
        ExportFormat.Html => "Webseite (.html)",
        _ => "Reiner Text (.txt)",
    };

    /// <summary>"Der Leuchtturm von Kerrin.docx" (characters a file name cannot have are left out).</summary>
    public static string SuggestedFileName(Project project, ExportFormat format)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var name = new string(project.Title.Where(character => !invalid.Contains(character)).ToArray()).Trim().TrimEnd('.');
        return (name.Length > 0 ? name : "Manuskript") + ExtensionOf(format);
    }

    /// <summary>The document as it would be exported (for a preview or a test).</summary>
    public static ManuscriptDocument Prepare(Guid projectId, ExportOptions options)
    {
        var project = AccessGuard.EnsureReadable(projectId);
        var document = ManuscriptDocument.From(project, ManuscriptService.Outline(projectId), options);
        if (document.Chapters.Count == 0)
        {
            throw new BusinessException("Es gibt nichts zu exportieren: Wähle mindestens ein Kapitel.", nameof(ExportOptions.ChapterIds));
        }

        return document;
    }

    public static ExportResult Export(Guid projectId, ExportOptions options, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new BusinessException("Bitte wähle, wohin die Datei soll.", "Path");
        }

        var document = Prepare(projectId, options);
        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new BusinessException("Dieser Ort geht nicht.", "Path");
        if (!Directory.Exists(folder))
        {
            throw new BusinessException("Diesen Ordner gibt es nicht.", "Path");
        }

        var temporary = Path.Combine(folder, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                Write(document, options.Format, stream, projectId);
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            throw new BusinessException($"Die Datei konnte nicht geschrieben werden: {exception.Message}", "Path");
        }

        Log.Info($"Exported project {projectId} as {options.Format} ({document.Words} words)");
        return new ExportResult(path, document.Words, document.Chapters.Count, new FileInfo(path).Length);
    }

    /// <summary>Writes the document in a format into a stream.</summary>
    public static void Write(ManuscriptDocument document, ExportFormat format, Stream output, Guid bookId)
    {
        switch (format)
        {
            case ExportFormat.Docx:
                DocxWriter.Write(document, output);
                break;
            case ExportFormat.Pdf:
                PdfWriter.Write(document, output);
                break;
            case ExportFormat.Epub:
                EpubWriter.Write(document, output, bookId, AppClock.UtcNow);
                break;
            default:
                var text = format switch
                {
                    ExportFormat.Markdown => TextWriters.Markdown(document),
                    ExportFormat.Html => TextWriters.Html(document),
                    _ => TextWriters.Text(document),
                };
                output.Write(new UTF8Encoding(format == ExportFormat.Text).GetPreamble());
                output.Write(Encoding.UTF8.GetBytes(text));
                break;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
