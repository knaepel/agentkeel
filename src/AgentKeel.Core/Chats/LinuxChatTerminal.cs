using System.Diagnostics;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Launch;

namespace AgentKeel.Core.Chats;

internal sealed class LinuxChatTerminal(HostEnvironment env)
{
    public IEnumerable<ProcessStartInfo> StartInfos(ChatSession session, ChatAgent target, string transcript)
    {
        var searchPath = string.Join(':', SearchPath().Distinct(StringComparer.Ordinal));
        string? Find(string command) => command.Length > 0 && (!command.Contains('/') || env.IsAbsolute(command))
            ? CommandLine.Resolve(command, searchPath, null, windows: false, IsExecutable)
            : null;

        var executable = Find(target.Command)
            ?? throw new FileNotFoundException($"The {target.Name} command was not found.", target.Command);

        var desktop = env.Variable("XDG_CURRENT_DESKTOP")?.Split(':') ?? [];
        string[] candidates =
        [
            "xdg-terminal-exec", env.Variable("TERMINAL") ?? "", "x-terminal-emulator",
            desktop.Contains("KDE", StringComparer.OrdinalIgnoreCase) ? "konsole" : "gnome-terminal",
            "konsole", "gnome-terminal", "xfce4-terminal", "alacritty", "kitty", "foot", "xterm",
        ];
        var terminals = candidates.Select(Find)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (terminals.Length == 0)
        {
            throw new FileNotFoundException("No supported terminal was found.");
        }

        var prompt = $"""
            Read the chat transcript at this absolute path:
            {transcript}

            Use it as context and continue the user's latest request in this project. Check the current project state before continuing.
            """;
        foreach (var terminal in terminals)
        {
            var start = new ProcessStartInfo(terminal) { WorkingDirectory = session.ProjectFolder };
            start.Environment["PATH"] = searchPath;
            foreach (var argument in TerminalArguments(Path.GetFileName(terminal), session.ProjectFolder))
            {
                start.ArgumentList.Add(argument);
            }
            start.ArgumentList.Add(executable);
            if (target == ChatAgent.OpenCode)
            {
                start.ArgumentList.Add("--prompt");
            }
            start.ArgumentList.Add(prompt);
            yield return start;
        }
    }

    private static string[] TerminalArguments(string terminal, string project) => terminal switch
    {
        "xdg-terminal-exec" => [$"--dir={project}", "--"],
        "konsole" => ["--separate", "--workdir", project, "-e"],
        "gnome-terminal" => [$"--working-directory={project}", "--"],
        "xfce4-terminal" => ["--disable-server", $"--working-directory={project}", "-x"],
        "alacritty" => ["--working-directory", project, "-e"],
        "foot" => [$"--working-directory={project}", "--"],
        _ => ["-e"],
    };

    private static bool IsExecutable(string path)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists(path))
        {
            return false;
        }
        var flags = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        try
        {
            return (File.GetUnixFileMode(path) & flags) != 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private IEnumerable<string> SearchPath()
    {
        foreach (var folder in (env.Variable("PATH") ?? "").Split(':').Where(env.IsAbsolute))
        {
            yield return folder;
        }
        yield return env.Combine(env.Home, ".local", "bin");
        yield return env.Combine(env.Variable("BUN_INSTALL") ?? env.Combine(env.Home, ".bun"), "bin");
        if (env.Variable("NVM_BIN") is { } nvmBin && env.IsAbsolute(nvmBin))
        {
            yield return nvmBin;
        }

        var xdgData = env.Variable("XDG_DATA_HOME") ?? env.Combine(env.Home, ".local", "share");
        foreach (var root in new[] { env.Variable("NVM_DIR"), env.Combine(env.Home, ".nvm"), env.Combine(xdgData, "nvm") })
        {
            if (root is null)
            {
                continue;
            }
            foreach (var versions in new[] { env.Combine(root, "versions", "node"), root })
            {
                if (!Directory.Exists(versions))
                {
                    continue;
                }
                foreach (var folder in Directory.EnumerateDirectories(versions, "v*")
                    .OrderByDescending(path => Version.TryParse(Path.GetFileName(path).AsSpan(1), out var version) ? version : null))
                {
                    yield return env.Combine(folder, "bin");
                }
            }
        }
        yield return "/usr/local/bin";
        yield return "/usr/bin";
        yield return "/bin";
    }
}
