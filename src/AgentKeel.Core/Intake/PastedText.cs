using System.Text;
using System.Text.RegularExpressions;

namespace AgentKeel.Core.Intake;

/// <summary>Cleans up what people copy from READMEs: code fences, shell prompts, line continuations.</summary>
internal static partial class PastedText
{
    /// <summary>The fenced code blocks of a Markdown excerpt, or the whole text when it has none.</summary>
    public static IReadOnlyList<string> Blocks(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        var blocks = Fence().Matches(normalized).Select(m => m.Groups["body"].Value.Trim()).Where(b => b.Length > 0).ToList();
        if (blocks.Count == 0)
        {
            return normalized.Length == 0 ? [] : [normalized];
        }
        // Text around the fences may hold install links (badges); keep it as a last candidate.
        var rest = Fence().Replace(normalized, "\n").Trim();
        if (rest.Length > 0)
        {
            blocks.Add(rest);
        }
        return blocks;
    }

    /// <summary>Only the fenced code blocks of a Markdown document.</summary>
    public static IReadOnlyList<string> Fenced(string markdown) =>
        Fence().Matches(markdown.Replace("\r\n", "\n", StringComparison.Ordinal))
            .Select(m => m.Groups["body"].Value.Trim())
            .Where(b => b.Length > 0)
            .ToList();

    /// <summary>
    /// Joins continued lines (<c>\</c>, PowerShell <c>`</c>, cmd <c>^</c>) and strips shell prompts, so each
    /// command is one line.
    /// </summary>
    public static IReadOnlyList<string> CommandLines(string block)
    {
        var joined = Continuation().Replace(block, " ");
        return joined.Split('\n')
            .Select(l => Prompt().Replace(l.Trim(), string.Empty).Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();
    }

    /// <summary>Upper snake case from free text: <c>&lt;your api key&gt;</c> becomes <c>YOUR_API_KEY</c>.</summary>
    public static string Identifier(string text)
    {
        var b = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                b.Append(char.ToUpperInvariant(c));
            }
            else if (b.Length > 0 && b[^1] != '_')
            {
                b.Append('_');
            }
        }
        return b.ToString().Trim('_');
    }

    [GeneratedRegex(@"^[ \t]*```[^\n]*\n(?<body>.*?)^[ \t]*```[ \t]*$", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex Fence();

    [GeneratedRegex(@"[ \t]*[\\`^][ \t]*\n[ \t]*")]
    private static partial Regex Continuation();

    [GeneratedRegex(@"^(\$|>|PS[^>]*>|%)\s+")]
    private static partial Regex Prompt();
}

/// <summary>Splits a command line into words the way a POSIX shell does for the cases found in READMEs.</summary>
internal static class ShellWords
{
    public static List<string> Split(string line)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        var inWord = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            switch (c)
            {
                case '\'':
                    inWord = true;
                    var end = line.IndexOf('\'', i + 1);
                    if (end < 0)
                    {
                        end = line.Length;
                    }
                    current.Append(line, i + 1, end - i - 1);
                    i = end;
                    break;
                case '"':
                    inWord = true;
                    for (i++; i < line.Length && line[i] != '"'; i++)
                    {
                        if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] is '"' or '\\' or '$' or '`')
                        {
                            i++;
                        }
                        current.Append(line[i]);
                    }
                    break;
                case '\\' when i + 1 < line.Length:
                    inWord = true;
                    current.Append(line[++i]);
                    break;
                case ' ' or '\t':
                    if (inWord)
                    {
                        words.Add(current.ToString());
                        current.Clear();
                        inWord = false;
                    }
                    break;
                default:
                    inWord = true;
                    current.Append(c);
                    break;
            }
        }
        if (inWord)
        {
            words.Add(current.ToString());
        }
        return words;
    }
}
