using System.Text.RegularExpressions;
using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Doctor;

/// <summary>How an agent would turn a configured command into a process: variable expansion and executable lookup.</summary>
internal static partial class CommandLine
{
    private const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD";

    /// <summary>Expands <c>${NAME}</c> and <c>${NAME:-default}</c>; unknown names become empty, like a shell.</summary>
    public static string Expand(string value, Func<string, string?> variable) =>
        Reference().Replace(value, m =>
        {
            var found = variable(m.Groups[1].Value);
            return !string.IsNullOrEmpty(found) ? found : m.Groups[2].Success ? m.Groups[2].Value : string.Empty;
        });

    /// <summary>
    /// The file to start. Windows does not search <c>PATHEXT</c> without a shell, so <c>npx</c> must become
    /// <c>npx.cmd</c>; elsewhere the process API searches <c>PATH</c> itself.
    /// </summary>
    public static string ResolveExecutable(string command, HostEnvironment env, Func<string, bool> fileExists)
    {
        if (env.Platform != HostPlatform.Windows)
        {
            return command;
        }

        var extensions = (env.Variable("PATHEXT") ?? DefaultPathExt)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hasExtension = Path.GetExtension(command.Replace('\\', '/')).Length > 0;
        IEnumerable<string> Variants(string path) => hasExtension ? [path] : extensions.Select(e => path + e.ToLowerInvariant());

        var hasDirectory = command.Contains('\\', StringComparison.Ordinal) || command.Contains('/', StringComparison.Ordinal);
        if (hasDirectory)
        {
            return Variants(command).FirstOrDefault(fileExists) ?? command;
        }

        var directories = (env.Variable("PATH") ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return directories
            .SelectMany(dir => Variants(env.Combine(dir, command)))
            .FirstOrDefault(fileExists) ?? command;
    }

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)(?::-([^}]*))?\}")]
    private static partial Regex Reference();
}
