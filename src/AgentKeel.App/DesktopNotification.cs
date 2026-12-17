using System.Diagnostics;

namespace AgentKeel.App;

/// <summary>
/// Desktop notifications with buttons through <c>notify-send --action</c> (libnotify 0.7.9+, Linux). Elsewhere, or
/// without notify-send, nothing is shown and the in-window notice is the only one.
/// </summary>
public static class DesktopNotification
{
    /// <summary>Shows the notification and returns the key of the action the user clicked, or null.</summary>
    public static async Task<string?> AskAsync(string title, string body, IReadOnlyList<(string Key, string Label)> actions)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        var start = new ProcessStartInfo("notify-send")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("--app-name=AgentKeel");
        start.ArgumentList.Add("--icon=agentkeel");
        foreach (var (key, label) in actions)
        {
            start.ArgumentList.Add($"--action={key}={label}");
        }
        start.ArgumentList.Add(title);
        start.ArgumentList.Add(body);
        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }
            var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            var chosen = output.Trim();
            return process.ExitCode == 0 && actions.Any(a => a.Key == chosen) ? chosen : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // notify-send is not installed
        }
    }
}
