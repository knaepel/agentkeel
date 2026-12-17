using System.Text;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>Short, readable server names from packages, images, hosts and command lines.</summary>
public static class ServerNames
{
    private static readonly string[] Prefixes = ["mcp-server-", "server-", "mcp-", "mcp_server_", "mcp_"];
    private static readonly string[] Suffixes = ["-mcp-server", "_mcp_server", "-mcp", "_mcp", ".mcp", "-server", "-mcp-go"];
    private static readonly HashSet<string> Launchers = ["npx", "bunx", "uvx", "pipx", "dnx", "npx.cmd"];
    private static readonly HashSet<string> GenericHostLabels = ["mcp", "api", "www", "app", "server", "remote"];

    /// <summary><c>@modelcontextprotocol/server-github@1.2</c> becomes <c>github</c>.</summary>
    public static string FromPackage(string package)
    {
        var name = package.Trim();
        var at = name.IndexOf('@', 1);
        if (at > 0)
        {
            name = name[..at];
        }
        var slash = name.LastIndexOf('/');
        var scope = slash > 0 ? name[..slash].TrimStart('@').Split('/')[^1] : null;
        name = name[(slash + 1)..].ToLowerInvariant();
        if (scope is not null && name is "mcp" or "server" or "mcp-server" or "cli")
        {
            return Clean(scope);
        }
        var stripped = name;
        foreach (var prefix in Prefixes)
        {
            if (stripped.StartsWith(prefix, StringComparison.Ordinal) && stripped.Length > prefix.Length)
            {
                stripped = stripped[prefix.Length..];
                break;
            }
        }
        foreach (var suffix in Suffixes)
        {
            if (stripped.EndsWith(suffix, StringComparison.Ordinal) && stripped.Length > suffix.Length)
            {
                stripped = stripped[..^suffix.Length];
                break;
            }
        }
        return Clean(stripped);
    }

    /// <summary><c>ghcr.io/github/github-mcp-server:latest</c> becomes <c>github</c>.</summary>
    public static string FromImage(string image)
    {
        var name = image;
        var digest = name.IndexOf('@', StringComparison.Ordinal);
        if (digest > 0)
        {
            name = name[..digest];
        }
        var slash = name.LastIndexOf('/');
        var colon = name.LastIndexOf(':');
        if (colon > slash)
        {
            name = name[..colon];
        }
        return FromPackage(name[(slash + 1)..]);
    }

    /// <summary><c>https://mcp.linear.app/mcp</c> becomes <c>linear</c>.</summary>
    public static string FromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return "remote";
        }
        if (uri.HostNameType != UriHostNameType.Dns || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            var segment = uri.Segments.Select(s => s.Trim('/')).FirstOrDefault(s => s.Length > 0 && !GenericHostLabels.Contains(s.ToLowerInvariant()));
            return Clean(segment ?? "local");
        }
        var labels = uri.Host.ToLowerInvariant().Split('.');
        var candidates = labels.Length > 1 ? labels[..^1] : labels;
        var pick = candidates.Reverse().FirstOrDefault(l => !GenericHostLabels.Contains(l)) ?? candidates[^1];
        return Clean(pick);
    }

    /// <summary>A name from the package, image or program a stdio server starts.</summary>
    public static (string Name, NameOrigin Origin) FromCommand(string command, IReadOnlyList<string> args)
    {
        var program = Path.GetFileNameWithoutExtension(command.Replace('\\', '/').Split('/')[^1]).ToLowerInvariant();
        if (Launchers.Contains(program) || program is "pnpm" or "yarn" or "bun" or "uv" or "pipx" or "deno")
        {
            var package = args.SkipWhile(a => a is "dlx" or "x" or "run" or "tool" or "exec").FirstOrDefault(a => !a.StartsWith('-'));
            if (package is not null && !package.StartsWith("npm:", StringComparison.Ordinal))
            {
                return (FromPackage(package), NameOrigin.Package);
            }
            if (package is not null)
            {
                return (FromPackage(package[4..]), NameOrigin.Package);
            }
        }
        if (program is "docker" or "podman" && DockerImage(args) is { } image)
        {
            return (FromImage(image), NameOrigin.Image);
        }
        if (program is "node" or "python" or "python3" or "deno" or "bun" && args.FirstOrDefault(a => !a.StartsWith('-')) is { } script)
        {
            var file = Path.GetFileNameWithoutExtension(script.Replace('\\', '/').Split('/')[^1]);
            var folder = script.Replace('\\', '/').Split('/') is { Length: > 2 } parts && file is "index" or "main" or "server" ? parts[^3] : file;
            return (FromPackage(folder), NameOrigin.Command);
        }
        return (FromPackage(program), NameOrigin.Command);
    }

    /// <summary>The image of <c>docker run [options] image [args]</c>.</summary>
    public static string? DockerImage(IReadOnlyList<string> args)
    {
        var run = args.ToList().IndexOf("run");
        if (run < 0)
        {
            return null;
        }
        string[] withValue = ["-e", "--env", "-v", "--volume", "--mount", "--name", "-p", "--publish", "--network", "--env-file", "-w", "--workdir", "-u", "--user", "--entrypoint", "--platform", "-l", "--label", "--pull"];
        for (var i = run + 1; i < args.Count; i++)
        {
            var a = args[i];
            if (withValue.Contains(a))
            {
                i++;
                continue;
            }
            if (!a.StartsWith('-'))
            {
                return a;
            }
        }
        return null;
    }

    /// <summary>A name for a server as a whole, using the best hint it carries.</summary>
    public static (string Name, NameOrigin Origin) For(McpServer server) => server.Transport == McpTransport.Stdio
        ? FromCommand(server.Command ?? "server", server.Args)
        : (FromUrl(server.Url ?? string.Empty), NameOrigin.Host);

    /// <summary>Appends <c>-2</c>, <c>-3</c>… until the name is free.</summary>
    public static string Unique(string name, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(name))
        {
            return name;
        }
        for (var i = 2; ; i++)
        {
            var candidate = $"{name}-{i}";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static readonly HashSet<string> ReservedOnWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    /// <summary>
    /// True when the name can be a file name on Linux, macOS and Windows alike. A server's name is its
    /// file name in the catalog, and the catalog is shared between machines of every platform, so the
    /// strictest rule applies everywhere.
    /// </summary>
    public static bool IsFileSafe(string name) =>
        name.Length is > 0 and <= 100
        && name.Trim() == name
        && name[0] != '.' && name[^1] != '.'
        && !name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
        && !ReservedOnWindows.Contains(name.Split('.')[0]);

    /// <summary>The name itself when it can be a file name everywhere, otherwise its cleaned form.</summary>
    public static string FileSafe(string name) => IsFileSafe(name) ? name : Clean(name);

    /// <summary>Lower case letters, digits, <c>-</c> and <c>_</c>: safe as a file name on every platform.</summary>
    public static string Clean(string name)
    {
        var b = new StringBuilder();
        foreach (var c in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            {
                b.Append(c);
            }
            else if (b.Length > 0 && b[^1] != '-')
            {
                b.Append('-');
            }
        }
        var result = b.ToString().Trim('-');
        return result.Length == 0 ? "server" : result;
    }
}
