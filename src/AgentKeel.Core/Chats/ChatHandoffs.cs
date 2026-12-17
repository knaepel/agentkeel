using System.ComponentModel;
using System.Diagnostics;
using AgentKeel.Core.Environment;
using Microsoft.Data.Sqlite;

namespace AgentKeel.Core.Chats;

public sealed record ChatList(IReadOnlyList<ChatSession> Sessions, IReadOnlyList<string> Errors);

public sealed class ChatHandoffs(HostEnvironment env)
{
    private readonly IChatReader[] _readers =
    [
        new JsonlChatReader(env, ChatAgent.ClaudeCode),
        new JsonlChatReader(env, ChatAgent.Codex),
        new OpenCodeChatReader(env),
        new JsonlChatReader(env, ChatAgent.Pi),
    ];

    public static IReadOnlyList<ChatAgent> Agents { get; } =
        [ChatAgent.ClaudeCode, ChatAgent.Codex, ChatAgent.OpenCode, ChatAgent.Pi];

    public bool CanLaunch => env.Platform == HostPlatform.Linux;

    internal string HandoffDirectory => env.Combine(new KeelPaths(env).StateDirectory, "handoffs");

    public ChatList List()
    {
        var sessions = new List<ChatSession>();
        var errors = new List<string>();
        foreach (var reader in _readers)
        {
            try
            {
                sessions.AddRange(reader.List());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
            {
                errors.Add($"{reader.Agent.Name}: {e.Message}");
            }
        }
        return new ChatList(sessions.OrderByDescending(session => session.UpdatedAt).ToList(), errors);
    }

    public async Task ContinueAsync(ChatSession session, ChatAgent target)
    {
        if (!CanLaunch)
        {
            throw new PlatformNotSupportedException();
        }
        if (!env.IsAbsolute(session.ProjectFolder) || !Directory.Exists(session.ProjectFolder))
        {
            throw new DirectoryNotFoundException(session.ProjectFolder);
        }

        var file = env.Combine(HandoffDirectory, $"{Guid.NewGuid():N}.md");
        var startInfos = new LinuxChatTerminal(env).StartInfos(session, target, file).ToArray();
        WriteTranscript(session, file);

        foreach (var startInfo in startInfos)
        {
            Process? process;
            try
            {
                process = Process.Start(startInfo);
            }
            catch (Win32Exception) when (startInfo != startInfos[^1])
            {
                continue;
            }
            using (process)
            {
                if (process is null)
                {
                    continue;
                }
                // A terminal can reject an invocation before opening a window.
                using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                try
                {
                    await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    if (process.ExitCode == 0)
                    {
                        return;
                    }
                }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested)
                {
                    return;
                }
            }
        }

        throw new IOException("The terminal could not start the agent.");
    }

    internal void WriteTranscript(ChatSession session, string file)
    {
        var reader = _readers.Single(item => item.Agent == session.Agent);
        using var messages = reader.Read(session).GetEnumerator();
        if (!messages.MoveNext())
        {
            throw new InvalidDataException("The chat has no user or assistant text.");
        }

        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(HandoffDirectory);
        }
        else
        {
            var ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Directory.CreateDirectory(HandoffDirectory, ownerOnly | UnixFileMode.UserExecute);
            options.UnixCreateMode = ownerOnly;
        }

        var temporary = file + ".tmp";
        try
        {
            using (var writer = new StreamWriter(new FileStream(temporary, options)))
            {
                writer.WriteLine("# Chat handoff");
                do
                {
                    var message = messages.Current;
                    writer.WriteLine();
                    writer.WriteLine(message.Role == "user" ? "## User" : "## Assistant");
                    writer.WriteLine();
                    writer.WriteLine(message.Text);
                }
                while (messages.MoveNext());
            }

            File.Move(temporary, file);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
