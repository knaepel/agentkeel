using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Vault;

/// <summary>
/// Keeps the vault key in a file only the owner can read, for machines without a keychain. Weaker than
/// a keychain, so nothing lands here unless the user chose it. See
/// docs/adr/0017-vault-key-file-without-keychain.md.
/// </summary>
public sealed class KeyFileKeychain(string directory) : IKeychain
{
    public string PathFor(string account) => Path.Combine(directory, account + ".key");

    public string? Read(string account)
    {
        var path = PathFor(account);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    public void Store(string account, string secret) => SafeFile.WritePrivate(PathFor(account), secret + "\n");

    public void Remove(string account)
    {
        // File.Delete throws when the folder itself is missing.
        if (File.Exists(PathFor(account)))
        {
            File.Delete(PathFor(account));
        }
    }
}

/// <summary>
/// The machine's keychain with the key file behind it: a key the user put into the file is found even
/// when no keychain exists, and locking removes it from both.
/// </summary>
public sealed class KeychainWithKeyFile(IKeychain keychain, KeyFileKeychain keyFile) : IKeychain
{
    public string? Read(string account) => keyFile.Read(account) ?? keychain.Read(account);

    public void Store(string account, string secret) => keychain.Store(account, secret);

    public void Remove(string account)
    {
        var hadFile = keyFile.Read(account) is not null;
        keyFile.Remove(account);
        try
        {
            keychain.Remove(account);
        }
        catch (KeychainUnavailableException) when (hadFile)
        {
            // Without a keychain the file was the only copy, and it is gone.
        }
    }
}
