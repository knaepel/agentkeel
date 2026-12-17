using System.Text.RegularExpressions;

namespace AgentKeel.Core.Mcp;

/// <summary>Recognises values that are probably secrets, so they can be masked or moved into the vault.</summary>
public static partial class Secrets
{
    public const string VaultPrefix = "vault:";

    public static bool IsReference(string value) => value.StartsWith(VaultPrefix, StringComparison.Ordinal) || WholeVariable().IsMatch(value);

    /// <summary>True for env keys and header names that usually carry credentials.</summary>
    public static bool IsSecretName(string name) => SecretName().IsMatch(name);

    /// <summary>
    /// A value worth protecting: under a secret-looking name, a URL with a password in it, or structured
    /// data (JSON) that carries a credential field.
    /// </summary>
    public static bool LooksSecret(string name, string value) =>
        !IsReference(value) && !OnlyReferences(value) && value.Length > 0 && (IsSecretName(name) || ContainsSecret(value));

    /// <summary>
    /// A value whose only sensitive part is a variable reference, e.g. <c>Bearer ${TOKEN}</c>: the agent
    /// expands it at runtime, so there is nothing to protect.
    /// </summary>
    public static bool OnlyReferences(string value) =>
        AnyVariable().IsMatch(value) && !UrlPassword().IsMatch(value) && AnyVariable().Replace(value, string.Empty).Trim() is { } rest
        && (rest.Length == 0 || rest.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || rest.Equals("Basic", StringComparison.OrdinalIgnoreCase) || rest.Equals("Token", StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the value itself carries a credential, whatever its name.</summary>
    public static bool ContainsSecret(string value) =>
        !IsReference(value) && (UrlPassword().IsMatch(value) || EmbeddedCredential().IsMatch(value));

    /// <summary>Masks the value for display; references stay readable.</summary>
    public static string Mask(string name, string value)
    {
        if (IsReference(value))
        {
            return value;
        }
        if (UrlPassword().IsMatch(value))
        {
            return UrlPassword().Replace(value, "$1:•••@");
        }
        if (EmbeddedCredential().IsMatch(value))
        {
            return "•••";
        }
        return IsSecretName(name) ? "•••" + (value.Length > 12 ? value[^4..] : string.Empty) : value;
    }

    /// <summary>A server with every secret-looking value masked, for display and logs.</summary>
    public static McpServer Redact(McpServer server) => server with
    {
        // "--api-key <value>": the value is an argument of its own, named by the one before it.
        Args = server.Args.Select((a, i) =>
            i > 0 && server.Args[i - 1] is ['-', ..] flag && !flag.Contains('=') && IsSecretName(flag) && !a.StartsWith('-') ? Mask(flag, a) : MaskText(a)).ToList(),
        Url = server.Url is null ? null : MaskText(server.Url),
        Env = server.Env.ToDictionary(p => p.Key, p => Mask(p.Key, p.Value)),
        Headers = server.Headers.ToDictionary(p => p.Key, p => Mask(p.Key, p.Value)),
    };

    /// <summary>
    /// Masks credentials inside free text such as an argument or a URL: the password of a URL, and the
    /// value of <c>--api-key=…</c> or <c>?token=…</c>. References stay readable.
    /// </summary>
    public static string MaskText(string value) =>
        NamedValue().Replace(UrlPassword().Replace(value, "$1:•••@"), m => IsReference(m.Groups[2].Value) ? m.Value : m.Groups[1].Value + "•••");

    [GeneratedRegex("(token|secret|password|passwd|pwd|api[_-]?key|apikey|auth|credential|private[_-]?key|cookie|session)", RegexOptions.IgnoreCase)]
    private static partial Regex SecretName();

    /// <summary>A flag or query parameter with a secret-looking name and its value.</summary>
    [GeneratedRegex(@"((?<![A-Za-z0-9])[\w-]*(?:token|secret|password|passwd|pwd|api[_-]?key|apikey|credential|private[_-]?key|access[_-]?key|authorization|cookie)[\w-]*=)([^&\s""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex NamedValue();

    /// <summary>A JSON or key-value field such as <c>"password": "…"</c> inside a larger value.</summary>
    [GeneratedRegex(@"[""']?(password|passwd|secret|token|api[_-]?key|client[_-]?secret)[""']?\s*[:=]\s*[""']?[^""',\s}]{3,}", RegexOptions.IgnoreCase)]
    private static partial Regex EmbeddedCredential();

    [GeneratedRegex(@"(\w+://[^:/@\s]+):[^@\s]+@")]
    private static partial Regex UrlPassword();

    [GeneratedRegex(@"\$\{[A-Za-z_][A-Za-z0-9_]*(:-[^}]*)?\}")]
    private static partial Regex AnyVariable();

    [GeneratedRegex(@"^\$\{[A-Za-z_][A-Za-z0-9_]*\}$")]
    private static partial Regex WholeVariable();
}
