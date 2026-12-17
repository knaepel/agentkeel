namespace AgentKeel.Core.Environment;

/// <summary>Where AgentKeel keeps its own machine-local files. Nothing here is synced between machines.</summary>
public sealed class KeelPaths(HostEnvironment env)
{
    /// <summary>Settings: catalog location, workspaces, overrides.</summary>
    public string ConfigDirectory => env.Platform == HostPlatform.Linux
        ? env.Combine(env.XdgConfig, "agentkeel")
        : env.Combine(env.AppData, "AgentKeel");

    /// <summary>Last written state, link state and backups.</summary>
    public string StateDirectory => env.Platform == HostPlatform.Linux
        ? env.Combine(env.Variable("XDG_STATE_HOME") ?? env.Combine(env.Home, ".local", "state"), "agentkeel")
        : env.Combine(ConfigDirectory, "state");

    public string SettingsFile => env.Combine(ConfigDirectory, "config.toml");

    public string SyncStateFile => env.Combine(StateDirectory, "sync-state.json");

    /// <summary>The release list the update check fetched last.</summary>
    public string UpdateCheckFile => env.Combine(StateDirectory, "update-check.json");

    /// <summary>Vault keys of machines without a keychain, one owner-only file per catalog.</summary>
    public string VaultKeyDirectory => env.Combine(StateDirectory, "keys");

    public string BackupDirectory => env.Combine(StateDirectory, "backups");

    public static KeelPaths Current() => new(HostEnvironment.Current());
}
