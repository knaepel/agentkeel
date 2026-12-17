using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>Turns a parsed server into a draft: a name when it has none, open values found.</summary>
public static class Drafts
{
    public static ServerDraft Create(McpServer server, NameOrigin? origin = null, IReadOnlyDictionary<string, PlaceholderHint>? hints = null, IReadOnlyList<string>? notes = null)
    {
        var nameOrigin = origin ?? NameOrigin.Given;
        if (string.IsNullOrWhiteSpace(server.Name))
        {
            var (name, derived) = ServerNames.For(server);
            server = server with { Name = name };
            nameOrigin = derived;
        }
        else
        {
            server = server with { Name = ServerNames.Clean(server.Name) };
        }
        var (scanned, missing) = Placeholders.Scan(server with { Enabled = true }, hints);
        return new ServerDraft(scanned, missing, nameOrigin) { Notes = notes ?? [] };
    }

    /// <summary>The finished server: entered values filled in, secrets moved to the vault when a sink is given.</summary>
    public static McpServer Complete(ServerDraft draft, string name, IReadOnlyList<string?> values, Sync.SecretSink? secrets)
    {
        var server = draft.Server with { Name = name };
        server = Placeholders.Fill(server, draft.Missing, values, secrets);
        // Real tokens pasted straight into the snippet move to the vault as well.
        return secrets is null ? server : Sync.Importer.MoveSecrets(server, secrets);
    }

    /// <summary>Open values that are required and still empty.</summary>
    public static IReadOnlyList<MissingValue> StillMissing(ServerDraft draft, IReadOnlyList<string?> values) =>
        draft.Missing.Where((m, i) => !m.Optional && string.IsNullOrEmpty(i < values.Count ? values[i] : null)).ToList();
}
