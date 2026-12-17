namespace AgentKeel.App;

/// <summary>Short forms of paths for display; the full path stays in tooltips and is used for opening.</summary>
public static class Display
{
    public static string Tilde(string path, string home) =>
        home.Length > 0 && path.StartsWith(home, StringComparison.Ordinal) ? "~" + path[home.Length..] : path;
}
