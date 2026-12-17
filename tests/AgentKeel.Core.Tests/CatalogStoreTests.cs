using AgentKeel.Core.Catalog;
using AgentKeel.Core.Tests.Skills;

namespace AgentKeel.Core.Tests;

public sealed class CatalogStoreTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly CatalogStore _store;

    public CatalogStoreTests()
    {
        _store = new CatalogStore(_machine.Catalog);
        _store.Initialize();
    }

    public void Dispose() => _machine.Dispose();

    private static CatalogServer Entry(string name, string scope = CatalogServer.GlobalScope) =>
        new() { Server = TestData.StdioServer(name), Scope = scope };

    [Fact]
    public void Inspect_InitializedCatalog_IsACatalog()
    {
        Assert.Equal(CatalogFolderKind.Catalog, CatalogStore.Inspect(_machine.Catalog));
    }

    [Fact]
    public void Inspect_FolderWithOnlyKeelToml_IsACatalog()
    {
        var folder = _machine.Dir("only-settings");
        File.WriteAllText(Path.Combine(folder, "keel.toml"), "global_scopes = []\n");

        Assert.Equal(CatalogFolderKind.Catalog, CatalogStore.Inspect(folder));
    }

    [Fact]
    public void Inspect_EmptyOrMissingFolder_IsEmpty()
    {
        Assert.Equal(CatalogFolderKind.Empty, CatalogStore.Inspect(_machine.Dir("empty")));
        Assert.Equal(CatalogFolderKind.Empty, CatalogStore.Inspect(_machine.Path("missing")));
    }

    [Fact]
    public void Inspect_FolderWithOtherFiles_IsOther()
    {
        var folder = _machine.Dir("documents");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a catalog");

        Assert.Equal(CatalogFolderKind.Other, CatalogStore.Inspect(folder));
    }

    [Fact]
    public void RenameScope_GroupWithServersAndSkills_MovesBothFolders()
    {
        // Arrange
        _store.Save(Entry("files", "work"));
        Directory.CreateDirectory(Path.Combine(_store.SkillsDirectory, "work", "review"));
        _store.SetGlobalScopes(["work", "other"]);

        // Act
        _store.RenameScope("work", "office");

        // Assert
        Assert.Equal("office", Assert.Single(_store.Load().Servers).Scope);
        Assert.True(Directory.Exists(Path.Combine(_store.SkillsDirectory, "office", "review")));
        Assert.DoesNotContain("work", _store.Scopes());
        Assert.Equal(["office", "other"], _store.GlobalScopes().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void RenameScope_ProjectsOnlyGroup_StaysProjectsOnly()
    {
        _store.Save(Entry("files", "work"));

        _store.RenameScope("work", "office");

        Assert.Empty(_store.GlobalScopes());
    }

    [Fact]
    public void RenameScope_TargetExists_ChangesNothing()
    {
        _store.Save(Entry("files", "work"));
        _store.Save(Entry("search", "office"));

        Assert.Throws<InvalidOperationException>(() => _store.RenameScope("work", "office"));

        Assert.Equal(["office", "work"], _store.Load().Servers.Select(s => s.Scope).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("common", "office")]
    [InlineData("work", "common")]
    [InlineData("work", "../outside")]
    [InlineData("..", "office")]
    [InlineData("missing", "office")]
    public void RenameScope_InvalidNames_AreRefused(string from, string to)
    {
        _store.Save(Entry("files", "work"));

        Assert.Throws<InvalidOperationException>(() => _store.RenameScope(from, to));

        Assert.Equal("work", Assert.Single(_store.Load().Servers).Scope);
    }

    [Fact]
    public void DeleteScope_EmptyGroup_RemovesFoldersAndGlobalEntry()
    {
        Directory.CreateDirectory(Path.Combine(_store.McpDirectory, "work"));
        Directory.CreateDirectory(Path.Combine(_store.SkillsDirectory, "work"));
        _store.SetGlobalScopes(["work"]);

        _store.DeleteScope("work");

        Assert.Equal([CatalogServer.GlobalScope], _store.Scopes());
        Assert.Empty(_store.GlobalScopes());
    }

    [Fact]
    public void DeleteScope_GroupWithServer_IsRefusedAndKeepsTheServer()
    {
        _store.Save(Entry("files", "work"));

        var error = Assert.Throws<InvalidOperationException>(() => _store.DeleteScope("work"));

        Assert.Contains("1 servers", error.Message, StringComparison.Ordinal);
        Assert.Single(_store.Load().Servers);
    }

    [Fact]
    public void DeleteScope_GroupWithSkill_IsRefused()
    {
        Directory.CreateDirectory(Path.Combine(_store.SkillsDirectory, "work", "review"));

        var error = Assert.Throws<InvalidOperationException>(() => _store.DeleteScope("work"));

        Assert.Contains("1 skills", error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(_store.SkillsDirectory, "work", "review")));
    }

    [Fact]
    public void DeleteScope_Common_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => _store.DeleteScope(CatalogServer.GlobalScope));

        Assert.True(Directory.Exists(Path.Combine(_store.McpDirectory, CatalogServer.GlobalScope)));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("aux")]
    [InlineData(".hidden")]
    [InlineData("trailing.")]
    [InlineData("")]
    public void Save_NameThatCannotBeAFileEverywhere_IsRefused(string name)
    {
        Assert.Throws<InvalidOperationException>(() => _store.Save(Entry(name)));

        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(_store.Root)!, "*.toml", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("a/b")]
    public void Save_GroupThatCannotBeAFolder_IsRefused(string scope) =>
        Assert.Throws<InvalidOperationException>(() => _store.Save(Entry("files", scope)));

    [Fact]
    public void Load_ServerWithConflictInItsName_IsAServerAndCopiesOfSyncToolsAreNot()
    {
        // Arrange
        _store.Save(Entry("git-conflict-resolver"));
        _store.Save(Entry("brave search"));
        var folder = Path.GetDirectoryName(_store.PathOf(Entry("files")))!;
        foreach (var copy in new[] { "files (conflicted copy 2026-01-04 101500)", "files.sync-conflict-20260104-101500-ABCDEFG", "files (In Konflikt stehende Kopie)" })
        {
            File.WriteAllText(Path.Combine(folder, copy + ".toml"), CatalogStore.Serialize(Entry("files")));
        }

        // Act
        var result = _store.Load();

        // Assert
        Assert.Equal(["brave search", "git-conflict-resolver"], result.Servers.Select(s => s.Name));
        Assert.Equal(3, result.ConflictCopies.Count);
    }

    [Fact]
    public void Save_KeysAndTablesAgentKeelDoesNotKnow_AreKept()
    {
        // Arrange: a newer version or a person added things this version has no field for.
        var entry = new CatalogServer
        {
            Server = TestData.StdioServer("files") with { Env = new Dictionary<string, string> { ["ROOT"] = "/data" } },
            Exclude = ["claude-desktop"],
        };
        _store.Save(entry);
        var path = _store.PathOf(entry);
        var edited = File.ReadAllText(path)
            .Replace("transport = ", "startup_timeout = 30\ntags = [\n  \"team\", # [not.a.table]\n  \"files\",\n]\ntransport = ", StringComparison.Ordinal)
            .Replace("[targets]\n", "[targets]\nonly_on = \"linux\"\n", StringComparison.Ordinal);
        File.WriteAllText(path, edited + "\n# owner of this server\n[owner]\nteam = \"platform\"\n\n[[checks]]\nname = \"smoke\"\n");

        // Act
        _store.Save(entry with { Description = "Files for everyone", Server = entry.Server with { Env = new Dictionary<string, string>() } }, entry);

        // Assert
        var saved = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(File.ReadAllText(path))!;
        Assert.Equal(30L, saved["startup_timeout"]);
        Assert.Equal(2, ((Tomlyn.Model.TomlArray)saved["tags"]).Count);
        Assert.Equal("linux", ((Tomlyn.Model.TomlTable)saved["targets"])["only_on"]);
        Assert.Equal("platform", ((Tomlyn.Model.TomlTable)saved["owner"])["team"]);
        Assert.Single((Tomlyn.Model.TomlTableArray)saved["checks"]);
        Assert.False(saved.ContainsKey("env"));
        Assert.Contains("# owner of this server\n[owner]", File.ReadAllText(path), StringComparison.Ordinal);
        var loaded = Assert.Single(_store.Load().Servers);
        Assert.Equal("Files for everyone", loaded.Description);
        Assert.Equal(["claude-desktop"], loaded.Exclude);
    }

    [Fact]
    public void Save_UnknownTargetKeyWhileTheTargetsBecomeEmpty_KeepsTheKey()
    {
        var entry = new CatalogServer { Server = TestData.StdioServer("files"), Exclude = ["claude-desktop"] };
        _store.Save(entry);
        var path = _store.PathOf(entry);
        File.WriteAllText(path, File.ReadAllText(path) + "only_on = \"linux\"\n");

        _store.Save(entry with { Exclude = [] }, entry);

        var saved = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(File.ReadAllText(path))!;
        Assert.Equal("linux", ((Tomlyn.Model.TomlTable)saved["targets"])["only_on"]);
        Assert.Empty(Assert.Single(_store.Load().Servers).Exclude);
    }

    [Fact]
    public void Save_HandEditedFile_KeepsItsComments()
    {
        // Arrange
        var entry = new CatalogServer
        {
            Server = TestData.StdioServer("files") with { Env = new Dictionary<string, string> { ["ROOT"] = "/data", ["MODE"] = "ro" } },
        };
        _store.Save(entry);
        var path = _store.PathOf(entry);
        var edited = File.ReadAllText(path)
            .Replace("transport = ", "# stdio because the HTTP variant needs a paid plan\ntransport = ", StringComparison.Ordinal)
            .Replace("[env]", "# read by the server at start\n[env]", StringComparison.Ordinal)
            .Replace("ROOT = \"/data\"", "ROOT = \"/data\"  # must exist", StringComparison.Ordinal);
        File.WriteAllText(path, "# Shared file server\n# owner: platform team\n\n" + edited + "\n# end of file note\n");

        // Act
        _store.Save(entry with { Description = "Files for everyone" }, entry);

        // Assert
        var saved = File.ReadAllText(path);
        Assert.StartsWith("# Shared file server\n# owner: platform team\n\n", saved, StringComparison.Ordinal);
        Assert.Contains("# stdio because the HTTP variant needs a paid plan\ntransport = ", saved, StringComparison.Ordinal);
        Assert.Contains("# read by the server at start\n[env]", saved, StringComparison.Ordinal);
        Assert.Contains("ROOT = \"/data\"  # must exist", saved, StringComparison.Ordinal);
        Assert.EndsWith("# end of file note\n", saved, StringComparison.Ordinal);
        var loaded = Assert.Single(_store.Load().Servers);
        Assert.Equal("Files for everyone", loaded.Description);
        Assert.Equal("/data", loaded.Server.Env["ROOT"]);
    }

    [Fact]
    public void Save_HashInsideAValue_IsNotTakenForAComment()
    {
        var entry = new CatalogServer { Server = TestData.StdioServer("files") with { Env = new Dictionary<string, string> { ["COLOR"] = "#ff00aa" } } };
        _store.Save(entry);

        _store.Save(entry, entry);

        var saved = File.ReadAllText(_store.PathOf(entry));
        Assert.Equal(1, saved.Split("#ff00aa").Length - 1);
        Assert.Equal("#ff00aa", Assert.Single(_store.Load().Servers).Server.Env["COLOR"]);
    }

    [Fact]
    public void Save_RemovedKey_DropsItsCommentAndKeepsTheOthers()
    {
        var entry = new CatalogServer { Server = TestData.StdioServer("files") with { Env = new Dictionary<string, string> { ["ROOT"] = "/data", ["MODE"] = "ro" } } };
        _store.Save(entry);
        var path = _store.PathOf(entry);
        File.WriteAllText(path, File.ReadAllText(path)
            .Replace("MODE = ", "# read only on purpose\nMODE = ", StringComparison.Ordinal)
            .Replace("ROOT = ", "# the share\nROOT = ", StringComparison.Ordinal));

        _store.Save(entry with { Server = entry.Server with { Env = new Dictionary<string, string> { ["ROOT"] = "/data" } } }, entry);

        var saved = File.ReadAllText(path);
        Assert.Contains("# the share\nROOT = ", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("read only on purpose", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_MovedToAnotherGroup_TakesTheCommentsAlong()
    {
        var entry = Entry("files");
        _store.Save(entry);
        File.WriteAllText(_store.PathOf(entry), "# Shared file server\n\n" + File.ReadAllText(_store.PathOf(entry)));
        var moved = entry with { Scope = "work" };

        _store.Save(moved, entry);

        Assert.StartsWith("# Shared file server\n\n", File.ReadAllText(_store.PathOf(moved)), StringComparison.Ordinal);
        Assert.False(File.Exists(_store.PathOf(entry)));
    }

    [Fact]
    public void Save_FileWithoutComments_IsWrittenAsBefore()
    {
        var entry = Entry("files");
        _store.Save(entry);
        var first = File.ReadAllText(_store.PathOf(entry));

        _store.Save(entry, entry);

        Assert.Equal(first, File.ReadAllText(_store.PathOf(entry)));
    }

    [Fact]
    public void SaveInstructions_Text_IsReadBackAndBlankGoesBackToTheDefault()
    {
        _store.SaveInstructions("## House rules\r\n\r\n- Be brief.\n\n");

        Assert.Equal("## House rules\n\n- Be brief.\n", _store.ReadInstructions());

        _store.SaveInstructions("  \n");

        Assert.Null(_store.ReadInstructions());
        Assert.False(File.Exists(_store.InstructionsFile));
    }

    [Fact]
    public void Save_RenamedServer_RemovesTheOldFile()
    {
        // Arrange
        var original = Entry("files");
        _store.Save(original);

        // Act
        _store.Save(Entry("files-renamed"), original);

        // Assert
        Assert.Equal(["files-renamed"], _store.Load().Servers.Select(s => s.Name));
    }

    [Fact]
    public void Save_MovedToAnotherScope_KeepsOneFile()
    {
        // Arrange
        var original = Entry("files");
        _store.Save(original);

        // Act
        _store.Save(Entry("files", "work"), original);

        // Assert
        var server = Assert.Single(_store.Load().Servers);
        Assert.Equal("work", server.Scope);
    }

    [Fact]
    public void Save_RenameOntoAnotherServer_ThrowsAndKeepsBoth()
    {
        // Arrange
        var original = Entry("files");
        _store.Save(original);
        _store.Save(Entry("docs", "work"));

        // Act
        var rename = () => _store.Save(Entry("docs"), original);

        // Assert
        Assert.Throws<InvalidOperationException>(rename);
        Assert.Equal(2, _store.Load().Servers.Count);
    }

    [Fact]
    public void Delete_WithBackupDirectory_KeepsACopy()
    {
        // Arrange
        var entry = Entry("files", "work");
        _store.Save(entry);
        var backups = _machine.Path("backups");

        // Act
        _store.Delete(entry, backups);

        // Assert
        Assert.Empty(_store.Load().Servers);
        Assert.True(File.Exists(Path.Combine(backups, "catalog", "mcp", "work", "files.toml")));
    }

    [Fact]
    public void ScopeOf_ExistingServer_ReturnsItsScope()
    {
        // Arrange
        _store.Save(Entry("files", "work"));

        // Act
        var scope = _store.ScopeOf("files");

        // Assert
        Assert.Equal("work", scope);
        Assert.Null(_store.ScopeOf("missing"));
    }
}
