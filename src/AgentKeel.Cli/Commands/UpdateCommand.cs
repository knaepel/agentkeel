using AgentKeel.Core;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Updates;

namespace AgentKeel.Cli;

/// <summary>
/// <c>keel update</c>: asks GitHub for a newer AgentKeel and prints what changed since this version.
/// It only reports; installing the new version is up to the user.
/// </summary>
internal static class UpdateCommand
{
    public const string Usage =
        "Usage: keel update            show whether a newer AgentKeel is released, and what changed\n" +
        "       keel update --check    the same, and exit 1 when a newer version exists\n" +
        "       keel update on|off     let the app look for a newer version once a day, or not";

    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        switch (args)
        {
            case ["on" or "off"]:
                service.SaveSettings(service.Settings with { CheckUpdates = args[0] == "on" });
                Console.WriteLine(args[0] == "on" ? "The app looks for a newer version once a day." : "The app no longer looks for a newer version.");
                return 0;
            case [] or ["--check"]:
                return Check(service, exitCode: args.Length == 1);
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private static int Check(KeelService service, bool exitCode)
    {
        using var http = IntakeResolver.CreateHttpClient();
        var checker = new UpdateChecker(http, service.Paths.UpdateCheckFile);
        var check = checker.CheckAsync(AppVersion.Current, DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
        if (check.Error is { } error)
        {
            Console.Error.WriteLine($"keel: could not ask GitHub for releases: {error}");
            return 2;
        }

        var installed = AppVersion.IsDevelopmentBuild ? "a build from source" : $"version {AppVersion.Current}";
        if (check.Update is not { } update)
        {
            Console.WriteLine($"This is {installed}. No newer release.");
            return 0;
        }
        Console.WriteLine($"AgentKeel {update.Latest} is released. This is {installed}.");
        foreach (var note in update.Notes)
        {
            Console.WriteLine();
            Console.WriteLine($"## {note.Version}");
            Console.WriteLine(note.Notes.Length > 0 ? note.Notes : "No release notes.");
        }
        Console.WriteLine();
        Console.WriteLine($"Download: {update.Url}");
        return exitCode ? 1 : 0;
    }
}
