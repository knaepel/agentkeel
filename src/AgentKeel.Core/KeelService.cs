using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core;

/// <summary>Result of applying plans: what was written, where the backups are, what went wrong.</summary>
public sealed record ApplyResult(IReadOnlyList<string> Written, IReadOnlyList<string> Backups, IReadOnlyList<string> Errors);

/// <summary>
/// Everything the CLI and the app do, in one place: settings, catalog, agent scan, matrix,
/// planning and applying changes on this machine.
/// </summary>
public sealed class KeelService
{
    public KeelService(HostEnvironment env)
    {
        Env = env;
        Paths = new KeelPaths(env);
        Settings = KeelSettings.Load(Paths.SettingsFile);
    }

    public HostEnvironment Env { get; }

    public KeelPaths Paths { get; }

    public KeelSettings Settings { get; private set; }

    public CatalogStore? Catalog => Settings.CatalogPath is { } path ? new CatalogStore(path) : null;

    public static KeelService Current() => new(HostEnvironment.Current());

    public void SaveSettings(KeelSettings settings)
    {
        settings.Save(Paths.SettingsFile);
        Settings = settings;
    }

    /// <summary>Renames a group in the catalog and carries this machine's folder for it over to the new name.</summary>
    public void RenameGroup(string from, string to)
    {
        var store = Catalog ?? throw new InvalidOperationException("No catalog folder configured.");
        store.RenameScope(from, to);
        if (Settings.Workspaces.TryGetValue(from, out var folder))
        {
            var map = Settings.Workspaces.Where(w => w.Key != from).ToDictionary(w => w.Key, w => w.Value);
            map[to] = folder;
            SaveSettings(Settings with { Workspaces = map });
        }
    }

    /// <summary>Deletes an empty group from the catalog and forgets this machine's folder for it.</summary>
    public void DeleteGroup(string scope)
    {
        var store = Catalog ?? throw new InvalidOperationException("No catalog folder configured.");
        store.DeleteScope(scope);
        if (Settings.Workspaces.ContainsKey(scope))
        {
            SaveSettings(Settings with { Workspaces = Settings.Workspaces.Where(w => w.Key != scope).ToDictionary(w => w.Key, w => w.Value) });
        }
    }

    public CatalogLoadResult LoadCatalog() =>
        Catalog?.Load() ?? new CatalogLoadResult([], [], []);

    public static IReadOnlyList<AgentSnapshot> Scan() => AgentDetector.ScanCurrent();

    /// <summary>Core agents take part in sync until switched off; further clients only once enabled in the settings.</summary>
    public bool Syncs(AgentDefinition agent) =>
        agent.Core ? !Settings.DisabledAgents.Contains(agent.Id) : Settings.Clients.Contains(agent.Id);

    /// <summary>Switches an agent on or off on this machine. What is already in its files stays as it is.</summary>
    public void SetSyncs(AgentDefinition agent, bool on)
    {
        // Each list holds the exceptions only: core agents that are off, further clients that are on.
        var listed = on != agent.Core;
        var ids = (agent.Core ? Settings.DisabledAgents : Settings.Clients).Where(id => id != agent.Id).ToList();
        if (listed)
        {
            ids.Add(agent.Id);
        }
        SaveSettings(agent.Core ? Settings with { DisabledAgents = ids } : Settings with { Clients = ids });
    }

    /// <summary><c>keel-run</c> from the settings, or the copy next to the running executable.</summary>
    public string? KeelRunPath()
    {
        if (Settings.KeelRunPath is { } configured && File.Exists(configured))
        {
            return configured;
        }
        var name = OperatingSystem.IsWindows() ? "keel-run.exe" : "keel-run";
        var local = Path.Combine(AppContext.BaseDirectory, name);
        return File.Exists(local) ? local : null;
    }

    public SecretDelivery Delivery() => new(KeelRunPath(), Env);

