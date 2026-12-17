using System.Text.RegularExpressions;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Vault;

/// <summary>Where a value sits in a server definition.</summary>
public enum SecretField
{
    Environment,
    Header,
    Argument,
    Url,
}

/// <summary>One vault reference used by a catalog server.</summary>
public sealed record SecretUse(string Reference, string Server, SecretField Field, string Key);

/// <summary>A secret-looking value stored as plain text in a catalog file.</summary>
public sealed record PlainSecret(string Server, SecretField Field, string Key);

/// <summary>Connects vault references and catalog servers: who uses which secret, and what is still plain text.</summary>
public static partial class SecretUsage
{
    public static IReadOnlyList<SecretUse> Uses(IEnumerable<CatalogServer> servers) =>
        servers.SelectMany(entry => Values(entry.Server)
                .SelectMany(v => Reference().Matches(v.Value).Select(m => new SecretUse(m.Value, entry.Name, v.Field, v.Key))))
            .Distinct()
            .ToList();

    public static IReadOnlyList<PlainSecret> Plain(IEnumerable<CatalogServer> servers) =>
        servers.SelectMany(entry => Values(entry.Server)
                .Where(v => v.Field switch
                {
                    SecretField.Argument or SecretField.Url => Secrets.ContainsSecret(v.Value),
                    _ => Secrets.LooksSecret(v.Key, v.Value),
                })
                .Select(v => new PlainSecret(entry.Name, v.Field, v.Key)))
            .ToList();

    private static IEnumerable<(SecretField Field, string Key, string Value)> Values(McpServer server) =>
        server.Env.Select(p => (SecretField.Environment, p.Key, p.Value))
            .Concat(server.Headers.Select(p => (SecretField.Header, p.Key, p.Value)))
            .Concat(server.Args.Select((a, i) => (SecretField.Argument, (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), a)))
            .Concat(server.Url is { } url ? [(SecretField.Url, "url", url)] : []);

    [GeneratedRegex(@"vault:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+")]
    private static partial Regex Reference();
}
