using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AgentKeel.Core.Launch;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Run;

/// <summary>
/// Starts the real stdio server with the merged environment. stdin, stdout and stderr are not redirected,
/// so the child talks to the agent directly; keel-run only waits and forwards the exit code.
/// </summary>
internal static partial class StdioLauncher
{
    private const int CommandNotFound = 127;

    public static int Run(McpServer server)
    {
        if (string.IsNullOrWhiteSpace(server.Command))
        {
            Console.Error.WriteLine($"keel-run: server '{server.Name}' has no command.");
            return 1;
        }

        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry pair in Environment.GetEnvironmentVariables())
        {
            environment[(string)pair.Key] = pair.Value as string;
        }
        foreach (var (key, value) in server.Env)
        {
            environment[key] = value;
        }

        var windows = OperatingSystem.IsWindows();
        string? Variable(string name) => windows
            ? environment.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value
            : environment.GetValueOrDefault(name);
        var file = CommandLine.Resolve(server.Command, Variable("PATH"), Variable("PATHEXT"), windows, File.Exists) ?? server.Command;

        var start = new ProcessStartInfo { UseShellExecute = false };
        if (windows && CommandLine.IsBatchFile(file))
        {
            // CreateProcess cannot start batch files with arbitrary arguments safely; cmd.exe with escaping can.
            start.FileName = Variable("ComSpec") ?? "cmd.exe";
            start.Arguments = CommandLine.CmdArguments(file, server.Args);
        }
        else
        {
            start.FileName = file;
            foreach (var arg in server.Args)
            {
                start.ArgumentList.Add(arg);
            }
        }
        foreach (var (key, value) in server.Env)
        {
            start.Environment[key] = value;
        }

        Process child;
        try
        {
            child = Process.Start(start) ?? throw new Win32Exception();
        }
        catch (Win32Exception e)
        {
            Console.Error.WriteLine($"keel-run: cannot start '{server.Command}' for server '{server.Name}': {e.Message}");
            return CommandNotFound;
        }

        using (child)
        using (ForwardSignals(child))
        {
            child.WaitForExit();
            return child.ExitCode;
        }
    }

    /// <summary>
    /// Keeps keel-run alive until the child exits. Ctrl+C already reaches the whole process group; a SIGTERM or
    /// SIGHUP sent to keel-run alone is passed on so the server is not orphaned.
    /// </summary>
    private static Registrations ForwardSignals(Process child)
    {
        var registrations = new List<PosixSignalRegistration>
        {
            PosixSignalRegistration.Create(PosixSignal.SIGINT, context => context.Cancel = true),
            PosixSignalRegistration.Create(PosixSignal.SIGQUIT, context => context.Cancel = true),
        };
        if (!OperatingSystem.IsWindows())
        {
            registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => Forward(context, child, 15)));
            registrations.Add(PosixSignalRegistration.Create(PosixSignal.SIGHUP, context => Forward(context, child, 1)));
        }
        return new Registrations(registrations);
    }

    private static void Forward(PosixSignalContext context, Process child, int signal)
    {
        context.Cancel = true;
        if (!child.HasExited)
        {
            _ = Kill(child.Id, signal);
        }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int Kill(int pid, int signal);

    private sealed class Registrations(List<PosixSignalRegistration> items) : IDisposable
    {
        public void Dispose() => items.ForEach(r => r.Dispose());
    }
}
