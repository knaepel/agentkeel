using System.Security.Cryptography;
using System.Text;

namespace AgentKeel.Core.Vault;

/// <summary>
/// AES-256-GCM and PBKDF2-HMAC-SHA256 from the base class library. Argon2id would be the better KDF but
/// is not in the BCL; the KDF name and parameters are stored with every wrapped key so it can change later.
/// </summary>
internal static class VaultCrypto
{
    public const int FormatVersion = 1;
    public const string CipherName = "aes-256-gcm";
    public const string KdfName = "pbkdf2-sha256";
    public const int KeySize = 32;
    public const int SaltSize = 16;

    public static byte[] RandomKey() => RandomNumberGenerator.GetBytes(KeySize);

    public static byte[] DeriveKey(string secret, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, iterations, HashAlgorithmName.SHA256, KeySize);

    public static (byte[] Nonce, byte[] Ciphertext, byte[] Tag) Encrypt(byte[] key, byte[] plaintext, string aad)
    {
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(aad));
        return (nonce, ciphertext, tag);
    }

    /// <exception cref="CryptographicException">Wrong key, wrong associated data or modified data.</exception>
    public static byte[] Decrypt(byte[] key, byte[] nonce, byte[] ciphertext, byte[] tag, string aad)
    {
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(key, tag.Length);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(aad));
        return plaintext;
    }

    public static SealedBox Seal(byte[] key, byte[] plaintext, string aad)
    {
        var (nonce, ciphertext, tag) = Encrypt(key, plaintext, aad);
        return new SealedBox
        {
            Nonce = Convert.ToBase64String(nonce),
            Ciphertext = Convert.ToBase64String(ciphertext),
            Tag = Convert.ToBase64String(tag),
        };
    }

    /// <exception cref="CryptographicException">Wrong key or modified data.</exception>
    /// <exception cref="FormatException">The box is not valid base64.</exception>
    public static byte[] Open(byte[] key, SealedBox box, string aad) =>
        Decrypt(key, Convert.FromBase64String(box.Nonce), Convert.FromBase64String(box.Ciphertext), Convert.FromBase64String(box.Tag), aad);

    public static WrappedKey Wrap(byte[] masterKey, string secret, string slot, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var wrappingKey = DeriveKey(secret, salt, iterations);
        try
        {
            return new WrappedKey
            {
                Iterations = iterations,
                Salt = Convert.ToBase64String(salt),
                Key = Seal(wrappingKey, masterKey, SlotAad(slot)),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    public static byte[]? TryUnwrap(WrappedKey wrapped, string secret, string slot)
    {
        if (wrapped.Kdf != KdfName)
        {
            throw new VaultException($"The vault uses the key derivation '{wrapped.Kdf}', which this version of AgentKeel does not know.");
        }

        var wrappingKey = DeriveKey(secret, Convert.FromBase64String(wrapped.Salt), wrapped.Iterations);
        try
        {
            var key = Open(wrappingKey, wrapped.Key, SlotAad(slot));
            return key.Length == KeySize ? key : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    private static string SlotAad(string slot) => "agentkeel-vault/" + slot;
}
