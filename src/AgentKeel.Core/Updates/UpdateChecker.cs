using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Updates;

/// <summary>What one release changed, as its release notes say.</summary>
public sealed record ReleaseNote(Version Version, string Notes);

/// <summary>A release newer than the running version, with the notes of every release in between.</summary>
public sealed record UpdateInfo(Version Latest, string Url, IReadOnlyList<ReleaseNote> Notes);

/// <summary>The outcome of asking for releases: an update, nothing newer, or the reason it could not be asked.</summary>
public sealed record UpdateCheck(UpdateInfo? Update, string? Error = null);

/// <summary>
/// Looks for a newer AgentKeel in the project's GitHub releases. It only reads the public release
/// list and sends nothing about this machine beyond the usual user agent. The last answer is kept
/// in the local state folder so the list is asked for once a day, not on every start.
/// See docs/adr/0016-update-check-against-github-releases.md.
/// </summary>
public sealed class UpdateChecker(HttpClient http, string stateFile)
{
    public const string ReleasesApi = "https://api.github.com/repos/knaepel/agentkeel/releases?per_page=30";

    public const string ReleasesPage = "https://github.com/knaepel/agentkeel/releases";

    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    /// <summary>True when the release list was never fetched or the last answer is older than <see cref="Interval"/>.</summary>
    public bool IsDue(DateTimeOffset now) => Stored() is not { } stored || now - stored.CheckedAt >= Interval;

    /// <summary>What the last fetched release list says for <paramref name="current"/>, without any network call.</summary>
    public UpdateInfo? Last(Version current) => Stored() is { } stored ? Newer(current, stored.Releases) : null;

    /// <summary>Fetches the release list and remembers it. Network and server failures are reported, not thrown.</summary>
    public async Task<UpdateCheck> CheckAsync(Version current, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesApi);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheck(null, $"GitHub answered {(int)response.StatusCode}.");
            }
            var releases = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var update = Newer(current, releases);
            Store(now, releases);
            return new UpdateCheck(update);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or UnauthorizedAccessException
            || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new UpdateCheck(null, e is OperationCanceledException ? "GitHub did not answer in time." : e.Message);
        }
    }

    /// <summary>
    /// Reads GitHub's release list and returns the newest release above <paramref name="current"/>.
    /// Drafts, pre-releases and tags that are no plain version are ignored.
    /// </summary>
    /// <exception cref="JsonException">The text is not a release list.</exception>
    public static UpdateInfo? Newer(Version current, string releasesJson)
    {
        if (JsonNode.Parse(releasesJson) is not JsonArray list)
        {
            throw new JsonException("The release list is not a JSON array.");
        }
        var newer = list.OfType<JsonObject>()
            .Where(r => !Flag(r, "draft") && !Flag(r, "prerelease"))
            .Select(r => (Version: AppVersion.FromTag(Text(r, "tag_name")), Release: r))
            .Where(r => r.Version is not null && r.Version > current)
            .OrderByDescending(r => r.Version)
            .ToList();
        if (newer.Count == 0)
        {
            return null;
        }
        return new UpdateInfo(
            newer[0].Version!,
            Text(newer[0].Release, "html_url") ?? ReleasesPage,
            newer.Select(r => new ReleaseNote(r.Version!, (Text(r.Release, "body") ?? string.Empty).Trim())).ToList());
    }

    private static string? Text(JsonObject release, string key) =>
        release[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool Flag(JsonObject release, string key) =>
        release[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private (DateTimeOffset CheckedAt, string Releases)? Stored()
    {
        try
        {
            if (!File.Exists(stateFile) || JsonNode.Parse(File.ReadAllText(stateFile)) is not JsonObject state)
            {
                return null;
            }
            return Text(state, "checked_at") is { } at
                && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var checkedAt)
                && Text(state, "releases") is { } releases
                    ? (checkedAt, releases)
                    : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // A damaged state file only means the list is fetched again.
            return null;
        }
    }

    private void Store(DateTimeOffset now, string releases)
    {
        var state = new JsonObject
        {
            ["checked_at"] = now.ToString("O", CultureInfo.InvariantCulture),
            ["releases"] = releases,
        };
        SafeFile.WritePrivate(stateFile, state.ToJsonString());
    }
}
