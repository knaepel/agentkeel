namespace AgentKeel.Core.Mcp;

/// <summary>
/// Follows a TOML file line by line and says whether a value is still open after a line: an array or
/// inline table spread over several lines, or a multi-line string. The line-based writers need this so
/// that a line inside such a value is never taken for a key or a table header.
/// </summary>
internal sealed class TomlValueScanner
{
    private int _depth;
    private string? _multiLine;

    /// <summary>True when the next line continues the value the last line left open.</summary>
    public bool IsOpen => _depth > 0 || _multiLine is not null;

    public void Feed(string line)
    {
        // Brackets before the "=" of a top-level line belong to a table header, not to a value.
        var inValue = IsOpen;
        for (var i = 0; i < line.Length; i++)
        {
            if (_multiLine is { } closing)
            {
                if (closing == "\"\"\"" && line[i] == '\\')
                {
                    i++;
                }
                else if (string.CompareOrdinal(line, i, closing, 0, 3) == 0)
                {
                    _multiLine = null;
                    i += 2;
                }
                continue;
            }
            var c = line[i];
            if (c == '#')
            {
                return;
            }
            if (c is '"' or '\'')
            {
                var triple = new string(c, 3);
                if (inValue && string.CompareOrdinal(line, i, triple, 0, 3) == 0)
                {
                    _multiLine = triple;
                    i += 2;
                    continue;
                }
                i = EndOfString(line, i, c);
            }
            else if (c == '=' && _depth == 0)
            {
                inValue = true;
            }
            else if (inValue && c is '[' or '{')
            {
                _depth++;
            }
            else if (inValue && c is ']' or '}' && _depth > 0)
            {
                _depth--;
            }
        }
    }

    private static int EndOfString(string line, int start, char quote)
    {
        for (var i = start + 1; i < line.Length; i++)
        {
            if (quote == '"' && line[i] == '\\')
            {
                i++;
            }
            else if (line[i] == quote)
            {
                return i;
            }
        }
        return line.Length;
    }
}
