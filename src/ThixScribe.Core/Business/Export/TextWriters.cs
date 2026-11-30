using System.Net;
using System.Text;

namespace ThixScribe.Core.Business.Export;

/// <summary>Markdown, plain text and HTML of a manuscript.</summary>
internal static class TextWriters
{
    public static string Markdown(ManuscriptDocument document)
    {
        var builder = new StringBuilder();
        if (document.Options.IncludeTitlePage)
        {
            builder.Append("# ").AppendLine(document.Title);
            if (document.Subtitle.Length > 0)
            {
                builder.AppendLine().Append("*").Append(document.Subtitle).AppendLine("*");
            }

            if (document.Author.Length > 0)
            {
                builder.AppendLine().Append("von ").AppendLine(document.Author);
            }

            builder.AppendLine();
        }

        foreach (var chapter in document.Chapters)
        {
            builder.Append("## ").AppendLine(chapter.Heading).AppendLine();
            WriteScenes(chapter, builder, scene => $"### {scene.Title}", "* * *", paragraph => string.Concat(paragraph.Runs.Select(MarkdownRun)), document.Options.IncludeSceneTitles);
        }

        return builder.ToString().TrimEnd() + "\n";
    }

    public static string Text(ManuscriptDocument document)
    {
        var builder = new StringBuilder();
        if (document.Options.IncludeTitlePage)
        {
            builder.AppendLine(document.Title.ToUpperInvariant());
            if (document.Subtitle.Length > 0)
            {
                builder.AppendLine(document.Subtitle);
            }

            if (document.Author.Length > 0)
            {
                builder.AppendLine().Append("von ").AppendLine(document.Author);
            }

            builder.AppendLine().AppendLine();
        }

        foreach (var chapter in document.Chapters)
        {
            builder.AppendLine(chapter.Heading).AppendLine(new string('=', Math.Min(60, chapter.Heading.Length))).AppendLine();
            WriteScenes(chapter, builder, scene => scene.Title, "* * *", paragraph => paragraph.PlainText, document.Options.IncludeSceneTitles);
            builder.AppendLine();
        }

        return builder.ToString().TrimEnd() + Environment.NewLine;
    }

    public static string Html(ManuscriptDocument document)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<!DOCTYPE html>").AppendLine("<html lang=\"de\"><head><meta charset=\"utf-8\">")
            .Append("<title>").Append(Encode(document.Title)).AppendLine("</title>")
            .AppendLine("<style>body{font-family:Georgia,'Iowan Old Style',serif;max-width:40em;margin:3em auto;padding:0 1em;line-height:1.6;color:#222}")
            .AppendLine("h1,h2{font-weight:normal;text-align:center}h2{margin-top:3em}h3{font-size:1em;font-style:italic}p{margin:0;text-indent:1.5em}")
            .AppendLine("h2+p,h3+p,.sep+p{text-indent:0}.sep{text-align:center;margin:1.2em 0}.title{text-align:center;margin:6em 0}</style></head><body>");
        if (document.Options.IncludeTitlePage)
        {
            builder.Append("<div class=\"title\"><h1>").Append(Encode(document.Title)).Append("</h1>");
            if (document.Subtitle.Length > 0)
            {
                builder.Append("<p><em>").Append(Encode(document.Subtitle)).Append("</em></p>");
            }

            if (document.Author.Length > 0)
            {
                builder.Append("<p>").Append(Encode(document.Author)).Append("</p>");
            }

            builder.AppendLine("</div>");
        }

        builder.Append(HtmlBody(document));
        builder.AppendLine("</body></html>");
        return builder.ToString();
    }

    /// <summary>The chapters as HTML elements (also the XHTML of the EPUB).</summary>
    public static string HtmlBody(ManuscriptDocument document, bool xhtml = false)
    {
        var builder = new StringBuilder();
        foreach (var chapter in document.Chapters)
        {
            builder.Append("<h2>").Append(Encode(chapter.Heading)).AppendLine("</h2>");
            builder.Append(ChapterHtml(chapter, document.Options.IncludeSceneTitles, xhtml));
        }

        return builder.ToString();
    }

    public static string ChapterHtml(ExportChapter chapter, bool sceneTitles, bool xhtml)
    {
        var builder = new StringBuilder();
        var separator = xhtml ? "<p class=\"sep\">* * *</p>" : "<p class=\"sep\">* * *</p>";
        WriteScenes(chapter, builder, scene => $"<h3>{Encode(scene.Title)}</h3>", separator,
            paragraph => "<p>" + string.Concat(paragraph.Runs.Select(HtmlRun)) + "</p>", sceneTitles);
        return builder.ToString();
    }

    public static string Encode(string text) => WebUtility.HtmlEncode(text);

    private static void WriteScenes(ExportChapter chapter, StringBuilder builder, Func<ExportScene, string> sceneTitle, string separator,
        Func<ExportParagraph, string> paragraph, bool sceneTitles)
    {
        for (var index = 0; index < chapter.Scenes.Count; index++)
        {
            var scene = chapter.Scenes[index];
            if (sceneTitles)
            {
                builder.AppendLine(sceneTitle(scene)).AppendLine();
            }
            else if (index > 0)
            {
                builder.AppendLine(separator).AppendLine();
            }

            foreach (var item in scene.Paragraphs)
            {
                builder.AppendLine(item.IsSeparator ? separator : paragraph(item)).AppendLine();
            }
        }
    }

    private static string MarkdownRun(Business.TextRun run) => run switch
    {
        { Bold: true, Italic: true } => $"***{run.Text}***",
        { Bold: true } => $"**{run.Text}**",
        { Italic: true } => $"*{run.Text}*",
        _ => run.Text,
    };

    private static string HtmlRun(Business.TextRun run)
    {
        var text = Encode(run.Text);
        if (run.Italic)
        {
            text = $"<em>{text}</em>";
        }

        return run.Bold ? $"<strong>{text}</strong>" : text;
    }
}
