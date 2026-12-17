using System.Globalization;
using AgentKeel.Core;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Cli;

internal static class DoctorCommand
{
    private const int DefaultTimeoutSeconds = 30;
    private const int DefaultParallelism = 4;

    /// <summary><c>doctor [server] [--timeout &lt;seconds&gt;] [--parallel &lt;n&gt;]</c></summary>
    public static int Run(string[] args)
    {
        var timeout = TimeSpan.FromSeconds(Option(args, "--timeout", DefaultTimeoutSeconds));
        var parallelism = Option(args, "--parallel", DefaultParallelism);
        var only = Positional(args);

        var servers = Servers(KeelService.Current(), out var source);
        if (only is not null)
        {
            servers = servers.Where(s => s.Name == only).ToList();
            if (servers.Count == 0)
            {
                Console.Error.WriteLine($"keel: no server '{only}' in the {source}.");
                return 1;
            }
        }
        if (servers.Count == 0)
        {
            Console.WriteLine($"No MCP servers found in the {source}.");
            return 0;
        }

        Console.WriteLine($"Checking {servers.Count} server(s) from the {source}…");
        var vault = AgentKeel.Core.Vault.VaultService.For(KeelService.Current());
        Func<McpServer, McpServer>? resolve = vault is { Exists: true, IsUnlocked: true } ? vault.Resolve : null;
        var results = McpDoctor.CheckAllAsync(servers, timeout, parallelism, CancellationToken.None, resolve).GetAwaiter().GetResult();
        Print(results);
        return results.Any(r => r.Status is DoctorStatus.Error or DoctorStatus.Timeout) ? 1 : 0;
    }

    /// <summary>Catalog servers when a catalog is set up, otherwise the reference definitions the agents hold.</summary>
    private static List<McpServer> Servers(KeelService service, out string source)
    {
        var catalog = service.LoadCatalog();
        if (catalog.Servers.Count > 0)
        {
            source = "catalog";
            return catalog.Servers
                .OrderBy(s => s.IsGlobal ? 0 : 1)
                .DistinctBy(s => s.Name)
                .Select(s => s.Server)
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        source = "agent configurations";
        var snapshots = KeelService.Scan().Where(s => s.Detected.ConfigExists).ToList();
        return McpMatrix.Build(snapshots).Select(r => r.Reference).ToList();
    }

    private static void Print(IReadOnlyList<DoctorResult> results)
    {
        var nameWidth = Math.Max(6, results.Max(r => r.Name.Length));
        Console.WriteLine();
        Console.WriteLine($"{"Server".PadRight(nameWidth)}  {"Status",-11}  {"Tools",5}  {"~Tokens",7}  {"Time",6}  Server info");
        foreach (var r in results)
        {
            var ok = r.Ok;
            var tools = ok ? r.ToolCount.ToString(CultureInfo.InvariantCulture) : "";
            var tokens = ok ? r.ToolTokens.ToString(CultureInfo.InvariantCulture) : "";
            var time = $"{r.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)}s";
            var info = ok ? Info(r) : FirstLine(r.Error);
            Console.WriteLine($"{r.Name.PadRight(nameWidth)}  {Label(r.Status),-11}  {tools,5}  {tokens,7}  {time,6}  {info}");
        }

        foreach (var r in results.Where(r => r.Error is not null && r.Error.Contains('\n', StringComparison.Ordinal)))
        {
            Console.WriteLine();
            Console.WriteLine($"{r.Name}:");
            foreach (var line in r.Error!.Split('\n'))
            {
                Console.WriteLine($"  {line}");
            }
        }

        Console.WriteLine();
        var total = results.Where(r => r.Ok).Sum(r => r.ToolTokens);
        Console.WriteLine($"{results.Count(r => r.Ok)} of {results.Count} ok; the tool lists cost about {total} tokens per prompt.");
    }

    private static string Info(DoctorResult r)
    {
        var parts = new List<string>();
        if (r.ServerName is not null)
        {
            parts.Add(r.ServerVersion is null ? r.ServerName : $"{r.ServerName} {r.ServerVersion}");
        }
        if (r.ProtocolVersion is not null)
        {
            parts.Add($"protocol {r.ProtocolVersion}");
        }
        if (r.Prompts)
        {
            parts.Add("prompts");
        }
        if (r.Resources)
        {
            parts.Add("resources");
        }
        return string.Join(", ", parts);
    }

    private static string Label(DoctorStatus status) => status switch
    {
        DoctorStatus.Ok => "ok",
        DoctorStatus.Error => "error",
        DoctorStatus.Timeout => "timeout",
        DoctorStatus.NeedsAuth => "needs auth",
        DoctorStatus.NeedsVault => "needs vault",
        _ => "unsupported",
    };

    private static string FirstLine(string? text) => text is null ? "" : text.Split('\n')[0];

    private static int Option(string[] args, string name, int fallback)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : fallback;
    }

    private static string? Positional(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                i++; // skip the option's value
                continue;
            }
            return args[i];
        }
        return null;
    }
}
