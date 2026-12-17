using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>
/// Command lines from READMEs: <c>claude|codex|gemini|opencode mcp add</c>, <c>claude mcp add-json</c>,
/// <c>code --add-mcp</c>, the <c>add-mcp</c> and <c>install-mcp</c> installers, and plain launch lines such as
/// <c>npx -y pkg</c>, <c>uvx pkg</c> or <c>docker run -i --rm -e TOKEN image</c>.
/// </summary>
internal static partial class CommandLines
{
    private static readonly HashSet<string> Programs =
    [
        "npx", "bunx", "bun", "pnpm", "yarn", "uvx", "uv", "pipx", "docker", "podman", "dnx", "dotnet", "node",
        "python", "python3", "deno", "java", "go", "cargo", "ruby", "php", "mcp-proxy",
    ];

    private static readonly HashSet<string> NpxLike = ["npx", "bunx", "pnpm", "yarn", "bun"];

    private static readonly HashSet<string> OptionsWithValue =
    [
        "-s", "--scope", "--client-id", "--callback-port", "--oauth-client-id", "--oauth-client-secret", "--timeout",
        "--include-tools", "--exclude-tools", "--description", "-a", "--agent", "--client", "--oauth-resource",
        "--startup-timeout", "--cwd",
    ];

    public static Recognition? Recognize(string block)
    {
        var lines = PastedText.CommandLines(block);
        if (SkillSources.FromCommands(lines) is { } skills)
        {
            return skills;
        }

        var drafts = new List<ServerDraft>();
        SnippetKind? kind = null;
        foreach (var line in lines)
        {
            var result = Line(ShellWords.Split(line));
            if (result is null)
            {
                continue;
            }
            if (result.Source is not null)
            {
                return result;
            }
            kind ??= result.Kind;
            drafts.AddRange(result.Servers);
        }
        return kind is null || drafts.Count == 0 ? null : new Recognition { Kind = kind.Value, Servers = drafts };
    }

    private static Recognition? Line(List<string> words)
    {
        if (words.Count == 0)
        {
            return null;
        }
        var tool = Program(words[0]);
        if (words is [_, "mcp", "add-json", ..] && tool == "claude")
        {
            return AddJson(words.Skip(3).ToList());
        }
        if (words is [_, "mcp", "add", ..])
        {
            var kind = tool switch
            {
                "claude" => SnippetKind.ClaudeCommand,
                "codex" => SnippetKind.CodexCommand,
                "gemini" => SnippetKind.GeminiCommand,
                "opencode" => SnippetKind.OpenCodeCommand,
                _ => SnippetKind.OtherMcpAddCommand,
            };
            return McpAdd(kind, words.Skip(3).ToList());
        }
        if (tool is "code" or "code-insiders" && words.IndexOf("--add-mcp") is var at and >= 0 && at + 1 < words.Count
            && JsonSnippets.Parse(words[at + 1]) is { } json)
        {
            return JsonSnippets.FromObject(json, null, SnippetKind.VsCodeCommand);
        }
        if (NpxLike.Contains(tool))
        {
            var rest = words.Skip(1).SkipWhile(w => w is "-y" or "--yes" or "dlx" or "x" or "exec").ToList();
            if (rest.Count > 0 && Program(rest[0]) is "add-mcp" or "install-mcp")
            {
                return Installer(rest.Skip(1).ToList());
            }
            if (rest.Count > 0 && rest[0].StartsWith("@smithery/cli", StringComparison.Ordinal) && rest.IndexOf("install") is var install and >= 0 && install + 1 < rest.Count)
            {
                return Single(SnippetKind.InstallerCommand, Server("npx", ["-y", rest[install + 1]]));
            }
        }
        return Launch(words);
    }

    /// <summary>Program name without path, version or <c>.cmd</c>/<c>.exe</c>.</summary>
    private static string Program(string word)
    {
        var name = word.Replace('\\', '/').Split('/')[^1].ToLowerInvariant();
        var at = name.IndexOf('@', 1);
        if (at > 0)
        {
            name = name[..at];
        }
        foreach (var ext in (string[])[".cmd", ".exe", ".bat"])
        {
            if (name.EndsWith(ext, StringComparison.Ordinal))
            {
                name = name[..^ext.Length];
            }
        }
        return name;
    }

    private static Recognition? AddJson(List<string> rest)
    {
        var positional = rest.Where((w, i) => !w.StartsWith('-') && (i == 0 || !OptionsWithValue.Contains(rest[i - 1]))).ToList();
        if (positional.Count < 2 || JsonSnippets.Parse(positional[1]) is not { } entry || JsonSnippets.Entry(positional[0], entry) is not { } server)
        {
            return null;
        }
        return Single(SnippetKind.ClaudeCommand, server, NameOrigin.Given);
    }

