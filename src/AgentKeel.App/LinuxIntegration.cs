using System.Security.Cryptography;
using AgentKeel.Core;

namespace AgentKeel.App;

/// <summary>
/// Desktop integration when AgentKeel runs as an AppImage on Linux. An AppImage is mounted at a new
/// path on every start, but agents need a stable path for keel-run, so the bundled tools are copied to
/// <c>~/.local/share/agentkeel</c>. It also adds a menu entry and, on request, an autostart entry.
/// </summary>
public static class LinuxIntegration
{
    private static readonly string[] Tools = ["keel-run", "keel"];

    /// <summary>Path of the running AppImage, or null when AgentKeel was not started from one.</summary>
    public static string? AppImage => OperatingSystem.IsLinux() ? System.Environment.GetEnvironmentVariable("APPIMAGE") : null;

    private static string Home => System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);

    private static string DataHome => System.Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d ? d : Path.Combine(Home, ".local", "share");

    private static string ConfigHome => System.Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Home, ".config");

    public static string ToolDirectory => Path.Combine(DataHome, "agentkeel");

    private static string AutostartFile => Path.Combine(ConfigHome, "autostart", "agentkeel.desktop");

    public static bool AutostartEnabled => File.Exists(AutostartFile);

    /// <summary>Copies the bundled tools, points the settings at keel-run, writes the menu entry.</summary>
    public static void Install(KeelService service)
    {
        if (!OperatingSystem.IsLinux() || AppImage is not { } appImage)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(ToolDirectory);
            foreach (var tool in Tools)
            {
                var source = Path.Combine(AppContext.BaseDirectory, tool);
                var target = Path.Combine(ToolDirectory, tool);
                if (File.Exists(source) && (!File.Exists(target) || !SameContent(source, target)))
                {
                    var temp = target + ".new";
                    File.Copy(source, temp, overwrite: true);
                    File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                    File.Move(temp, target, overwrite: true);
                }
            }

            var keelLink = Path.Combine(Home, ".local", "bin", "keel");
            if (!File.Exists(keelLink) && new FileInfo(keelLink).LinkTarget is null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(keelLink)!);
                File.CreateSymbolicLink(keelLink, Path.Combine(ToolDirectory, "keel"));
            }

            var keelRun = Path.Combine(ToolDirectory, "keel-run");
            if (service.Settings.KeelRunPath is null || !File.Exists(service.Settings.KeelRunPath))
            {
                service.SaveSettings(service.Settings with { KeelRunPath = keelRun });
            }

            var icon = Path.Combine(DataHome, "icons", "hicolor", "256x256", "apps", "agentkeel.png");
            Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
            var bundledIcon = Path.Combine(AppContext.BaseDirectory, "agentkeel.png");
            if (File.Exists(bundledIcon))
            {
                File.Copy(bundledIcon, icon, overwrite: true);
            }

            var menu = Path.Combine(DataHome, "applications", "agentkeel.desktop");
            Directory.CreateDirectory(Path.GetDirectoryName(menu)!);
            File.WriteAllText(menu, DesktopEntry(appImage, tray: false));
            if (AutostartEnabled)
            {
                File.WriteAllText(AutostartFile, DesktopEntry(appImage, tray: true));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"AgentKeel: desktop integration failed: {e.Message}");
        }
    }

    /// <summary>Starts AgentKeel in the tray when the user logs in.</summary>
    public static void SetAutostart(bool enabled)
    {
        if (AppImage is not { } appImage)
        {
            return;
        }
        if (enabled)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AutostartFile)!);
            File.WriteAllText(AutostartFile, DesktopEntry(appImage, tray: true));
        }
        else if (File.Exists(AutostartFile))
        {
            File.Delete(AutostartFile);
        }
    }

    private static string DesktopEntry(string appImage, bool tray) => $"""
        [Desktop Entry]
        Type=Application
        Name=AgentKeel
        Comment={L.T("MCP servers and skills for every coding agent", "MCP-Server und Skills für alle Coding-Agenten")}
        Exec="{appImage}"{(tray ? " --tray" : string.Empty)}
        Icon=agentkeel
        Terminal=false
        Categories=Development;Utility;
        StartupWMClass=AgentKeel
        """ + "\n";

    private static bool SameContent(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length)
        {
            return false;
        }
        using var fa = File.OpenRead(a);
        using var fb = File.OpenRead(b);
        return SHA256.HashData(fa).AsSpan().SequenceEqual(SHA256.HashData(fb));
    }
}
