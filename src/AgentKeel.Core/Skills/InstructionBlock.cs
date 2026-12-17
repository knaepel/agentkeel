namespace AgentKeel.Core.Skills;

/// <summary>
/// The marked block AgentKeel keeps in the agents' global instruction files. Everything outside the
/// markers belongs to the user and is preserved.
/// </summary>
public static class InstructionBlock
{
    public const string Begin = "<!-- agentkeel:begin -->";
    public const string End = "<!-- agentkeel:end -->";

    /// <summary>Block content when the catalog has no <c>instructions/global.md</c>.</summary>
    public static string DefaultBody(string skillsDirectory) =>
        $"""
        ## Shared agent skills

        - Shared skills live in `{skillsDirectory}`, one folder per scope; AgentKeel links them into the agents and repositories.
        - Edit a skill in its catalog folder or through its link. Never replace a linked skill folder with a local copy.
        - Create new skills in the catalog under the matching scope, then run `keel skills apply`.
        - Workspace scopes apply only inside their workspace; do not assume their skills exist elsewhere.
        """;

    /// <summary>Inserts or replaces the block in <paramref name="content"/>.</summary>
    /// <exception cref="FormatException">The markers are unbalanced, repeated or out of order.</exception>
    public static string Apply(string content, string body)
    {
        var block = Begin + "\n" + body.Trim('\n', '\r') + "\n" + End;
        if (Locate(content, Begin, End) is { } current)
        {
            return content[..current.Start] + block + content[current.End..];
        }
        return content.TrimEnd() + (content.Trim().Length > 0 ? "\n\n" : string.Empty) + block + "\n";
    }

    /// <summary>Takes the block out again; everything around it stays.</summary>
    /// <exception cref="FormatException">The markers are unbalanced, repeated or out of order.</exception>
    public static string Remove(string content)
    {
        if (Locate(content, Begin, End) is not { } range)
        {
            return content;
        }
        return Remove(content, range).TrimEnd() is { Length: > 0 } rest ? rest + "\n" : string.Empty;
    }

    private static (int Start, int End)? Locate(string content, string begin, string end)
    {
        var beginCount = Count(content, begin);
        var endCount = Count(content, end);
        if (beginCount == 0 && endCount == 0)
        {
            return null;
        }
        if (beginCount != 1 || endCount != 1)
        {
            throw new FormatException($"Malformed instruction block: expected one '{begin}' and one '{end}'. Repair the file by hand.");
        }
        var start = content.IndexOf(begin, StringComparison.Ordinal);
        var finish = content.IndexOf(end, StringComparison.Ordinal);
        if (finish < start)
        {
            throw new FormatException($"Malformed instruction block: '{end}' comes before '{begin}'. Repair the file by hand.");
        }
        return (start, finish + end.Length);
    }

    private static string Remove(string content, (int Start, int End) range)
    {
        var end = range.End;
        while (end < content.Length && content[end] is '\n' or '\r')
        {
            end++;
        }
        return content[..range.Start] + content[end..];
    }

    private static int Count(string content, string marker)
    {
        var count = 0;
        for (var i = content.IndexOf(marker, StringComparison.Ordinal); i >= 0; i = content.IndexOf(marker, i + marker.Length, StringComparison.Ordinal))
        {
            count++;
        }
        return count;
    }
}
