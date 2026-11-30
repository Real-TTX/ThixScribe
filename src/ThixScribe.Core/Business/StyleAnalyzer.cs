using System.Globalization;
using System.Text.RegularExpressions;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>The kinds of things the style analysis points at.</summary>
public enum FindingKind
{
    Repetition,
    FillerWord,
    LongSentence,
    Passive,
    WeakVerb,
    StockPhrase,
    NominalStyle,
    SameStart,
    DoubledWord,
    Typography,
}

/// <summary>One place in a text the style analysis points at.</summary>
public sealed record StyleFinding(FindingKind Kind, int Start, int Length, string Message);

/// <summary>A finding in a scene of the manuscript.</summary>
public sealed record SceneFinding(Guid SceneId, string SceneTitle, string ChapterTitle, StyleFinding Finding, string Snippet);

/// <summary>What the style analysis found in a text.</summary>
public sealed record StyleReport(
    TextNumbers Numbers,
    double Readability,
    double AverageSentenceLength,
    int LongestSentence,
    double DialogueShare,
    double LexicalVariety,
    IReadOnlyList<StyleFinding> Findings,
    IReadOnlyList<WordCount> FrequentWords)
{
    public int Count(FindingKind kind) => Findings.Count(finding => finding.Kind == kind);

    public string ReadabilityLabel => StyleAnalyzer.ReadabilityLabel(Readability);
}

/// <summary>A word and how often it is there.</summary>
public sealed record WordCount(string Word, int Count);

/// <summary>The analysis of a whole manuscript (or a chapter): the report of all text together and the findings per scene.</summary>
public sealed record ManuscriptReport(StyleReport Overall, IReadOnlyList<SceneFinding> Findings, IReadOnlyList<(string Chapter, double Readability, int Words)> Chapters);

/// <summary>
/// The style analysis of German prose: word repetitions close together, filler words, long sentences, passive voice, weak verbs, stock phrases,
/// nominal style, sentences that start alike, doubled words and typography – and the numbers: readability (Flesch reading ease for German,
/// after Amstad), sentence lengths, the share of dialogue, the variety of words and the most frequent words. Everything is heuristic: the
/// analysis points, the author decides.
/// </summary>
public static partial class StyleAnalyzer
{
    /// <summary>A sentence with more words than this is long.</summary>
    public const int LongSentenceWords = 30;

    /// <summary>The same word again within this many words is a repetition.</summary>
    public const int RepetitionDistance = 40;

