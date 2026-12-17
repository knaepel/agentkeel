using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>An entry found in the official MCP Registry.</summary>
public sealed record RegistryServer(string Name, string? Title, string? Description, string? Version, string? Repository);

/// <summary>
/// The official MCP Registry (public, no key) plus the npm and PyPI links to it (<c>mcpName</c>,
/// <c>mcp-name:</c>). A <c>server.json</c> tells which environment variables a server needs, which are secrets
/// and what they are for.
/// </summary>
public sealed partial class McpRegistry(HttpClient http)
{
    public const string BaseUrl = "https://registry.modelcontextprotocol.io/v0.1";

    public async Task<IReadOnlyList<RegistryServer>> SearchAsync(string query, CancellationToken ct)
    {
        if (query.Trim().Length < 3)
        {
            return [];
        }
        var url = $"{BaseUrl}/servers?search={Uri.EscapeDataString(query.Trim())}&version=latest&limit=30";
        if (await GetJsonAsync(url, ct).ConfigureAwait(false) is not JsonObject root || root["servers"] is not JsonArray servers)
        {
            return [];
        }
        return servers.OfType<JsonObject>()
            .Where(Active)
            .Select(Unwrap)
            .OfType<JsonObject>()
            .Select(s => new RegistryServer(
                Json.String(s, "name") ?? string.Empty,
                Json.String(s, "title"),
                Json.String(s, "description"),
                Json.String(s, "version"),
                (s["repository"] as JsonObject) is { } repo ? Json.String(repo, "url") : null))
            .Where(s => s.Name.Length > 0)
            .ToList();
    }

    /// <summary>The latest <c>server.json</c> of a registry entry, or null when it does not exist.</summary>
    public async Task<JsonObject?> GetAsync(string name, CancellationToken ct) =>
        Unwrap(await GetJsonAsync($"{BaseUrl}/servers/{Uri.EscapeDataString(name)}/versions/latest", ct).ConfigureAwait(false) as JsonObject);

    /// <summary>The registry name an npm package declares in <c>mcpName</c>.</summary>
    public async Task<string?> NpmNameAsync(string package, CancellationToken ct)
    {
        var bare = package.Length > 1 && package.IndexOf('@', 1) is > 0 and var at ? package[..at] : package;
        var url = "https://registry.npmjs.org/" + bare.Replace("/", "%2F", StringComparison.Ordinal) + "/latest";
        return await GetJsonAsync(url, ct).ConfigureAwait(false) is JsonObject root ? Json.String(root, "mcpName") : null;
    }

    /// <summary>The registry name a PyPI package declares with <c>mcp-name:</c> in its description.</summary>
    public async Task<string?> PyPiNameAsync(string package, CancellationToken ct)
    {
        if (await GetJsonAsync($"https://pypi.org/pypi/{Uri.EscapeDataString(package)}/json", ct).ConfigureAwait(false) is not JsonObject root
            || root["info"] is not JsonObject info || Json.String(info, "description") is not { } description)
        {
            return null;
        }
        return McpName().Match(description) is { Success: true } m ? m.Groups["name"].Value : null;
    }