    public IReadOnlyList<MatrixRow> Matrix(IReadOnlyList<AgentSnapshot> snapshots, CatalogLoadResult catalog)
    {
        var delivery = Delivery();
        var global = catalog.Servers.Where(s => s.IsGlobal).ToDictionary(s => s.Name, s => s.Server);
        var rows = McpMatrix.Build(snapshots, global, (agent, server) =>
        {
            var entry = catalog.Servers.FirstOrDefault(s => s.Name == server.Name);
            return entry is not null && !entry.AppliesTo(agent.Id) ? null : delivery.Render(server, agent).Server;
        });

        // Tell "kept away on purpose" from "not possible for this agent".
        var result = rows.Select(row =>
        {
            var entry = catalog.Servers.FirstOrDefault(s => s.Name == row.Name);
            return entry is null || !entry.IsGlobal ? row : row with
            {
                Cells = row.Cells.Select(c => c.State == CellState.Unsupported && !entry.AppliesTo(c.AgentId)
                    ? c with { State = CellState.Excluded }
                    : c).ToList(),
            };
        }).ToList();

        // Servers of project-only groups never land in an agent's user file; their row says where they go instead.
        foreach (var entry in catalog.Servers.Where(s => !s.IsGlobal))
        {
            result.RemoveAll(r => r.Name == entry.Name);
            result.Add(new MatrixRow(entry.Name, entry.Server, true, snapshots.Select(s => new MatrixCell(
                s.Agent.Id,
                !entry.AppliesTo(s.Agent.Id) ? CellState.Excluded
                    : !s.Agent.Format.Capabilities.Supports(entry.Server) ? CellState.Unsupported
                    : CellState.Projects,
                s.Servers.FirstOrDefault(x => x.Name == entry.Name))).ToList()));
        }
        return result.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Why a catalog server does or does not reach an agent's user file, in the order the reasons are checked.
    /// </summary>
    public ServerAssignment Assignment(CatalogServer entry, AgentDefinition agent)
    {
        if (!Syncs(agent))
        {
            return ServerAssignment.AgentNotSynced;
        }
        if (entry.Exclude.Contains(agent.Id))
        {
            return ServerAssignment.Excluded;
        }
        if (entry.Include.Count > 0 && !entry.Include.Contains(agent.Id))
        {
            return ServerAssignment.NotIncluded;
        }
        if (!agent.Format.Capabilities.Supports(entry.Server))
        {
            return ServerAssignment.Unsupported;
        }
        if (!entry.IsGlobal)
        {
            return Settings.Workspaces.ContainsKey(entry.Scope) ? ServerAssignment.ProjectsOnly : ServerAssignment.NoGroupFolder;
        }
        return ServerAssignment.Gets;
    }

    /// <summary>Plans every installed agent's user-level file against the global catalog scope.</summary>
    /// <param name="overwrite">Single conflicts to resolve with the catalog version, as <see cref="OverwriteKey"/> values.</param>
    public IReadOnlyList<AgentPlan> Plan(
        IReadOnlyList<AgentSnapshot> snapshots, CatalogLoadResult catalog, bool force = false, IReadOnlySet<string>? overwrite = null)
    {
        var state = SyncState.Load(Paths.SyncStateFile);
        var delivery = Delivery();
        var global = catalog.Servers.Where(s => s.IsGlobal).ToList();
        var installed = snapshots.Where(s => s.Detected.Installed && Syncs(s.Agent)).ToList();
        var plans = installed
            .Select(s => SyncPlanner.Plan(s.Agent.Id, s, global, state.For(s.Agent.Id), delivery, force, OverwritesFor(s.Agent.Id, overwrite)))
            .ToList();
        plans.AddRange(PlanProjects(installed, catalog, state, delivery, force, overwrite));
        return plans;
    }

    /// <summary>
    /// Scoped servers go to every project of their scope's workspace: the workspace root and the git
    /// repositories below it. Project files AgentKeel did not create are only touched when they already
    /// carry AgentKeel state, so a project's own checked-in configuration is left alone.
    /// </summary>
    private IEnumerable<AgentPlan> PlanProjects(
        IReadOnlyList<AgentSnapshot> installed, CatalogLoadResult catalog, SyncState state, SecretDelivery delivery, bool force,
        IReadOnlySet<string>? overwrite)
    {
        var scoped = catalog.Servers.Where(s => !s.IsGlobal).ToList();
        var workspaces = Settings.Workspaces
            .Where(w => scoped.Any(s => s.Scope == w.Key) || state.Written.Keys.Any(k => k.Contains('@', StringComparison.Ordinal)))
            .ToList();
        var projects = workspaces.SelectMany(w => ProjectTargets.Projects(w.Value)).Distinct(StringComparer.Ordinal).ToList();

        foreach (var project in projects)
        {
            var desired = DesiredFor("x@" + project, catalog).ToList();
            foreach (var snapshot in installed)
            {
                if (ProjectTargets.For(Env, snapshot.Agent, project, snapshot.Detected.ConfigPath) is not { } target)
                {
                    continue;
                }
                var written = state.For(target.Target);
                if (desired.Count == 0 && written.Count == 0)
                {
                    continue;
                }

                var exists = File.Exists(target.ConfigPath);
                if (exists && target.RepoRelativeFile is not null && written.Count == 0 && !state.Written.ContainsKey(target.Target + "#created"))
                {
                    var foreign = AgentDetector.Read(new DetectedAgent(target.Agent, target.ConfigPath, true), File.ReadAllText);
                    if (foreign.Servers.Count > 0 || foreign.Error is not null)
                    {
                        yield return new AgentPlan(target.Target, target.Agent, target.ConfigPath, null, null, [], [],
                            [$"{target.RepoRelativeFile} exists in {project} and is not managed by AgentKeel"], null, written)
                        { ProjectPath = project };
                        continue;
                    }
                }

                var projectSnapshot = AgentDetector.Read(new DetectedAgent(target.Agent, target.ConfigPath, exists), File.ReadAllText);
                var plan = SyncPlanner.Plan(target.Target, projectSnapshot, desired, written, delivery, force, OverwritesFor(target.Target, overwrite));
                yield return plan with { ProjectPath = project, RepoRelativeFile = exists ? null : target.RepoRelativeFile };
            }
        }
    }

    /// <summary>
    /// Writes the plans. Each file is read again right before writing; if the agent changed it since the
    /// plan was made (Claude Code rewrites its file constantly), that file is planned again first.
    /// </summary>
    public ApplyResult Apply(
        IReadOnlyList<AgentPlan> plans, CatalogLoadResult catalog, bool force = false, IReadOnlySet<string>? overwrite = null)
    {
        var state = SyncState.Load(Paths.SyncStateFile);
        var written = new List<string>();
        var backups = new List<string>();
        var errors = new List<string>();
        var backupDir = Path.Combine(Paths.BackupDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        Backups.Tidy(Paths.BackupDirectory, DateTime.UtcNow);

        foreach (var original in plans)
        {
            var plan = original;
            if (plan.Error is not null)
            {
                errors.Add($"{plan.Agent.DisplayName}: {plan.Error}");
                continue;
            }

            if (plan.HasChanges)
            {
                var fresh = File.Exists(plan.Path) ? File.ReadAllText(plan.Path) : null;
                if (fresh != plan.OldContent)
                {
                    var snapshot = AgentDetector.Read(new DetectedAgent(plan.Agent, plan.Path, fresh is not null), _ => fresh!);
                    var desired = DesiredFor(plan.Target, catalog);
                    plan = SyncPlanner.Plan(plan.Target, snapshot, desired, state.For(plan.Target), Delivery(), force, OverwritesFor(plan.Target, overwrite)) with
                    {
                        ProjectPath = original.ProjectPath,
                        RepoRelativeFile = original.RepoRelativeFile,
                    };
                    if (plan.Error is not null)
                    {
                        errors.Add($"{plan.Agent.DisplayName}: {plan.Error}");
                        continue;
                    }
                }

                if (plan.HasChanges)
                {
                    try
                    {
                        if (SafeFile.Write(plan.Path, plan.NewContent!, backupDir, plan.Agent.Id) is { } backup)
                        {
                            backups.Add(backup);
                        }
                        written.Add(plan.Path);
                        if (original.RepoRelativeFile is { } relative && original.ProjectPath is { } project)
                        {
                            ProjectTargets.Exclude(project, relative);
                            state.For(plan.Target + "#created");
                        }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        errors.Add($"{plan.Agent.DisplayName}: {e.Message}");
                        continue;
                    }
                }
            }

            state.Written[plan.Target] = new Dictionary<string, string>(plan.WrittenAfter);
        }

        state.Save(Paths.SyncStateFile);
        return new ApplyResult(written, backups, errors);
    }

    /// <summary>Key for one conflict to overwrite: the plan target and the server name.</summary>
    public static string OverwriteKey(string target, string server) => target + "|" + server;

    private static HashSet<string>? OverwritesFor(string target, IReadOnlySet<string>? overwrite) =>
        overwrite?.Where(k => k.StartsWith(target + "|", StringComparison.Ordinal)).Select(k => k[(target.Length + 1)..]).ToHashSet(StringComparer.Ordinal);

    /// <summary>Catalog servers meant for a plan target (global scope; project targets carry their scope).</summary>
    public IEnumerable<CatalogServer> DesiredFor(string target, CatalogLoadResult catalog)
    {
        var at = target.IndexOf('@', StringComparison.Ordinal);
        if (at < 0)
        {
            return catalog.Servers.Where(s => s.IsGlobal);
        }
        var project = target[(at + 1)..];
        var scopes = ScopesFor(project);
        return catalog.Servers.Where(s => !s.IsGlobal && scopes.Contains(s.Scope));
    }

    /// <summary>Scopes whose workspace folder contains <paramref name="path"/>.</summary>
    public HashSet<string> ScopesFor(string path) =>
        Settings.Workspaces
            .Where(w => IsInside(path, w.Value))
            .Select(w => w.Key)
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsInside(string path, string root)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var dir = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        return full == dir || full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>Adds what the agents have to the catalog and records it as written, so later edits show as drift.</summary>
    public IReadOnlyList<CatalogServer> Import(IReadOnlyList<AgentSnapshot> snapshots, string? preferAgentId, SecretSink? secrets, bool everywhere = false)
    {
        var store = Catalog ?? throw new InvalidOperationException("No catalog folder configured.");
        store.Initialize();
        var existing = store.Load().Servers.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var imported = Importer.Import(snapshots, existing, preferAgentId, secrets, everywhere);
        foreach (var entry in imported)
        {
            store.Save(entry);
        }
        Baseline(snapshots, store.Load());
        return imported;
    }

    /// <summary>Takes one agent's version of a server into the catalog.</summary>
    public CatalogServer Adopt(AgentSnapshot snapshot, string name, SecretSink? secrets)
    {
        var store = Catalog ?? throw new InvalidOperationException("No catalog folder configured.");
        var server = snapshot.Servers.FirstOrDefault(s => s.Name == name)
            ?? throw new InvalidOperationException($"{snapshot.Agent.DisplayName} has no server '{name}'.");
        var previous = store.Load().Servers.FirstOrDefault(s => s.Name == name);
        var adopted = secrets is null ? server : Importer.MoveSecrets(server, secrets);
        var client = adopted.OAuthClient ?? previous?.Server.OAuthClient;
        var entry = (previous ?? new CatalogServer { Server = adopted }) with
        {
            Server = adopted with { Enabled = true, UsesOAuth = adopted.UsesOAuth || client is not null, OAuthClient = client },
        };
        store.Save(entry, previous);
        return entry;
    }

    /// <summary>Records every agent server that already matches the catalog as written by AgentKeel.</summary>
    public void Baseline(IReadOnlyList<AgentSnapshot> snapshots, CatalogLoadResult catalog)
    {
        var state = SyncState.Load(Paths.SyncStateFile);
        var delivery = Delivery();
        foreach (var snapshot in snapshots.Where(s => s.Error is null && Syncs(s.Agent)))
        {
            var written = state.For(snapshot.Agent.Id);
            foreach (var entry in catalog.Servers.Where(s => s.IsGlobal && s.AppliesTo(snapshot.Agent.Id)))
            {
                var current = snapshot.Servers.FirstOrDefault(s => s.Name == entry.Name);
                var rendered = delivery.Render(entry.Server, snapshot.Agent).Server;
                if (current is not null && rendered is not null && current.Satisfies(rendered))
                {
                    written[entry.Name] = rendered.DefinitionKey();
                }
            }
        }
        state.Save(Paths.SyncStateFile);
    }
}
