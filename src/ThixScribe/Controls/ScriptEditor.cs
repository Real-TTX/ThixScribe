using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Search;
using MatDesktop;
using ThixScribe.Core.Business;
using ThixScribe.Core.Models;

namespace ThixScribe.Controls;

/// <summary>
/// The text of a scene (AvaloniaEdit), laid out like a page: a column of the chosen width in the middle, the chosen face, size and line
/// spacing. What it shows in the text: *kursiv* in italics and **fett** in bold (the asterisks faint), separator lines faint, the names of
/// the project's characters, places … in the accent (the editor finds them by name and aliases), and – when asked – the style findings
/// underlined. It offers the formatting (bold, italic, separator), the search of the scene, selecting a place, and the typewriter
/// scrolling: the line with the caret stays in the middle. One code base for every editor of the app (several can live side by side).
/// </summary>
public sealed partial class ScriptEditor : UserControl
{
    private readonly TextEditor _editor = new();
    private readonly Border _page = new();
    private readonly EmphasisColorizer _emphasis;
    private readonly NameColorizer _names;
    private readonly FindingColorizer _findings;
    private SearchPanel? _search;
    private bool _isLoading;
    private bool _typewriter;

    public ScriptEditor()
    {
        _editor.WordWrap = true;
        _editor.ShowLineNumbers = false;
        _editor.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        _editor.Options.HighlightCurrentLine = false;
        _editor.Options.EnableHyperlinks = false;
        _editor.Options.EnableEmailHyperlinks = false;
        _editor.Options.AllowScrollBelowDocument = true;
        _editor.Options.EnableRectangularSelection = false;
        _editor.Options.ConvertTabsToSpaces = false;
        _editor.Padding = new Thickness(0, 28, 0, 28);
        _editor.Use(TextEditor.BackgroundProperty, "Mat.Surface");
        _editor.Use(TextEditor.ForegroundProperty, "Mat.Text");
        AutomationProperties.SetName(_editor, T("Text der Szene", "Text of the scene"));

        _emphasis = new EmphasisColorizer(this);
        _names = new NameColorizer(this);
        _findings = new FindingColorizer(this);
        _editor.TextArea.TextView.LineTransformers.Add(_emphasis);
        _editor.TextArea.TextView.LineTransformers.Add(_names);
        _editor.TextArea.TextView.LineTransformers.Add(_findings);
        _editor.TextChanged += (_, _) =>
        {
            if (!_isLoading)
            {
                TextEdited?.Invoke(this, EventArgs.Empty);
            }
        };
        _editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            CaretMoved?.Invoke(this, EventArgs.Empty);
            if (_typewriter)
            {
                Dispatcher.UIThread.Post(CenterCaret, DispatcherPriority.Background);
            }
        };

