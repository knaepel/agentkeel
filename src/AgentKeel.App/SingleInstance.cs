using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace AgentKeel.App;

/// <summary>
/// Keeps one AgentKeel per user and home folder. A second start hands its arguments to the running app
/// (which shows its window) and exits, so the tray never fills up with copies.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly FileStream _lock;
    private NamedPipeServerStream? _server;

    private SingleInstance(FileStream lockFile, NamedPipeServerStream? server)
    {
        _lock = lockFile;
        _server = server;
    }

    /// <summary>Called on a background thread with the arguments of a later start.</summary>
    public event Action<string[]>? Started;

    // One instance per user and home folder: a test run with a throw-away HOME stays separate from the real app.
    private static string Name
    {
        get
        {
            var key = Environment.UserName + "|" + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
            return "agentkeel-" + hash;
        }
    }

    /// <summary>
    /// Becomes the running instance, or returns null after passing <paramref name="args"/> to the one that already runs.
    /// The lock file decides: it is held open exclusively while the app runs, and the system frees it when the app ends,
    /// also after a crash. The pipe only carries the arguments.
    /// </summary>
    public static SingleInstance? Claim(string[] args)
    {
        var lockPath = Path.Combine(Path.GetTempPath(), Name + ".lock");
        try
        {
            var lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new SingleInstance(lockFile, new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous));
        }
        catch (IOException)
        {
            // Another instance holds the lock.
        }
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            client.Connect(TimeSpan.FromSeconds(3));
            using var writer = new StreamWriter(client, Encoding.UTF8);
            writer.Write(string.Join('\n', args));
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("AgentKeel already runs but did not answer: " + e.Message);
        }
        return null;
    }

    /// <summary>Listens for later starts until disposed.</summary>
    public void Listen() => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested && _server is { } server)
        {
            try
            {
                await server.WaitForConnectionAsync(_stop.Token);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                var text = await reader.ReadToEndAsync(_stop.Token);
                Started?.Invoke(text.Length == 0 ? [] : text.Split('\n'));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // A start that gave up while connecting; wait for the next one.
            }
            if (server.IsConnected)
            {
                server.Disconnect();
            }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        _server?.Dispose();
        _server = null;
        _lock.Dispose();
        _stop.Dispose();
    }
}
