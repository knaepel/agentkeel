namespace AgentKeel.Core.Skills;

/// <summary>
/// The <c>---</c> header of a <c>SKILL.md</c>. Only flat <c>key: value</c> lines are read; indented lines
/// belong to the key above them (nested metadata) and are kept out of the result. No YAML library needed.
/// </summary>
public sealed record SkillFrontmatter(IReadOnlyDictionary<string, string> Values)
{
    public const int MaxDescriptionLength = 1024;

    public string? Name => Values.GetValueOrDefault("name");

    public string? Description => Values.GetValueOrDefault("description");

    /// <summary>Parses the header; problems describe why it is not usable.</summary>
    public static (SkillFrontmatter? Frontmatter, IReadOnlyList<string> Problems) Parse(string content)
    {
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd() != "---")
        {
            return (null, ["missing front matter: the file must start with a '---' line"]);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var problems = new List<string>();
        string? lastKey = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.TrimEnd() == "---")
            {
                return (new SkillFrontmatter(values), problems);
            }
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith('#'))
            {
                continue;
            }
            if (char.IsWhiteSpace(line[0]))
            {
                if (lastKey is null)
                {
                    problems.Add($"line {i + 1}: indented line without a key above it");
                }
                else if (lastKey == "description")
                {
                    problems.Add("description must be a single line");
                }
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                problems.Add($"line {i + 1}: expected 'key: value'");
                continue;
            }
            var key = line[..colon].Trim();
            var value = Unquote(line[(colon + 1)..].Trim());
            if (!values.TryAdd(key, value))
            {
                problems.Add($"duplicate key '{key}'");
            }
            if (key == "description" && value is "|" or "|-" or ">" or ">-")
            {
                problems.Add("description must be a single line");
            }
            lastKey = key;
        }
        return (null, ["front matter is not closed with a '---' line"]);
    }

    /// <summary>Checks the rules agents enforce: name equals the folder name, short single-line description.</summary>
    public static IReadOnlyList<string> Validate(string content, string directoryName)
    {
        var (frontmatter, problems) = Parse(content);
        var result = new List<string>(problems);
        if (frontmatter is null)
        {
            return result;
        }
        if (string.IsNullOrEmpty(frontmatter.Name))
        {
            result.Add("'name' is missing");
        }
        else if (frontmatter.Name != directoryName)
        {
            result.Add($"'name' is '{frontmatter.Name}' but the folder is '{directoryName}'");
        }
        if (string.IsNullOrEmpty(frontmatter.Description))
        {
            result.Add("'description' is missing");
        }
        else if (frontmatter.Description.Length > MaxDescriptionLength)
        {
            result.Add($"'description' has {frontmatter.Description.Length} characters, at most {MaxDescriptionLength} are allowed");
        }
        return result.Distinct().ToList();
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\'')
            ? value[1..^1]
            : value;
}
