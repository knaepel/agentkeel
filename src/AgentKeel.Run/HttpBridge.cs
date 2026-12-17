using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Run;

/// <summary>
/// Bridges an agent's stdio to a remote MCP server for agents that cannot send the resolved headers
/// themselves. Reads newline-delimited JSON-RPC from stdin and writes every response as one line to stdout.
/// <c>http</c> servers use Streamable HTTP; <c>sse</c> servers use the older HTTP+SSE transport.
/// </summary>
internal static class HttpBridge
{
    private const string SessionHeader = "Mcp-Session-Id";

    private static readonly SemaphoreSlim OutputLock = new(1, 1);
    private static readonly Stream Output = Console.OpenStandardOutput();

    public static async Task<int> RunAsync(McpServer server)
    {
        if (server.Url is null || !Uri.TryCreate(server.Url, UriKind.Absolute, out var url))
        {
            Console.Error.WriteLine($"keel-run: server '{server.Name}' has no valid URL.");
            return 1;
        }

        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        foreach (var (key, value) in server.Headers)
        {
            if (!http.DefaultRequestHeaders.TryAddWithoutValidation(key, value))
            {
                Console.Error.WriteLine($"keel-run: header '{key}' cannot be sent and is skipped.");
            }
        }

        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        return server.Transport == McpTransport.Sse
            ? await LegacySseAsync(http, url, input).ConfigureAwait(false)
            : await StreamableAsync(http, url, input).ConfigureAwait(false);
    }

    /// <summary>Streamable HTTP: one POST per message; the answer is JSON or an SSE stream.</summary>
    private static async Task<int> StreamableAsync(HttpClient http, Uri url, StreamReader input)
    {
        string? session = null;
        var pending = new List<Task>();
        while (await input.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            // Initialize must finish first: every later request needs the session id it returns.
            var send = SendAsync(line);
            if (session is null)
            {
                await send.ConfigureAwait(false);
            }
            else
            {
                pending.Add(send);
                pending.RemoveAll(t => t.IsCompleted);
            }
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
        if (session is not null)
        {
            try
            {
                using var delete = new HttpRequestMessage(HttpMethod.Delete, url);
                delete.Headers.Add(SessionHeader, session);
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                using var _ = await http.SendAsync(delete, cancel.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                // Ending the session is a courtesy; the server expires it anyway.
            }
        }
        return 0;

        async Task SendAsync(string message)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(message, Encoding.UTF8, "application/json"),
                };
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                if (session is not null)
                {
                    request.Headers.Add(SessionHeader, session);
                }

                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                if (response.Headers.TryGetValues(SessionHeader, out var ids))
                {
                    session = ids.FirstOrDefault() ?? session;
                }
                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    await FailAsync(message, $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {Shorten(body)}").ConfigureAwait(false);
                    return;
                }

                var type = response.Content.Headers.ContentType?.MediaType;
                if (type == "text/event-stream")
                {
                    await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    await ReadEventsAsync(stream, (_, data) => WriteAsync(data)).ConfigureAwait(false);
                }
                else if (type == "application/json")
                {
                    await WriteAsync(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).ConfigureAwait(false);
                }
            }
            catch (HttpRequestException e)
            {
                await FailAsync(message, e.Message).ConfigureAwait(false);
            }
        }
    }

    /// <summary>HTTP+SSE (2024-11-05): a GET stream announces the POST endpoint and carries every response.</summary>
    private static async Task<int> LegacySseAsync(HttpClient http, Uri url, StreamReader input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException e)
        {
            Console.Error.WriteLine($"keel-run: cannot open the event stream of {url.GetLeftPart(UriPartial.Path)}: {e.Message}");
            return 1;
        }

        using (response)
        {
            var endpoint = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
            var events = Task.Run(async () =>
            {
                await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await ReadEventsAsync(stream, async (name, data) =>
                {
                    if (name == "endpoint")
                    {
                        endpoint.TrySetResult(new Uri(url, data.Trim()));
                    }
                    else
                    {
                        await WriteAsync(data).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);
            });

            var post = await Task.WhenAny(endpoint.Task, events).ConfigureAwait(false) == endpoint.Task ? endpoint.Task.Result : null;
            if (post is null)
            {
                Console.Error.WriteLine("keel-run: the server closed the event stream before announcing its endpoint.");
                return 1;
            }
            // The headers may carry a token: they go to the configured server only, wherever it points.
            if (post.GetLeftPart(UriPartial.Authority) != url.GetLeftPart(UriPartial.Authority))
            {
                Console.Error.WriteLine($"keel-run: the server announced an endpoint on another host ({post.Host}); refusing to send to it.");
                return 1;
            }

            while (await input.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (line.Trim().Length == 0)
                {
                    continue;
                }
                try
                {
                    using var content = new StringContent(line, Encoding.UTF8, "application/json");
                    using var answer = await http.PostAsync(post, content).ConfigureAwait(false);
                    if (!answer.IsSuccessStatusCode)
                    {
                        await FailAsync(line, $"HTTP {(int)answer.StatusCode} {answer.ReasonPhrase}").ConfigureAwait(false);
                    }
                }
                catch (HttpRequestException e)
                {
                    await FailAsync(line, e.Message).ConfigureAwait(false);
                }
            }
            return 0;
        }
    }

    /// <summary>Calls <paramref name="onEvent"/> with the event name and the joined <c>data:</c> lines of each event.</summary>
    private static async Task ReadEventsAsync(Stream stream, Func<string, string, Task> onEvent)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var data = new StringBuilder();
        var name = "message";
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (line.Length == 0)
            {
                if (data.Length > 0)
                {
                    await onEvent(name, data.ToString()).ConfigureAwait(false);
                }
                data.Clear();
                name = "message";
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (data.Length > 0)
                {
                    data.Append('\n');
                }
                data.Append(line.AsSpan(5).TrimStart(' '));
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                name = line[6..].Trim();
            }
        }
        if (data.Length > 0)
        {
            await onEvent(name, data.ToString()).ConfigureAwait(false);
        }
    }

    /// <summary>Writes one JSON-RPC message as a single line.</summary>
    private static async Task WriteAsync(string json)
    {
        json = json.Trim();
        if (json.Length == 0)
        {
            return;
        }
        if (json.Contains('\n', StringComparison.Ordinal))
        {
            try
            {
                json = JsonNode.Parse(json)?.ToJsonString() ?? json.ReplaceLineEndings(" ");
            }
            catch (JsonException)
            {
                json = json.ReplaceLineEndings(" ");
            }
        }

        var bytes = Encoding.UTF8.GetBytes(json + "\n");
        await OutputLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await Output.WriteAsync(bytes).ConfigureAwait(false);
            await Output.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            OutputLock.Release();
        }
    }

    /// <summary>Reports a failed request on stderr and, for a request with an id, answers it so the agent does not wait forever.</summary>
    private static async Task FailAsync(string message, string reason)
    {
        Console.Error.WriteLine($"keel-run: {reason}");
        JsonNode? id = null;
        try
        {
            id = (JsonNode.Parse(message) as JsonObject)?["id"]?.DeepClone();
        }
        catch (JsonException)
        {
            // Not JSON: nothing to answer.
        }
        if (id is null)
        {
            return;
        }
        var error = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = -32000, ["message"] = reason },
        };
        await WriteAsync(error.ToJsonString()).ConfigureAwait(false);
    }

    private static string Shorten(string text)
    {
        var flat = text.ReplaceLineEndings(" ").Trim();
        return flat.Length > 200 ? flat[..200] + "…" : flat;
    }
}
