using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace AgentKeel.Core.Doctor;

/// <summary>MCP streamable HTTP: every message is a POST; the answer comes back as JSON or as an SSE stream.</summary>
internal sealed class HttpChannel(HttpClient http, Uri url, IReadOnlyDictionary<string, string> headers) : IMcpChannel
{
    private const string SessionHeader = "Mcp-Session-Id";

    private string? _sessionId;
    private string? _protocolVersion;
    private long _nextId;

    public async Task<JsonObject> RequestAsync(string method, JsonObject? parameters, CancellationToken ct)
    {
        var id = ++_nextId;
        using var response = await PostAsync(JsonRpc.Request(id, method, parameters), ct).ConfigureAwait(false);
        if (response.Headers.TryGetValues(SessionHeader, out var values))
        {
            _sessionId = values.FirstOrDefault() ?? _sessionId;
        }

        var result = await ReadResultAsync(response, id, ct).ConfigureAwait(false)
            ?? throw new McpProtocolException($"no answer to {method}");
        if (method == "initialize" && result["protocolVersion"] is JsonValue version && version.TryGetValue<string>(out var v))
        {
            _protocolVersion = v;
        }
        return result;
    }

    public async Task NotifyAsync(string method, CancellationToken ct)
    {
        using var response = await PostAsync(JsonRpc.Notification(method), ct).ConfigureAwait(false);
    }

    /// <summary>Ends the session politely; servers that do not support it answer 405, which is fine.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_sessionId is null)
        {
            return;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, url);
            AddHeaders(request);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var response = await http.SendAsync(request, cts.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            // best effort
        }
    }

    /// <summary>Finds the answer to <paramref name="id"/> in a JSON or SSE response body.</summary>
    internal static async Task<JsonObject?> ReadResultAsync(HttpResponseMessage response, long id, CancellationToken ct)
    {
        var media = response.Content.Headers.ContentType?.MediaType;
        if (media == "text/event-stream")
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), Encoding.UTF8);
            await foreach (var data in SseReader.ReadAsync(reader, ct).ConfigureAwait(false))
            {
                if (JsonRpc.Parse(data) is { } message && JsonRpc.ResultFor(message, id) is { } result)
                {
                    return result;
                }
            }
            return null;
        }

        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return FindResult(body, id);
    }

    /// <summary>The answer to <paramref name="id"/> in a JSON body holding one message or a batch.</summary>
    internal static JsonObject? FindResult(string body, long id)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(body);
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new McpProtocolException("the server answered with invalid JSON", e);
        }

        var messages = node switch
        {
            JsonObject single => [single],
            JsonArray batch => batch.OfType<JsonObject>().ToList(),
            _ => new List<JsonObject>(),
        };
        return messages.Select(m => JsonRpc.ResultFor(m, id)).FirstOrDefault(r => r is not null);
    }

    private async Task<HttpResponseMessage> PostAsync(string json, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        AddHeaders(request);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new McpProtocolException(e.Message, e);
        }
        finally
        {
            request.Dispose();
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            var code = (int)response.StatusCode;
            response.Dispose();
            throw new McpAuthException($"HTTP {code}: the server needs authentication");
        }
        if (!response.IsSuccessStatusCode)
        {
            var code = (int)response.StatusCode;
            response.Dispose();
            throw new McpProtocolException(code is 404 or 405
                ? $"HTTP {code}: no streamable HTTP endpoint here (legacy SSE server?)"
                : $"HTTP {code}");
        }
        return response;
    }

    private void AddHeaders(HttpRequestMessage request)
    {
        foreach (var (key, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(key, value);
        }
        if (_sessionId is not null)
        {
            request.Headers.TryAddWithoutValidation(SessionHeader, _sessionId);
        }
        if (_protocolVersion is not null)
        {
            request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", _protocolVersion);
        }
    }
}
