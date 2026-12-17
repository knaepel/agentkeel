// keel-run: agents start this instead of the real MCP server. It reads the server definition from the
// catalog, resolves vault secrets and starts the server with stdio passed through, or bridges stdio to a
// remote server. See docs/adr/0004-vault-and-launcher.md.
//
// stdout belongs to the MCP protocol (or to the value an agent asked for), so every message goes to stderr.

using System.Text.Json.Nodes;
using AgentKeel.Core;
using AgentKeel.Core.Launch;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;
using AgentKeel.Run;

const string Usage = """
    Usage: keel-run <server>             start a catalog server (stdio) or bridge it (http/sse)
           keel-run --headers <server>   print the server's resolved headers as JSON
           keel-run --secret <vault:ref> print one secret value
    """;

try
{
    switch (args)
    {
        case ["--secret", var reference]:
            Console.Out.Write(OpenVault().Get(reference));
            return 0;
        case ["--headers", var name]:
            var headers = new JsonObject();
            foreach (var (key, value) in Load(name).Headers.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                headers[key] = value;
            }
            Console.Out.WriteLine(headers.ToJsonString());
            return 0;
        case ["--version"]:
            Console.Out.WriteLine(AgentKeel.Core.Updates.AppVersion.Current);
            return 0;
        case [var name] when !name.StartsWith('-'):
            var server = Load(name);
            return server.Transport == McpTransport.Stdio
                ? StdioLauncher.Run(server)
                : await HttpBridge.RunAsync(server).ConfigureAwait(false);
        default:
            Console.Error.WriteLine(Usage);
            return 2;
    }
}
catch (InvalidOperationException e)
{
    Console.Error.WriteLine($"keel-run: {e.Message}");
    return 1;
}

static VaultService OpenVault() =>
    VaultService.For(KeelService.Current()) ?? throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");

// The server from any catalog scope, with ${VAR} expanded from this process and vault references resolved.
static McpServer Load(string name)
{
    var service = KeelService.Current();
    if (service.Catalog is null)
    {
        throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");
    }
    var catalog = service.LoadCatalog();
    var entry = catalog.Servers.FirstOrDefault(s => s.Name == name)
        ?? throw new InvalidOperationException($"The catalog has no server '{name}'."
            + (catalog.Errors.Count > 0 ? " Catalog errors: " + string.Join("; ", catalog.Errors) : string.Empty));

    string Expand(string value) => CommandLine.Expand(value, Environment.GetEnvironmentVariable);
    var server = entry.Server with
    {
        Command = entry.Server.Command is null ? null : Expand(entry.Server.Command),
        Args = entry.Server.Args.Select(Expand).ToList(),
        Env = entry.Server.Env.ToDictionary(p => p.Key, p => Expand(p.Value)),
        Headers = entry.Server.Headers.ToDictionary(p => p.Key, p => Expand(p.Value)),
        Url = entry.Server.Url is null ? null : Expand(entry.Server.Url),
    };

    if (!SecretDelivery.UsesVault(server))
    {
        return server;
    }

    // Vault values may themselves hold references such as "Bearer ${TOKEN}"; expand those as well.
    var resolved = VaultService.For(service)!.Resolve(server);
    return resolved with
    {
        Args = resolved.Args.Select(Expand).ToList(),
        Env = resolved.Env.ToDictionary(p => p.Key, p => Expand(p.Value)),
        Headers = resolved.Headers.ToDictionary(p => p.Key, p => Expand(p.Value)),
        Url = resolved.Url is null ? null : Expand(resolved.Url),
    };
}
