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
            if (KnownAgents.All.FirstOrDefault(a => a.Id == id) is not { } chosen)
            {
                Console.Error.WriteLine($"keel: unknown client '{id}'. Known: {string.Join(", ", KnownAgents.All.Select(a => a.Id))}.");
                return 2;
            }
            service.SetSyncs(chosen, args[0] == "enable");
            Console.WriteLine(args[0] == "enable"
                ? $"{id} takes part in sync now."
                : $"{id} is no longer synced. What is in its files stays as it is.");
            return 0;
        }

        var env = HostEnvironment.Current();
        var width = KnownAgents.All.Max(a => a.DisplayName.Length);
        foreach (var agent in KnownAgents.All)
        {
            var candidates = agent.McpConfigCandidates(env);
            var existing = candidates.FirstOrDefault(File.Exists);
            var kind = !service.Syncs(agent) ? (agent.Core ? "off   " : "shown ") : agent.Core ? "core  " : "synced";
            var state = existing is null ? "missing" : "found  ";
            Console.WriteLine($"{agent.DisplayName.PadRight(width)}  {kind}  {state}  {existing ?? candidates[0]}");
        }

        Console.WriteLine();
        Console.WriteLine("Core agents take part in sync until 'keel clients disable <id>'. Further clients are shown once installed and synced after 'keel clients enable <id>'.");
        return 0;
    }
}
