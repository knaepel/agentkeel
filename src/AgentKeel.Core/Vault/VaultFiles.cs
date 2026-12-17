using System.Text.Json.Serialization;

namespace AgentKeel.Core.Vault;

/// <summary>
/// <c>vault/vault.key.json</c>: the random master key, wrapped once with the passphrase and once with
/// the recovery code, plus a check value that tells whether a cached key belongs to this vault.
/// </summary>
internal sealed class VaultKeyFile
{
    public int Version { get; set; } = VaultCrypto.FormatVersion;

    public string Cipher { get; set; } = VaultCrypto.CipherName;

    public SealedBox Check { get; set; } = new();

    public WrappedKey Passphrase { get; set; } = new();

    public WrappedKey Recovery { get; set; } = new();
}

/// <summary>The master key encrypted with a key derived from a passphrase or recovery code.</summary>
internal sealed class WrappedKey
{
    public string Kdf { get; set; } = VaultCrypto.KdfName;

    public int Iterations { get; set; }

    public string Salt { get; set; } = string.Empty;

    public SealedBox Key { get; set; } = new();
}

/// <summary>AES-256-GCM output, base64.</summary>
internal sealed class SealedBox
{
    public string Nonce { get; set; } = string.Empty;

    public string Ciphertext { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;
}

/// <summary><c>vault/&lt;server&gt;/&lt;NAME&gt;.secret</c>: one secret, encrypted with the master key.</summary>
internal sealed class SecretFile
{
    public int Version { get; set; } = VaultCrypto.FormatVersion;

    public string Nonce { get; set; } = string.Empty;

    public string Ciphertext { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VaultKeyFile))]
[JsonSerializable(typeof(SecretFile))]
internal sealed partial class VaultJsonContext : JsonSerializerContext;
