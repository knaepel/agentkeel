using AgentKeel.Core.Doctor;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

public enum ProbeOutcome
{
    /// <summary>The server answered without credentials.</summary>
    Works,

    /// <summary>401/403 and the snippet brings no token: the agent signs in with OAuth.</summary>
    OAuth,

    /// <summary>401/403 and the snippet expects a token in a header.</summary>
    NeedsToken,

    /// <summary>No answer, a protocol error, or the legacy SSE transport.</summary>
    Unknown,
}

public sealed record ProbeResult(ProbeOutcome Outcome, DoctorResult Check);

/// <summary>Asks a remote server once, without credentials, what it needs.</summary>
public static class RemoteProbe
{
    public static async Task<ProbeResult> ProbeAsync(ServerDraft draft, HttpClient? http, CancellationToken ct)
    {
        var server = draft.Server;
        // Placeholders and references would only produce a confusing error; ask without them.
        var headers = server.Headers
            .Where(h => !draft.Missing.Any(m => m.Kind == SlotKind.Header && m.Name == h.Key))
            .ToDictionary(h => h.Key, h => h.Value);
        var check = await McpDoctor.CheckAsync(server with { Headers = headers }, TimeSpan.FromSeconds(10), ct, http: http).ConfigureAwait(false);
        var expectsToken = draft.Missing.Any(m => m.Kind == SlotKind.Header) || server.Headers.ContainsKey("Authorization");
        var outcome = check.Status switch
        {
            DoctorStatus.Ok => ProbeOutcome.Works,
            DoctorStatus.NeedsAuth => expectsToken ? ProbeOutcome.NeedsToken : ProbeOutcome.OAuth,
            _ => ProbeOutcome.Unknown,
        };
        return new ProbeResult(outcome, check);
    }

    /// <summary>The draft with the OAuth flag set when the probe found the server signs agents in itself.</summary>
    public static ServerDraft Apply(ServerDraft draft, ProbeResult result) =>
        result.Outcome == ProbeOutcome.OAuth ? draft with { Server = draft.Server with { UsesOAuth = true } } : draft;
}
