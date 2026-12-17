using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Sync;

public enum ChangeKind
{
    Add,
    Update,
    Remove,
}

/// <summary>One server change in one agent file.</summary>
public sealed record ServerChange(string Name, ChangeKind Kind, McpServer? Before, McpServer? After);

/// <summary>Why a server in an agent file is a conflict.</summary>
public enum ConflictKind
{
    /// <summary>The agent already had the server, defined differently, before AgentKeel wrote it.</summary>
    DefinedDifferently,

    /// <summary>Someone changed the server in the agent after AgentKeel wrote it.</summary>
    ChangedInAgent,

    /// <summary>The server left the catalog, but the agent's copy was changed by hand.</summary>
    RemovedButChanged,
}

/// <summary>A server AgentKeel will not touch without being told to.</summary>
/// <param name="CatalogVersion">What the catalog would write; null when the server left the catalog.</param>
public sealed record SyncConflict(string Name, string Reason, McpServer? AgentVersion)
{
    public ConflictKind Kind { get; init; }

    public McpServer? CatalogVersion { get; init; }
}

/// <summary>Everything AgentKeel would do to one agent file.</summary>
public sealed record AgentPlan(
    string Target,
    AgentDefinition Agent,
    string Path,
    string? OldContent,
    string? NewContent,
    IReadOnlyList<ServerChange> Changes,
    IReadOnlyList<SyncConflict> Conflicts,
    IReadOnlyList<string> Skipped,
    string? Error,
    IReadOnlyDictionary<string, string> WrittenAfter)
{
    public bool HasChanges => NewContent is not null && NewContent != OldContent;

    /// <summary>Set for project-level files: the project folder.</summary>
    public string? ProjectPath { get; init; }

    /// <summary>Set when the file is created inside a repository and must be kept out of git.</summary>
    public string? RepoRelativeFile { get; init; }
}

public static class SyncPlanner
{
    /// <summary>
    /// Plans one agent file. Three sources meet here: the catalog (what should be), the agent file
    /// (what is) and <paramref name="written"/> (what AgentKeel wrote last time). A server the agent
    /// changed since then becomes a conflict instead of being overwritten, unless <paramref name="force"/>.
    /// </summary>
    /// <param name="target">State key: agent id, or agent id plus project path.</param>
    /// <param name="desired">Catalog servers meant for this file, already filtered by scope and target.</param>
    /// <param name="overwrite">Server names whose conflicts are resolved by writing the catalog version, like <paramref name="force"/> for single servers.</param>
    public static AgentPlan Plan(
        string target,
        AgentSnapshot snapshot,
        IEnumerable<CatalogServer> desired,
        IReadOnlyDictionary<string, string> written,
        SecretDelivery delivery,
        bool force = false,
        IReadOnlySet<string>? overwrite = null)
    {
        bool Forced(string name) => force || (overwrite?.Contains(name) ?? false);
        var agent = snapshot.Agent;
        var path = snapshot.Detected.ConfigPath;
        if (snapshot.Error is not null)
        {
            return new AgentPlan(target, agent, path, null, null, [], [], [], snapshot.Error, written);
        }

        var current = snapshot.Servers.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var changes = new List<ServerChange>();
        var conflicts = new List<SyncConflict>();
        var skipped = new List<string>();
        var after = new Dictionary<string, string>(written, StringComparer.Ordinal);
        var wanted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in desired.Where(d => d.AppliesTo(agent.Id)))
        {
            var (rendered, problem) = delivery.Render(entry.Server, agent);
            if (rendered is null)
            {
                skipped.Add($"{entry.Name}: {problem}");
                continue;
            }
            if (!rendered.Enabled && !agent.Format.Capabilities.EnabledFlag)
            {
                continue; // disabled and the agent has no switch: leave it out (removed below if we wrote it)
            }

            wanted.Add(entry.Name);
            var key = rendered.DefinitionKey();
            current.TryGetValue(entry.Name, out var existing);

            if (existing is not null && existing.Satisfies(rendered) && existing.Enabled == rendered.Enabled)
            {
                after[entry.Name] = key;
                continue;
            }

            if (existing is not null && !Forced(entry.Name))
            {
                var changedByAgent = !written.TryGetValue(entry.Name, out var last) || !existing.IsUnchangedSince(last, rendered);
                if (changedByAgent)
                {
                    var kind = written.ContainsKey(entry.Name) ? ConflictKind.ChangedInAgent : ConflictKind.DefinedDifferently;
                    conflicts.Add(new SyncConflict(entry.Name,
                        kind == ConflictKind.ChangedInAgent ? "changed in the agent since AgentKeel wrote it" : "already defined differently in the agent",
                        existing) { Kind = kind, CatalogVersion = rendered });
                    continue;
                }
            }

            changes.Add(new ServerChange(entry.Name, existing is null ? ChangeKind.Add : ChangeKind.Update, existing, rendered));
            after[entry.Name] = key;
        }

        foreach (var (name, lastKey) in written)
        {
            if (wanted.Contains(name))
            {
                continue;
            }
            after.Remove(name);
            if (!current.TryGetValue(name, out var existing))
            {
                continue;
            }
            if (!existing.IsUnchangedSince(lastKey) && !Forced(name))
            {
                conflicts.Add(new SyncConflict(name, "removed from the catalog but changed in the agent", existing) { Kind = ConflictKind.RemovedButChanged });
                continue;
            }
            changes.Add(new ServerChange(name, ChangeKind.Remove, existing, null));
        }

        string? newContent = null;
        string? error = null;
        if (changes.Count > 0)
        {
            try
            {
                newContent = agent.Format.Write(
                    snapshot.Content,
                    changes.Where(c => c.After is not null).Select(c => c.After!).ToList(),
                    changes.Where(c => c.Kind == ChangeKind.Remove).Select(c => c.Name).ToList());
            }
            catch (McpConfigException e)
            {
                error = e.Message;
            }
        }

        return new AgentPlan(target, agent, path, snapshot.Content, newContent, changes, conflicts, skipped, error, after);
    }
}
