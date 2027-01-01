using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;

namespace AgentKeel.Core.Uninstall;

/// <param name="Changed">Agent and instruction files AgentKeel took its entries out of.</param>
/// <param name="Removed">Links, files and folders of AgentKeel that are gone.</param>
/// <param name="Left">What stays on purpose, and why.</param>
public sealed record UninstallResult(
    IReadOnlyList<string> Changed, IReadOnlyList<string> Removed, IReadOnlyList<string> Left, IReadOnlyList<string> Errors);

/// <summary>
/// Takes AgentKeel off a machine: its servers out of the agent files, its skill links and instruction
/// block, the vault key, the desktop entries and its own settings. The catalog is shared with other
/// machines and stays; so does everything a person changed by hand in an agent.
/// </summary>
public static class Uninstaller
{
    public static UninstallResult Run(KeelService service, IReadOnlyList<AgentSnapshot> snapshots, bool keepBackups = true)
    {
        var changed = new List<string>();
        var removed = new List<string>();
        var left = new List<string>();
        var errors = new List<string>();

        // An agent that was switched off may still hold what AgentKeel wrote before; without keel-run that is dead.
        service.SaveSettings(service.Settings with { DisabledAgents = [] });

        // Planning against an empty catalog removes exactly what AgentKeel wrote and nothing else.
        var empty = new CatalogLoadResult([], [], []);
        var plans = service.Plan(snapshots, empty);
        var servers = service.Apply(plans, empty);
        changed.AddRange(servers.Written);
        errors.AddRange(servers.Errors);
        left.AddRange(plans.SelectMany(p => p.Conflicts.Select(c => $"{p.Agent.DisplayName}: '{c.Name}' was changed by hand and stays in {p.Path}")));

        if (service.Settings.CatalogPath is { } catalog)
        {
            if (Directory.Exists(Path.Combine(catalog, "skills")))
            {
                var linker = new SkillLinker(service.Env, service.Paths, catalog, service.Settings.Workspaces);
                var plan = SkillPlanner.Plan(linker.Setup with { Detach = true }, SkillLinkState.Load(linker.StateFile));
                var skills = linker.Apply(plan);
                changed.AddRange(skills.Written);
                errors.AddRange(plan.Errors.Concat(skills.Errors));
            }
            else
            {
                errors.Add($"The catalog folder {catalog} is not available, so skill links and the note in the agents' instruction files were not removed.");
            }
            Try(errors, () => ForgetVaultKey(service));
            left.Add($"The catalog in {catalog} stays: other machines use it. Delete the folder yourself if this was the last one.");
        }

        foreach (var path in DesktopFiles(service.Env).Concat(LocalData(service.Paths, keepBackups)))
        {
            Try(errors, () =>
            {
                if (Delete(path))
                {
                    removed.Add(path);
                }
            });
        }
        // With the backups kept, the folders around them are emptied entry by entry; drop the ones left empty.
        foreach (var folder in new[] { service.Paths.StateDirectory, service.Paths.ConfigDirectory })
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        if (keepBackups && Directory.Exists(service.Paths.BackupDirectory))
        {
            left.Add($"The backups of your agent files stay in {service.Paths.BackupDirectory}. They may hold tokens; delete them once you no longer need them.");
        }
        return new UninstallResult(changed, removed, left, errors);
    }

    /// <summary>What the AppImage puts on a Linux desktop: tools, the keel link, menu, autostart and icon.</summary>
    public static IReadOnlyList<string> DesktopFiles(HostEnvironment env)
    {
        if (env.Platform != HostPlatform.Linux)
        {
            return [];
        }
        var data = env.Variable("XDG_DATA_HOME") ?? env.Combine(env.Home, ".local", "share");
        return
        [
            env.Combine(env.Home, ".local", "bin", "keel"),
            env.Combine(data, "agentkeel"),
            env.Combine(data, "applications", "agentkeel.desktop"),
            env.Combine(data, "icons", "hicolor", "256x256", "apps", "agentkeel.png"),
            env.Combine(env.XdgConfig, "autostart", "agentkeel.desktop"),
        ];
    }

    /// <summary>AgentKeel's settings and state on this machine; with <paramref name="keepBackups"/> the backups stay.</summary>
    private static IEnumerable<string> LocalData(KeelPaths paths, bool keepBackups)
    {
        if (!keepBackups || !Directory.Exists(paths.BackupDirectory))
        {
            return [paths.StateDirectory, paths.ConfigDirectory];
        }
        // On Windows and macOS the state folder lies inside the settings folder: remove around the backups.
        return new[] { paths.StateDirectory, paths.ConfigDirectory }
            .Where(Directory.Exists)
            .SelectMany(Directory.EnumerateFileSystemEntries)
            .Where(entry => entry != paths.BackupDirectory && entry != paths.StateDirectory);
    }

    private static void ForgetVaultKey(KeelService service)
    {
        if (VaultService.For(service) is not { Exists: true } vault)
        {
            return;
        }
        try
        {
            vault.Lock();
        }
        catch (KeychainUnavailableException)
        {
            // No keychain on this machine, so no key of ours is in one; a key file goes with the local data.
        }
    }

    private static bool Delete(string path)
    {
        // A link is removed as a link, whatever it points at; keel in ~/.local/bin is one.
        if (new FileInfo(path).LinkTarget is { } target)
        {
            if (Path.GetFileName(path) == "keel" && !target.Contains("agentkeel", StringComparison.OrdinalIgnoreCase))
            {
                return false; // someone else's keel
            }
            File.Delete(path);
            return true;
        }
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
            return true;
        }
        if (File.Exists(path) && Path.GetFileName(path) != "keel")
        {
            File.Delete(path);
            return true;
        }
        return false;
    }

    private static void Try(List<string> errors, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or VaultException or InvalidOperationException)
        {
            errors.Add(e.Message);
        }
    }
}