    private static Recognition? McpAdd(SnippetKind kind, List<string> rest)
    {
        string? transport = null, url = null, bearer = null, clientId = null;
        int? callbackPort = null;
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        var positional = new List<string>();
        List<string>? command = null;

        for (var i = 0; i < rest.Count; i++)
        {
            var word = rest[i];
            if (word == "--")
            {
                command = rest[(i + 1)..];
                break;
            }
            if (positional.Count == 1 && !word.StartsWith('-') && !IsUrl(word))
            {
                command = rest[i..]; // everything after the name belongs to the server's command line
                break;
            }
            var eq = word.StartsWith("--", StringComparison.Ordinal) ? word.IndexOf('=', StringComparison.Ordinal) : -1;
            var key = eq > 0 ? word[..eq] : word;
            string Next() => eq > 0 ? word[(eq + 1)..] : i + 1 < rest.Count ? rest[++i] : string.Empty;
            switch (key)
            {
                case "-t" or "--transport":
                    transport = Next();
                    break;
                case "-e" or "--env":
                    AddPair(env, Next());
                    break;
                case "-H" or "--header" or "-h":
                    AddPair(headers, Next());
                    break;
                case "--url":
                    url = Next();
                    break;
                case "--bearer-token-env-var" or "--bearer-token-env":
                    bearer = Next();
                    break;
                case "--client-id" or "--oauth-client-id":
                    clientId = Next();
                    break;
                case "--callback-port":
                    callbackPort = int.TryParse(Next(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) ? port : null;
                    break;
                case var option when OptionsWithValue.Contains(option):
                    Next();
                    break;
                case var flag when flag.StartsWith('-'):
                    break;
                default:
                    positional.Add(word);
                    break;
            }
        }

        if (positional.Count == 0)
        {
            return null;
        }
        var name = positional[0];
        url ??= positional.Skip(1).FirstOrDefault(IsUrl);
        if (bearer is not null)
        {
            headers["Authorization"] = "Bearer ${" + bearer + "}";
        }

        McpServer server;
        if (url is not null && command is null)
        {
            server = new McpServer
            {
                Name = name,
                Transport = transport?.ToLowerInvariant() == "sse" ? McpTransport.Sse : McpTransport.Http,
                Url = url,
                Headers = headers,
                UsesOAuth = clientId is not null,
                OAuthClient = clientId is null ? null : new OAuthClient(clientId, callbackPort),
            };
        }
        else if (command is { Count: > 0 })
        {
            server = Tidy(new McpServer { Name = name, Command = command[0], Args = command[1..], Env = env });
        }
        else
        {
            return null;
        }
        return Single(kind, server, NameOrigin.Given);
    }

    /// <summary><c>npx add-mcp &lt;url|package|"command"&gt; [-n name] [-t http|sse] [-h "K: V"] [--env K=V]</c>.</summary>
    private static Recognition? Installer(List<string> rest)
    {
        string? target = null, name = null, transport = null, bearer = null;
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < rest.Count; i++)
        {
            var word = rest[i];
            string Next() => i + 1 < rest.Count ? rest[++i] : string.Empty;
            switch (word)
            {
                case "-n" or "--name":
                    name = Next();
                    break;
                case "-t" or "--transport":
                    transport = Next();
                    break;
                case "-h" or "-H" or "--header":
                    AddPair(headers, Next());
                    break;
                case "--env" or "-e":
                    AddPair(env, Next());
                    break;
                case "--bearer-token-env":
                    bearer = Next();
                    break;
                case "-a" or "--agent" or "--client" or "-c":
                    Next();
                    break;
                case var flag when flag.StartsWith('-'):
                    break;
                default:
                    target ??= word;
                    break;
            }
        }
        if (target is null)
        {
            return null;
        }
        if (bearer is not null)
        {
            headers["Authorization"] = "Bearer ${" + bearer + "}";
        }
        McpServer server;
        if (IsUrl(target))
        {
            server = new McpServer
            {
                Name = name ?? string.Empty,
                Transport = transport?.ToLowerInvariant() == "sse" ? McpTransport.Sse : McpTransport.Http,
                Url = target,
                Headers = headers,
            };
        }
        else
        {
            var parts = target.Contains(' ', StringComparison.Ordinal) ? ShellWords.Split(target) : ["npx", "-y", target];
            server = Tidy(new McpServer { Name = name ?? string.Empty, Command = parts[0], Args = parts[1..], Env = env });
        }
        return Single(SnippetKind.InstallerCommand, server, name is null ? null : NameOrigin.Given);
    }

