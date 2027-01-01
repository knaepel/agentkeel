using System.Text;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Catalog;

/// <summary>
/// Machine-local settings in <c>config.toml</c>: where the shared catalog lives on this machine,
/// which folder belongs to which scope, and where <c>keel-run</c> is installed.
/// </summary>
public sealed record KeelSettings
{
    public string? CatalogPath { get; init; }

    /// <summary>Scope name → workspace folder on this machine.</summary>
    public IReadOnlyDictionary<string, string> Workspaces { get; init; } = new Dictionary<string, string>();

    /// <summary>Absolute path of <c>keel-run</c>; defaults to the copy next to the running executable.</summary>
    public string? KeelRunPath { get; init; }

    /// <summary>Further clients (beyond the core agents) that take part in sync, by id.</summary>
    public IReadOnlyList<string> Clients { get; init; } = [];

    /// <summary>Core agents AgentKeel leaves alone on this machine, by id: no servers, no skill links, no note.</summary>
    public IReadOnlyList<string> DisabledAgents { get; init; } = [];

    /// <summary>Apply catalog changes from other machines without asking (tray app).</summary>
    public bool AutoApply { get; init; }

    /// <summary>Link skills and project servers into new repositories and worktrees as they appear (tray app).</summary>
    public bool AutoLink { get; init; } = true;

    /// <summary>The first-start steps are still shown; set when a catalog is chosen for the first time.</summary>
    public bool SetupPending { get; init; }

    /// <summary>Ask GitHub once a day whether a newer AgentKeel has been released.</summary>
    public bool CheckUpdates { get; init; } = true;

    /// <summary>Language of the app, <c>en</c> or <c>de</c>; null follows the system.</summary>
    public string? Language { get; init; }

    public static KeelSettings Parse(string content)
    {
        var root = Toml.Parse(content);
        return new KeelSettings
        {
            CatalogPath = Toml.Text(root, "catalog"),
            KeelRunPath = Toml.Text(root, "keel_run"),
            Language = Toml.Text(root, "language"),
            AutoApply = root.TryGetValue("auto_apply", out var auto) && auto is true,
            AutoLink = !root.TryGetValue("auto_link", out var link) || link is true,
            CheckUpdates = !root.TryGetValue("check_updates", out var updates) || updates is true,
            SetupPending = root.TryGetValue("setup_pending", out var setup) && setup is true,
            Workspaces = Toml.Map(root, "workspaces"),
            Clients = Toml.Strings(root, "clients"),
            DisabledAgents = Toml.Strings(root, "disabled_agents"),
        };
    }

    public string Serialize()
    {
        var builder = new StringBuilder("# AgentKeel settings for this machine. Not synced.\n");
        if (CatalogPath is not null)
        {
            builder.Append("catalog = ").Append(Toml.String(CatalogPath)).Append('\n');
        }
        if (KeelRunPath is not null)
        {
            builder.Append("keel_run = ").Append(Toml.String(KeelRunPath)).Append('\n');
        }
        if (Language is not null)
        {
            builder.Append("language = ").Append(Toml.String(Language)).Append('\n');
        }
        builder.Append("auto_apply = ").Append(AutoApply ? "true" : "false").Append('\n');
        builder.Append("auto_link = ").Append(AutoLink ? "true" : "false").Append('\n');
        builder.Append("check_updates = ").Append(CheckUpdates ? "true" : "false").Append('\n');
        if (SetupPending)
        {
            builder.Append("setup_pending = true\n");
        }
        if (Clients.Count > 0)
        {
            builder.Append("clients = ").Append(Toml.Array(Clients)).Append('\n');
        }
        if (DisabledAgents.Count > 0)
        {
            builder.Append("disabled_agents = ").Append(Toml.Array(DisabledAgents)).Append('\n');
        }
        if (Workspaces.Count > 0)
        {
            builder.Append("\n[workspaces]\n");
            foreach (var (scope, path) in Workspaces.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                builder.Append(Toml.Key(scope)).Append(" = ").Append(Toml.String(path)).Append('\n');
            }
        }
        return builder.ToString();
    }

    public static KeelSettings Load(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : new KeelSettings();

    public void Save(string path)
    {
        Sync.SafeFile.WriteShared(path, Serialize());
    }
}
