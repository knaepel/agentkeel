using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public sealed class DirectoryLinksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "agentkeel-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }
        // Windows refuses to delete a folder tree that still holds a junction, so the links go first.
        var agent = Path.Combine(_root, "agent");
        foreach (var link in Directory.Exists(agent) ? Directory.GetDirectories(agent) : [])
        {
            DirectoryLinks.Remove(link);
        }
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("a&b")]
    [InlineData("a^b")]
    [InlineData("%PATH%")]
    [InlineData("a b (c)")]
    [InlineData("a!b")]
    public void Create_FolderNameWithShellCharacters_LinksThatFolder(string name)
    {
        var target = Path.Combine(_root, "catalog", name);
        var link = Path.Combine(_root, "agent", name);
        Directory.CreateDirectory(target);

        DirectoryLinks.Create(link, target);

        Assert.True(DirectoryLinks.PointsTo(link, target));
        Assert.Equal([Path.Combine(_root, "agent", name)], Directory.GetFileSystemEntries(Path.Combine(_root, "agent")));
    }

    [Fact]
    public void JunctionCommand_AnyPaths_KeepsThemOutOfTheCommandLine()
    {
        const string link = @"C:\repos\a&calc\.claude\skills\notes";
        const string target = @"C:\catalog\skills\common\notes";

        var command = DirectoryLinks.JunctionCommand(link, target);

        Assert.Equal("cmd.exe", command.FileName);
        Assert.Equal("/D /V:OFF /C mklink /J \"%AGENTKEEL_LINK%\" \"%AGENTKEEL_TARGET%\"", command.Arguments);
        Assert.Empty(command.ArgumentList);
        Assert.Equal(link, command.Environment["AGENTKEEL_LINK"]);
        Assert.Equal(target, command.Environment["AGENTKEEL_TARGET"]);
    }

    [Theory]
    [InlineData("C:\\repos\\a\" & calc & \"", @"C:\catalog\notes")]
    [InlineData(@"C:\repos\notes", "C:\\catalog\\a\" & calc & \"")]
    public void JunctionCommand_QuoteInPath_Refuses(string link, string target)
    {
        Assert.Throws<IOException>(() => DirectoryLinks.JunctionCommand(link, target));
    }
}
