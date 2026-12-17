using System.Text.Json.Nodes;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;

namespace AgentKeel.Core.Tests.Vault;

public sealed class VaultServiceTests : IDisposable
{
    private readonly VaultFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void Sink_ServerNameWithSpacesOrSlashes_StoresUnderASafeReference()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);
        vault.Unlock(VaultFixture.Passphrase);

        var reference = vault.Sink()("brave search", "API KEY", "invented");

        Assert.Equal("vault:brave-search/API-KEY", reference);
        Assert.Equal("invented", vault.Get(reference));
    }

    [Fact]
    public void Create_NewVault_WritesKeyFileAndFormattedRecoveryCode()
    {
        var vault = _fixture.Open();

        var recovery = vault.Create(VaultFixture.Passphrase);

        Assert.True(vault.Exists);
        Assert.Matches("^[A-Z2-7]{5}(-[A-Z2-7]{5}){4}$", recovery);
        Assert.False(vault.IsUnlocked);
    }

    [Fact]
    public void Create_KeyFile_StoresVersionAndKdfParameters()
    {
        var vault = _fixture.Open();

        vault.Create(VaultFixture.Passphrase);

        var file = JsonNode.Parse(File.ReadAllText(vault.KeyFile))!;
        Assert.Equal(1, (int)file["version"]!);
        Assert.Equal("aes-256-gcm", (string)file["cipher"]!);
        Assert.Equal("pbkdf2-sha256", (string)file["passphrase"]!["kdf"]!);
        Assert.Equal(1_000, (int)file["recovery"]!["iterations"]!);
    }

    [Fact]
    public void Create_ExistingVault_Throws()
    {
        var (vault, _) = _fixture.CreateUnlocked();

        Assert.Throws<VaultException>(() => vault.Create(VaultFixture.Passphrase));
    }

    [Fact]
    public void Create_ShortPassphrase_Throws()
    {
        var vault = _fixture.Open();

        Assert.Throws<VaultException>(() => vault.Create("short"));
        Assert.False(vault.Exists);
    }

    [Fact]
    public void Unlock_Passphrase_StoresKeyInKeychain()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        vault.Unlock(VaultFixture.Passphrase);

        Assert.True(vault.IsUnlocked);
        Assert.Equal(32, Convert.FromBase64String(_fixture.Keychain.Entries[VaultFixture.Account]).Length);
    }

    [Fact]
    public void Unlock_WrongPassphrase_ThrowsAndStaysLocked()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        Assert.Throws<VaultException>(() => vault.Unlock("not the passphrase"));

        Assert.False(vault.IsUnlocked);
        Assert.Empty(_fixture.Keychain.Entries);
    }

    [Fact]
    public void Unlock_RecoveryCodeInAnySpelling_Unlocks()
    {
        var vault = _fixture.Open();
        var recovery = vault.Create(VaultFixture.Passphrase);

        vault.Unlock(" " + recovery.Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant() + " ");

        Assert.True(vault.IsUnlocked);
    }

    [Fact]
    public void Unlock_NoKeychain_ThrowsKeychainUnavailable()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);
        _fixture.Keychain.Unavailable = true;

        Assert.Throws<KeychainUnavailableException>(() => vault.Unlock(VaultFixture.Passphrase));
        Assert.False(vault.IsUnlocked);
    }

    [Fact]
    public void CreateAndUnlock_Keychain_UnlocksTheVault()
    {
        var vault = _fixture.Open();

        var created = vault.CreateAndUnlock(VaultFixture.Passphrase);

        Assert.True(created.IsUnlocked);
        Assert.True(vault.IsUnlocked);
    }

    [Fact]
    public void CreateAndUnlock_NoKeychain_StillReturnsAWorkingRecoveryCode()
    {
        var vault = _fixture.Open();
        _fixture.Keychain.Unavailable = true;

        var created = vault.CreateAndUnlock(VaultFixture.Passphrase);

        Assert.False(created.IsUnlocked);
        Assert.Equal("No keychain in this test.", created.KeychainError);
        Assert.True(vault.Exists);
        Assert.Equal(vault.ExportKey(VaultFixture.Passphrase), vault.ExportKey(created.RecoveryCode));
    }

    [Fact]
    public void Lock_UnlockedVault_RemovesKey()
    {
        var (vault, _) = _fixture.CreateUnlocked();

        vault.Lock();

        Assert.False(vault.IsUnlocked);
        Assert.False(_fixture.Open().IsUnlocked);
    }

    [Fact]
    public void Get_LockedVault_Throws()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "abc");
        vault.Lock();

        var error = Assert.Throws<VaultException>(() => vault.Get("forgejo", "FORGEJO_TOKEN"));

        Assert.Contains("locked", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SetGet_RoundTrip_ReturnsValueInAnotherInstance()
    {
        var (vault, _) = _fixture.CreateUnlocked();

        var reference = vault.Set("forgejo", "FORGEJO_TOKEN", "tok-äöü-123");

        Assert.Equal("vault:forgejo/FORGEJO_TOKEN", reference);
        Assert.Equal("tok-äöü-123", _fixture.Open().Get(reference));
        Assert.DoesNotContain("tok-", File.ReadAllText(Path.Combine(_fixture.VaultDirectory, "forgejo", "FORGEJO_TOKEN.secret")), StringComparison.Ordinal);
    }

    [Fact]
    public void Get_TamperedCiphertext_Throws()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "secret-value");
        var path = Path.Combine(_fixture.VaultDirectory, "forgejo", "FORGEJO_TOKEN.secret");
        var file = JsonNode.Parse(File.ReadAllText(path))!;
        var bytes = Convert.FromBase64String((string)file["ciphertext"]!);
        bytes[0] ^= 1;
        file["ciphertext"] = Convert.ToBase64String(bytes);
        File.WriteAllText(path, file.ToJsonString());

        var error = Assert.Throws<VaultException>(() => vault.Get("forgejo", "FORGEJO_TOKEN"));

        Assert.Contains("modified", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Get_SecretFileMovedToAnotherName_Throws()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "secret-value");
        Directory.CreateDirectory(Path.Combine(_fixture.VaultDirectory, "other"));
        File.Copy(
            Path.Combine(_fixture.VaultDirectory, "forgejo", "FORGEJO_TOKEN.secret"),
            Path.Combine(_fixture.VaultDirectory, "other", "FORGEJO_TOKEN.secret"));

        Assert.Throws<VaultException>(() => vault.Get("other", "FORGEJO_TOKEN"));
    }

    [Fact]
    public void Get_KeyFromAnotherVault_ThrowsNotBelonging()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "value");
        _fixture.Keychain.Entries[VaultFixture.Account] = Convert.ToBase64String(new byte[32]);

        var error = Assert.Throws<VaultException>(() => _fixture.Open().Get("forgejo", "FORGEJO_TOKEN"));

        Assert.Contains("does not belong", error.Message, StringComparison.Ordinal);
        Assert.False(_fixture.Open().IsUnlocked);
    }

    [Theory]
    [InlineData("../etc", "NAME")]
    [InlineData("server", "a/b")]
    [InlineData("..", "NAME")]
    [InlineData("server", "")]
    public void Set_UnsafeName_Throws(string server, string name)
    {
        var (vault, _) = _fixture.CreateUnlocked();

        Assert.Throws<VaultException>(() => vault.Set(server, name, "value"));
    }

    [Fact]
    public void List_StoredSecrets_ReturnsSortedReferences()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("zeta", "TOKEN", "1");
        vault.Set("alpha", "API_KEY", "2");

        Assert.Equal(["vault:alpha/API_KEY", "vault:zeta/TOKEN"], vault.List());
    }

    [Fact]
    public void Delete_LastSecretOfServer_RemovesFolder()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "1");

        Assert.True(vault.Delete("forgejo", "FORGEJO_TOKEN"));

        Assert.Empty(vault.List());
        Assert.False(Directory.Exists(Path.Combine(_fixture.VaultDirectory, "forgejo")));
        Assert.False(vault.Delete("forgejo", "FORGEJO_TOKEN"));
    }

    [Fact]
    public void ChangePassphrase_NewPassphraseWorks_OldFailsRecoveryStays()
    {
        var vault = _fixture.Open();
        var recovery = vault.Create(VaultFixture.Passphrase);

        vault.ChangePassphrase(VaultFixture.Passphrase, "a much newer passphrase");

        Assert.Throws<VaultException>(() => _fixture.Open().Unlock(VaultFixture.Passphrase));
        _fixture.Open().Unlock("a much newer passphrase");
        _fixture.Open().Unlock(recovery);
        Assert.True(_fixture.Open().IsUnlocked);
    }

    [Fact]
    public void ChangePassphrase_WithRecoveryCode_KeepsSecretsReadable()
    {
        var (vault, recovery) = _fixture.CreateUnlocked();
        vault.Set("forgejo", "FORGEJO_TOKEN", "value");
        vault.Lock();

        vault.ChangePassphrase(recovery, "forgotten and replaced");
        vault.Unlock("forgotten and replaced");

        Assert.Equal("value", vault.Get("vault:forgejo/FORGEJO_TOKEN"));
    }

    [Fact]
    public void ExportKey_KeyInEnvironmentVariable_UnlocksWithoutKeychain()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);
        var exported = vault.ExportKey(VaultFixture.Passphrase);
        var env = TestData.Linux((Keychains.KeyVariable, exported));
        var keychain = new EnvironmentKeychain(env, new FakeKeychain { Unavailable = true });

        var headless = _fixture.Open(keychain);

        Assert.True(headless.IsUnlocked);
        Assert.Empty(_fixture.Keychain.Entries);
    }

    [Fact]
    public void Resolve_VaultReferences_ReplacesEnvHeadersArgsAndUrl()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        vault.Set("remote", "TOKEN", "t-1");
        vault.Set("remote", "HEADER_AUTHORIZATION", "Bearer t-2");
        vault.Set("remote", "URL", "https://user:pw@mcp.example.org/mcp");
        var server = new McpServer
        {
            Name = "remote",
            Transport = McpTransport.Http,
            Args = ["--token", "vault:remote/TOKEN"],
            Env = new Dictionary<string, string> { ["API_TOKEN"] = "vault:remote/TOKEN", ["REGION"] = "eu" },
            Headers = new Dictionary<string, string> { ["Authorization"] = "vault:remote/HEADER_AUTHORIZATION" },
            Url = "vault:remote/URL",
        };

        var resolved = vault.Resolve(server);

        Assert.Equal(["--token", "t-1"], resolved.Args);
        Assert.Equal("t-1", resolved.Env["API_TOKEN"]);
        Assert.Equal("eu", resolved.Env["REGION"]);
        Assert.Equal("Bearer t-2", resolved.Headers["Authorization"]);
        Assert.Equal("https://user:pw@mcp.example.org/mcp", resolved.Url);
    }

    [Fact]
    public void Resolve_MissingSecret_ThrowsNamingReference()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        var server = new McpServer { Name = "x", Env = new Dictionary<string, string> { ["TOKEN"] = "vault:x/TOKEN" } };

        var error = Assert.Throws<VaultException>(() => vault.Resolve(server));

        Assert.Contains("vault:x/TOKEN", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sink_MoveSecrets_StoresSecretsAndLeavesReferences()
    {
        var (vault, _) = _fixture.CreateUnlocked();
        var server = new McpServer
        {
            Name = "forgejo",
            Env = new Dictionary<string, string> { ["FORGEJO_TOKEN"] = "abc", ["FORGEJO_URL"] = "https://git.example.org" },
        };

        var moved = Importer.MoveSecrets(server, vault.Sink());

        Assert.Equal("vault:forgejo/FORGEJO_TOKEN", moved.Env["FORGEJO_TOKEN"]);
        Assert.Equal("https://git.example.org", moved.Env["FORGEJO_URL"]);
        Assert.Equal("abc", vault.Get(moved.Env["FORGEJO_TOKEN"]));
    }

    [Fact]
    public void AccountFor_DifferentCatalogs_DifferentAccounts()
    {
        var a = VaultService.AccountFor(Path.Combine(_fixture.Root, "a"));
        var b = VaultService.AccountFor(Path.Combine(_fixture.Root, "b"));

        Assert.NotEqual(a, b);
        Assert.Equal(a, VaultService.AccountFor(Path.Combine(_fixture.Root, "a") + Path.DirectorySeparatorChar));
        Assert.StartsWith("vault-", a, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("vault:forgejo/TOKEN", true)]
    [InlineData("vault:forgejo", false)]
    [InlineData("vault:a/b/c", false)]
    [InlineData("${TOKEN}", false)]
    public void TryParseReference_Values_RecognisesOnlyServerSlashName(string value, bool expected)
    {
        Assert.Equal(expected, VaultService.TryParseReference(value, out _, out _));
    }

    [Fact]
    public void EnvironmentKeychain_NoVariable_UsesInnerKeychain()
    {
        var inner = new FakeKeychain();
        inner.Store("acct", "stored");
        var keychain = new EnvironmentKeychain(new HostEnvironment(HostPlatform.Linux, TestData.LinuxHome, _ => null), inner);

        Assert.Equal("stored", keychain.Read("acct"));
        Assert.False(keychain.HasVariable);
    }

    [Fact]
    public void UnlockWithKeyFile_NoKeychain_UnlocksForLaterProcesses()
    {
        // Arrange
        _fixture.Keychain.Unavailable = true;
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        // Act
        var path = vault.UnlockWithKeyFile(VaultFixture.Passphrase);

        // Assert
        var later = _fixture.Open();
        Assert.True(later.IsUnlocked);
        Assert.Equal("vault:server/TOKEN", later.Set("server", "TOKEN", "invented-value"));
        Assert.Equal(path, later.KeyFilePath);
        Assert.StartsWith(_fixture.KeyDirectory, path, StringComparison.Ordinal);
    }

    [Fact]
    public void UnlockWithKeyFile_KeyFile_IsReadableByTheOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        var path = vault.UnlockWithKeyFile(VaultFixture.Passphrase);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [Fact]
    public void UnlockWithKeyFile_WrongPassphrase_WritesNoFile()
    {
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        Assert.Throws<VaultException>(() => vault.UnlockWithKeyFile("not the passphrase"));

        Assert.False(Directory.Exists(_fixture.KeyDirectory));
    }

    [Fact]
    public void Unlock_KeychainAvailable_WritesNoKeyFile()
    {
        var (vault, _) = _fixture.CreateUnlocked();

        Assert.Null(vault.KeyFilePath);
        Assert.False(Directory.Exists(_fixture.KeyDirectory));
    }

    [Fact]
    public void Lock_KeyFileWithoutKeychain_RemovesTheFile()
    {
        // Arrange
        _fixture.Keychain.Unavailable = true;
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);
        var path = vault.UnlockWithKeyFile(VaultFixture.Passphrase);

        // Act
        vault.Lock();

        // Assert
        Assert.False(File.Exists(path));
        Assert.False(_fixture.Open().IsUnlocked);
    }

    [Fact]
    public void Lock_NoKeychainAndNoKeyFile_StillReportsTheMissingKeychain()
    {
        _fixture.Keychain.Unavailable = true;
        var vault = _fixture.Open();
        vault.Create(VaultFixture.Passphrase);

        Assert.Throws<KeychainUnavailableException>(vault.Lock);
    }
}
