using System.Diagnostics;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Doctor;

/// <summary>
/// Starts or calls an MCP server the way an agent would, runs the handshake and lists its tools.
/// Nothing is written anywhere; a stdio server is killed as soon as the check is done.
/// </summary>
public static class McpDoctor
{
    private static readonly HttpClient SharedHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <param name="resolveVault">
    /// Replaces <c>vault:</c> references with real values. Without it, servers that use the vault report
    /// <see cref="DoctorStatus.NeedsVault"/> instead of being started with placeholders.
    /// </param>
    /// <param name="http">Client for remote servers; a shared one by default.</param>
    public static async Task<DoctorResult> CheckAsync(
        McpServer server,
        TimeSpan timeout,
        CancellationToken ct,
        Func<McpServer, McpServer>? resolveVault = null,
        HttpClient? http = null)
    {
        var watch = Stopwatch.StartNew();
        DoctorResult Fail(DoctorStatus status, string? error) => new(server.Name, status, watch.Elapsed, error);

        if (SecretDelivery.UsesVault(server))
        {
            if (resolveVault is null)
            {
                return Fail(DoctorStatus.NeedsVault, "uses vault secrets; unlock the vault to check it");
            }
            server = resolveVault(server);
            if (SecretDelivery.UsesVault(server))
            {
                return Fail(DoctorStatus.NeedsVault, "vault secrets could not be resolved");
            }
        }

        if (server.Transport == McpTransport.Sse)
        {
            return Fail(DoctorStatus.Unsupported, "legacy SSE transport is not checked");
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var env = HostEnvironment.Current();
        StdioChannel? stdio = null;
        try
        {
            IMcpChannel channel = server.Transport == McpTransport.Stdio
                ? stdio = StartStdio(server, env)
                : OpenHttp(server, env, http ?? SharedHttp);
            await using (channel.ConfigureAwait(false))
            {
                var info = await McpSession.RunAsync(channel, cts.Token).ConfigureAwait(false);
                return new DoctorResult(
                    server.Name,
                    DoctorStatus.Ok,
                    watch.Elapsed,
                    ServerName: info.ServerName,
                    ServerVersion: info.ServerVersion,
                    ProtocolVersion: info.ProtocolVersion,
                    ToolCount: info.ToolCount,
                    ToolTokens: info.ToolTokens,
                    Prompts: info.Prompts,
                    Resources: info.Resources);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail(DoctorStatus.Timeout, WithStderr($"no answer within {timeout.TotalSeconds:0}s", stdio));
        }
        catch (McpAuthException e)
        {
            return Fail(DoctorStatus.NeedsAuth, e.Message);
        }
        catch (Exception e) when (e is McpProtocolException or IOException)
        {
            return Fail(DoctorStatus.Error, WithStderr(e.Message, stdio));
        }
    }

    /// <summary>Checks several servers at once, at most <paramref name="parallelism"/> at a time, in input order.</summary>
    public static async Task<IReadOnlyList<DoctorResult>> CheckAllAsync(
        IReadOnlyList<McpServer> servers,
        TimeSpan timeout,
        int parallelism,
        CancellationToken ct,
        Func<McpServer, McpServer>? resolveVault = null)
    {
        var results = new DoctorResult[servers.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, servers.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallelism), CancellationToken = ct },
            async (i, token) => results[i] = await CheckAsync(servers[i], timeout, token, resolveVault).ConfigureAwait(false))
            .ConfigureAwait(false);
        return results;
    }

    private static StdioChannel StartStdio(McpServer server, HostEnvironment env)
    {
        if (string.IsNullOrWhiteSpace(server.Command))
        {
            throw new McpProtocolException("no command configured");
        }

        var command = CommandLine.Expand(server.Command, env.Variable);
        var file = CommandLine.ResolveExecutable(command, env, File.Exists);
        var args = server.Args.Select(a => CommandLine.Expand(a, env.Variable));
        var variables = server.Env.ToDictionary(p => p.Key, p => CommandLine.Expand(p.Value, env.Variable));
        return StdioChannel.Start(file, args, variables);
    }

    private static HttpChannel OpenHttp(McpServer server, HostEnvironment env, HttpClient http)
    {
        var raw = server.Url is null ? null : CommandLine.Expand(server.Url, env.Variable);
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            throw new McpProtocolException("no valid http(s) URL configured");
        }
        var headers = server.Headers.ToDictionary(p => p.Key, p => CommandLine.Expand(p.Value, env.Variable));
        return new HttpChannel(http, url, headers);
    }

    private static string WithStderr(string message, StdioChannel? stdio) =>
        stdio?.StderrTail is { Length: > 0 } tail ? $"{message}\n{tail}" : message;
}
