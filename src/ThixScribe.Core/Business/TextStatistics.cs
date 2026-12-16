using System.Text;
using System.Text.RegularExpressions;

namespace ThixScribe.Core.Business;

/// <summary>The numbers of a text (status bar, goals, analysis).</summary>
public sealed record TextNumbers(int Words, int Characters, int CharactersWithoutSpaces, int Sentences, int Paragraphs)
{
    /// <summary>Standard manuscript pages (Normseite: 30 lines of 60 characters, about 1 500 characters with spaces).</summary>
    public double StandardPages => Characters / 1500.0;

    /// <summary>Minutes to read aloud or silently (230 words per minute).</summary>
    public double ReadingMinutes => Words / 230.0;
}

/// <summary>A word of a text: where it starts, how long it is, and the word itself.</summary>
public readonly record struct TextWord(int Start, int Length, string Value);

/// <summary>A sentence of a text: where it starts and how long it is (with its words).</summary>
public sealed record TextSentence(int Start, int Length, IReadOnlyList<TextWord> Words);

/// <summary>
/// Counting and splitting the text of a scene. The text is light Markdown: *kursiv*, **fett**, a line of three asterisks ("***" or "* * *")
/// separates parts of a scene. Words are letters and digits (with inner hyphens and apostrophes: "Hans-Peter", "geht’s").
/// </summary>
public static partial class TextStatistics
{
    public static int CountWords(string? text) => string.IsNullOrEmpty(text) ? 0 : WordPattern().Count(text);

    public static TextNumbers Measure(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new TextNumbers(0, 0, 0, 0, 0);
        }

        var plain = StripMarkup(text);
        var withoutSpaces = plain.Count(character => !char.IsWhiteSpace(character));
        var paragraphs = plain.Split('\n').Count(line => line.Trim().Length > 0);
        return new TextNumbers(CountWords(text), plain.Length, withoutSpaces, Sentences(text).Count, paragraphs);
    }

    /// <summary>The words of a text with their positions (in the text as it is, markup included).</summary>
    public static List<TextWord> Words(string text) =>
        WordPattern().Matches(text).Select(match => new TextWord(match.Index, match.Length, match.Value)).ToList();

    /// <summary>
    /// The sentences of a text: they end at . ! ? … (with closing quotes) followed by a space, and at the end of a paragraph. Abbreviations such
    /// as "z. B.", "Dr." and "usw." do not end a sentence.
    /// </summary>
    public static List<TextSentence> Sentences(string text)
    {
        var sentences = new List<TextSentence>();
        var words = Words(text);
        var start = -1;
        var sentenceWords = new List<TextWord>();
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (start < 0)
            {
                if (char.IsWhiteSpace(character) || character == '*')
                {
                    continue;
                }

                start = index;
            }

            var endsParagraph = character == '\n';
            var endsSentence = character is '.' or '!' or '?' or '…' && !IsAbbreviation(text, index) && IsFollowedByBreak(text, index);
            if (!endsParagraph && !endsSentence && index < text.Length - 1)
            {
                continue;
            }

            var end = endsParagraph ? index : SkipClosingMarks(text, index) + 1;
            if (end > start)
            {
                sentenceWords.Clear();
                sentenceWords.AddRange(words.Where(word => word.Start >= start && word.Start < end));
                if (sentenceWords.Count > 0)
                {
                    sentences.Add(new TextSentence(start, end - start, sentenceWords.ToList()));
                }
            }

            start = -1;
            index = Math.Max(index, end - 1);
        }

        return sentences;
    }

    /// <summary>The text without the markup (asterisks of emphasis, separator lines become an empty line).</summary>
    public static string StripMarkup(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
            {
                builder.Append('\n');
            }

            if (IsSeparator(lines[index]))
            {
                continue;
            }

            builder.Append(EmphasisPattern().Replace(lines[index], match => match.Groups["text"].Value));
        }

        return builder.ToString();
    }

    /// <summary>A line that separates parts of a scene ("***", "* * *", "#").</summary>
    public static bool IsSeparator(string line)
    {
        var trimmed = line.Trim();
        return trimmed is "#" || (trimmed.Length >= 3 && trimmed.All(character => character is '*' or ' ') && trimmed.Count(character => character == '*') >= 3);
    }

    /// <summary>The runs of a paragraph: plain, italic and bold parts (for the exports).</summary>
    public static List<TextRun> Runs(string paragraph)
    {
        var runs = new List<TextRun>();
        var position = 0;
        foreach (Match match in EmphasisPattern().Matches(paragraph))
        {
            if (match.Index > position)
            {
                runs.Add(new TextRun(paragraph[position..match.Index], false, false));
            }

            var marks = match.Groups["marks"].Value.Length;
            runs.Add(new TextRun(match.Groups["text"].Value, marks is 1 or 3, marks >= 2));
            position = match.Index + match.Length;
        }

        if (position < paragraph.Length)
        {
            runs.Add(new TextRun(paragraph[position..], false, false));
        }

        return runs;
    }

    /// <summary>A number a person reads in the language of the program: "12.345" (German thousands) when German, else in the culture in force ("12,345").</summary>
    public static string Format(int number) => IsGerman ? FormatGerman(number) : number.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>"12.345" (German thousands) always: the exported documents, which stay German.</summary>
    public static string FormatGerman(int number) => number.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "z", "b", "d", "h", "u", "a", "s", "o", "v", "Dr", "Prof", "Nr", "St", "Hr", "Fr", "usw", "bzw", "ca", "etc", "vgl", "evtl", "ggf", "inkl", "Mio", "Mrd", "Str", "Jh", "Abs",
    };

    private static bool IsAbbreviation(string text, int dot)
    {
        if (text[dot] != '.')
        {
            return false;
        }

        var start = dot;
        while (start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        var word = text[start..dot];
        if (word.Length == 0)
        {
            // "3. März": an ordinal number before a month
            return dot > 0 && char.IsDigit(text[dot - 1]) && dot + 2 < text.Length && IsMonth(text, dot + 2);
        }

        return Abbreviations.Contains(word);
    }

    private static bool IsMonth(string text, int start) =>
        new[] { "Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember" }
            .Any(month => string.CompareOrdinal(text, start, month, 0, month.Length) == 0);

    private static bool IsFollowedByBreak(string text, int index)
    {
        var next = SkipClosingMarks(text, index) + 1;
        return next >= text.Length || char.IsWhiteSpace(text[next]);
    }

    private static int SkipClosingMarks(string text, int index)
    {
        while (index + 1 < text.Length && text[index + 1] is '"' or '“' or '”' or '«' or '»' or '‘' or '’' or ')' or '*' or '.' or '!' or '?' or '…')
        {
            index++;
        }

        return index;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:[-'’][\p{L}\p{N}]+)*")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"(?<marks>\*{1,3})(?<text>[^*\n]+?)\k<marks>")]
    private static partial Regex EmphasisPattern();
}

/// <summary>A piece of a paragraph with its emphasis.</summary>
public sealed record TextRun(string Text, bool Italic, bool Bold);