    /// <summary>
    /// The draft with descriptions and secret flags from the registry when its command starts a package that
    /// is registered there. Required variables the snippet left out are added.
    /// </summary>
    public async Task<ServerDraft> EnrichAsync(ServerDraft draft, CancellationToken ct)
    {
        var server = draft.Server;
        if (server.Transport != McpTransport.Stdio || server.Command is null || draft.Notes.Any(n => n.StartsWith("registry:", StringComparison.Ordinal)))
        {
            return draft;
        }
        var package = server.Args.FirstOrDefault(a => !a.StartsWith('-'));
        string? registryName = null;
        if (package is not null && server.Command is "npx" or "bunx")
        {
            registryName = await NpmNameAsync(package, ct).ConfigureAwait(false);
        }
        else if (package is not null && server.Command is "uvx" or "pipx")
        {
            registryName = await PyPiNameAsync(package, ct).ConfigureAwait(false);
        }
        if (registryName is null || await GetAsync(registryName, ct).ConfigureAwait(false) is not { } json)
        {
            return draft;
        }

        var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
        var env = new Dictionary<string, string>(server.Env, StringComparer.Ordinal);
        foreach (var package_ in (json["packages"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            foreach (var variable in (package_["environmentVariables"] as JsonArray)?.OfType<JsonObject>() ?? [])
            {
                if (Json.String(variable, "name") is not { } name)
                {
                    continue;
                }
                var required = Json.Bool(variable, "isRequired") is true;
                hints[name] = new PlaceholderHint(Json.String(variable, "description"), Json.Bool(variable, "isSecret"), !required);
                if (required && !env.ContainsKey(name))
                {
                    env[name] = Json.String(variable, "default") ?? string.Empty;
                }
            }
        }
        var enriched = Drafts.Create(server with { Env = env }, draft.NameOrigin, hints, draft.Notes);
        return enriched with { Notes = [.. draft.Notes, "registry:" + registryName] };
    }

    /// <summary>Drafts for every way a <c>server.json</c> offers to run the server: local packages first, then remotes.</summary>
    public static IReadOnlyList<ServerDraft> ToDrafts(JsonObject serverJson)
    {
        var registryName = Json.String(serverJson, "name") ?? "server";
        var name = ServerNames.FromPackage(registryName[(registryName.LastIndexOf('/') + 1)..]);
        var drafts = new List<ServerDraft>();

        foreach (var package in (serverJson["packages"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Package(package, name) is { } draft)
            {
                drafts.Add(draft);
            }
        }
        foreach (var remote in (serverJson["remotes"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Json.String(remote, "url") is not { } url)
            {
                continue;
            }
            var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var header in (remote["headers"] as JsonArray)?.OfType<JsonObject>() ?? [])
            {
                if (Json.String(header, "name") is not { } headerName)
                {
                    continue;
                }
                var required = Json.Bool(header, "isRequired") is true;
                if (!required && Json.String(header, "value") is null)
                {
                    continue;
                }
                headers[headerName] = Json.String(header, "value") ?? string.Empty;
                hints[headerName] = new PlaceholderHint(Json.String(header, "description"), Json.Bool(header, "isSecret"), !required);
            }
            var server = new McpServer
            {
                Name = name,
                Transport = Json.String(remote, "type") == "sse" ? McpTransport.Sse : McpTransport.Http,
                Url = url,
                Headers = headers,
            };
            drafts.Add(Drafts.Create(server, NameOrigin.Package, hints, ["registry:" + registryName]));
        }
        return drafts;
    }

    private static ServerDraft? Package(JsonObject package, string name)
    {
        var transport = (package["transport"] as JsonObject) is { } t ? Json.String(t, "type") : "stdio";
        if (transport is not (null or "stdio") || Json.String(package, "identifier") is not { } identifier)
        {
            return null; // a package that listens on a port needs a process manager, not an agent entry
        }
        var type = Json.String(package, "registryType");
        var version = Json.String(package, "version");
        var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var variable in (package["environmentVariables"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Json.String(variable, "name") is not { } variableName)
            {
                continue;
            }
            var required = Json.Bool(variable, "isRequired") is true;
            var fallback = Json.String(variable, "default");
            hints[variableName] = new PlaceholderHint(Json.String(variable, "description"), Json.Bool(variable, "isSecret"), !required);
            if (required || fallback is not null)
            {
                env[variableName] = fallback ?? string.Empty;
            }
        }
        var runtime = Arguments(package["runtimeArguments"] as JsonArray);
        var arguments = Arguments(package["packageArguments"] as JsonArray);

        (string Command, List<string> Args)? line = type switch
        {
            "npm" => (Json.String(package, "runtimeHint") ?? "npx", [.. runtime.Contains("-y") ? runtime : ["-y", .. runtime], identifier, .. arguments]),
            "pypi" => (Json.String(package, "runtimeHint") ?? "uvx", [.. runtime, identifier, .. arguments]),
            "oci" => ("docker", ["run", "-i", "--rm", .. runtime, .. env.Keys.SelectMany(k => new[] { "-e", k }), identifier, .. arguments]),
            "nuget" => (Json.String(package, "runtimeHint") ?? "dnx", [.. runtime, version is null ? identifier : $"{identifier}@{version}", "--yes", .. arguments]),
            _ => null,
        };
        if (line is not { } l)
        {
            return null;
        }
        var server = new McpServer { Name = name, Command = l.Command, Args = l.Args, Env = env };
        return Drafts.Create(server, NameOrigin.Package, hints, ["registry:" + type]);
    }

    /// <summary>Registry arguments: positional values and named options; required ones without a value become placeholders.</summary>
    private static List<string> Arguments(JsonArray? arguments)
    {
        var result = new List<string>();
        foreach (var argument in arguments?.OfType<JsonObject>() ?? [])
        {
            var value = Json.String(argument, "value") ?? Json.String(argument, "default");
            var required = Json.Bool(argument, "isRequired") is true;
            if (value is null && !required)
            {
                continue;
            }
            value ??= "<" + (Json.String(argument, "valueHint") ?? Json.String(argument, "name") ?? "value") + ">";
            value = RegistryVariable().Replace(value, "<$1>");
            if (Json.String(argument, "type") == "named" && Json.String(argument, "name") is { } option)
            {
                result.Add(option);
            }
            result.Add(value);
        }
        return result;
    }

    private static bool Active(JsonObject entry) =>
        entry["_meta"] is not JsonObject meta
        || meta["io.modelcontextprotocol.registry/official"] is not JsonObject official
        || Json.String(official, "status") is null or "active";

    private static JsonObject? Unwrap(JsonObject? entry) => entry?["server"] as JsonObject ?? entry;

    private async Task<JsonNode?> GetJsonAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(url), ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }
            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return JsonNode.Parse(text);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    [GeneratedRegex(@"mcp-name:\s*(?<name>[\w.-]+/[\w.-]+)")]
    private static partial Regex McpName();

    [GeneratedRegex(@"(?<!\$)\{([A-Za-z_][\w-]*)\}")]
    private static partial Regex RegistryVariable();
}
