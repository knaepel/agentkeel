using AgentKeel.Core;
using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;

namespace AgentKeel.Cli;

internal static class ClientsCommand
{
    /// <summary>Every client AgentKeel knows, installed or not, with the file it reads.</summary>
    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        if (args is ["enable" or "disable", var id])
        {
            if (KnownAgents.All.FirstOrDefault(a => a.Id == id && !a.Core) is null)
            {
                Console.Error.WriteLine($"keel: '{id}' is not a further client (see keel clients).");
                return 2;
            }
            var clients = service.Settings.Clients.Where(c => c != id).ToList();
            if (args[0] == "enable")
            {
                clients.Add(id);
            }
            service.SaveSettings(service.Settings with { Clients = clients });
            Console.WriteLine($"{id} {(args[0] == "enable" ? "takes part in sync now" : "is no longer synced")}.");
            return 0;
        }

        var env = HostEnvironment.Current();
        var width = KnownAgents.All.Max(a => a.DisplayName.Length);
        foreach (var agent in KnownAgents.All)
        {
            var candidates = agent.McpConfigCandidates(env);
            var existing = candidates.FirstOrDefault(File.Exists);
            var kind = agent.Core ? "core  " : service.Syncs(agent) ? "synced" : "shown ";
            var state = existing is null ? "missing" : "found  ";
            Console.WriteLine($"{agent.DisplayName.PadRight(width)}  {kind}  {state}  {existing ?? candidates[0]}");
        }

        Console.WriteLine();
        Console.WriteLine("Core agents always take part in sync. Further clients are shown once installed and synced after 'keel clients enable <id>'.");
        return 0;
    }
}
