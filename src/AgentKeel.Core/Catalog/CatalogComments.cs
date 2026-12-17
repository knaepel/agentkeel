using System.Text;
using System.Text.RegularExpressions;

namespace AgentKeel.Core.Catalog;

/// <summary>
/// Carries the comments of a hand-edited server file over when AgentKeel rewrites it. A catalog file is
/// meant to be read and edited without AgentKeel, so a note someone left there must survive a save
/// from the app. Comments belong to the key or table below them, or to the end of a key's line; a
/// comment block followed by a blank line at the top is the file's header.
/// </summary>
internal static partial class CatalogComments
{
    private const string Header = "\0header";
    private const string Trailer = "\0end";

    public static string Carry(string previous, string fresh)
    {
        var (above, beside) = Read(previous);
        if (above.Count == 0 && beside.Count == 0)
        {
            return fresh;
        }

        var result = new StringBuilder();
        if (above.TryGetValue(Header, out var header))
        {
            result.AppendJoin('\n', header).Append("\n\n");
        }
        var table = string.Empty;
        foreach (var line in Lines(fresh))
        {
            var id = Id(line, ref table);
            if (id is not null && above.TryGetValue(id, out var comments))
            {
                result.AppendJoin('\n', comments).Append('\n');
            }
            result.Append(line);
            if (id is not null && beside.TryGetValue(id, out var note))
            {
                result.Append("  ").Append(note);
            }
            result.Append('\n');
        }
        if (above.TryGetValue(Trailer, out var trailer))
        {
            result.Append('\n').AppendJoin('\n', trailer).Append('\n');
        }
        return result.ToString();
    }

    private static (Dictionary<string, List<string>> Above, Dictionary<string, string> Beside) Read(string content)
    {
        var above = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var beside = new Dictionary<string, string>(StringComparer.Ordinal);
        var pending = new List<string>();
        var table = string.Empty;
        var atTop = true;
        foreach (var line in Lines(content))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('#'))
            {
                pending.Add(trimmed);
                continue;
            }
            if (trimmed.Length == 0)
            {
                if (atTop && pending.Count > 0)
                {
                    above[Header] = [.. pending];
                    pending.Clear();
                }
                atTop = false;
                continue;
            }
            atTop = false;
            if (Id(line, ref table) is not { } id)
            {
                // The inside of a multi-line value: its comments stay with the next key.
                continue;
            }
            if (pending.Count > 0)
            {
                above[id] = [.. pending];
                pending.Clear();
            }
            if (TrailingComment(line) is { } note)
            {
                beside[id] = note;
            }
        }
        if (pending.Count > 0)
        {
            above[Trailer] = pending;
        }
        return (above, beside);
    }

    /// <summary>Names a key line or table header so the same line can be found in the rewritten file.</summary>
    private static string? Id(string line, ref string table)
    {
        var trimmed = line.Trim();
        if (TableLine().Match(trimmed) is { Success: true } header)
        {
            table = header.Groups["name"].Value.Trim();
            return "[" + table + "]";
        }
        return KeyLine().Match(trimmed) is { Success: true } key ? table + "/" + key.Groups["key"].Value.Trim('"', '\'') : null;
    }

    /// <summary>The comment after a value, found outside of quoted text.</summary>
    private static string? TrailingComment(string line)
    {
        char? quote = null;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote is null && c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == quote && (c == '\'' || !Escaped(line, i)))
            {
                quote = null;
            }
            else if (c == '#' && quote is null)
            {
                return line[i..].TrimEnd();
            }
        }
        return null;
    }

    private static bool Escaped(string line, int index)
    {
        var slashes = 0;
        while (index - slashes - 1 >= 0 && line[index - slashes - 1] == '\\')
        {
            slashes++;
        }
        return slashes % 2 == 1;
    }

    private static string[] Lines(string content) => content.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    [GeneratedRegex(@"^\[(?<name>[^\[\]]+)\]\s*(#.*)?$")]
    private static partial Regex TableLine();

    [GeneratedRegex(@"^(?<key>[A-Za-z0-9_-]+|""[^""]+""|'[^']+')\s*=")]
    private static partial Regex KeyLine();
}
