using System.IO.Compression;
using System.Security;
using System.Text;

namespace ThixScribe.Core.Business.Export;

/// <summary>
/// A Word document (.docx, Office Open XML) of a manuscript, written by hand (no library): styles for the chapters and scenes, a title page,
/// and the page of the layout – Normseite (A4, Courier New 12 pt, exact line spacing for 30 lines of 60 characters, a header with author,
/// title and page number) or a book page (A5, a serif face, justified, the first line indented, every chapter on a new page).
/// </summary>
internal static class DocxWriter
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static void Write(ManuscriptDocument document, Stream output)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        Add(zip, "[Content_Types].xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
              <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
              <Override PartName="/word/header1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml"/>
              <Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/>
            </Types>
            """);
        Add(zip, "_rels/.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
              <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/>
            </Relationships>
            """);
        Add(zip, "word/_rels/document.xml.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
              <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header" Target="header1.xml"/>
            </Relationships>
            """);
        Add(zip, "docProps/core.xml", $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <dc:title>{Escape(document.Title)}</dc:title>
              <dc:creator>{Escape(document.Author)}</dc:creator>
              <dc:language>de-DE</dc:language>
            </cp:coreProperties>
            """);
        Add(zip, "word/styles.xml", Styles(document.Options.Layout));
        Add(zip, "word/header1.xml", Header(document));
        Add(zip, "word/document.xml", Body(document));
    }

    private static string Body(ManuscriptDocument document)
    {
        var builder = new StringBuilder();
        builder.Append($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{WordNamespace}" xmlns:r="{RelationshipNamespace}"><w:body>""");
        var isBook = document.Options.Layout == PageLayout.Book;
        if (document.Options.IncludeTitlePage)
        {
            if (!isBook)
            {
                // the Normseite title page: author and words at the top left, the title in the middle
                Paragraph(builder, "Plain", document.Author);
                Paragraph(builder, "Plain", document.RoundedWords);
                if (document.Genre.Length > 0)
                {
                    Paragraph(builder, "Plain", document.Genre);
                }
            }

            Paragraph(builder, "Title", document.Title);
            if (document.Subtitle.Length > 0)
            {
                Paragraph(builder, "Subtitle", document.Subtitle);
            }

            if (isBook && document.Author.Length > 0)
            {
                Paragraph(builder, "Subtitle", document.Author);
            }

            builder.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
        }

        foreach (var chapter in document.Chapters)
        {
            Paragraph(builder, "Heading1", chapter.Heading);
            var first = true;
            for (var index = 0; index < chapter.Scenes.Count; index++)
            {
                var scene = chapter.Scenes[index];
                if (document.Options.IncludeSceneTitles)
                {
                    Paragraph(builder, "Heading2", scene.Title);
                    first = true;
                }
                else if (index > 0)
                {
                    Paragraph(builder, "Separator", "* * *");
                    first = true;
                }

                foreach (var paragraph in scene.Paragraphs)
                {
                    if (paragraph.IsSeparator)
                    {
                        Paragraph(builder, "Separator", "* * *");
                        first = true;
                        continue;
                    }

                    builder.Append("<w:p><w:pPr><w:pStyle w:val=\"").Append(first ? "FirstParagraph" : "Normal").Append("\"/></w:pPr>");
                    foreach (var run in paragraph.Runs)
                    {
                        Run(builder, run.Text, run.Italic, run.Bold);
                    }

                    builder.Append("</w:p>");
                    first = false;
                }
            }
        }

        builder.Append(SectionProperties(document.Options.Layout));
        builder.Append("</w:body></w:document>");
        return builder.ToString();
    }

    private static string SectionProperties(PageLayout layout) => layout == PageLayout.Book
        // A5, mirrored-ish margins of a book page
        ? """<w:sectPr><w:headerReference w:type="default" r:id="rId2"/><w:pgSz w:w="8391" w:h="11906"/><w:pgMar w:top="1134" w:right="1021" w:bottom="1247" w:left="1134" w:header="567" w:footer="567" w:gutter="0"/><w:titlePg/></w:sectPr>"""
        // A4, 60 characters of Courier 12 pt between the margins (2.5 cm left, 3.3 cm right)
        : """<w:sectPr><w:headerReference w:type="default" r:id="rId2"/><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1418" w:right="1871" w:bottom="1134" w:left="1418" w:header="709" w:footer="709" w:gutter="0"/><w:titlePg/></w:sectPr>""";

    private static string Header(ManuscriptDocument document)
    {
        var isBook = document.Options.Layout == PageLayout.Book;
        var left = isBook ? document.Title : $"{document.Author} – {document.Title}".Trim(' ', '–');
        var right = isBook ? 8391 - 1134 - 1021 : 11906 - 1418 - 1871; // the width between the margins of the page
        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:hdr xmlns:w="{WordNamespace}" xmlns:r="{RelationshipNamespace}">
              <w:p><w:pPr><w:pStyle w:val="Header"/><w:tabs><w:tab w:val="right" w:pos="{right}"/></w:tabs></w:pPr>
                <w:r><w:t xml:space="preserve">{Escape(left)}</w:t></w:r><w:r><w:tab/></w:r>
                <w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText xml:space="preserve"> PAGE </w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>1</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
              </w:p>
            </w:hdr>
            """;
    }

    private static string Styles(PageLayout layout)
    {
        var isBook = layout == PageLayout.Book;
        var font = isBook ? "Georgia" : "Courier New";
        var size = isBook ? 21 : 24; // half points
        // Normseite: exactly 30 lines on the page (about 23.3 pt each); book: 1.25 lines
        var spacing = isBook ? """<w:spacing w:before="0" w:after="0" w:line="300" w:lineRule="auto"/>""" : """<w:spacing w:before="0" w:after="0" w:line="466" w:lineRule="exact"/>""";
        var justify = isBook ? """<w:jc w:val="both"/>""" : "";
        var indent = isBook ? """<w:ind w:firstLine="340"/>""" : """<w:ind w:firstLine="425"/>""";
        var chapterBreak = isBook ? "<w:pageBreakBefore/>" : "<w:pageBreakBefore/>";
        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:styles xmlns:w="{WordNamespace}">
              <w:docDefaults>
                <w:rPrDefault><w:rPr><w:rFonts w:ascii="{font}" w:hAnsi="{font}" w:cs="{font}" w:eastAsia="{font}"/><w:sz w:val="{size}"/><w:szCs w:val="{size}"/><w:lang w:val="de-DE"/></w:rPr></w:rPrDefault>
                <w:pPrDefault><w:pPr>{spacing}</w:pPr></w:pPrDefault>
              </w:docDefaults>
              <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:qFormat/><w:pPr>{indent}{justify}<w:widowControl/></w:pPr></w:style>
              <w:style w:type="paragraph" w:styleId="FirstParagraph"><w:name w:val="First Paragraph"/><w:basedOn w:val="Normal"/><w:pPr><w:ind w:firstLine="0"/></w:pPr></w:style>
              <w:style w:type="paragraph" w:styleId="Plain"><w:name w:val="Plain"/><w:pPr><w:ind w:firstLine="0"/></w:pPr></w:style>
              <w:style w:type="paragraph" w:styleId="Title"><w:name w:val="Title"/><w:qFormat/><w:pPr><w:spacing w:before="2400" w:after="240"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:sz w:val="{size + 12}"/></w:rPr></w:style>
              <w:style w:type="paragraph" w:styleId="Subtitle"><w:name w:val="Subtitle"/><w:qFormat/><w:pPr><w:spacing w:after="240"/><w:jc w:val="center"/></w:pPr><w:rPr><w:i/></w:rPr></w:style>
              <w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/><w:qFormat/><w:pPr>{chapterBreak}<w:keepNext/><w:spacing w:before="{(isBook ? 1700 : 932)}" w:after="466"/><w:jc w:val="{(isBook ? "center" : "left")}"/><w:outlineLvl w:val="0"/></w:pPr><w:rPr><w:b/><w:sz w:val="{size + 4}"/></w:rPr></w:style>
              <w:style w:type="paragraph" w:styleId="Heading2"><w:name w:val="heading 2"/><w:qFormat/><w:pPr><w:keepNext/><w:spacing w:before="466" w:after="233"/><w:outlineLvl w:val="1"/></w:pPr><w:rPr><w:i/></w:rPr></w:style>
              <w:style w:type="paragraph" w:styleId="Separator"><w:name w:val="Separator"/><w:pPr><w:jc w:val="center"/><w:spacing w:before="233" w:after="233"/></w:pPr></w:style>
              <w:style w:type="paragraph" w:styleId="Header"><w:name w:val="header"/><w:pPr><w:spacing w:line="240" w:lineRule="auto"/></w:pPr><w:rPr><w:sz w:val="{size - 4}"/></w:rPr></w:style>
            </w:styles>
            """;
    }

    private static void Paragraph(StringBuilder builder, string style, string text)
    {
        builder.Append("<w:p><w:pPr><w:pStyle w:val=\"").Append(style).Append("\"/></w:pPr>");
        Run(builder, text, false, false);
        builder.Append("</w:p>");
    }

    private static void Run(StringBuilder builder, string text, bool italic, bool bold)
    {
        builder.Append("<w:r>");
        if (italic || bold)
        {
            builder.Append("<w:rPr>").Append(bold ? "<w:b/>" : "").Append(italic ? "<w:i/>" : "").Append("</w:rPr>");
        }

        builder.Append("<w:t xml:space=\"preserve\">").Append(Escape(text)).Append("</w:t></w:r>");
    }

    private static string Escape(string text) => SecurityElement.Escape(RemoveControlCharacters(text)) ?? "";

    /// <summary>XML 1.0 does not allow most control characters (a pasted text may carry them).</summary>
    private static string RemoveControlCharacters(string text) =>
        text.Any(character => char.IsControl(character) && character is not '\t') ? new string(text.Where(character => !char.IsControl(character) || character == '\t').ToArray()) : text;

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content.TrimStart());
        stream.Write(bytes);
    }
}
