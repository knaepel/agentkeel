using AgentKeel.Cli;

// Each command lives in its own file under Commands/ and registers itself here.
var commands = new Dictionary<string, (string Help, Func<string[], int> Run)>(StringComparer.Ordinal)
{
    ["status"] = ("Show detected agents and where their MCP configuration lives", StatusCommand.Run),
    ["matrix"] = ("matrix [--drift] [--all]: every MCP server across the synced agents (--all: every installed client)", MatrixCommand.Run),
    ["clients"] = ("clients [enable|disable <id>]: list every known client, choose which further clients to sync", ClientsCommand.Run),
    ["doctor"] = ("doctor [server] [--timeout <s>] [--parallel <n>]: start servers and check they answer", DoctorCommand.Run),
    ["init"] = ("init <catalog-folder>: set up or connect the shared catalog", CatalogCommands.Init),
    ["workspace"] = ("workspace <scope> <folder>: map a scope to a folder on this machine", CatalogCommands.Workspace),
    ["scope"] = ("scope [<scope> global|local|rename <new>|delete]: global scopes only sort servers, local ones apply to their workspace", CatalogCommands.Scope),
    ["add"] = ("add <command|snippet|link|URL|package|repository>: recognise what a README says and add the server or skills", AddCommand.Run),
    ["library"] = ("library servers|skills|categories: browse Docker's MCP catalog and well-known skill repositories", LibraryCommand.Run),
    ["import"] = ("import [--prefer <agent>] [--everywhere]: add servers the agents already have to the catalog", CatalogCommands.Import),
    ["adopt"] = ("adopt <agent> <server>: take one agent's version into the catalog", CatalogCommands.Adopt),
    ["plan"] = ("plan [--force]: preview what sync would change", SyncCommands.Plan),
    ["sync"] = ("sync [--force] [--check]: write the catalog into every agent", SyncCommands.Sync),
    ["skills"] = ("skills check|plan|apply|matrix|new|move|delete|update: manage and link catalog skills", SkillCommands.Run),
    ["vault"] = ("vault init|unlock|lock|status|set|get|delete|list|migrate|passphrase: encrypted secrets", VaultCommands.Run),
    ["uninstall"] = ("uninstall [--yes] [--purge]: take AgentKeel off this machine; the catalog stays", UninstallCommand.Run),
    ["update"] = ("update [--check] | on | off: show whether a newer AgentKeel is released, and what changed", UpdateCommand.Run),
};

// Import and adopt store secrets in the vault when it is unlocked.
CatalogCommands.SecretSinkFactory = VaultCommands.SinkFor;

if (args is ["--version"])
{
    Console.WriteLine(AgentKeel.Core.Updates.AppVersion.Current);
    return 0;
}

var name = args.Length == 0 ? "status" : args[0];
if (!commands.TryGetValue(name, out var command))
{
    Console.Error.WriteLine("keel is the AgentKeel command line for coding agents and scripts. People use the AgentKeel app.");
    Console.Error.WriteLine("Every command works on the catalog the app uses; preview with 'plan' before 'sync'.\n");
    Console.Error.WriteLine("Usage: keel <command> [options]\n\nCommands:");
    foreach (var (key, (help, _)) in commands)
    {
        Console.Error.WriteLine($"  {key,-10}  {help}");
    }
    return 2;
}

try
{
    return command.Run(args.Skip(1).ToArray());
}
catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"keel: {e.Message}");
    return 1;
}
