using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Vault;

/// <summary>A vault operation failed: locked, wrong passphrase, missing or damaged secret.</summary>
public class VaultException(string message) : InvalidOperationException(message);

/// <summary>No keychain can hold the master key on this machine.</summary>
public sealed class KeychainUnavailableException(string message) : VaultException(message);

/// <summary>
/// A freshly created vault. <see cref="KeychainError"/> is set when the vault exists but its key could
/// not be cached on this machine; the recovery code is valid either way.
/// </summary>
public sealed record VaultCreated(string RecoveryCode, string? KeychainError)
{
    public bool IsUnlocked => KeychainError is null;
}

/// <summary>
/// The encrypted vault in the catalog's <c>vault/</c> folder. Secrets are encrypted with a random master
/// key; the key is wrapped with a passphrase and a recovery code in <c>vault.key.json</c> and, once
/// unlocked, cached in the machine's keychain. See docs/adr/0004-vault-and-launcher.md.
/// </summary>
public sealed partial class VaultService
{
    public const int DefaultIterations = 600_000;
    public const int MinimumPassphraseLength = 8;
    public const string KeyFileName = "vault.key.json";
    public const string SecretExtension = ".secret";

    private const string PassphraseSlot = "passphrase";
    private const string RecoverySlot = "recovery";
    private const string CheckAad = "agentkeel-vault/check";
    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int RecoveryLength = 25;

    private readonly IKeychain _keychain;
    private readonly KeyFileKeychain? _keyFile;
    private readonly int _iterations;
    private byte[]? _key;

    /// <param name="directory">The catalog's <c>vault/</c> folder.</param>
    /// <param name="keychain">Where the unwrapped master key is cached on this machine.</param>
    /// <param name="account">Keychain account; <see cref="AccountFor"/> derives one per catalog.</param>
    /// <param name="iterations">PBKDF2 iterations for new wrapped keys; existing ones keep theirs.</param>
    /// <param name="keyFile">Where the key goes instead when the user chose a file over a keychain.</param>
    public VaultService(string directory, IKeychain keychain, string account, int iterations = DefaultIterations, KeyFileKeychain? keyFile = null)
    {
        Directory = directory;
        Account = account;
        _keychain = keyFile is null ? keychain : new KeychainWithKeyFile(keychain, keyFile);
        _keyFile = keyFile;
        _iterations = iterations;
    }

    public string Directory { get; }

    public string Account { get; }

    public string KeyFile => Path.Combine(Directory, KeyFileName);

    public bool Exists => File.Exists(KeyFile);

    /// <summary>The vault of the configured catalog, or null when no catalog is set.</summary>
    public static VaultService? For(KeelService service) =>
        service.Catalog is { } store
            ? new VaultService(store.VaultDirectory, Keychains.ForCurrentPlatform(service.Env), AccountFor(store.Root),
                keyFile: new KeyFileKeychain(service.Paths.VaultKeyDirectory))
            : null;

