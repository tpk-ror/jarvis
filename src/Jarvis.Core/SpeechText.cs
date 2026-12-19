using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>
/// Turns a reply that arrives in pieces into sentences to say. Each sentence is ready as soon
/// as it ends, so the voice can start while Claude is still writing. Formatting is dropped,
/// and code and tables are only mentioned.
/// </summary>
public sealed partial class SpeechText
{
    private const int LongSentence = 240;
    private const string CodeNote = "There's some code on screen.", TableNote = "There's a table on screen.";

    private readonly StringBuilder _line = new();
    private bool _isCode, _isTable;

    /// <summary>Takes the next piece and returns the sentences it finished.</summary>
    public IReadOnlyList<string> Add(string piece)
    {
        var ready = new List<string>();
        foreach (char c in piece)
        {
            if (c == '\n')
            {
                EndLine(ready);
                continue;
            }
            if (char.IsWhiteSpace(c)) EndSentence(ready);
            _line.Append(c);
        }
        return ready;
    }

    /// <summary>Returns what is left once the reply, or a part of it, is complete.</summary>
    public IReadOnlyList<string> Flush()
    {
        var ready = new List<string>();
        EndLine(ready);
        _isCode = _isTable = false;
        return ready;
    }

    private void EndSentence(List<string> ready)
    {
        if (_isCode || _line.Length == 0) return;
        string text = _line.ToString();
        string start = text.TrimStart();
        if (start.Length == 0 || start[0] == '|' || MayBeFence(start)) return;

        bool isSentence = SentenceEnd().IsMatch(text) && !Abbreviation().IsMatch(text) && !ListNumber().IsMatch(text);
        bool isLongPart = text.Length > LongSentence && text[^1] is ',' or ';' or ':';
        bool isInsideLink = text.LastIndexOf('[') > text.LastIndexOf(']') || text.LastIndexOf("](", StringComparison.Ordinal) > text.LastIndexOf(')');
        if ((isSentence || isLongPart) && !isInsideLink)
        {
            _line.Clear();
            Say(text, ready);
        }
    }

    private void EndLine(List<string> ready)
    {
        string text = _line.ToString();
        _line.Clear();
        string start = text.Trim();

        if (start.StartsWith("```", StringComparison.Ordinal) || start.StartsWith("~~~", StringComparison.Ordinal))
        {
            _isCode = !_isCode;
            if (_isCode) ready.Add(CodeNote);
            return;
        }
        if (_isCode) return;

        bool isTable = start.StartsWith('|');
        if (isTable && !_isTable) ready.Add(TableNote);
        _isTable = isTable;
        if (!isTable && !Rule().IsMatch(start)) Say(text, ready);
    }

    /// <summary>The line may still turn out to open a block of code.</summary>
    private static bool MayBeFence(string start) =>
        start.StartsWith("```", StringComparison.Ordinal) || start.StartsWith("~~~", StringComparison.Ordinal);

    private static void Say(string text, List<string> ready)
    {
        text = LineMark().Replace(text, "");
        text = Link().Replace(text, "$1");
        text = Url().Replace(text, "a link");
        text = FilePath().Replace(text, "${last}");
        text = text.Replace("→", " to ").Replace(" — ", ", ").Replace(" – ", ", ").Replace('_', ' ');

        var spoken = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            bool isMark = rune.Value is '*' or '`' or '~';
            // Emoji and check marks have no useful sound; a degree sign does.
            const int pictureStyle = 0xFE0F;
            bool isPicture = rune.Value == pictureStyle || (rune.Value != '°'
                && Rune.GetUnicodeCategory(rune) is UnicodeCategory.OtherSymbol or UnicodeCategory.Format);
            if (!isMark && !isPicture) spoken.Append(rune);
        }

        string result = Spaces().Replace(spoken.ToString(), " ").Trim();
        if (!result.Any(char.IsLetterOrDigit)) return;
        // Headings and list items often end bare; a full stop gives the voice its pause.
        ready.Add(char.IsLetterOrDigit(result[^1]) ? result + "." : result);
    }

    [GeneratedRegex("""[.!?]["'”’)\]*_`]*$""")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"(?:^|[\s(])(?:e\.g|i\.e|etc|vs|approx|Mr|Mrs|Ms|Dr|St|No)\.$", RegexOptions.IgnoreCase)]
    private static partial Regex Abbreviation();

    [GeneratedRegex(@"^\s*\d+\.$")]
    private static partial Regex ListNumber();

    [GeneratedRegex(@"^(?:[-*_]\s*){3,}$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"^\s*(?:(?:#{1,6}|>|[-*+]|\d+[.)])\s+)*(?:\[[ xX]\]\s+)?")]
    private static partial Regex LineMark();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"https?://[^\s)]+[^\s).,;:!?]")]
    private static partial Regex Url();

    /// <summary>Keeps the last part of a path: one with a root, or one that ends in a file.</summary>
    [GeneratedRegex(@"(?<![\w/\\.])(?:(?:[A-Za-z]:|~|\.{1,2})?(?:[\\/][\w.\-@]+)*[\\/](?<last>[\w.\-@]*[\w\-@])|(?:[\w.\-@]+[\\/])+(?<last>[\w\-@]+\.\w{1,6}))(?::\d+)*[\\/]?", RegexOptions.CultureInvariant)]
    private static partial Regex FilePath();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
