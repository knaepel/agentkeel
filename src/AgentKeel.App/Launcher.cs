using System.Diagnostics;

namespace AgentKeel.App;

/// <summary>Opens files, folders and web pages with the system's default program.</summary>
public static class Launcher
{
    public static void Open(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path) && !IsWebPage(path))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Nothing to open it with; the path is shown in the app anyway.
        }
    }

    /// <summary>Only http and https: nothing else a catalog or a release list names is handed to the system.</summary>
    private static bool IsWebPage(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>Opens the folder that holds <paramref name="path"/>, or the folder itself.</summary>
    public static void Reveal(string path) => Open(Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path);
}
