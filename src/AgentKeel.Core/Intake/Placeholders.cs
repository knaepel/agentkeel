using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Intake;

/// <summary>What a pasted snippet tells about one placeholder: its description and whether it is a secret.</summary>
public sealed record PlaceholderHint(string? Description, bool? Secret, bool Optional = false);

/// <summary>
/// Finds the values a snippet leaves open (<c>YOUR_API_KEY</c>, <c>&lt;token&gt;</c>, <c>${input:pat}</c>, empty
/// secrets, <c>${VAR}</c>) and turns variable references of every client dialect into <c>${VAR}</c>.
/// </summary>
public static partial class Placeholders
{
    /// <summary>The server with references normalised, plus every value still to be filled in.</summary>
    /// <param name="hints">Descriptions keyed by placeholder text or variable name (VS Code inputs, registry metadata).</param>
    public static (McpServer Server, IReadOnlyList<MissingValue> Missing) Scan(
        McpServer server, IReadOnlyDictionary<string, PlaceholderHint>? hints = null)
    {
        hints ??= new Dictionary<string, PlaceholderHint>();
        var missing = new List<MissingValue>();

        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, raw) in server.Env)
        {
            var value = NormalizeReferences(raw);
            env[name] = value;
            if (Find(SlotKind.Env, name, value, hints) is { } slot)
            {
                missing.Add(slot);
            }
        }

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, raw) in server.Headers)
        {
            var value = NormalizeReferences(raw);
            headers[name] = value;
            if (Find(SlotKind.Header, name, value, hints) is { } slot)
            {
                missing.Add(slot);
            }
        }

        var args = server.Args.Select(NormalizeReferences).ToList();
        for (var i = 0; i < args.Count; i++)
        {
            if (Literal().Match(args[i]) is { Success: true } match)
            {
                var name = i > 0 && args[i - 1].StartsWith("--", StringComparison.Ordinal)
                    ? PastedText.Identifier(args[i - 1])
                    : PastedText.Identifier(match.Value) is { Length: > 0 } fromText ? fromText : $"ARG{i + 1}";
                missing.Add(Slot(SlotKind.Argument, name, args[i], match, hints) with { Index = i });
            }
            else if (args[i].Contains('=', StringComparison.Ordinal) && args[i].StartsWith("--", StringComparison.Ordinal)
                     && Literal().Match(args[i][(args[i].IndexOf('=', StringComparison.Ordinal) + 1)..]) is { Success: true } inner)
            {
                var eq = args[i].IndexOf('=', StringComparison.Ordinal);
                missing.Add(new MissingValue
                {
                    Kind = SlotKind.Argument,
                    Name = PastedText.Identifier(args[i][..eq]),
                    Index = i,
                    Found = inner.Value,
                    Secret = IsSecret(args[i][..eq], inner.Value, hints),
                    Description = HintFor(inner.Value, hints)?.Description,
                    Before = args[i][..(eq + 1 + inner.Index)],
                    After = args[i][(eq + 1 + inner.Index + inner.Length)..],
                });
            }
        }

        var url = server.Url is null ? null : NormalizeReferences(server.Url);
        if (url is not null)
        {
            var urlMatch = Literal().Match(url);
            if (!urlMatch.Success)
            {
                urlMatch = RegistryVariable().Match(url);
            }
            if (urlMatch.Success)
            {
                missing.Add(Slot(SlotKind.Url, "URL", url, urlMatch, hints) with { Secret = false });
            }
        }

        return (server with { Env = env, Headers = headers, Args = args, Url = url }, missing);
    }

    /// <summary>
    /// Writes the entered values into the server. Secret values go to <paramref name="secrets"/> when given;
    /// empty optional values keep their reference, empty required ones keep the placeholder.
    /// </summary>
    public static McpServer Fill(McpServer server, IReadOnlyList<MissingValue> missing, IReadOnlyList<string?> values, SecretSink? secrets)
    {
        var env = new Dictionary<string, string>(server.Env, StringComparer.Ordinal);
        var headers = new Dictionary<string, string>(server.Headers, StringComparer.Ordinal);
        var args = server.Args.ToList();
        var url = server.Url;

        for (var i = 0; i < missing.Count; i++)
        {
            var input = i < values.Count ? values[i] : null;
            if (string.IsNullOrEmpty(input))
            {
                continue;
            }
            var slot = missing[i];
            var full = slot.Before + input + slot.After;
            var stored = slot.Secret && secrets is not null ? secrets(server.Name, slot.VaultName, full) : full;
            switch (slot.Kind)
            {
                case SlotKind.Env:
                    env[slot.Name] = stored;
                    break;
                case SlotKind.Header:
                    headers[slot.Name] = stored;
                    break;
                case SlotKind.Argument when slot.Index >= 0 && slot.Index < args.Count:
                    args[slot.Index] = stored;
                    break;
                case SlotKind.Url:
                    url = full;
                    break;
            }
        }

        return server with { Env = env, Headers = headers, Args = args, Url = url };
    }

    /// <summary>True when the value still holds a literal placeholder.</summary>
    public static bool HasPlaceholder(string value) => Literal().IsMatch(value);

    /// <summary><c>${env:X}</c>, <c>{env:X}</c>, <c>$X</c> and PowerShell <c>$env:X</c> become <c>${X}</c>.</summary>
    public static string NormalizeReferences(string value) =>
        OtherReference().Replace(value, m =>
            m.Groups.Cast<Group>().Skip(1).FirstOrDefault(g => g.Success)?.Value is { } name ? "${" + name + "}" : m.Value);

    private static MissingValue? Find(SlotKind kind, string name, string value, IReadOnlyDictionary<string, PlaceholderHint> hints)
    {
        if (value.Length == 0)
        {
            var hint = hints.GetValueOrDefault(name);
            return new MissingValue
            {
                Kind = kind,
                Name = name,
                Found = string.Empty,
                Secret = hint?.Secret ?? Secrets.IsSecretName(name),
                Optional = hint?.Optional ?? false,
                Description = hint?.Description,
            };
        }
        if (Literal().Match(value) is { Success: true } literal)
        {
            return Slot(kind, name, value, literal, hints);
        }
        if (Reference().Match(value) is { Success: true } reference && Secrets.OnlyReferences(value))
        {
            var variable = reference.Groups["name"].Value;
            var hint = hints.GetValueOrDefault(variable) ?? hints.GetValueOrDefault(name);
            return new MissingValue
            {
                Kind = kind,
                Name = name,
                Found = reference.Value,
                Secret = hint?.Secret ?? (Secrets.IsSecretName(name) || Secrets.IsSecretName(variable)),
                Optional = true,
                Description = hint?.Description,
                Before = value[..reference.Index],
                After = value[(reference.Index + reference.Length)..],
            };
        }
        if (RegistryVariable().Match(value) is { Success: true } variableMatch)
        {
            return Slot(kind, name, value, variableMatch, hints);
        }
        return null;
    }

    private static MissingValue Slot(SlotKind kind, string name, string value, Match match, IReadOnlyDictionary<string, PlaceholderHint> hints)
    {
        var hint = HintFor(match.Value, hints) ?? hints.GetValueOrDefault(name);
        return new MissingValue
        {
            Kind = kind,
            Name = name,
            Found = match.Value,
            Secret = hint?.Secret ?? IsSecret(name, match.Value, hints),
            Optional = hint?.Optional ?? false,
            Description = hint?.Description,
            Before = value[..match.Index],
            After = value[(match.Index + match.Length)..],
        };
    }

    private static PlaceholderHint? HintFor(string placeholder, IReadOnlyDictionary<string, PlaceholderHint> hints)
    {
        if (hints.TryGetValue(placeholder, out var direct))
        {
            return direct;
        }
        var inner = InputId().Match(placeholder);
        return inner.Success ? hints.GetValueOrDefault(inner.Groups["id"].Value) : null;
    }

    private static bool IsSecret(string name, string placeholder, IReadOnlyDictionary<string, PlaceholderHint> hints) =>
        HintFor(placeholder, hints)?.Secret ?? (Secrets.IsSecretName(name) || Secrets.IsSecretName(placeholder) || placeholder.Contains("PAT", StringComparison.Ordinal));

    /// <summary>Placeholders people write into snippets.</summary>
    [GeneratedRegex(@"<[^<>\r\n]{1,80}>|\{\{\s*[\w.-]+\s*\}\}|\$\{input:[\w.-]+\}|[\w-]*?your[\w-]*|\b(?:REPLACE_ME|CHANGE_?ME|INSERT_\w+)\b|\w*\*{3,}\w*|\bx{4,}\b|/path/to/[\w./-]*", RegexOptions.IgnoreCase)]
    private static partial Regex Literal();

    /// <summary>MCP Registry templating: <c>{api_key}</c>, never <c>${VAR}</c>.</summary>
    [GeneratedRegex(@"(?<!\$)\{[A-Za-z_][\w-]*\}")]
    private static partial Regex RegistryVariable();

    [GeneratedRegex(@"\$\{input:(?<id>[\w.-]+)\}")]
    private static partial Regex InputId();

    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(:-[^}]*)?\}")]
    private static partial Regex Reference();

    [GeneratedRegex(@"\$\{env:([A-Za-z_][A-Za-z0-9_]*)\}|(?<!\$)\{env:([A-Za-z_][A-Za-z0-9_]*)\}|\$env:([A-Za-z_][A-Za-z0-9_]*)|\$(?![{(])([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex OtherReference();
}
