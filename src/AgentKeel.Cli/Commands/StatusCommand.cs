using AgentKeel.Core;

namespace AgentKeel.Cli;

internal static class StatusCommand
{
    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        var snapshots = KeelService.Scan();
        var width = snapshots.Max(s => s.Agent.DisplayName.Length);
        foreach (var s in snapshots)
        {
            var state = s.Error is not null ? "error  " : s.Detected.ConfigExists ? "found  " : s.Detected.Installed ? "ready  " : "missing";
            var count = s.Detected.ConfigExists && s.Error is null ? $"{s.Servers.Count,3} servers" : "           ";
            Console.WriteLine($"{s.Agent.DisplayName.PadRight(width)}  {state}  {count}  {s.Detected.ConfigPath}");
            if (s.Error is not null)
            {
                Console.WriteLine($"{"".PadRight(width)}  {s.Error}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Catalog:  {service.Settings.CatalogPath ?? "not set (keel init <folder>)"}");
        Console.WriteLine($"keel-run: {service.KeelRunPath() ?? "not found"}");
        Console.WriteLine($"Settings: {service.Paths.SettingsFile}");
        return 0;
    }
}
