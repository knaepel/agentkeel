using AgentKeel.Core;
using AgentKeel.Core.Uninstall;

namespace AgentKeel.Cli;

/// <summary>
/// <c>keel uninstall</c>: takes AgentKeel off this machine. The catalog stays, and so does the program
/// file itself, which a running program cannot remove on every platform.
/// </summary>
internal static class UninstallCommand
{
    public const string Usage =
        "Usage: keel uninstall [--yes] [--purge]\n" +
        "  Removes AgentKeel's servers, skill links and note from the agents on this machine, the vault key,\n" +
        "  the desktop entries and AgentKeel's own settings. The catalog folder stays.\n" +
        "  --yes     do not ask\n" +
        "  --purge   also delete the backups of your agent files";

    public static int Run(string[] args)
    {
        if (args.Except(["--yes", "-y", "--purge"]).Any())
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        var service = KeelService.Current();
        if (!args.Contains("--yes") && !args.Contains("-y"))
        {
            if (Console.IsInputRedirected)
            {
                throw new InvalidOperationException("Nothing was removed: pass --yes to uninstall without a question.");
            }
            Console.Error.WriteLine(
                "This takes AgentKeel's servers, skill links and note out of every agent on this machine and removes\n" +
                "the vault key and AgentKeel's settings. Servers that start through keel-run stop working in the agents.\n" +
                "The catalog folder stays.");
            Console.Error.Write("Remove AgentKeel from this machine? [y/N] ");
            if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes"))
            {
                Console.Error.WriteLine("Nothing was removed.");
                return 1;
            }
        }

        var result = Uninstaller.Run(service, KeelService.Scan(), keepBackups: !args.Contains("--purge"));
        foreach (var path in result.Changed)
        {
            Console.WriteLine($"~ {path}");
        }
        foreach (var path in result.Removed)
        {
            Console.WriteLine($"- {path}");
        }
        foreach (var line in result.Left)
        {
            Console.WriteLine($"· {line}");
        }
        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"! {error}");
        }
        Console.WriteLine("· Delete the AgentKeel program itself (the AppImage, the app or its folder) to finish.");
        return result.Errors.Count == 0 ? 0 : 1;
    }
}
