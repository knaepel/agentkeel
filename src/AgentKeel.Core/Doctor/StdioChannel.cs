using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace AgentKeel.Core.Doctor;

/// <summary>Newline-delimited JSON-RPC over a child process's stdin and stdout. No shell is involved.</summary>
internal sealed class StdioChannel : IMcpChannel
{
    private const int StderrLines = 10;

    private readonly Process _process;
    private readonly Queue<string> _stderr = new();
    private long _nextId;

    private StdioChannel(Process process)
    {
        _process = process;
    }

    public static StdioChannel Start(string fileName, IEnumerable<string> args, IReadOnlyDictionary<string, string> env)
    {
        var info = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        foreach (var (key, value) in env)
        {
            info.Environment[key] = value;
        }

        var process = new Process { StartInfo = info };
        var channel = new StdioChannel(process);
        process.ErrorDataReceived += (_, e) => channel.AddStderr(e.Data);
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new McpProtocolException($"cannot start '{fileName}': {e.Message}", e);
        }
        process.BeginErrorReadLine();
        return channel;
    }

    /// <summary>The last lines the server wrote to stderr, for error messages.</summary>
    public string StderrTail
    {
        get
        {
            lock (_stderr)
            {
                return string.Join('\n', _stderr);
            }
        }
    }

    public async Task<JsonObject> RequestAsync(string method, JsonObject? parameters, CancellationToken ct)
    {
        var id = ++_nextId;
        await SendAsync(JsonRpc.Request(id, method, parameters), ct).ConfigureAwait(false);

        while (true)
        {
            var line = await _process.StandardOutput.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
            {
                var code = _process.WaitForExit(1000) ? $" with code {_process.ExitCode}" : string.Empty;
                throw new McpProtocolException($"server exited{code} before answering {method}");
            }

            if (JsonRpc.Parse(line) is not { } message)
            {
                continue; // not JSON-RPC: a server logging to stdout
            }

            if (JsonRpc.IsServerRequest(message))
            {
                await SendAsync(JsonRpc.ReplyToServer(message), ct).ConfigureAwait(false);
                continue;
            }

            if (JsonRpc.ResultFor(message, id) is { } result)
            {
                return result;
            }
        }
    }

    public Task NotifyAsync(string method, CancellationToken ct) => SendAsync(JsonRpc.Notification(method), ct);

    public ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // already gone
        }
        _process.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task SendAsync(string json, CancellationToken ct)
    {
        try
        {
            await _process.StandardInput.WriteAsync((json + "\n").AsMemory(), ct).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync(ct).ConfigureAwait(false);
        }
        catch (IOException e)
        {
            throw new McpProtocolException("server closed its input", e);
        }
    }

    private void AddStderr(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }
        lock (_stderr)
        {
            _stderr.Enqueue(line);
            while (_stderr.Count > StderrLines)
            {
                _stderr.Dequeue();
            }
        }
    }
}
