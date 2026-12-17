using System.Collections.Concurrent;
using System.Text.Json;
using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Chats;

internal sealed class JsonlChatReader(HostEnvironment env, ChatAgent agent) : IChatReader
{
    private readonly ConcurrentDictionary<string, (DateTime Updated, long Length, string? Title)> _claudeTitles = new(StringComparer.Ordinal);

    public ChatAgent Agent => agent;

    internal static IEnumerable<string> Locations(HostEnvironment env, ChatAgent agent)
    {
        if (agent == ChatAgent.ClaudeCode)
        {
            yield return env.Combine(env.Variable("CLAUDE_CONFIG_DIR") ?? env.Combine(env.Home, ".claude"), "projects");
        }
        else if (agent == ChatAgent.Codex)
        {
            var home = env.Variable("CODEX_HOME") ?? env.Combine(env.Home, ".codex");
            yield return env.Combine(home, "sessions");
            yield return env.Combine(home, "archived_sessions");
        }
        else if (agent == ChatAgent.Pi)
        {
            yield return env.Combine(env.Variable("PI_CODING_AGENT_DIR") ?? env.Combine(env.Home, ".pi", "agent"), "sessions");
        }
    }

    public IEnumerable<ChatSession> List()
    {
        foreach (var location in Locations(env, Agent))
        {
            if (!Directory.Exists(location))
            {
                continue;
            }

            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                MaxRecursionDepth = Agent == ChatAgent.Codex ? 3 : 1,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            var pattern = Agent == ChatAgent.Codex ? "rollout-*.jsonl" : "*.jsonl";
            foreach (var file in Directory.EnumerateFiles(location, pattern, options))
            {
                if (Describe(file) is { } session)
                {
                    yield return session;
                }
            }
        }
    }

    private ChatSession? Describe(string file)
    {
        try
        {
            string? project = null;
            string? title = null;
            var info = new FileInfo(file);
            var updated = info.LastWriteTimeUtc;
            foreach (var row in ChatJson.Lines(file))
            {
                project ??= ProjectFolder(row);
                var message = Message(row);
                if (message is { Role: "user" })
                {
                    title ??= message.Text;
                }
                if (project is not null && title is not null)
                {
                    var savedTitle = Agent == ChatAgent.ClaudeCode ? ClaudeTitle(info) : null;
                    return new ChatSession(Agent, savedTitle ?? Title(title), project, updated) { Location = file };
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A session can be moved or removed while the agent is running.
        }
        return null;
    }

    private string? ClaudeTitle(FileInfo file)
    {
        var length = file.Length;
        var updated = file.LastWriteTimeUtc;
        if (_claudeTitles.TryGetValue(file.FullName, out var cached) && cached.Updated == updated && cached.Length == length)
        {
            return cached.Title;
        }

        string? custom = null;
        string? generated = null;
        foreach (var row in ChatJson.Lines(file.FullName, line =>
            line.Contains("\"custom-title\"", StringComparison.Ordinal) || line.Contains("\"ai-title\"", StringComparison.Ordinal)))
        {
            switch (row.Text("type"))
            {
                case "custom-title" when row.Text("customTitle") is { } title && !string.IsNullOrWhiteSpace(title):
                    custom = title.Trim();
                    break;
                case "ai-title" when row.Text("aiTitle") is { } title && !string.IsNullOrWhiteSpace(title):
                    generated = title.Trim();
                    break;
            }
        }

        var result = custom ?? generated;
        _claudeTitles[file.FullName] = (updated, length, result);
        return result;
    }

    private string? ProjectFolder(JsonElement row)
    {
        var type = row.Text("type");
        var path = Agent == ChatAgent.ClaudeCode && !row.Flag("isSidechain") ? row.Text("cwd")
            : Agent == ChatAgent.Codex && type == "session_meta" ? row.Field("payload").Text("cwd")
            : Agent == ChatAgent.Pi && type == "session" ? row.Text("cwd")
            : null;
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static string Title(string text)
    {
        var firstLine = text.TrimStart().AsSpan();
        var end = firstLine.IndexOfAny('\n', '\r');
        firstLine = (end < 0 ? firstLine : firstLine[..end]).TrimEnd();
        return firstLine.Length <= 120 ? firstLine.ToString() : firstLine[..120].ToString() + "…";
    }

    public IEnumerable<ChatMessage> Read(ChatSession session) => Agent == ChatAgent.Pi
        ? ReadPiBranch(session.Location)
        : ChatJson.Lines(session.Location).Select(Message).OfType<ChatMessage>();

    private Stack<ChatMessage> ReadPiBranch(string path)
    {
        var entries = new Dictionary<string, (string? Parent, ChatMessage? Message)>(StringComparer.Ordinal);
        string? leaf = null;
        foreach (var row in ChatJson.Lines(path))
        {
            if (row.Text("type") != "session" && row.Text("id") is { } id)
            {
                entries[id] = (row.Text("parentId"), Message(row));
                leaf = id;
            }
        }

        var branch = new Stack<ChatMessage>();
        while (leaf is not null && entries.Remove(leaf, out var entry))
        {
            if (entry.Message is { } message)
            {
                branch.Push(message);
            }
            leaf = entry.Parent;
        }
        return branch;
    }

    private ChatMessage? Message(JsonElement row)
    {
        var type = row.Text("type");
        if (Agent == ChatAgent.ClaudeCode && type is "user" or "assistant"
            && !row.Flag("isSidechain") && !row.Flag("isMeta") && !row.Flag("isCompactSummary"))
        {
            return ChatJson.Message(type, row.Field("message").Field("content"), "text");
        }
        if (Agent == ChatAgent.Pi && type == "message")
        {
            var message = row.Field("message");
            return ChatJson.Message(message.Text("role"), message.Field("content"), "text");
        }
        if (Agent == ChatAgent.Codex && type == "response_item")
        {
            var payload = row.Field("payload");
            if (payload.Text("type") == "message")
            {
                var role = payload.Text("role");
                var message = ChatJson.Message(role, payload.Field("content"), role == "user" ? "input_text" : "output_text");
                if (message is { Role: "user" } && IsCodexContext(message.Text))
                {
                    return null;
                }
                return message;
            }
        }
        return null;
    }

    private static bool IsCodexContext(string text)
    {
        var trimmed = text.AsSpan().Trim();
        return trimmed.EndsWith("</environment_context>", StringComparison.Ordinal)
            && (trimmed.StartsWith("<environment_context>", StringComparison.Ordinal)
                || trimmed.StartsWith("# AGENTS.md instructions for ", StringComparison.Ordinal));
    }
}