        _page.Child = _editor;
        _page.HorizontalAlignment = HorizontalAlignment.Center;
        _page.Padding = new Thickness(40, 0);
        Content = _page;
        ActualThemeVariantChanged += (_, _) => Redraw();
    }

    /// <summary>The user changed the text (typing, pasting, formatting, undo) – not <see cref="Load"/>.</summary>
    public event EventHandler? TextEdited;

    public event EventHandler? CaretMoved;

    public TextEditor Editor => _editor;

    public string Text => _editor.Document?.Text ?? "";

    public int CaretOffset => _editor.CaretOffset;

    public int CaretLine => _editor.TextArea.Caret.Line;

    public int CaretColumn => _editor.TextArea.Caret.Column;

    public bool IsReadOnly
    {
        get => _editor.IsReadOnly;
        set => _editor.IsReadOnly = value;
    }

    /// <summary>Shows a text (a new document: the undo history starts over).</summary>
    public void Load(string text, bool isReadOnly)
    {
        _isLoading = true;
        try
        {
            _editor.Document = new TextDocument(text.Replace("\r\n", "\n"));
            _editor.IsReadOnly = isReadOnly;
            _editor.CaretOffset = 0;
            _findings.Set([]);
        }
        finally
        {
            _isLoading = false;
        }

        _search?.Close();
        Redraw();
    }

    /// <summary>Puts a text from elsewhere in (the cloud) and keeps the caret near where it was.</summary>
    public void Replace(string text)
    {
        var caret = _editor.CaretOffset;
        _isLoading = true;
        try
        {
            _editor.Document.Text = text.Replace("\r\n", "\n");
            _editor.CaretOffset = Math.Min(caret, _editor.Document.TextLength);
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>Face, size, line spacing, width of the column and the typewriter scrolling of the settings.</summary>
    public void Apply(AppSettings settings, bool isFocusMode = false)
    {
        _editor.FontFamily = settings.EditorFont switch
        {
            EditorFont.Mono => new FontFamily("Courier New, Menlo, Consolas, monospace"),
            EditorFont.Sans => this.TryFindResource("Mat.Font", out var font) && font is FontFamily family ? family : FontFamily.Default,
            _ => new FontFamily("Georgia, Iowan Old Style, Cambria, Times New Roman, serif"),
        };
        _editor.FontSize = settings.EditorFontSize + (isFocusMode ? 2 : 0);
        _editor.Options.LineHeightFactor = settings.LineSpacing;
        _page.MaxWidth = settings.TextWidth == 0 ? double.PositiveInfinity : settings.TextWidth + 80;
        _page.HorizontalAlignment = settings.TextWidth == 0 ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        _typewriter = settings.TypewriterScrolling;
        Redraw();
    }

    /// <summary>The names the editor marks (characters, places … of the project).</summary>
    public void SetNames(IEnumerable<string> names)
    {
        _names.Set(names);
        Redraw();
    }

    /// <summary>The style findings the editor underlines (empty: none).</summary>
    public void SetFindings(IReadOnlyList<StyleFinding> findings)
    {
        _findings.Set(findings);
        Redraw();
    }

    public void FocusText() => _editor.TextArea.Focus();

    /// <summary>Selects a place of the text and brings it into the middle of the view.</summary>
    public void Select(int start, int length)
    {
        var textLength = _editor.Document.TextLength;
        start = Math.Clamp(start, 0, textLength);
        length = Math.Clamp(length, 0, textLength - start);
        _editor.Select(start, length);
        _editor.CaretOffset = start + length;
        var location = _editor.Document.GetLocation(start);
        _editor.ScrollTo(location.Line, location.Column);
        Dispatcher.UIThread.Post(() =>
        {
            CenterOn(start);
            FocusText();
        }, DispatcherPriority.Background);
    }

    /// <summary>*kursiv* (one asterisk) or **fett** (two) around the selection – or away again; without a selection the marks wait for the word.</summary>
    public void ToggleEmphasis(string marks)
    {
        if (_editor.IsReadOnly)
        {
            return;
        }

        var document = _editor.Document;
        var start = _editor.SelectionStart;
        var length = _editor.SelectionLength;
        document.BeginUpdate();
        try
        {
            if (length == 0)
            {
                document.Insert(start, marks + marks);
                _editor.CaretOffset = start + marks.Length;
                return;
            }

            var text = document.GetText(start, length);
            if (text.Length >= 2 * marks.Length && text.StartsWith(marks, StringComparison.Ordinal) && text.EndsWith(marks, StringComparison.Ordinal))
            {
                var inner = text[marks.Length..^marks.Length];
                document.Replace(start, length, inner);
                _editor.Select(start, inner.Length);
                return;
            }

            var wrapped = start >= marks.Length && start + length + marks.Length <= document.TextLength
                          && document.GetText(start - marks.Length, marks.Length) == marks && document.GetText(start + length, marks.Length) == marks;
            if (wrapped)
            {
                document.Remove(start + length, marks.Length);
                document.Remove(start - marks.Length, marks.Length);
                _editor.Select(start - marks.Length, length);
                return;
            }

            document.Replace(start, length, marks + text + marks);
            _editor.Select(start + marks.Length, length);
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>A line "* * *" at the caret: a break inside the scene (time jump, change of place).</summary>
    public void InsertSeparator()
    {
        if (_editor.IsReadOnly)
        {
            return;
        }

        var offset = _editor.CaretOffset;
        var document = _editor.Document;
        var before = offset > 0 && document.GetCharAt(offset - 1) != '\n' ? "\n\n" : offset > 1 && document.GetCharAt(offset - 2) != '\n' ? "\n" : "";
        var insert = before + "* * *\n\n";
        document.Insert(offset, insert);
        _editor.CaretOffset = offset + insert.Length;
    }

    /// <summary>Opens the search of this scene (Ctrl/Cmd+F), with a word to look for.</summary>
    public void OpenSearch(string? pattern = null)
    {
        _search ??= SearchPanel.Install(_editor);
        if (!string.IsNullOrEmpty(pattern))
        {
            _search.SearchPattern = pattern;
        }

        _search.Open();
    }

    private void CenterCaret() => CenterOn(_editor.CaretOffset);

    /// <summary>Scrolls so the line of <paramref name="offset"/> is in the middle of the view.</summary>
    private void CenterOn(int offset)
    {
        var textView = _editor.TextArea.TextView;
        if (_editor.Document is null || textView.Bounds.Height <= 0)
        {
            return;
        }

        var location = _editor.Document.GetLocation(Math.Clamp(offset, 0, _editor.Document.TextLength));
        textView.EnsureVisualLines();
        var position = textView.GetVisualPosition(new TextViewPosition(location), VisualYPosition.LineMiddle);
        _editor.ScrollToVerticalOffset(Math.Max(0, position.Y - textView.Bounds.Height / 2));
    }

    private void Redraw() => _editor.TextArea.TextView.Redraw();

    /// <summary>A brush of MatDesktop's theme for the current light or dark (the colourizers are no controls).</summary>
    internal IBrush ThemeBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : NoBrush;

    private static readonly IBrush NoBrush = new SolidColorBrush();

    /// <summary>*kursiv*, **fett** and ***beides***: the text in its style, the asterisks faint; a separator line faint.</summary>
    private sealed partial class EmphasisColorizer(ScriptEditor owner) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            var text = CurrentContext.Document.GetText(line);
            if (TextStatistics.IsSeparator(text))
            {
                if (line.Length > 0)
                {
                    ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(owner.ThemeBrush("Mat.TextFaint")));
                }

                return;
            }

            foreach (Match match in EmphasisPattern().Matches(text))
            {
                var marks = match.Groups["marks"].Value.Length;
                var start = line.Offset + match.Index;
                var end = start + match.Length;
                ChangeLinePart(start + marks, end - marks, element =>
                {
                    var face = element.TextRunProperties.Typeface;
                    element.TextRunProperties.SetTypeface(new Typeface(face.FontFamily,
                        marks is 1 or 3 ? FontStyle.Italic : face.Style,
                        marks >= 2 ? FontWeight.Bold : face.Weight));
                });
                var faint = owner.ThemeBrush("Mat.TextFaint");
                ChangeLinePart(start, start + marks, element => element.TextRunProperties.SetForegroundBrush(faint));
                ChangeLinePart(end - marks, end, element => element.TextRunProperties.SetForegroundBrush(faint));
            }
        }

        [GeneratedRegex(@"(?<marks>\*{1,3})(?<text>[^*\n]+?)\k<marks>")]
        private static partial Regex EmphasisPattern();
    }

    /// <summary>The names of the project's elements in the accent text colour (whole words only).</summary>
    private sealed class NameColorizer(ScriptEditor owner) : DocumentColorizingTransformer
    {
        private Regex? _pattern;

        public void Set(IEnumerable<string> names)
        {
            var list = names.Where(name => name.Length >= 2).Distinct(StringComparer.Ordinal).OrderByDescending(name => name.Length).Select(Regex.Escape).ToList();
            _pattern = list.Count == 0 ? null : new Regex($@"(?<![\p{{L}}\p{{N}}])(?:{string.Join('|', list)})(?![\p{{L}}\p{{N}}])", RegexOptions.CultureInvariant);
        }

        protected override void ColorizeLine(DocumentLine line)
        {
            if (_pattern is null || line.Length == 0)
            {
                return;
            }

            var text = CurrentContext.Document.GetText(line);
            foreach (Match match in _pattern.Matches(text))
            {
                ChangeLinePart(line.Offset + match.Index, line.Offset + match.Index + match.Length,
                    element => element.TextRunProperties.SetForegroundBrush(owner.ThemeBrush("Mat.AccentText")));
            }
        }
    }

    /// <summary>The style findings: a soft warning background and a warning underline.</summary>
    private sealed class FindingColorizer(ScriptEditor owner) : DocumentColorizingTransformer
    {
        private IReadOnlyList<StyleFinding> _findings = [];

        public void Set(IReadOnlyList<StyleFinding> findings) => _findings = findings;

        protected override void ColorizeLine(DocumentLine line)
        {
            if (_findings.Count == 0 || line.Length == 0)
            {
                return;
            }

            foreach (var finding in _findings)
            {
                var start = Math.Max(finding.Start, line.Offset);
                var end = Math.Min(finding.Start + finding.Length, line.EndOffset);
                if (end <= start || end > CurrentContext.Document.TextLength)
                {
                    continue;
                }

                ChangeLinePart(start, end, element =>
                {
                    element.TextRunProperties.SetBackgroundBrush(owner.ThemeBrush("Mat.WarningBg"));
                    element.TextRunProperties.SetTextDecorations(
                    [
                        new TextDecoration { Location = TextDecorationLocation.Underline, Stroke = owner.ThemeBrush("Mat.Warning"), StrokeThickness = 1.5 },
                    ]);
                });
            }
        }
    }
}
