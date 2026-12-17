using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Tests;

public sealed class BackupsTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 6, 30, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Directory.CreateTempSubdirectory("agentkeel-test-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Run(string name)
    {
        var run = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        File.WriteAllText(Path.Combine(run, "agent.json"), "{}");
        return run;
    }

    [Theory]
    [InlineData("20260530-115959")]
    [InlineData("20260530-115959-123")]
    [InlineData("skills-20260101-000000")]
    public void Tidy_RunOlderThanRetention_IsRemoved(string name)
    {
        var old = Run(name);

        var removed = Backups.Tidy(_root, Now);

        Assert.Equal([old], removed);
        Assert.False(Directory.Exists(old));
    }

    [Theory]
    [InlineData("20260531-120000")]
    [InlineData("20260630-115959-999")]
    [InlineData("skills-20260629-080000")]
    public void Tidy_RunWithinRetention_Stays(string name)
    {
        var recent = Run(name);

        var removed = Backups.Tidy(_root, Now);

        Assert.Empty(removed);
        Assert.True(File.Exists(Path.Combine(recent, "agent.json")));
    }

    [Theory]
    [InlineData("my-notes")]
    [InlineData("2019")]
    [InlineData("20190101-000000-copy")]
    [InlineData("99999999-999999")]
    public void Tidy_FolderAgentKeelDidNotName_IsLeftAlone(string name)
    {
        var foreign = Run(name);

        var removed = Backups.Tidy(_root, Now);

        Assert.Empty(removed);
        Assert.True(Directory.Exists(foreign));
    }

    [Fact]
    public void Tidy_OldFileNextToTheRuns_IsLeftAlone()
    {
        var file = Path.Combine(_root, "20190101-000000");
        File.WriteAllText(file, "not a run folder");

        Backups.Tidy(_root, Now);

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Tidy_NoBackupFolder_CreatesItForTheOwnerOnly()
    {
        var missing = Path.Combine(_root, "state", "backups");

        var removed = Backups.Tidy(missing, Now);

        Assert.Empty(removed);
        Assert.True(Directory.Exists(missing));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(missing));
        }
    }

    [Fact]
    public void Tidy_FolderOpenToOthers_BecomesPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        Backups.Tidy(_root, Now);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_root));
    }
}
