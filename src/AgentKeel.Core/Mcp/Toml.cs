using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tomlyn;
using Tomlyn.Model;

namespace AgentKeel.Core.Mcp;

/// <summary>TOML parsing through the source-generated context, plus a minimal emitter for the values AgentKeel writes.</summary>
internal static partial class Toml
{
    public static TomlTable Parse(string content)
    {
        try
        {
            return TomlSerializer.Deserialize(content, TomlContext.Default.TomlTable) ?? [];
        }
        catch (Exception e) when (e is not McpConfigException)
        {
            throw new McpConfigException($"Invalid TOML: {e.Message}", e);
        }
    }

    public static string? Text(TomlTable table, string key) =>
        table.TryGetValue(key, out var value) ? value as string : null;

    public static int? Number(TomlTable table, string key) =>
        table.TryGetValue(key, out var value) && value is long number and >= int.MinValue and <= int.MaxValue ? (int)number : null;

    public static IReadOnlyList<string> Strings(TomlTable table, string key) =>
        table.TryGetValue(key, out var value) && value is TomlArray array
            ? array.Select(a => Convert.ToString(a, CultureInfo.InvariantCulture) ?? string.Empty).ToList()
            : [];

    public static Dictionary<string, string> Map(TomlTable table, string key) =>
        table.TryGetValue(key, out var value) && value is TomlTable map
            ? map.ToDictionary(p => p.Key, p => Convert.ToString(p.Value, CultureInfo.InvariantCulture) ?? string.Empty)
            : [];

    public static string Key(string key) => BareKey().IsMatch(key) ? key : String(key);

    public static string String(string value)
    {
        var builder = new StringBuilder("\"");
        foreach (var c in value)
        {
            builder.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ when char.IsControl(c) => $"\\u{(int)c:X4}",
                _ => c.ToString(),
            });
        }
        return builder.Append('"').ToString();
    }

    public static string Array(IEnumerable<string> values) => "[" + string.Join(", ", values.Select(String)) + "]";

    public static string InlineTable(IReadOnlyDictionary<string, string> map) =>
        "{ " + string.Join(", ", map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{Key(p.Key)} = {String(p.Value)}")) + " }";

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex BareKey();
}
