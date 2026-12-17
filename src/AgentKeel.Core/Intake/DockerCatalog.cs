using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>
/// Docker's MCP catalog (<c>catalog.json</c>, MIT licensed): a curated list of servers that run as container
/// images or as remotes, with their secrets and settings described. Each entry becomes a ready draft:
/// <c>docker run -i --rm …</c> for images, the URL and headers for remotes.
/// </summary>
public static partial class DockerCatalog
{
    public static IReadOnlyList<LibraryHit> Parse(JsonObject? root)
    {
        var hits = new List<LibraryHit>();
        if (root?["registry"] is not JsonObject registry)
        {
            return hits;
        }
        foreach (var (key, node) in registry)
        {
            if (node is not JsonObject entry || Json.String(entry, "title") is not { } title
                || title.Contains("(Archived)", StringComparison.OrdinalIgnoreCase) || title.Contains("Deprecated", StringComparison.OrdinalIgnoreCase)
                || Draft(key, entry) is not { } draft)
            {
                continue;
            }
            var meta = entry["metadata"] as JsonObject;
            hits.Add(new LibraryHit(LibrarySource.Docker, LibraryKind.Server, key, title)
            {
                Description = Json.String(entry, "description"),
                Category = meta is null ? null : Json.String(meta, "category"),
                Tags = meta is null ? [] : Json.Strings(meta, "tags"),
                Popularity = meta?["pulls"] is JsonValue pulls && pulls.TryGetValue<long>(out var n) ? n : 0,
                Homepage = NonEmpty(Json.String(entry, "upstream")) ?? NonEmpty(Json.String(entry, "source")),
                Drafts = [draft],
            });
        }
        return hits;
    }

    /// <summary>The draft for one entry, or null for kinds AgentKeel cannot run (tool-only images).</summary>
    public static ServerDraft? Draft(string key, JsonObject entry)
    {
        var settings = Settings(entry);
        var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
        foreach (var secret in (entry["secrets"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Json.String(secret, "env") is { } env)
            {
                hints[env] = new PlaceholderHint(Plain(Json.String(secret, "description")), true);
                hints["<" + env + ">"] = hints[env];
            }
        }
        var notes = new List<string> { "docker-catalog:" + key };
        switch (Json.String(entry, "type"))
        {
            case "remote" when entry["remote"] is JsonObject remote && Json.String(remote, "url") is { } url:
            {
                var headers = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (name, value) in Json.Map(remote, "headers"))
                {
                    // ${VAR} would be optional (read from the environment); the catalog means "enter this".
                    headers[name] = EnvReference().Replace(value, "<$1>");
                }
                var server = new McpServer
                {
                    Name = key,
                    Transport = Json.String(remote, "transport_type") == "sse" ? McpTransport.Sse : McpTransport.Http,
                    Url = url,
                    Headers = headers,
                };
                return Drafts.Create(server, NameOrigin.Given, hints, notes);
            }
            case "server" when Json.String(entry, "image") is { } image:
            {
                var env = new Dictionary<string, string>(StringComparer.Ordinal);
                var args = new List<string> { "run", "-i", "--rm" };
                foreach (var secret in (entry["secrets"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    if (Json.String(secret, "env") is { } name)
                    {
                        env[name] = string.Empty;
                    }
                }
                foreach (var variable in (entry["env"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    if (Json.String(variable, "name") is { } name && Fill(Json.String(variable, "value") ?? string.Empty, settings, hints) is { } value)
                    {
                        env[name] = value;
                    }
                }
                args.AddRange(env.Keys.SelectMany(k => new[] { "-e", k }));
                foreach (var volume in Json.Strings(entry, "volumes"))
                {
                    if (Fill(volume, settings, hints) is { } value)
                    {
                        args.AddRange(["-v", value]);
                    }
                }
                args.Add(image.Split('@')[0]); // the digest pins one build; the catalog moves on, so take the image's latest
                foreach (var argument in Json.Strings(entry, "command"))
                {
                    if (Fill(argument, settings, hints) is { } value)
                    {
                        args.Add(value);
                    }
                }
                var server = new McpServer { Name = key, Command = "docker", Args = args, Env = env };
                return Drafts.Create(server, NameOrigin.Given, hints, notes);
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// Replaces <c>{{server.setting|filters}}</c> with a placeholder the form asks for. A value that only needs
    /// an optional setting is left out (null), so nothing half-filled ends up in the catalog.
    /// </summary>
    private static string? Fill(string value, IReadOnlyDictionary<string, (string? Description, bool Required)> settings, Dictionary<string, PlaceholderHint> hints)
    {
        var optional = false;
        var result = Template().Replace(value, m =>
        {
            var name = m.Groups["name"].Value;
            var (description, required) = settings.GetValueOrDefault(name);
            optional |= !required;
            hints["<" + name + ">"] = new PlaceholderHint(Plain(description), false);
            return "<" + name + ">";
        });
        return optional ? null : result;
    }

    /// <summary>The settings an entry declares (<c>config[].properties</c>): name → description and whether it is required.</summary>
    private static Dictionary<string, (string? Description, bool Required)> Settings(JsonObject entry)
    {
        var settings = new Dictionary<string, (string?, bool)>(StringComparer.Ordinal);
        foreach (var config in (entry["config"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            var required = Json.Strings(config, "required").ToHashSet(StringComparer.Ordinal);
            foreach (var property in (config["properties"] as JsonArray)?.OfType<JsonObject>() ?? [])
            {
                if (Json.String(property, "Name") is { } name)
                {
                    var schema = property["Schema"] as JsonObject;
                    settings[name] = (schema is null ? null : Json.String(schema, "description"), required.Contains(name));
                }
            }
        }
        return settings;
    }

    /// <summary>Markdown links shown as their text.</summary>
    private static string? Plain(string? text) => text is null ? null : MarkdownLink().Replace(text, "$1 ($2)");

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    [GeneratedRegex(@"\{\{\s*(?:[\w-]+\.)?(?<name>[\w-]+)(?:\|[^}]*)?\s*\}\}")]
    private static partial Regex Template();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex EnvReference();

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]+)\)")]
    private static partial Regex MarkdownLink();
}
