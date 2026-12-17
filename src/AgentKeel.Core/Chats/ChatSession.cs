namespace AgentKeel.Core.Chats;

public sealed record ChatAgent(string Name, string Command)
{
    public static ChatAgent ClaudeCode { get; } = new("Claude Code", "claude");
    public static ChatAgent Codex { get; } = new("Codex", "codex");
    public static ChatAgent OpenCode { get; } = new("OpenCode", "opencode");
    public static ChatAgent Pi { get; } = new("pi", "pi");

    public override string ToString() => Name;
}

public sealed record ChatSession(ChatAgent Agent, string Title, string ProjectFolder, DateTimeOffset UpdatedAt)
{
    internal string Location { get; init; } = string.Empty;
    internal string? Id { get; init; }
}

internal sealed record ChatMessage(string Role, string Text);

internal interface IChatReader
{
    ChatAgent Agent { get; }
    IEnumerable<ChatSession> List();
    IEnumerable<ChatMessage> Read(ChatSession session);
}
