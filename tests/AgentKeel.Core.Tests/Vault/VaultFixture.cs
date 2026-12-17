using AgentKeel.Core.Vault;

namespace AgentKeel.Core.Tests.Vault;

/// <summary>In-memory keychain; tests never touch the machine's real one.</summary>
internal sealed class FakeKeychain : IKeychain
{
    public Dictionary<string, string> Entries { get; } = [];

    public bool Unavailable { get; set; }

    public string? Read(string account)
    {
        ThrowIfUnavailable();
        return Entries.GetValueOrDefault(account);
    }

    public void Store(string account, string secret)
    {
        ThrowIfUnavailable();
        Entries[account] = secret;
    }

    public void Remove(string account)
    {
        ThrowIfUnavailable();
        Entries.Remove(account);
    }

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new KeychainUnavailableException("No keychain in this test.");
        }
    }
}

/// <summary>A vault in a fresh temporary folder, with few PBKDF2 iterations so tests stay fast.</summary>
internal sealed class VaultFixture : IDisposable
{
    public const string Passphrase = "correct horse battery";
    public const string Account = "vault-test";
    private const int FastIterations = 1_000;

    public VaultFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "agentkeel-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string VaultDirectory => Path.Combine(Root, "vault");

    public FakeKeychain Keychain { get; } = new();

    /// <summary>A second service instance on the same folder and keychain, as another process would see it.</summary>
    public VaultService Open(IKeychain? keychain = null) =>
        new(VaultDirectory, keychain ?? Keychain, Account, FastIterations, new KeyFileKeychain(KeyDirectory));

    /// <summary>Where a machine without a keychain keeps the key; local, outside the catalog.</summary>
    public string KeyDirectory => Path.Combine(Root, "state", "keys");

    /// <summary>Creates the vault, unlocks it and returns the service and the recovery code.</summary>
    public (VaultService Vault, string RecoveryCode) CreateUnlocked()
    {
        var vault = Open();
        var recovery = vault.Create(Passphrase);
        vault.Unlock(Passphrase);
        return (vault, recovery);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