    /// <summary>A keychain account per catalog folder, so several catalogs can be unlocked side by side.</summary>
    public static string AccountFor(string catalogRoot)
    {
        var normalized = Path.GetFullPath(catalogRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return "vault-" + Convert.ToHexStringLower(hash)[..16];
    }

    public static string Reference(string server, string name) => $"{Secrets.VaultPrefix}{server}/{name}";

    public static bool TryParseReference(string value, out string server, out string name)
    {
        server = name = string.Empty;
        if (!value.StartsWith(Secrets.VaultPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        var parts = value[Secrets.VaultPrefix.Length..].Split('/');
        if (parts.Length != 2 || !IsValidPart(parts[0]) || !IsValidPart(parts[1]))
        {
            return false;
        }
        (server, name) = (parts[0], parts[1]);
        return true;
    }

    /// <summary>Creates the vault. The key is not cached; call <see cref="Unlock"/> afterwards.</summary>
    /// <returns>The recovery code, to be shown to the user exactly once.</returns>
    public string Create(string passphrase)
    {
        if (Exists)
        {
            throw new VaultException($"A vault already exists in {Directory}.");
        }
        RequireStrong(passphrase);

        var recovery = NewRecoveryCode();
        var key = VaultCrypto.RandomKey();
        try
        {
            var file = new VaultKeyFile
            {
                Check = VaultCrypto.Seal(key, [], CheckAad),
                Passphrase = VaultCrypto.Wrap(key, passphrase, PassphraseSlot, _iterations),
                Recovery = VaultCrypto.Wrap(key, NormalizeRecovery(recovery)!, RecoverySlot, _iterations),
            };
            System.IO.Directory.CreateDirectory(Directory);
            WriteAtomic(KeyFile, JsonSerializer.Serialize(file, VaultJsonContext.Default.VaultKeyFile));
            return recovery;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Creates the vault and unlocks it on this machine. The recovery code exists only in the result, so a
    /// machine without a keychain must not lose it: that failure is reported, not thrown.
    /// </summary>
    public VaultCreated CreateAndUnlock(string passphrase)
    {
        var recovery = Create(passphrase);
        try
        {
            Unlock(passphrase);
            return new VaultCreated(recovery, null);
        }
        catch (KeychainUnavailableException e)
        {
            return new VaultCreated(recovery, e.Message);
        }
    }

    /// <summary>Unwraps the master key with the passphrase or the recovery code and caches it in the keychain.</summary>
    public void Unlock(string passphraseOrRecoveryCode)
    {
        var key = Open(passphraseOrRecoveryCode);
        _keychain.Store(Account, Convert.ToBase64String(key));
        _key = key;
    }

    /// <summary>
    /// Unlocks on a machine without a keychain: the master key goes into a file only the owner can read.
    /// Only on the user's explicit choice, because any program running as that user can read it.
    /// </summary>
    /// <returns>The key file.</returns>
    public string UnlockWithKeyFile(string passphraseOrRecoveryCode)
    {
        var keyFile = _keyFile ?? throw new VaultException("This vault has no place for a key file.");
        var key = Open(passphraseOrRecoveryCode);
        keyFile.Store(Account, Convert.ToBase64String(key));
        _key = key;
        return keyFile.PathFor(Account);
    }

    /// <summary>The key file, when this machine keeps the key in one.</summary>
    public string? KeyFilePath => _keyFile?.Read(Account) is not null ? _keyFile.PathFor(Account) : null;

    /// <summary>The master key as base64 for <see cref="Keychains.KeyVariable"/>, without touching the keychain.</summary>
    public string ExportKey(string passphraseOrRecoveryCode) => Convert.ToBase64String(Open(passphraseOrRecoveryCode));

    /// <summary>Removes the cached key from this machine: keychain and key file.</summary>
    public void Lock()
    {
        _key = null;
        _keychain.Remove(Account);
    }

    /// <summary>True when a key for this vault is available (keychain or environment variable).</summary>
    public bool IsUnlocked
    {
        get
        {
            if (!Exists)
            {
                return false;
            }
            try
            {
                return TryCachedKey() is not null;
            }
            catch (VaultException)
            {
                return false;
            }
        }
    }

    /// <summary>Wraps the master key with a new passphrase; the recovery code stays valid.</summary>
    public void ChangePassphrase(string currentPassphraseOrRecoveryCode, string newPassphrase)
    {
        RequireStrong(newPassphrase);
        var key = Open(currentPassphraseOrRecoveryCode);
        try
        {
            var file = LoadKeyFile();
            file.Passphrase = VaultCrypto.Wrap(key, newPassphrase, PassphraseSlot, _iterations);
            WriteAtomic(KeyFile, JsonSerializer.Serialize(file, VaultJsonContext.Default.VaultKeyFile));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Encrypts and stores a secret.</summary>
    /// <returns>The reference to put into the catalog, <c>vault:server/NAME</c>.</returns>
    public string Set(string server, string name, string value)
    {
        RequireValid(server, name);
        var key = RequireKey();
        var (nonce, ciphertext, tag) = VaultCrypto.Encrypt(key, Encoding.UTF8.GetBytes(value), SecretAad(server, name));
        var file = new SecretFile
        {
            Nonce = Convert.ToBase64String(nonce),
            Ciphertext = Convert.ToBase64String(ciphertext),
            Tag = Convert.ToBase64String(tag),
        };
        var path = SecretPath(server, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteAtomic(path, JsonSerializer.Serialize(file, VaultJsonContext.Default.SecretFile));
        return Reference(server, name);
    }

    public string Get(string reference) =>
        TryParseReference(reference, out var server, out var name)
            ? Get(server, name)
            : throw new VaultException($"'{reference}' is not a vault reference (expected {Secrets.VaultPrefix}<server>/<NAME>).");

    public string Get(string server, string name)
    {
        RequireValid(server, name);
        var path = SecretPath(server, name);
        if (!File.Exists(path))
        {
            throw new VaultException($"The vault has no secret {Reference(server, name)}.");
        }

        var key = RequireKey();
        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(path), VaultJsonContext.Default.SecretFile)
                ?? throw new VaultException($"{path} is empty.");
            if (file.Version != VaultCrypto.FormatVersion)
            {
                throw new VaultException($"{path} has format version {file.Version}, which this version of AgentKeel does not know.");
            }
            var plaintext = VaultCrypto.Decrypt(
                key,
                Convert.FromBase64String(file.Nonce),
                Convert.FromBase64String(file.Ciphertext),
                Convert.FromBase64String(file.Tag),
                SecretAad(server, name));
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException)
        {
            throw new VaultException($"{Reference(server, name)} cannot be decrypted: the file was modified or damaged.");
        }
    }

    /// <summary>Every stored secret as a reference, sorted. Decrypts nothing.</summary>
    public IReadOnlyList<string> List()
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return [];
        }
        return System.IO.Directory.EnumerateDirectories(Directory)
            .SelectMany(dir => System.IO.Directory.EnumerateFiles(dir, "*" + SecretExtension)
                .Select(file => (Server: Path.GetFileName(dir), Name: Path.GetFileNameWithoutExtension(file))))
            .Where(s => IsValidPart(s.Server) && IsValidPart(s.Name))
            .Select(s => Reference(s.Server, s.Name))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <returns>False when the secret did not exist.</returns>
    public bool Delete(string server, string name)
    {
        RequireValid(server, name);
        var path = SecretPath(server, name);
        if (!File.Exists(path))
        {
            return false;
        }
        File.Delete(path);
        var dir = Path.GetDirectoryName(path)!;
        if (!System.IO.Directory.EnumerateFileSystemEntries(dir).Any())
        {
            System.IO.Directory.Delete(dir);
        }
        return true;
    }

    /// <summary>The server with every vault reference in env, headers, args and URL replaced by its value.</summary>
    public McpServer Resolve(McpServer server)
    {
        string Value(string value) => value.StartsWith(Secrets.VaultPrefix, StringComparison.Ordinal) ? Get(value) : value;

        return server with
        {
            Env = server.Env.ToDictionary(p => p.Key, p => Value(p.Value)),
            Headers = server.Headers.ToDictionary(p => p.Key, p => Value(p.Value)),
            Args = server.Args.Select(Value).ToList(),
            Url = server.Url is null ? null : Value(server.Url),
        };
    }

    /// <summary>For import and adopt: stores each plain-text secret and hands back its reference.</summary>
    public SecretSink Sink() => (server, name, value) => Set(Part(server), Part(name), value);

    /// <summary>A server or variable name as a part of a vault reference: anything outside the allowed characters becomes a hyphen.</summary>
    private static string Part(string text) =>
        UnsafeCharacters().Replace(text, "-").Trim('-') is { Length: > 0 } part && part is not ("." or "..") ? part : "value";

    internal static string? NormalizeRecovery(string code)
    {
        var compact = new string(code.Where(c => c != '-' && !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        return compact.Length == RecoveryLength && compact.All(c => Base32.Contains(c, StringComparison.Ordinal)) ? compact : null;
    }

    private static string NewRecoveryCode()
    {
        // 256 is a multiple of 32, so masking a random byte picks every character equally often.
        var bytes = RandomNumberGenerator.GetBytes(RecoveryLength);
        var chars = bytes.Select(b => Base32[b & 31]).ToArray();
        return string.Join('-', Enumerable.Range(0, RecoveryLength / 5).Select(i => new string(chars, i * 5, 5)));
    }

    private byte[] Open(string passphraseOrRecoveryCode)
    {
        var file = LoadKeyFile();
        var key = VaultCrypto.TryUnwrap(file.Passphrase, passphraseOrRecoveryCode, PassphraseSlot);
        if (key is null && NormalizeRecovery(passphraseOrRecoveryCode) is { } code)
        {
            key = VaultCrypto.TryUnwrap(file.Recovery, code, RecoverySlot);
        }
        return key ?? throw new VaultException("Wrong passphrase or recovery code.");
    }

    private VaultKeyFile LoadKeyFile()
    {
        if (!Exists)
        {
            throw new VaultException($"No vault in {Directory}. Run 'keel vault init' first.");
        }
        try
        {
            var file = JsonSerializer.Deserialize(File.ReadAllText(KeyFile), VaultJsonContext.Default.VaultKeyFile)
                ?? throw new VaultException($"{KeyFile} is empty.");
            if (file.Version != VaultCrypto.FormatVersion || file.Cipher != VaultCrypto.CipherName)
            {
                throw new VaultException($"{KeyFile} uses format {file.Version}/{file.Cipher}, which this version of AgentKeel does not know.");
            }
            return file;
        }
        catch (JsonException e)
        {
            throw new VaultException($"{KeyFile} is damaged: {e.Message}");
        }
    }

    private byte[] RequireKey() =>
        TryCachedKey() ?? throw new VaultException("The vault is locked. Run 'keel vault unlock'.");

    private byte[]? TryCachedKey()
    {
        if (_key is not null)
        {
            return _key;
        }

        var stored = _keychain.Read(Account);
        if (stored is null)
        {
            return null;
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(stored);
        }
        catch (FormatException)
        {
            throw new VaultException($"The stored vault key (keychain or {Keychains.KeyVariable}) is not valid base64.");
        }

        var check = LoadKeyFile().Check;
        try
        {
            VaultCrypto.Open(key, check, CheckAad);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException or FormatException)
        {
            throw new VaultException($"The stored vault key (keychain or {Keychains.KeyVariable}) does not belong to this vault. Run 'keel vault unlock'.");
        }
        _key = key;
        return key;
    }

    private string SecretPath(string server, string name) => Path.Combine(Directory, server, name + SecretExtension);

    private static string SecretAad(string server, string name) => $"{server}/{name}";

    private static void RequireStrong(string passphrase)
    {
        if (passphrase.Length < MinimumPassphraseLength)
        {
            throw new VaultException($"The passphrase needs at least {MinimumPassphraseLength} characters.");
        }
    }

    private static void RequireValid(string server, string name)
    {
        if (!IsValidPart(server) || !IsValidPart(name))
        {
            throw new VaultException($"'{server}/{name}' is not a valid secret name; use letters, digits, '.', '_' and '-'.");
        }
    }

    private static bool IsValidPart(string part) => part is not ("." or "..") && SafePart().IsMatch(part);

    private static void WriteAtomic(string path, string content)
    {
        var temp = path + ".agentkeel-tmp";
        File.WriteAllText(temp, content + "\n");
        File.Move(temp, path, overwrite: true);
    }

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex SafePart();

    [GeneratedRegex("[^A-Za-z0-9._-]+")]
    private static partial Regex UnsafeCharacters();
}
