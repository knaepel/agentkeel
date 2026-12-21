using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Sync;

/// <summary>
/// Turns a catalog definition into what an agent's file should hold. Values that reference the vault
/// (<c>vault:server/NAME</c>) never reach an agent file: stdio servers are started through
/// <c>keel-run &lt;name&gt;</c>, which resolves them at launch.
/// </summary>
public sealed class SecretDelivery(string? keelRunPath, HostEnvironment env)
{
    public static bool UsesVault(McpServer server) =>
        server.Env.Values.Concat(server.Headers.Values).Concat(server.Args).Append(server.Url ?? string.Empty)
            .Any(v => v.StartsWith(Secrets.VaultPrefix, StringComparison.Ordinal));

    /// <summary>The server as the agent should see it, or a reason why it cannot be delivered.</summary>
    public (McpServer? Server, string? Problem) Render(McpServer server, AgentDefinition agent)
    {
        if (!agent.Format.Capabilities.Supports(server))
        {
            return (null, $"{agent.DisplayName} cannot use {server.Transport} servers");
        }

        if (!agent.Format.Capabilities.PreRegisteredOAuthClient)
        {
            server = server with { OAuthClient = null };
        }

        if (!UsesVault(server))
        {
            return (server, null);
        }

        if (keelRunPath is null)
        {
            return (null, "uses vault secrets but keel-run was not found");
        }

        // Codex starts stdio servers with a reduced environment. On Linux the vault's
        // Secret Service client needs the desktop D-Bus session address.
        var launcherEnv = new Dictionary<string, string>();
        if (agent == KnownAgents.Codex && env.Platform == HostPlatform.Linux)
        {
            launcherEnv["DBUS_SESSION_BUS_ADDRESS"] = "${DBUS_SESSION_BUS_ADDRESS}";
        }
        if (agent == KnownAgents.Vibe && env.Platform == HostPlatform.Linux)
        {
            // Vibe starts stdio servers with a scrubbed environment and does not expand
            // ${VAR} in env values, so the addresses go into the config literally.
            if (env.Variable("DBUS_SESSION_BUS_ADDRESS") is { } dbus)
            {
                launcherEnv["DBUS_SESSION_BUS_ADDRESS"] = dbus;
            }
            if (env.Variable("XDG_RUNTIME_DIR") is { } xdg)
            {
                launcherEnv["XDG_RUNTIME_DIR"] = xdg;
            }
        }
        if (agent == KnownAgents.Grok && env.Platform == HostPlatform.Linux)
        {
            // Grok's daemon spawns stdio servers with only HOME, LOGNAME, PATH, SHELL, TERM
            // and USER. Forward from Grok's environment with the current session as fallback.
            if (env.Variable("DBUS_SESSION_BUS_ADDRESS") is { } dbus)
            {
                launcherEnv["DBUS_SESSION_BUS_ADDRESS"] = $"${{DBUS_SESSION_BUS_ADDRESS:-{dbus}}}";
            }
            if (env.Variable("XDG_RUNTIME_DIR") is { } xdg)
            {
                launcherEnv["XDG_RUNTIME_DIR"] = $"${{XDG_RUNTIME_DIR:-{xdg}}}";
            }
        }

        if (server.Transport == McpTransport.Stdio)
        {
            return (server with { Command = keelRunPath, Args = [server.Name], Env = launcherEnv }, null);
        }

        // Remote server with vault headers: keel-run bridges stdio to HTTP and adds the headers.
        if (agent.Format.Capabilities.Supports(server with { Transport = McpTransport.Stdio }))
        {
            return (new McpServer
            {
                Name = server.Name,
                Command = keelRunPath,
                Args = [server.Name],
                Env = launcherEnv,
                Enabled = server.Enabled,
            }, null);
        }

        return (null, "uses vault secrets in a way this agent cannot receive");
    }
}
