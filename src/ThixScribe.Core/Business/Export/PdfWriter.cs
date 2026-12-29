using SkiaSharp;

namespace ThixScribe.Core.Business.Export;

/// <summary>
/// A PDF of a manuscript, laid out here and drawn with Skia's PDF backend (the fonts are embedded as subsets):
///   Normseite – A4, Courier New 12 pt, at most 60 characters per line and 30 lines per page, a header with author, title and page number;
///   Book      – A5, Georgia 10.5 pt, justified, the first line of a paragraph indented, every chapter on a new page.
/// Italic and bold runs keep their face; a word longer than the line is broken.
/// </summary>
internal sealed class PdfWriter : IDisposable
{
    private const float Point = 1f;
    private const float Centimeter = 28.3465f;

    private readonly ManuscriptDocument _document;
    private readonly SKDocument _pdf;
    private readonly PageSpec _page;
    private readonly Faces _faces;
    private SKCanvas? _canvas;
    private float _y;
    private int _pageNumber;
    private bool _pageHasText;

    private PdfWriter(ManuscriptDocument document, Stream output)
    {
        _document = document;
        _page = document.Options.Layout == PageLayout.Book ? PageSpec.Book : PageSpec.StandardManuscript;
        _faces = new Faces(_page.FontFamily);
        _pdf = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata
        {
            Title = document.Title,
            Author = document.Author,
            Creator = "ThixScribe",
            Producer = "ThixScribe",
            RasterDpi = 300,
        });
    }

    public static void Write(ManuscriptDocument document, Stream output)
    {
        using var writer = new PdfWriter(document, output);
        writer.WriteDocument();
    }

    public void Dispose()
    {
        _faces.Dispose();
        _pdf.Dispose();
    }

    private void WriteDocument()
    {
        if (_document.Options.IncludeTitlePage)
        {
            WriteTitlePage();
        }

        foreach (var chapter in _document.Chapters)
        {
            if (_pageHasText || _canvas is null)
            {
                NewPage();
            }

            _y += _page.ChapterSpaceAbove;
            WriteParagraph([new TextRun(chapter.Heading, false, true)], _page.HeadingSize, _page.HeadingAlignment, indent: 0, keepLines: 4);
            _y += _page.LineHeight;
            var first = true;
            for (var index = 0; index < chapter.Scenes.Count; index++)
            {
                var scene = chapter.Scenes[index];
                if (_document.Options.IncludeSceneTitles)
                {
                    _y += _page.LineHeight * 0.5f;
                    WriteParagraph([new TextRun(scene.Title, true, false)], _page.FontSize, Alignment.Left, 0, keepLines: 3);
                    first = true;
                }
                else if (index > 0)
                {
                    WriteSeparator();
                    first = true;
                }

                foreach (var paragraph in scene.Paragraphs)
                {
                    if (paragraph.IsSeparator)
                    {
                        WriteSeparator();
                        first = true;
                        continue;
                    }

                    WriteParagraph(paragraph.Runs, _page.FontSize, _page.BodyAlignment, first ? 0 : _page.Indent, keepLines: 2);
                    first = false;
                }
            }
        }

        if (_canvas is null)
        {
            NewPage();
        }

        _pdf.EndPage();
        _pdf.Close();
    }

    private void WriteTitlePage()
    {
        NewPage(withHeader: false);
        if (_document.Options.Layout == PageLayout.StandardManuscript)
        {
            foreach (var line in new[] { _document.Author, _document.RoundedWords, _document.Genre }.Where(line => line.Length > 0))
            {
                WriteParagraph([new TextRun(line, false, false)], _page.FontSize, Alignment.Left, 0);
            }
        }

        _y = _page.Height * 0.36f;
        WriteParagraph([new TextRun(_document.Title, false, true)], _page.TitleSize, Alignment.Center, 0);
        _y += _page.LineHeight * 0.5f;
        if (_document.Subtitle.Length > 0)
        {
            WriteParagraph([new TextRun(_document.Subtitle, true, false)], _page.FontSize + 1, Alignment.Center, 0);
        }

        if (_document.Options.Layout == PageLayout.Book && _document.Author.Length > 0)
        {
            _y += _page.LineHeight * 2;
            WriteParagraph([new TextRun(_document.Author, false, false)], _page.FontSize + 1, Alignment.Center, 0);
        }

        _pageHasText = true;
    }

    private void WriteSeparator()
    {
        _y += _page.LineHeight * 0.3f;
        WriteParagraph([new TextRun("* * *", false, false)], _page.FontSize, Alignment.Center, 0, keepLines: 3);
        _y += _page.LineHeight * 0.3f;
    }

    /// <summary>Lays a paragraph out into lines and draws them; a new page starts when a line does not fit (<paramref name="keepLines"/> keeps that many lines together).</summary>
    private void WriteParagraph(IReadOnlyList<TextRun> runs, float size, Alignment alignment, float indent, int keepLines = 1)
    {
        var lineHeight = _page.LineHeight * Math.Max(1, size / _page.FontSize);
        var lines = Break(runs, size, indent);
        if (_canvas is null || _y + lineHeight * Math.Min(keepLines, lines.Count) > _page.Height - _page.Bottom)
        {
            NewPage();
        }

        for (var index = 0; index < lines.Count; index++)
        {
            if (_y + lineHeight > _page.Height - _page.Bottom + 0.5f)
            {
                NewPage();
            }

            var line = lines[index];
            var available = _page.TextWidth - (index == 0 ? indent : 0);
            var x = _page.Left + (index == 0 ? indent : 0);
            var gaps = line.Pieces.Count(piece => piece.EndsWithSpace && piece != line.Pieces[^1]);
            var extra = 0f;
            switch (alignment)
            {
                case Alignment.Center:
                    x += Math.Max(0, (available - line.Width) / 2);
                    break;
                case Alignment.Justify when index < lines.Count - 1 && gaps > 0:
                    extra = (available - line.Width) / gaps;
                    break;
            }

            var baseline = _y + size * 0.95f;
            foreach (var piece in line.Pieces)
            {
                using var paint = Paint(piece.Italic, piece.Bold, size);
                _canvas!.DrawText(piece.Text, x, baseline, paint);
                x += piece.Width + (piece.EndsWithSpace && piece != line.Pieces[^1] ? extra : 0);
            }

            _y += lineHeight;
        }

        _pageHasText = true;
    }

    /// <summary>The lines of a paragraph: words (with their space) of their face, as many as fit.</summary>
    private List<Line> Break(IReadOnlyList<TextRun> runs, float size, float indent)
    {
        var words = new List<Piece>();
        foreach (var run in runs)
        {
            using var font = Paint(run.Italic, run.Bold, size);
            var start = 0;
            for (var index = 0; index <= run.Text.Length; index++)
            {
                if (index < run.Text.Length && run.Text[index] != ' ')
                {
                    continue;
                }

                var text = run.Text[start..index];
                var withSpace = index < run.Text.Length;
                if (text.Length > 0 || withSpace)
                {
                    var measured = text + (withSpace ? " " : "");
                    words.Add(new Piece(measured, font.MeasureText(measured), run.Italic, run.Bold, withSpace));
                }

                start = index + 1;
            }
        }

        var lines = new List<Line>();
        var current = new List<Piece>();
        var width = 0f;
        foreach (var word in words)
        {
            var available = _page.TextWidth - (lines.Count == 0 ? indent : 0);
            var trimmed = word.EndsWithSpace ? word.Width - SpaceWidth(word, size) : word.Width;
            if (current.Count > 0 && width + trimmed > available)
            {
                lines.Add(new Line(current, width - TrailingSpace(current, size)));
                current = [];
                width = 0;
                available = _page.TextWidth;
            }

            if (current.Count == 0 && trimmed > available)
            {
                // a word longer than the line: broken by characters
                foreach (var part in BreakWord(word, size, available))
                {
                    lines.Add(new Line([part], part.Width));
                }

                continue;
            }

            current.Add(word);
            width += word.Width;
        }

        if (current.Count > 0)
        {
            lines.Add(new Line(current, width - TrailingSpace(current, size)));
        }

        return lines;
    }

    private IEnumerable<Piece> BreakWord(Piece word, float size, float available)
    {
        using var font = Paint(word.Italic, word.Bold, size);
        var start = 0;
        for (var end = 1; end <= word.Text.Length; end++)
        {
            if (end == word.Text.Length || font.MeasureText(word.Text[start..(end + 1)]) > available)
            {
                var text = word.Text[start..end];
                yield return word with { Text = text, Width = font.MeasureText(text), EndsWithSpace = false };
                start = end;
            }
        }
    }

    private float SpaceWidth(Piece piece, float size)
    {
        using var font = Paint(piece.Italic, piece.Bold, size);
        return font.MeasureText(" ");
    }

    private float TrailingSpace(List<Piece> pieces, float size) => pieces[^1].EndsWithSpace ? SpaceWidth(pieces[^1], size) : 0;

    private void NewPage(bool withHeader = true)
    {
        if (_canvas is not null)
        {
            _pdf.EndPage();
        }

        _pageNumber++;
        _canvas = _pdf.BeginPage(_page.Width, _page.Height);
        _y = _page.Top;
        _pageHasText = false;
        if (withHeader)
        {
            DrawHeader();
        }
    }

    private void DrawHeader()
    {
        var left = _document.Options.Layout == PageLayout.Book ? _document.Title : $"{_document.Author} – {_document.Title}".Trim(' ', '–');
        using var font = Paint(false, false, _page.FontSize - 2);
        using var paint = Paint(false, false, _page.FontSize - 2);
        paint.Color = new SKColor(0x55, 0x55, 0x55);
        var baseline = _page.Top - _page.LineHeight;
        var number = _pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var numberWidth = font.MeasureText(number);
        var room = _page.TextWidth - numberWidth - 12;
        while (left.Length > 3 && font.MeasureText(left) > room)
        {
            left = left[..^2] + "…";
        }

        _canvas!.DrawText(left, _page.Left, baseline, paint);
        _canvas.DrawText(number, _page.Left + _page.TextWidth - numberWidth, baseline, paint);
    }

    /// <summary>The paint of a face and size (Skia 2.88 measures and draws text with a paint).</summary>
    private SKPaint Paint(bool italic, bool bold, float size) =>
        new() { Typeface = _faces.Get(italic, bold), TextSize = size, IsAntialias = true, Color = SKColors.Black, TextEncoding = SKTextEncoding.Utf16 };

    private enum Alignment
    {
        Left,
        Center,
        Justify,
    }

    private sealed record Piece(string Text, float Width, bool Italic, bool Bold, bool EndsWithSpace);

    private sealed record Line(List<Piece> Pieces, float Width);

    /// <summary>The measures of a page (points).</summary>
    private sealed record PageSpec(
        float Width,
        float Height,
        float Top,
        float Bottom,
        float Left,
        float TextWidth,
        string FontFamily,
        float FontSize,
        float LineHeight,
        float Indent,
        float HeadingSize,
        float TitleSize,
        float ChapterSpaceAbove,
        Alignment BodyAlignment,
        Alignment HeadingAlignment)
    {
        /// <summary>A4; Courier New 12 pt is 7.2 pt per character: 60 characters = 432 pt; 30 lines between the margins.</summary>
        public static PageSpec StandardManuscript { get; } = new(
            595.28f, 841.89f, 2.5f * Centimeter, 2.0f * Centimeter, 2.5f * Centimeter, 60 * 7.2f + 0.5f,
            "Courier New", 12 * Point, (841.89f - 4.5f * Centimeter) / 30, 4 * 7.2f, 12, 16, 2 * 23.8f, Alignment.Left, Alignment.Left);

        /// <summary>A5 with the margins of a paperback.</summary>
        public static PageSpec Book { get; } = new(
            419.53f, 595.28f, 2.0f * Centimeter, 2.2f * Centimeter, 2.0f * Centimeter, 419.53f - 3.8f * Centimeter,
            "Georgia", 10.5f, 14.6f, 12, 15, 22, 5 * 14.6f, Alignment.Justify, Alignment.Center);
    }

    /// <summary>The four faces of the family (regular, italic, bold, bold italic), loaded once.</summary>
    private sealed class Faces(string family) : IDisposable
    {
        private readonly Dictionary<(bool, bool), SKTypeface> _faces = [];

        public SKTypeface Get(bool italic, bool bold)
        {
            if (!_faces.TryGetValue((italic, bold), out var face))
            {
                var style = (italic, bold) switch
                {
                    (true, true) => SKFontStyle.BoldItalic,
                    (true, false) => SKFontStyle.Italic,
                    (false, true) => SKFontStyle.Bold,
                    _ => SKFontStyle.Normal,
                };
                face = Find(style);
                _faces[(italic, bold)] = face;
            }

            return face;
        }

        /// <summary>The font of the page, on a computer without it (Linux) one of its kind. SkiaSharp's default font may have no letter there: it comes last.</summary>
        private SKTypeface Find(SKFontStyle style)
        {
            string[] alike = family == "Courier New" ? ["Liberation Mono", "DejaVu Sans Mono", "Noto Sans Mono"] : ["Gelasio", "Liberation Serif", "Noto Serif", "DejaVu Serif"];
            foreach (var name in alike.Prepend(family))
            {
                if (SKFontManager.Default.MatchFamily(name, style) is { } face)
                {
                    if (face.GlyphCount > 0 && string.Equals(face.FamilyName, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return face;
                    }

                    face.Dispose();
                }
            }

            return SKFontManager.Default.MatchCharacter(family, style, null, 'a') ?? SKTypeface.Default;
        }

        public void Dispose()
        {
            foreach (var face in _faces.Values.Where(face => !ReferenceEquals(face, SKTypeface.Default)))
            {
                face.Dispose();
            }
        }
    }
}
