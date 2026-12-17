using System.Text.Json;

namespace AgentKeel.Core.Chats;

internal static class ChatJson
{
    public static IEnumerable<JsonElement> Lines(string file, Func<string, bool>? include = null)
    {
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (include is not null && !include(line))
            {
                continue;
            }
            using var document = Parse(line);
            if (document is not null)
            {
                yield return document.RootElement;
            }
        }
    }

    public static JsonDocument? Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            // A live session can end with a partially written record.
            return null;
        }
    }

    public static JsonElement Field(this JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var field) ? field : default;

    public static string? Text(this JsonElement value, string name) => value.Field(name).AsText();

    public static bool Flag(this JsonElement value, string name) => value.Field(name).ValueKind == JsonValueKind.True;

    public static string? AsText(this JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static long? TryGetInt64Value(this JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    public static ChatMessage? Message(string? role, JsonElement content, string textType)
    {
        if (role is not ("user" or "assistant"))
        {
            return null;
        }

        var text = content.ValueKind == JsonValueKind.Array
            ? string.Join("\n\n", content.EnumerateArray()
                .Where(part => part.Text("type") == textType)
                .Select(part => part.Text("text"))
                .Where(part => !string.IsNullOrWhiteSpace(part)))
            : content.AsText();
        return string.IsNullOrWhiteSpace(text) ? null : new ChatMessage(role, text);
    }
}
