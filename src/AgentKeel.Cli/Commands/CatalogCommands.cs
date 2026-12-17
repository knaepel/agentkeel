using AgentKeel.Core;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Sync;

namespace AgentKeel.Cli;

internal static class CatalogCommands
{
    /// <summary>Set by the vault feature: stores a secret and returns its reference. Null keeps secrets in place.</summary>
    public static Func<KeelService, SecretSink?> SecretSinkFactory { get; set; } = _ => null;

    public static int Init(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: keel init <catalog-folder>");
            return 2;
        }
        var service = KeelService.Current();
        var path = Path.GetFullPath(args[0]);
        new CatalogStore(path).Initialize();
        service.SaveSettings(service.Settings with { CatalogPath = path });
        Console.WriteLine($"Catalog: {path}");
        Console.WriteLine("Next: keel import, then keel matrix.");
        return 0;
    }

    public static int Workspace(string[] args)
    {
        var service = KeelService.Current();
        if (args.Length == 0)
        {
            foreach (var (scope, folder) in service.Settings.Workspaces)
            {
                Console.WriteLine($"{scope,-12} {folder}");
            }
            return 0;
        }
        if (args.Length != 2 || args[0] == CatalogServer.GlobalScope)
        {
            Console.Error.WriteLine("Usage: keel workspace <scope> <folder>   (scope 'common' is global and needs no folder)");
            return 2;
        }
        var workspaces = new Dictionary<string, string>(service.Settings.Workspaces) { [args[0]] = Path.GetFullPath(args[1]) };
        service.SaveSettings(service.Settings with { Workspaces = workspaces });
        Console.WriteLine($"{args[0]} → {workspaces[args[0]]}");
        return 0;
    }

    /// <summary>Marks a scope global (sorted into its folder, still everywhere) or local (only its workspace).</summary>
    public static int Scope(string[] args)
    {
        var service = KeelService.Current();
        var store = service.Catalog ?? throw new InvalidOperationException("No catalog configured.");
        if (args is [var old, "rename", var renamed])
        {
            service.RenameGroup(old, renamed);
            Console.Error.WriteLine("Run 'keel skills apply' to move the skill links. Other machines map their folder again: keel workspace.");
            args = [];
        }
        else if (args is [var removed, "delete"])
        {
            service.DeleteGroup(removed);
            args = [];
        }
        var global = store.GlobalScopes().ToHashSet(StringComparer.Ordinal);
        if (args is [var name, var mode] && mode is "global" or "local" && name != CatalogServer.GlobalScope)
        {
            if (mode == "global")
            {
                global.Add(name);
            }
            else
            {
                global.Remove(name);
            }
            store.SetGlobalScopes(global);
        }
        else if (args.Length > 0)
        {
            Console.Error.WriteLine("Usage: keel scope [<scope> global|local | <scope> rename <new-name> | <scope> delete]");
            return 2;
        }
        foreach (var scope in store.Scopes())
        {
            var kind = scope == CatalogServer.GlobalScope || global.Contains(scope) ? "global: every agent" : "local: only projects in its workspace";
            Console.WriteLine($"{scope,-12} {kind}");
        }
        return 0;
    }

    public static int Import(string[] args)
    {
        var service = KeelService.Current();
        var prefer = Option(args, "--prefer");
        var sink = SecretSinkFactory(service);
        var imported = service.Import(KeelService.Scan(), prefer, sink, args.Contains("--everywhere"));
        foreach (var entry in imported)
        {
            Console.WriteLine($"+ {entry.Name}" + (entry.Exclude.Count > 0 ? $"  (not in: {string.Join(", ", entry.Exclude)})" : string.Empty));
        }
        Console.WriteLine($"{imported.Count} servers added to the catalog.");
        if (sink is null && imported.Any(e => e.Server.Env.Keys.Concat(e.Server.Headers.Keys).Any(AgentKeel.Core.Mcp.Secrets.IsSecretName)))
        {
            Console.WriteLine("Note: secrets were copied as plain text. Unlock the vault and run 'keel vault migrate' to move them.");
        }
        return 0;
    }

    public static int Adopt(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: keel adopt <agent-id> <server>");
            return 2;
        }
        var service = KeelService.Current();
        var snapshot = KeelService.Scan().FirstOrDefault(s => s.Agent.Id == args[0])
            ?? throw new InvalidOperationException($"Unknown agent '{args[0]}'.");
        var entry = service.Adopt(snapshot, args[1], SecretSinkFactory(service));
        Console.WriteLine($"Catalog now uses {snapshot.Agent.DisplayName}'s version of {entry.Name}. Run 'keel sync' to roll it out.");
        return 0;
    }

    internal static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
