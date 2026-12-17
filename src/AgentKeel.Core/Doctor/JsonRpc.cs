using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentKeel.Core.Doctor;

/// <summary>The server broke the MCP protocol or answered a request with an error.</summary>
public sealed class McpProtocolException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The server wants credentials AgentKeel does not have.</summary>
public sealed class McpAuthException(string message) : Exception(message);

/// <summary>JSON-RPC 2.0 messages as MCP uses them.</summary>
internal static class JsonRpc
{
    public static string Request(long id, string method, JsonObject? parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }
        return message.ToJsonString();
    }

    public static string Notification(string method) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method }.ToJsonString();

    /// <summary>Parses one message; null when the text is not a JSON object (e.g. a stray log line).</summary>
    public static JsonObject? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True for a request the server sends to the client (it has both an id and a method).</summary>
    public static bool IsServerRequest(JsonObject message) => message["method"] is not null && message["id"] is not null;

    /// <summary>The answer to a server request: <c>ping</c> gets an empty result, everything else "method not found".</summary>
    public static string ReplyToServer(JsonObject request)
    {
        var reply = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = request["id"]?.DeepClone() };
        if (request["method"]?.GetValue<string>() == "ping")
        {
            reply["result"] = new JsonObject();
        }
        else
        {
            reply["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" };
        }
        return reply.ToJsonString();
    }

    /// <summary>The result when <paramref name="message"/> answers request <paramref name="id"/>; null when it is about something else.</summary>
    /// <exception cref="McpProtocolException">The answer is an error.</exception>
    public static JsonObject? ResultFor(JsonObject message, long id)
    {
        if (message["method"] is not null || message["id"] is not JsonValue value || !Matches(value, id))
        {
            return null;
        }

        if (message["error"] is JsonObject error)
        {
            var text = error["message"] is JsonValue m && m.TryGetValue<string>(out var s) ? s : error.ToJsonString();
            throw new McpProtocolException($"server error: {text}");
        }

        return message["result"] as JsonObject ?? throw new McpProtocolException("answer without a result");
    }

    private static bool Matches(JsonValue value, long id) =>
        (value.TryGetValue<long>(out var number) && number == id) ||
        (value.TryGetValue<string>(out var text) && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
