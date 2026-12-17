using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentKeel.Core.Mcp;

/// <summary>Small helpers shared by the JSON-based formats.</summary>
internal static class Json
{
    private static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static JsonObject ParseObject(string content)
    {
        try
        {
            return JsonNode.Parse(content, documentOptions: Lenient) as JsonObject
                ?? throw new McpConfigException("The file does not hold a JSON object.");
        }
        catch (JsonException e)
        {
            throw new McpConfigException($"Invalid JSON: {e.Message}", e);
        }
    }

    /// <summary>Parses for rewriting: comments would be lost, so a file with comments is refused.</summary>
    public static JsonObject ParseForWrite(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(content, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) as JsonObject
                ?? throw new McpConfigException("The file does not hold a JSON object.");
        }
        catch (JsonException)
        {
            ParseObject(content); // throws when the file is invalid even with comments allowed
            throw new McpConfigException("The file contains comments; AgentKeel will not rewrite it and lose them. Edit it by hand.");
        }
    }

    public static string Serialize(JsonObject root) => root.ToJsonString(Indented) + "\n";

    public static IEnumerable<(string Name, JsonObject Entry)> Entries(JsonObject root, string key) =>
        root[key] is JsonObject servers
            ? servers.Where(p => p.Value is JsonObject).Select(p => (p.Key, (JsonObject)p.Value!))
            : [];

    public static JsonObject Section(JsonObject root, string key)
    {
        if (root[key] is JsonObject existing)
        {
            return existing;
        }

        var created = new JsonObject();
        root[key] = created;
        return created;
    }

    public static string? String(JsonObject entry, string key) =>
        entry[key] is JsonValue value && value.TryGetValue<string>(out var s) ? s : null;

    public static bool? Bool(JsonObject entry, string key) =>
        entry[key] is JsonValue value && value.TryGetValue<bool>(out var b) ? b : null;

    public static int? Int(JsonObject entry, string key) =>
        entry[key] is JsonValue value && value.TryGetValue<int>(out var i) ? i : null;

    public static IReadOnlyList<string> Strings(JsonObject entry, string key) =>
        entry[key] is JsonArray array
            ? array.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToJsonString() ?? string.Empty).ToList()
            : [];

    public static IReadOnlyDictionary<string, string> Map(JsonObject entry, string key, Func<string, string>? normalize = null) =>
        entry[key] is JsonObject map
            ? map.ToDictionary(
                p => p.Key,
                p =>
                {
                    var raw = p.Value is JsonValue v && v.TryGetValue<string>(out var s) ? s : p.Value?.ToJsonString() ?? string.Empty;
                    return normalize is null ? raw : normalize(raw);
                })
            : new Dictionary<string, string>();

    public static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    public static JsonObject Object(IReadOnlyDictionary<string, string> map, Func<string, string>? render = null)
    {
        var result = new JsonObject();
        foreach (var (key, value) in map.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            result[key] = render is null ? value : render(value);
        }
        return result;
    }

    /// <summary>Sets or removes a key so an existing entry keeps the keys AgentKeel does not manage.</summary>
    public static void Set(JsonObject entry, string key, JsonNode? value, bool keep)
    {
        if (keep && value is not null)
        {
            entry[key] = value;
        }
        else
        {
            entry.Remove(key);
        }
    }
}
