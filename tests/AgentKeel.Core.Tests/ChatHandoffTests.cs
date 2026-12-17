using AgentKeel.Core.Chats;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Tests.Skills;

namespace AgentKeel.Core.Tests;

public sealed class ChatHandoffTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly string _project;
    private readonly ChatHandoffs _handoffs;

    public ChatHandoffTests()
    {
        _project = _machine.Dir("workspaces", "My invoices");
        _handoffs = new ChatHandoffs(new HostEnvironment(_machine.Env.Platform, _machine.Home, name => name switch
        {
            "PATH" => _machine.Path("bin"),
            "TERMINAL" => "fixture-terminal",
            _ => null,
        }));
    }

    [Theory]
    [InlineData("Claude Code")]
    [InlineData("Codex")]
    [InlineData("pi")]
    public void JsonlHandoffKeepsOnlyConversationTextInOrder(string source)
    {
        // Arrange
        TestData.WriteChat(_machine, _project, source);
        var session = Assert.Single(_handoffs.List().Sessions);
        var transcript = Path.Combine(_handoffs.HandoffDirectory, "invoice.md");

        // Act
        _handoffs.WriteTranscript(session, transcript);

        // Assert
        Assert.Equal(source, session.Agent.Name);
        Assert.Equal(_project, session.ProjectFolder);
        Assert.Equal(ExpectedTranscript, File.ReadAllText(transcript), ignoreLineEndingDifferences: true);
    }

    [Theory]
    [InlineData(false, false, "Find the overdue invoices.")]
    [InlineData(true, false, "Generated invoice title")]
    [InlineData(true, true, "Revised invoice title")]
    public void ClaudeChatListUsesTheSavedTitleWhenAvailable(bool generated, bool custom, string expectedTitle)
    {
        // Arrange
        TestData.WriteChat(_machine, _project, "Claude Code");
        _handoffs.List(); // Prime the cache before Claude appends a title.
        if (custom)
        {
            TestData.AppendClaudeChatTitle(_machine, "First invoice title", custom: true);
            TestData.AppendClaudeChatTitle(_machine, expectedTitle, custom: true);
        }
        if (generated)
        {
            TestData.AppendClaudeChatTitle(_machine, "Generated invoice title");
        }

        // Act
        var result = _handoffs.List();

        // Assert
        Assert.Equal(expectedTitle, Assert.Single(result.Sessions).Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenCodeHandoffKeepsOnlyConversationTextInOrder(bool v2)
    {
        // Arrange
        TestData.WriteOpenCodeDatabase(_machine, _project, v2);
        var session = Assert.Single(_handoffs.List().Sessions);
        var transcript = Path.Combine(_handoffs.HandoffDirectory, "invoice.md");

        // Act
        _handoffs.WriteTranscript(session, transcript);

        // Assert
        Assert.Equal(ChatAgent.OpenCode, session.Agent);
        Assert.Equal(_project, session.ProjectFolder);
        Assert.Equal(ExpectedTranscript, File.ReadAllText(transcript), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public async Task ContinueUsesFallbackTerminalInProjectAndPassesTranscriptAsOneArgument()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // Arrange
        TestData.WriteChat(_machine, _project, "Claude Code");
        TestData.WriteChatLauncher(_machine);
        var session = Assert.Single(_handoffs.List().Sessions);

        // Act
        await _handoffs.ContinueAsync(session, ChatAgent.OpenCode);

        // Assert
        var transcript = Assert.Single(Directory.GetFiles(_handoffs.HandoffDirectory, "*.md"));
        Assert.Equal(_project, File.ReadAllText(Path.Combine(_project, "working-directory.txt")).TrimEnd());
        Assert.Contains(transcript, File.ReadAllText(Path.Combine(_project, "prompt.txt")), StringComparison.Ordinal);
        Assert.Equal(ExpectedTranscript, File.ReadAllText(transcript), ignoreLineEndingDifferences: true);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(transcript));
    }

    private static string ExpectedTranscript =>
        $"# Chat handoff\n\n## User\n\n{TestData.ChatQuestion}\n\n## Assistant\n\n{TestData.ChatAnswer}\n";

    public void Dispose() => _machine.Dispose();
}
