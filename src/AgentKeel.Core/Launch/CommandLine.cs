using System.Text;
using System.Text.RegularExpressions;

namespace AgentKeel.Core.Launch;

/// <summary>How <c>keel-run</c> finds and starts a server's command, as pure functions so every platform can be tested anywhere.</summary>
public static partial class CommandLine
{
    /// <summary>
    /// Finds <paramref name="command"/> in <paramref name="path"/> the way the platform's shell does; on Windows
    /// also tries each <c>PATHEXT</c> extension so <c>npx</c> finds <c>npx.cmd</c>.
    /// </summary>
    /// <returns>The full path, or null when nothing matches.</returns>
    public static string? Resolve(string command, string? path, string? pathExt, bool windows, Func<string, bool> fileExists)
    {
        var separator = windows ? '\\' : '/';
        var extensions = windows
            ? (pathExt ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [];
        var hasExtension = windows && extensions.Any(e => command.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        IEnumerable<string> Candidates(string file) =>
            hasExtension || !windows ? [file] : extensions.Select(e => file + e.ToLowerInvariant()).Prepend(file);

        if (command.Contains('/', StringComparison.Ordinal) || (windows && (command.Contains('\\', StringComparison.Ordinal) || command.Contains(':', StringComparison.Ordinal))))
        {
            return Candidates(command).FirstOrDefault(c => fileExists(c) && (!windows || HasExtension(c, extensions)));
        }

        foreach (var dir in (path ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries))
        {
            var root = dir.Trim().Trim('"').TrimEnd('/', '\\');
            var match = Candidates(root + separator + command).FirstOrDefault(c => fileExists(c) && (!windows || HasExtension(c, extensions)));
            if (match is not null)
            {
                return match;
            }
        }
        return null;
    }

    public static bool IsBatchFile(string file) =>
        file.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Arguments for <c>cmd.exe</c> that run a <c>.cmd</c>/<c>.bat</c> file with exactly these arguments, escaped like
    /// cross-spawn does: quoted for the C runtime, then every cmd metacharacter caret-escaped (twice for npm shims,
    /// which pass <c>%*</c> through a second cmd parse). Pass the result verbatim as <c>ProcessStartInfo.Arguments</c>.
    /// </summary>
    public static string CmdArguments(string batchFile, IEnumerable<string> args)
    {
        var doubleEscape = NpmShim().IsMatch(batchFile);
        var line = new StringBuilder(Meta().Replace(batchFile, "^$1"));
        foreach (var arg in args)
        {
            line.Append(' ').Append(EscapeArgument(arg, doubleEscape));
        }
        return $"/d /s /c \"{line}\"";
    }

    /// <summary>
    /// Replaces <c>${NAME}</c> with the variable's value and <c>${NAME:-default}</c> with the value or the
    /// default; an unknown variable without a default stays as it is.
    /// </summary>
    public static string Expand(string value, Func<string, string?> variable) =>
        Variable().Replace(value, m => variable(m.Groups[1].Value) is { Length: > 0 } found ? found : m.Groups[2].Success ? m.Groups[2].Value : m.Value);

    private static string EscapeArgument(string arg, bool doubleEscape)
    {
        var quoted = TrailingBackslashes().Replace(QuoteBackslashes().Replace(arg, "$1$1\\\""), "$1$1");
        var escaped = Meta().Replace("\"" + quoted + "\"", "^$1");
        return doubleEscape ? Meta().Replace(escaped, "^$1") : escaped;
    }

    private static bool HasExtension(string file, string[] extensions) =>
        extensions.Any(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"([()\][%!^""`<>&|;, *?])")]
    private static partial Regex Meta();

    [GeneratedRegex(@"(\\*)""")]
    private static partial Regex QuoteBackslashes();

    [GeneratedRegex(@"(\\*)$")]
    private static partial Regex TrailingBackslashes();

    [GeneratedRegex(@"node_modules[\\/]\.bin[\\/][^\\/]+\.cmd$", RegexOptions.IgnoreCase)]
    private static partial Regex NpmShim();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)(?::-([^}]*))?\}")]
    private static partial Regex Variable();
}