    /// <summary>A plain launch line: <c>[KEY=value …] program args</c>.</summary>
    private static Recognition? Launch(List<string> words)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        if (words[0] == "env")
        {
            i++;
        }
        for (; i < words.Count && Assignment().Match(words[i]) is { Success: true } m; i++)
        {
            env[m.Groups["key"].Value] = m.Groups["value"].Value;
        }
        if (i >= words.Count)
        {
            return null;
        }
        var command = words[i];
        var program = Program(command);
        var pathLike = !command.Contains("://", StringComparison.Ordinal) && !command.StartsWith('@')
            && (command.Contains('/', StringComparison.Ordinal) || command.Contains('\\', StringComparison.Ordinal));
        if (!Programs.Contains(program) && !pathLike && program is not ("cmd" or "mcp-remote"))
        {
            return null;
        }
        var server = Tidy(new McpServer { Name = string.Empty, Command = command, Args = words[(i + 1)..], Env = env });
        return Single(SnippetKind.CommandLine, server);
    }

    /// <summary>
    /// Cleans what clients accept but AgentKeel should not keep: a whole command line in <c>command</c>,
    /// <c>cmd /c</c>, <c>npx.cmd</c>, <c>docker -e NAME=value</c>, and the <c>mcp-remote</c> bridge, which
    /// becomes a remote server again.
    /// </summary>
    public static McpServer Tidy(McpServer server)
    {
        if (server.Command is not { } command)
        {
            return server;
        }
        var args = server.Args.ToList();
        if (args.Count == 0 && command.Trim().Contains(' ', StringComparison.Ordinal))
        {
            var parts = ShellWords.Split(command.Trim());
            command = parts[0];
            args = parts[1..];
        }
        if (Program(command) == "cmd" && args.Count > 1 && args[0].Equals("/c", StringComparison.OrdinalIgnoreCase))
        {
            command = args[1];
            args = args[2..];
        }
        var program = Program(command);
        if (program is "npx" or "bunx" or "uvx" or "pnpm" && !command.Contains('/', StringComparison.Ordinal) && !command.Contains('\\', StringComparison.Ordinal))
        {
            command = program;
        }

        var env = new Dictionary<string, string>(server.Env, StringComparer.Ordinal);
        if (program is "docker" or "podman")
        {
            for (var i = 0; i < args.Count; i++)
            {
                string? pair = null;
                if (args[i] is "-e" or "--env" && i + 1 < args.Count)
                {
                    pair = args[++i];
                }
                else if (args[i].StartsWith("--env=", StringComparison.Ordinal))
                {
                    pair = args[i]["--env=".Length..];
                    args[i] = "--env";
                    args.Insert(++i, pair);
                }
                if (pair is null)
                {
                    continue;
                }
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                var key = eq > 0 ? pair[..eq] : pair;
                if (eq > 0)
                {
                    env.TryAdd(key, pair[(eq + 1)..]);
                    args[i] = key;
                }
                else
                {
                    env.TryAdd(key, string.Empty);
                }
            }
        }

        var bridge = args.FindIndex(a => a == "mcp-remote" || a.StartsWith("mcp-remote@", StringComparison.Ordinal));
        if (program == "mcp-remote")
        {
            args.Insert(0, "mcp-remote");
            bridge = 0;
        }
        if (bridge >= 0 && args.Skip(bridge + 1).FirstOrDefault(IsUrl) is { } url)
        {
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            var transport = McpTransport.Http;
            for (var i = bridge + 1; i < args.Count; i++)
            {
                if (args[i] == "--header" && i + 1 < args.Count)
                {
                    var header = args[++i];
                    var colon = header.IndexOf(':', StringComparison.Ordinal);
                    if (colon > 0)
                    {
                        var value = header[(colon + 1)..].Trim();
                        foreach (var (key, envValue) in env)
                        {
                            value = value.Replace("${" + key + "}", envValue, StringComparison.Ordinal);
                        }
                        headers[header[..colon].Trim()] = value;
                    }
                }
                else if (args[i] == "--transport" && i + 1 < args.Count && args[++i] == "sse-only")
                {
                    transport = McpTransport.Sse;
                }
            }
            return new McpServer { Name = server.Name, Transport = transport, Url = url, Headers = headers, Enabled = server.Enabled };
        }

        return server with { Command = command, Args = args, Env = env };
    }

    private static Recognition Single(SnippetKind kind, McpServer server, NameOrigin? origin = null) =>
        new() { Kind = kind, Servers = [Drafts.Create(server, string.IsNullOrEmpty(server.Name) ? null : origin ?? NameOrigin.Given)] };

    private static McpServer Server(string command, List<string> args) => Tidy(new McpServer { Name = string.Empty, Command = command, Args = args });

    /// <summary><c>KEY=value</c> or <c>Header: value</c>, whichever separator comes first.</summary>
    private static void AddPair(Dictionary<string, string> map, string pair)
    {
        var colon = pair.IndexOf(':', StringComparison.Ordinal);
        var eq = pair.IndexOf('=', StringComparison.Ordinal);
        var at = colon < 0 ? eq : eq < 0 ? colon : Math.Min(colon, eq);
        if (at > 0)
        {
            map[pair[..at].Trim()] = pair[(at + 1)..].Trim();
        }
        else if (pair.Length > 0)
        {
            map[pair.Trim()] = string.Empty;
        }
    }

    internal static bool IsUrl(string word) =>
        word.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || word.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?<key>[A-Za-z_][A-Za-z0-9_]*)=(?<value>.*)$")]
    private static partial Regex Assignment();
}