    public static StyleReport Analyze(string? text)
    {
        text ??= "";
        var numbers = TextStatistics.Measure(text);
        var sentences = TextStatistics.Sentences(text);
        var words = TextStatistics.Words(text);
        var findings = new List<StyleFinding>();

        FindRepetitions(words, findings);
        FindWords(words, FillerWords, FindingKind.FillerWord, word => $"Füllwort „{word}“: Braucht der Satz es?", findings);
        FindWords(words, WeakVerbs, FindingKind.WeakVerb, word => $"Schwaches Verb „{word}“: Gibt es ein genaueres?", findings);
        FindSentences(text, sentences, findings);
        FindPhrases(text, findings);
        FindDoubledWords(text, words, findings);
        FindTypography(text, findings);
        findings.Sort((left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : left.Kind.CompareTo(right.Kind));

        var averageSentence = sentences.Count == 0 ? 0 : sentences.Average(sentence => sentence.Words.Count);
        var syllablesPerWord = words.Count == 0 ? 0 : words.Average(word => Syllables(word.Value));
        var readability = words.Count == 0 ? 0 : Math.Clamp(180 - averageSentence - 58.5 * syllablesPerWord, 0, 100);
        var content = words.Select(word => word.Value.ToLower(German)).Where(word => !StopWords.Contains(word) && word.Length > 2).ToList();
        var frequent = content.GroupBy(word => word).Select(group => new WordCount(group.Key, group.Count()))
            .OrderByDescending(entry => entry.Count).ThenBy(entry => entry.Word, StringComparer.Ordinal).Take(30).ToList();
        var variety = words.Count == 0 ? 0 : words.Select(word => word.Value.ToLower(German)).Distinct().Count() / (double)words.Count;

        return new StyleReport(numbers, Math.Round(readability, 1), Math.Round(averageSentence, 1), sentences.Count == 0 ? 0 : sentences.Max(sentence => sentence.Words.Count),
            DialogueShare(text), Math.Round(variety, 3), findings, frequent);
    }

    /// <summary>The analysis of scenes (the manuscript in its order, a chapter, a scene): one report for all of it and the findings per scene.</summary>
    public static ManuscriptReport AnalyzeManuscript(IReadOnlyList<ChapterOutline> chapters)
    {
        var findings = new List<SceneFinding>();
        var perChapter = new List<(string, double, int)>();
        foreach (var chapter in chapters)
        {
            foreach (var scene in chapter.Scenes)
            {
                foreach (var finding in Analyze(scene.Text).Findings)
                {
                    findings.Add(new SceneFinding(scene.Id, scene.Title, chapter.Chapter.Title, finding, Snippet(scene.Text, finding)));
                }
            }

            var chapterText = string.Join("\n\n", chapter.Scenes.Select(scene => scene.Text));
            var chapterReport = Analyze(chapterText);
            perChapter.Add((chapter.Chapter.Title, chapterReport.Readability, chapterReport.Numbers.Words));
        }

        var overall = Analyze(string.Join("\n\n", chapters.SelectMany(chapter => chapter.Scenes).Select(scene => scene.Text)));
        return new ManuscriptReport(overall, findings, perChapter);
    }

    /// <summary>"Wortwiederholung", "Füllwort" …</summary>
    public static string NameOf(FindingKind kind) => kind switch
    {
        FindingKind.Repetition => "Wortwiederholung",
        FindingKind.FillerWord => "Füllwort",
        FindingKind.LongSentence => "Langer Satz",
        FindingKind.Passive => "Passiv",
        FindingKind.WeakVerb => "Schwaches Verb",
        FindingKind.StockPhrase => "Floskel",
        FindingKind.NominalStyle => "Nominalstil",
        FindingKind.SameStart => "Gleicher Satzanfang",
        FindingKind.DoubledWord => "Doppeltes Wort",
        _ => "Typografie",
    };

    /// <summary>What a kind of finding means, in one sentence.</summary>
    public static string DescriptionOf(FindingKind kind) => kind switch
    {
        FindingKind.Repetition => $"Dasselbe Wort kurz hintereinander (innerhalb von {RepetitionDistance} Wörtern).",
        FindingKind.FillerWord => "Wörter, die selten etwas hinzufügen: eigentlich, irgendwie, ziemlich, wirklich …",
        FindingKind.LongSentence => $"Sätze mit mehr als {LongSentenceWords} Wörtern.",
        FindingKind.Passive => "„wurde … gemacht“: Wer handelt? Aktiv ist oft lebendiger.",
        FindingKind.WeakVerb => "machen, tun, geben, bekommen: Ein genaueres Verb zeigt mehr.",
        FindingKind.StockPhrase => "Abgegriffene Wendungen wie „wie vom Blitz getroffen“.",
        FindingKind.NominalStyle => "Sätze mit vielen Substantiven auf -ung, -heit, -keit, -ion.",
        FindingKind.SameStart => "Mehrere Sätze hintereinander beginnen mit demselben Wort.",
        FindingKind.DoubledWord => "Dasselbe Wort zweimal direkt hintereinander („der der“).",
        _ => "Doppelte Leerzeichen, gerade Anführungszeichen, drei Punkte statt …, Bindestrich statt Gedankenstrich.",
    };

    /// <summary>The German words of the Flesch scale (after Amstad).</summary>
    public static string ReadabilityLabel(double value) => value switch
    {
        >= 90 => "sehr leicht",
        >= 80 => "leicht",
        >= 70 => "eher leicht",
        >= 60 => "mittel",
        >= 50 => "eher schwer",
        >= 30 => "schwer",
        _ => "sehr schwer",
    };

    /// <summary>The syllables of a German word (vowel groups; ei, ie, au, eu, äu count once).</summary>
    public static int Syllables(string word) => Math.Max(1, VowelGroupPattern().Count(word.ToLower(German)));

    /// <summary>The share of the characters inside quotation marks (dialogue), 0..1.</summary>
    public static double DialogueShare(string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        var inside = DialoguePattern().Matches(text).Sum(match => match.Length);
        return Math.Round(Math.Min(1, inside / (double)text.Length), 3);
    }

    // ---- Finders ---------------------------------------------------------------------------------------------------

    private static void FindRepetitions(List<TextWord> words, List<StyleFinding> findings)
    {
        var lastSeen = new Dictionary<string, int>();
        for (var index = 0; index < words.Count; index++)
        {
            var word = words[index].Value.ToLower(German);
            if (word.Length < 4 || StopWords.Contains(word) || word.All(char.IsDigit))
            {
                continue;
            }

            var stem = Stem(word);
            if (lastSeen.TryGetValue(stem, out var previous) && index - previous <= RepetitionDistance)
            {
                findings.Add(new StyleFinding(FindingKind.Repetition, words[index].Start, words[index].Length,
                    $"„{words[index].Value}“ kam {index - previous} Wörter vorher schon vor."));
            }

            lastSeen[stem] = index;
        }
    }

    private static void FindWords(List<TextWord> words, HashSet<string> list, FindingKind kind, Func<string, string> message, List<StyleFinding> findings)
    {
        foreach (var word in words)
        {
            if (list.Contains(word.Value.ToLower(German)))
            {
                findings.Add(new StyleFinding(kind, word.Start, word.Length, message(word.Value)));
            }
        }
    }

    private static void FindSentences(string text, List<TextSentence> sentences, List<StyleFinding> findings)
    {
        string? previousStart = null;
        var sameStarts = 0;
        foreach (var sentence in sentences)
        {
            if (sentence.Words.Count > LongSentenceWords)
            {
                findings.Add(new StyleFinding(FindingKind.LongSentence, sentence.Start, sentence.Length, $"Dieser Satz hat {sentence.Words.Count} Wörter."));
            }

            var lower = sentence.Words.Select(word => word.Value.ToLower(German)).ToList();
            var passiveAt = lower.FindIndex(word => PassiveAuxiliaries.Contains(word));
            if (passiveAt >= 0 && sentence.Words.Skip(passiveAt + 1).FirstOrDefault(word => IsParticiple(word.Value)) is { Value: not null } participle)
            {
                var start = sentence.Words[passiveAt].Start;
                findings.Add(new StyleFinding(FindingKind.Passive, start, participle.Start + participle.Length - start, "Passiv: Wer tut es?"));
            }

            var nominal = sentence.Words.Where(word => word.Value.Length > 6 && char.IsUpper(word.Value[0]) && NominalPattern().IsMatch(word.Value)).ToList();
            if (nominal.Count >= 3)
            {
                findings.Add(new StyleFinding(FindingKind.NominalStyle, sentence.Start, sentence.Length,
                    $"Viele Substantive ({string.Join(", ", nominal.Take(4).Select(word => word.Value))}): Ließe sich das mit Verben sagen?"));
            }

            var first = lower.Count > 0 ? lower[0] : null;
            if (first is not null && first == previousStart && !IsDialogueStart(text, sentence.Start))
            {
                sameStarts++;
                if (sameStarts >= 2)
                {
                    findings.Add(new StyleFinding(FindingKind.SameStart, sentence.Words[0].Start, sentence.Words[0].Length,
                        $"Schon der {sameStarts + 1}. Satz hintereinander beginnt mit „{sentence.Words[0].Value}“."));
                }
            }
            else
            {
                sameStarts = 0;
            }

            previousStart = first;
        }
    }

    private static void FindPhrases(string text, List<StyleFinding> findings)
    {
        foreach (var phrase in StockPhrases)
        {
            foreach (Match match in Regex.Matches(text, Regex.Escape(phrase).Replace(@"\ ", @"\s+"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                findings.Add(new StyleFinding(FindingKind.StockPhrase, match.Index, match.Length, $"Floskel „{match.Value}“: Wie würdest du es zum ersten Mal sagen?"));
            }
        }
    }

    private static void FindDoubledWords(string text, List<TextWord> words, List<StyleFinding> findings)
    {
        for (var index = 1; index < words.Count; index++)
        {
            var previous = words[index - 1];
            var current = words[index];
            var between = text[(previous.Start + previous.Length)..current.Start];
            if (string.Equals(previous.Value, current.Value, StringComparison.OrdinalIgnoreCase) && between.Length > 0 && between.All(character => character is ' ' or '\t'))
            {
                findings.Add(new StyleFinding(FindingKind.DoubledWord, previous.Start, current.Start + current.Length - previous.Start, $"„{current.Value}“ steht zweimal da."));
            }
        }
    }

    private static void FindTypography(string text, List<StyleFinding> findings)
    {
        foreach (Match match in DoubleSpacePattern().Matches(text))
        {
            findings.Add(new StyleFinding(FindingKind.Typography, match.Index, match.Length, "Mehrere Leerzeichen hintereinander."));
        }

        foreach (Match match in SpaceBeforePunctuationPattern().Matches(text))
        {
            findings.Add(new StyleFinding(FindingKind.Typography, match.Index, match.Length, "Leerzeichen vor einem Satzzeichen."));
        }

        foreach (Match match in ThreeDotsPattern().Matches(text))
        {
            findings.Add(new StyleFinding(FindingKind.Typography, match.Index, match.Length, "Drei Punkte: das Auslassungszeichen „…“ ist eins."));
        }

        foreach (Match match in HyphenDashPattern().Matches(text))
        {
            findings.Add(new StyleFinding(FindingKind.Typography, match.Index + 1, 1, "Bindestrich als Gedankenstrich: „–“ (Strg+Minus) ist der richtige."));
        }

        foreach (Match match in StraightQuotePattern().Matches(text))
        {
            findings.Add(new StyleFinding(FindingKind.Typography, match.Index, 1, "Gerades Anführungszeichen: im Deutschen „so“ oder »so«."));
        }
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    /// <summary>A rough stem: "Augen" and "Auge", "lief" and "liefen" meet (only endings are cut, never below four letters).</summary>
    private static string Stem(string word)
    {
        foreach (var ending in new[] { "ern", "en", "em", "er", "es", "e", "n", "s" })
        {
            if (word.Length - ending.Length >= 4 && word.EndsWith(ending, StringComparison.Ordinal))
            {
                return word[..^ending.Length];
            }
        }

        return word;
    }

    private static bool IsParticiple(string word)
    {
        var lower = word.ToLower(German);
        if (lower.Length < 5)
        {
            return false;
        }

        var hasGe = lower.StartsWith("ge", StringComparison.Ordinal) || ParticiplePrefixes.Any(prefix => lower.StartsWith(prefix + "ge", StringComparison.Ordinal));
        var inseparable = InseparablePrefixes.Any(prefix => lower.StartsWith(prefix, StringComparison.Ordinal)) && lower.EndsWith('t');
        return (hasGe && (lower.EndsWith('t') || lower.EndsWith("en", StringComparison.Ordinal))) || inseparable || lower.EndsWith("iert", StringComparison.Ordinal);
    }

    private static bool IsDialogueStart(string text, int start) => start > 0 && text[start - 1] is '„' or '"' or '»' or '«';

    private static string Snippet(string text, StyleFinding finding)
    {
        var from = Math.Max(0, finding.Start - 30);
        var to = Math.Min(text.Length, finding.Start + Math.Min(finding.Length, 120) + 40);
        return (from > 0 ? "…" : "") + text[from..to].Replace('\n', ' ') + (to < text.Length ? "…" : "");
    }

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private static readonly HashSet<string> FillerWords = new(StringComparer.Ordinal)
    {
        "eigentlich", "irgendwie", "ziemlich", "wirklich", "total", "quasi", "sozusagen", "gewissermaßen", "einigermaßen", "regelrecht",
        "durchaus", "ohnehin", "überhaupt", "halt", "eben", "einfach", "letztlich", "schlichtweg", "tatsächlich", "praktisch", "relativ",
        "vielleicht", "irgendwann", "irgendwo", "absolut", "äußerst", "ungemein", "fast", "beinahe", "wohl", "plötzlich", "allmählich",
    };

    private static readonly HashSet<string> WeakVerbs = new(StringComparer.Ordinal)
    {
        "machen", "macht", "machte", "machten", "gemacht", "tun", "tut", "tat", "taten", "getan", "bekam", "bekommen", "bekommt", "kriegen", "kriegte",
        "gekriegt", "befand", "befanden", "befindet", "befinden",
    };

    private static readonly HashSet<string> PassiveAuxiliaries = new(StringComparer.Ordinal)
    {
        "wird", "werden", "wurde", "wurden", "worden", "wirst", "werdet", "wurdest",
    };

    private static readonly string[] ParticiplePrefixes = ["ab", "an", "auf", "aus", "bei", "durch", "ein", "fest", "fort", "her", "hin", "los", "mit", "nach", "um", "vor", "weg", "zu", "zurück", "zusammen"];

    private static readonly string[] InseparablePrefixes = ["be", "emp", "ent", "er", "ge", "miss", "ver", "zer"];

    private static readonly string[] StockPhrases =
    [
        "wie aus heiterem Himmel", "wie vom Blitz getroffen", "Schmetterlinge im Bauch", "das Herz schlug bis zum Hals", "bis zum Hals schlug",
        "ein kalter Schauer", "lief ihm eiskalt den Rücken hinunter", "lief ihr eiskalt den Rücken hinunter", "die Zeit schien stillzustehen",
        "wie in Zeitlupe", "atmete erleichtert auf", "hielt den Atem an", "Bruchteil einer Sekunde", "aus dem Nichts", "wie ein Lauffeuer",
        "über beide Ohren", "ein Lächeln huschte", "Totenstille", "mucksmäuschenstill", "wie angewurzelt", "Tränen in den Augen", "Blut in den Adern gefror",
        "es war einmal", "ohne Vorwarnung", "seine Augen funkelten", "ihre Augen funkelten", "mit klopfendem Herzen", "den Tränen nahe", "zitterte wie Espenlaub",
    ];

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "eines", "und", "oder", "aber", "doch", "denn", "sondern",
        "ich", "du", "er", "sie", "es", "wir", "ihr", "mich", "dich", "sich", "uns", "euch", "ihn", "ihm", "ihnen", "mir", "dir", "mein", "meine", "meinen",
        "meinem", "meiner", "dein", "deine", "sein", "seine", "seinen", "seinem", "seiner", "seines", "ihre", "ihren", "ihrem", "ihrer", "ihres", "unser",
        "unsere", "euer", "eure", "ist", "war", "waren", "sind", "bin", "bist", "seid", "wäre", "wären", "hat", "hatte", "hatten", "haben", "habe", "hast",
        "hätte", "hätten", "wird", "werden", "wurde", "wurden", "kann", "konnte", "konnten", "können", "muss", "musste", "mussten", "müssen", "soll", "sollte",
        "will", "wollte", "darf", "durfte", "mag", "mochte", "nicht", "kein", "keine", "keinen", "keinem", "keiner", "auch", "noch", "schon", "nur", "mal",
        "ja", "nein", "so", "wie", "als", "wenn", "dass", "daß", "ob", "weil", "da", "dann", "nun", "jetzt", "hier", "dort", "mit", "von", "vom", "zu", "zum",
        "zur", "bei", "beim", "nach", "vor", "aus", "auf", "an", "am", "in", "im", "ins", "um", "für", "über", "unter", "durch", "gegen", "ohne", "bis", "seit",
        "zwischen", "hinter", "neben", "was", "wer", "wo", "wohin", "woher", "warum", "dies", "diese", "dieser", "diesen", "diesem", "dieses", "jener", "man",
        "alle", "alles", "allem", "allen", "etwas", "nichts", "viel", "viele", "mehr", "sehr", "immer", "wieder", "dabei", "darauf", "davon", "damit", "dazu",
        "sagte", "sagt", "sagen", "fragte", "ging", "kam", "einmal", "selbst", "ganz", "gar", "zwei", "drei", "eins", "denen", "deren", "dessen", "welche",
        "welcher", "welches", "hin", "her", "hatte", "habt", "gibt", "gab",
    };

    [GeneratedRegex(@"[aeiouyäöü]+")]
    private static partial Regex VowelGroupPattern();

    [GeneratedRegex(@"„[^“”\n]*[“”]|»[^«\n]*«|""[^""\n]*""|«[^»\n]*»")]
    private static partial Regex DialoguePattern();

    [GeneratedRegex(@"(ung|ungen|heit|heiten|keit|keiten|ion|ionen|ität|itäten|nis|nisse)$")]
    private static partial Regex NominalPattern();

    [GeneratedRegex(@"(?<=\S) {2,}(?=\S)")]
    private static partial Regex DoubleSpacePattern();

    [GeneratedRegex(@"(?<=[\p{L}\p{N}]) +[,.;:!?](?![.!?])")]
    private static partial Regex SpaceBeforePunctuationPattern();

    [GeneratedRegex(@"(?<!\.)\.\.\.(?!\.)")]
    private static partial Regex ThreeDotsPattern();

    [GeneratedRegex(@" - ")]
    private static partial Regex HyphenDashPattern();

    [GeneratedRegex(@"""")]
    private static partial Regex StraightQuotePattern();
}
