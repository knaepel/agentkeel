namespace AgentKeel.Core.Environment;

/// <summary>
/// The parts of the machine that decide where agents keep their configuration.
/// Built from the real process in production and by hand in tests, so path rules
/// for every platform can be checked on any platform.
/// </summary>
public sealed class HostEnvironment
{
    private readonly Func<string, string?> _variable;

    public HostEnvironment(HostPlatform platform, string home, Func<string, string?> variable)
    {
        Platform = platform;
        Home = home;
        _variable = variable;
    }

    public HostPlatform Platform { get; }

    public string Home { get; }

    public static HostEnvironment Current() => new(
        OperatingSystem.IsWindows() ? HostPlatform.Windows
            : OperatingSystem.IsMacOS() ? HostPlatform.MacOS
            : HostPlatform.Linux,
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
        System.Environment.GetEnvironmentVariable);

    public string? Variable(string name)
    {
        var value = _variable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>Per-user directory where GUI apps keep their settings.</summary>
    public string AppData => Platform switch
    {
        HostPlatform.Windows => Variable("APPDATA") ?? Combine(Home, "AppData", "Roaming"),
        HostPlatform.MacOS => Combine(Home, "Library", "Application Support"),
        _ => XdgConfig,
    };

    /// <summary>XDG config home; CLI tools use it on every platform, under the home folder on Windows and macOS.</summary>
    public string XdgConfig => Variable("XDG_CONFIG_HOME") ?? Combine(Home, ".config");

    public bool IsAbsolute(string path) => Platform == HostPlatform.Windows
        ? path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)
            || (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
        : path.StartsWith('/');

    /// <summary>Joins path parts with the separator of <see cref="Platform"/>, not of the running process.</summary>
    public string Combine(params string[] parts)
    {
        var separator = Platform == HostPlatform.Windows ? '\\' : '/';
        var other = separator == '\\' ? '/' : '\\';
        return string.Join(separator, parts.Select((part, index) =>
        {
            var normalized = part.Replace(other, separator);
            return index == 0 ? normalized.TrimEnd(separator) : normalized.Trim(separator);
        }));
    }
}
