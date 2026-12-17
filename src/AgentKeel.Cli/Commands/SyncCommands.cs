using AgentKeel.Core;
using AgentKeel.Core.Sync;

namespace AgentKeel.Cli;

internal static class SyncCommands
{
    public static int Plan(string[] args)
    {
        var service = KeelService.Current();
        var plans = service.Plan(KeelService.Scan(), RequireCatalog(service), args.Contains("--force"));
        Print(plans);
        return 0;
    }

    /// <summary>With <c>--check</c>: exit code 1 when anything would change or conflicts, writes nothing.</summary>
    public static int Sync(string[] args)
    {
        var service = KeelService.Current();
        var catalog = RequireCatalog(service);
        var force = args.Contains("--force");
        var plans = service.Plan(KeelService.Scan(), catalog, force);
        Print(plans);

        if (args.Contains("--check"))
        {
            return plans.Any(p => p.HasChanges || p.Conflicts.Count > 0 || p.Error is not null) ? 1 : 0;
        }

        var result = service.Apply(plans, catalog, force);
        foreach (var path in result.Written)
        {
            Console.WriteLine($"wrote {path}");
        }
        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"error: {error}");
        }
        if (result.Backups.Count > 0)
        {
            Console.WriteLine($"Backups: {Path.GetDirectoryName(result.Backups[0])}");
        }
        return result.Errors.Count > 0 ? 1 : 0;
    }

    internal static void Print(IReadOnlyList<AgentPlan> plans)
    {
        foreach (var plan in plans)
        {
            var label = plan.Target.Contains('@', StringComparison.Ordinal) ? $"{plan.Agent.DisplayName} ({plan.Path})" : plan.Agent.DisplayName;
            if (plan.Error is not null)
            {
                Console.WriteLine($"{label}: error: {plan.Error}");
                continue;
            }
            if (plan.Changes.Count == 0 && plan.Conflicts.Count == 0 && plan.Skipped.Count == 0)
            {
                Console.WriteLine($"{label}: up to date");
                continue;
            }
            Console.WriteLine($"{label}:");
            foreach (var change in plan.Changes)
            {
                var mark = change.Kind switch { ChangeKind.Add => "+", ChangeKind.Remove => "-", _ => "~" };
                Console.WriteLine($"  {mark} {change.Name}");
                if (change.Kind == ChangeKind.Update)
                {
                    foreach (var line in ServerDiff.Describe(change.Before!, change.After!))
                    {
                        Console.WriteLine($"      {line}");
                    }
                }
            }
            foreach (var conflict in plan.Conflicts)
            {
                Console.WriteLine($"  ! {conflict.Name}: {conflict.Reason} (keel adopt {plan.Agent.Id} {conflict.Name}, or sync --force)");
            }
            foreach (var skipped in plan.Skipped)
            {
                Console.WriteLine($"  · skipped {skipped}");
            }
        }
    }

    private static AgentKeel.Core.Catalog.CatalogLoadResult RequireCatalog(KeelService service)
    {
        if (service.Catalog is null)
        {
            throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");
        }
        return service.LoadCatalog();
    }
}
