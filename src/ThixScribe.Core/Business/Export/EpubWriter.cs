using System.IO.Compression;
using System.Text;

namespace ThixScribe.Core.Business.Export;

/// <summary>
/// An e-book (EPUB 3, with the table of contents of EPUB 2 for older readers): the title page and one XHTML file per chapter, a style sheet
/// for a calm book page. The first file of the archive is "mimetype", stored without compression, as the format asks.
/// </summary>
internal static class EpubWriter
{
    public static void Write(ManuscriptDocument document, Stream output, Guid bookId, DateTimeOffset modified)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        Add(zip, "mimetype", "application/epub+zip", CompressionLevel.NoCompression);
        Add(zip, "META-INF/container.xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
              <rootfiles><rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/></rootfiles>
            </container>
            """);
        Add(zip, "OEBPS/style.css", """
            body { font-family: serif; line-height: 1.5; margin: 0 5%; }
            h1, h2 { font-weight: normal; text-align: center; }
            h1 { margin-top: 30%; font-size: 1.8em; }
            h2 { margin: 2.5em 0 1.5em; font-size: 1.3em; }
            h3 { font-size: 1em; font-style: italic; margin: 1.5em 0 0.5em; }
            p { margin: 0; text-indent: 1.4em; text-align: justify; }
            h2 + p, h3 + p, p.sep + p { text-indent: 0; }
            p.sep { text-align: center; text-indent: 0; margin: 1em 0; }
            .title p { text-align: center; text-indent: 0; margin-top: 1em; }
            """);

        var chapters = document.Chapters.Select((chapter, index) => (Chapter: chapter, File: $"chapter-{index + 1:000}.xhtml", Id: $"c{index + 1}")).ToList();
        Add(zip, "OEBPS/title.xhtml", Page(document.Title, $"""
            <div class="title"><h1>{E(document.Title)}</h1>{(document.Subtitle.Length > 0 ? $"<p><em>{E(document.Subtitle)}</em></p>" : "")}{(document.Author.Length > 0 ? $"<p>{E(document.Author)}</p>" : "")}</div>
            """));
        foreach (var (chapter, file, _) in chapters)
        {
            Add(zip, $"OEBPS/{file}", Page(chapter.Heading, $"<h2>{E(chapter.Heading)}</h2>\n{TextWriters.ChapterHtml(chapter, document.Options.IncludeSceneTitles, xhtml: true)}"));
        }

        var navigation = new StringBuilder();
        foreach (var (chapter, file, _) in chapters)
        {
            navigation.Append("<li><a href=\"").Append(file).Append("\">").Append(E(chapter.Heading)).AppendLine("</a></li>");
        }

        Add(zip, "OEBPS/nav.xhtml", $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE html>
            <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" lang="de" xml:lang="de">
            <head><meta charset="UTF-8"/><title>Inhalt</title><link rel="stylesheet" type="text/css" href="style.css"/></head>
            <body><nav epub:type="toc" id="toc"><h2>Inhalt</h2><ol>
            {navigation}</ol></nav></body></html>
            """);

        var ncx = new StringBuilder();
        var order = 1;
        foreach (var (chapter, file, id) in chapters)
        {
            ncx.Append($"<navPoint id=\"{id}\" playOrder=\"{order++}\"><navLabel><text>{E(chapter.Heading)}</text></navLabel><content src=\"{file}\"/></navPoint>\n");
        }

        var identifier = $"urn:uuid:{bookId:D}";
        Add(zip, "OEBPS/toc.ncx", $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
            <head><meta name="dtb:uid" content="{identifier}"/></head>
            <docTitle><text>{E(document.Title)}</text></docTitle>
            <navMap>
            {ncx}</navMap></ncx>
            """);

        var manifest = new StringBuilder();
        var spine = new StringBuilder();
        foreach (var (_, file, id) in chapters)
        {
            manifest.Append($"<item id=\"{id}\" href=\"{file}\" media-type=\"application/xhtml+xml\"/>\n");
            spine.Append($"<itemref idref=\"{id}\"/>\n");
        }

        Add(zip, "OEBPS/content.opf", $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="book-id" xml:lang="de">
            <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
              <dc:identifier id="book-id">{identifier}</dc:identifier>
              <dc:title>{E(document.Title)}</dc:title>
              {(document.Author.Length > 0 ? $"<dc:creator>{E(document.Author)}</dc:creator>" : "")}
              <dc:language>de</dc:language>
              <meta property="dcterms:modified">{modified.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}</meta>
            </metadata>
            <manifest>
              <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>
              <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>
              <item id="css" href="style.css" media-type="text/css"/>
              <item id="title" href="title.xhtml" media-type="application/xhtml+xml"/>
            {manifest}</manifest>
            <spine toc="ncx">
              <itemref idref="title"/>
            {spine}</spine>
            </package>
            """);
    }

    private static string Page(string title, string body) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE html>
        <html xmlns="http://www.w3.org/1999/xhtml" lang="de" xml:lang="de">
        <head><meta charset="UTF-8"/><title>{E(title)}</title><link rel="stylesheet" type="text/css" href="style.css"/></head>
        <body>
        {body}
        </body></html>
        """;

    private static string E(string text) => TextWriters.Encode(text);

    private static void Add(ZipArchive zip, string name, string content, CompressionLevel level = CompressionLevel.Optimal)
    {
        var entry = zip.CreateEntry(name, level);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(name == "mimetype" ? content : content.TrimStart()));
    }
}
