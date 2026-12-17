using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Tests;

public sealed class SafeFileTests : IDisposable
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    private readonly string _root = Directory.CreateTempSubdirectory("agentkeel-test-").FullName;

    private string Backups => Path.Combine(_root, "state", "backups", "run");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Write_ExistingFile_ReplacesItAndKeepsTheOldContentAsBackup()
    {
        var file = Path.Combine(_root, "agent.json");
        File.WriteAllText(file, "old");

        var backup = SafeFile.Write(file, "new", Backups, "agent");

        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal("old", File.ReadAllText(Assert.IsType<string>(backup)));
        Assert.Equal([file], Directory.GetFiles(_root));
    }

    [Fact]
    public void Write_LinkedFile_WritesThroughTheLinkAndKeepsIt()
    {
        // Arrange: a dotfile manager links the agent file into its repository.
        var real = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "dotfiles")).FullName, "agent.json");
        File.WriteAllText(real, "old");
        var link = Path.Combine(_root, "agent.json");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return; // Windows without the right to create links
        }

        // Act
        SafeFile.Write(link, "new", Backups, "agent");

        // Assert
        Assert.Equal("new", File.ReadAllText(real));
        Assert.Equal(real, new FileInfo(link).LinkTarget);
    }

    [Fact]
    public void WriteShared_ExistingFile_ReplacesItAndLeavesNoTempFile()
    {
        var file = Path.Combine(_root, "server.toml");
        File.WriteAllText(file, "old");

        SafeFile.WriteShared(file, "new");

        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_root));
    }

    [Fact]
    public void Write_NewFile_NeedsNoBackup()
    {
        var file = Path.Combine(_root, "new", "agent.json");

        var backup = SafeFile.Write(file, "new", Backups, "agent");

        Assert.Null(backup);
        Assert.Equal("new", File.ReadAllText(file));
        Assert.False(Directory.Exists(Backups));
    }

    [Fact]
    public void Write_LeftoverTempFile_IsReplaced()
    {
        var file = Path.Combine(_root, "agent.json");
        File.WriteAllText(file + ".agentkeel-tmp", "left over from a crashed run");

        SafeFile.Write(file, "new", Backups, "agent");

        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_root));
    }

    [Fact]
    public void Write_FileReadableByOthers_KeepsItsModeButMakesTheBackupPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var file = Path.Combine(_root, "agent.json");
        File.WriteAllText(file, "old");
        const UnixFileMode shared = OwnerFile | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        File.SetUnixFileMode(file, shared);

        var backup = SafeFile.Write(file, "new", Backups, "agent");

        Assert.Equal(shared, File.GetUnixFileMode(file));
        Assert.Equal(OwnerFile, File.GetUnixFileMode(backup!));
        Assert.Equal(OwnerDirectory, File.GetUnixFileMode(Backups));
    }

    [Fact]
    public void Write_NewFile_IsPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var file = Path.Combine(_root, "agent.json");

        SafeFile.Write(file, "new", Backups, "agent");

        Assert.Equal(OwnerFile, File.GetUnixFileMode(file));
    }

    [Fact]
    public void WritePrivate_StateFile_ReplacesItForTheOwnerOnly()
    {
        var file = Path.Combine(_root, "state", "sync-state.json");
        SafeFile.WritePrivate(file, "first");

        SafeFile.WritePrivate(file, "second");

        Assert.Equal("second", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(Path.Combine(_root, "state")));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(OwnerFile, File.GetUnixFileMode(file));
            Assert.Equal(OwnerDirectory, File.GetUnixFileMode(Path.Combine(_root, "state")));
        }
    }
}
