namespace AgentKeel.Core.Updates;

/// <summary>
/// The version of the running AgentKeel. A release build takes it from its tag; a build from source
/// has none and reports <c>0.0.0</c>.
/// </summary>
public static class AppVersion
{
    private static readonly Version None = new(0, 0, 0);

    public static Version Current { get; } = Three(typeof(AppVersion).Assembly.GetName().Version);

    /// <summary>Built from source, not from a release tag.</summary>
    public static bool IsDevelopmentBuild => Current == None;

    /// <summary>The version of a release tag such as <c>v1.2.3</c>; null for pre-releases and other tags.</summary>
    public static Version? FromTag(string? tag)
    {
        var text = tag?.TrimStart('v');
        return text is not null && text.Count(c => c == '.') == 2 && Version.TryParse(text, out var version) ? version : null;
    }

    private static Version Three(Version? version) =>
        version is null ? None : new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
}
