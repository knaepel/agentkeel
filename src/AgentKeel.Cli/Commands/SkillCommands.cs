using AgentKeel.Core;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Skills;

namespace AgentKeel.Cli;

internal static class SkillCommands
{
    private const string Usage = """
        Usage: keel skills <command>
          check                                  validate every SKILL.md in the catalog
          plan                                   preview link changes
          apply                                  write the links
          matrix                                 every skill across the agents' skill folders
          new <scope> <name> <description>       create a skill folder with a valid SKILL.md
          move <name> <scope>                    move a skill to another scope
          delete <name>                          move a skill into the backups
          update [--apply] [--force]             compare skills taken from a repository with their source
        Links follow 'new', 'move' and 'delete' on the next 'keel skills apply'.
        """;

    public static int Run(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        var service = KeelService.Current();
        return args[0] switch
        {
            "check" => Check(Linker(service)),
            "plan" => Plan(Linker(service)),
            "apply" => Apply(Linker(service)),
            "matrix" => Matrix(Linker(service)),
            "new" when args.Length >= 4 => New(service, args[1], args[2], string.Join(' ', args[3..])),
            "move" when args.Length == 3 => Move(service, args[1], args[2]),
            "delete" when args.Length == 2 => Delete(service, args[1]),
            "update" => Update(service, args.Contains("--apply"), args.Contains("--force")),
            _ => UsageError(),
        };
    }

    private static SkillEditor Editor(KeelService service) =>
        new(Linker(service).Setup.SkillsDirectory, Path.Combine(service.Paths.BackupDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)));

    private static CatalogSkill Find(KeelService service, string name) =>
        Linker(service).Check().Skills.FirstOrDefault(s => s.Name == name)
            ?? throw new InvalidOperationException($"No valid skill named '{name}' in the catalog.");

    private static int New(KeelService service, string scope, string name, string description)
    {
        var folder = Editor(service).Create(scope, name, description);
        Console.WriteLine($"Created {Path.Combine(folder, SkillCatalog.SkillFile)}. Run 'keel skills apply' to link it.");
        return 0;
    }

    private static int Move(KeelService service, string name, string scope)
    {
        var skill = Find(service, name);
        var folder = Editor(service).Move(name, skill.Scope, scope);
        Console.WriteLine($"Moved {name} to {folder}. Run 'keel skills apply' to relink it.");
        return 0;
    }

    private static int Delete(KeelService service, string name)
    {
        var skill = Find(service, name);
        var backup = Editor(service).Delete(name, skill.Scope);
        Console.WriteLine($"Moved {name} to {backup}. Run 'keel skills apply' to remove its links.");
        return 0;
    }

    private static int UsageError()
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static int Check(SkillLinker linker)
    {
        var result = linker.Check();
        foreach (var problem in result.Problems)
        {
            Console.WriteLine($"! {problem.Scope}/{problem.Name}: {problem.Message}");
        }
        Console.WriteLine($"{result.Skills.Count} valid skills, {result.HeldNames.Count} skipped.");
        return result.Problems.Count > 0 ? 1 : 0;
    }

    private static int Plan(SkillLinker linker)
    {
        var plan = linker.Plan();
        Print(plan, linker);
        return plan.Errors.Count > 0 ? 1 : 0;
    }

    private static int Apply(SkillLinker linker)
    {
        var plan = linker.Plan();
        Print(plan, linker);
        var result = linker.Apply(plan);
        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"error: {error}");
        }
        if (result.Written.Count > 0)
        {
            Console.WriteLine($"Applied {result.Written.Count} changes. Restart agent sessions (or /reload in pi) to see new skills.");
        }
        if (result.Backups.Count > 0)
        {
            Console.WriteLine($"Backups: {Path.GetDirectoryName(result.Backups[0])}");
        }
        return result.Errors.Count > 0 ? 1 : 0;
    }

    private static int Matrix(SkillLinker linker)
    {
        var columns = SkillMatrix.Columns(linker.Setup.Env, linker.Setup.DisabledAgents);
        var rows = linker.Matrix();
        var nameWidth = Math.Max(5, rows.Count == 0 ? 0 : rows.Max(r => r.Name.Length));
        var scopeWidth = Math.Max(5, rows.Count == 0 ? 0 : rows.Max(r => (r.Scope ?? string.Empty).Length));
        var widths = columns.Select(c => Math.Max(c.DisplayName.Length, 4)).ToList();

        Console.Write("Skill".PadRight(nameWidth) + "  " + "Scope".PadRight(scopeWidth));
        for (var i = 0; i < columns.Count; i++)
        {
            Console.Write("  " + columns[i].DisplayName.PadRight(widths[i]));
        }
        Console.WriteLine();
        foreach (var row in rows)
        {
            Console.Write(row.Name.PadRight(nameWidth) + "  " + (row.Scope ?? "?").PadRight(scopeWidth));
            for (var i = 0; i < row.Cells.Count; i++)
            {
                Console.Write("  " + SkillMatrix.Symbol(row.Cells[i]).PadRight(widths[i]));
            }
            Console.WriteLine();
        }
        Console.WriteLine();
        Console.WriteLine("✓ linked to the catalog  copy real folder  ≠ other link  – missing  ? not in the catalog");
        return 0;
    }

    private static int Update(KeelService service, bool apply, bool force)
    {
        var linker = Linker(service);
        var skills = linker.Check().Skills.Select(s => (s.Name, s.Scope, s.Path)).ToList();
        using var http = IntakeResolver.CreateHttpClient();
        var resolver = new IntakeResolver(http, service.Env.Combine(service.Paths.StateDirectory, "intake"));
        var updates = resolver.CheckUpdatesAsync(skills, CancellationToken.None).GetAwaiter().GetResult();
        if (updates.Count == 0)
        {
            Console.WriteLine("No catalog skill remembers a source. Skills added with 'keel add' do.");
            return 0;
        }
        var backups = service.Env.Combine(service.Paths.BackupDirectory, "skills-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var update in updates)
        {
            var label = $"{update.Scope}/{update.Name}";
            switch (update.State)
            {
                case SkillUpdateState.UpToDate:
                    Console.WriteLine($"✓ {label} is up to date");
                    break;
                case SkillUpdateState.Failed:
                    Console.WriteLine($"! {label}: {update.Message}");
                    break;
                default:
                    var local = update.State == SkillUpdateState.LocallyModified;
                    Console.WriteLine($"~ {label}: new version {update.NewOrigin?.Describe() ?? string.Empty}" + (local ? " (changed in the catalog too)" : string.Empty));
                    foreach (var change in update.Changes)
                    {
                        Console.WriteLine("    " + change);
                    }
                    if (apply && update.Incoming is not null && update.NewOrigin is not null && (!local || force))
                    {
                        SkillImport.Replace(update.Folder, update.Incoming, update.NewOrigin, backups);
                        Console.WriteLine($"  updated; the previous version is in {backups}");
                    }
                    else if (apply && local)
                    {
                        Console.WriteLine("  kept: edited in the catalog. Use --force to replace it anyway.");
                    }
                    break;
            }
        }
        if (!apply && updates.Any(u => u.State is SkillUpdateState.Changed or SkillUpdateState.LocallyModified && u.Changes.Count > 0))
        {
            Console.WriteLine("Run 'keel skills update --apply' to take the new versions.");
        }
        return 0;
    }

    internal static SkillLinker Linker(KeelService service)
    {
        if (service.Settings.CatalogPath is not { } catalog)
        {
            throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");
        }
        return new SkillLinker(service.Env, service.Paths, catalog, service.Settings.Workspaces, service.Settings.DisabledAgents);
    }

    private static void Print(SkillPlan plan, SkillLinker linker)
    {
        foreach (var warning in plan.Warnings)
        {
            Console.WriteLine($"warning: {warning}");
        }
        foreach (var error in plan.Errors)
        {
            Console.Error.WriteLine($"error: {error}");
        }
        foreach (var action in plan.Actions)
        {
            var label = action.Kind switch
            {
                SkillActionKind.CreateLink => "+ link   ",
                SkillActionKind.ReplaceLink => "~ relink ",
                SkillActionKind.ReplaceCopy => "~ backup and link",
                SkillActionKind.RemoveCopy => "- backup and remove",
                SkillActionKind.RemoveLink => "- unlink ",
                _ => "~ write  ",
            };
            Console.WriteLine($"{label} {action.Path}" + (action.Target is null ? string.Empty : $" → {action.Target}"));
        }
        Console.WriteLine(plan.HasChanges ? $"{plan.Actions.Count} pending changes." : "Skills are up to date.");
        if (plan.Actions.Any(a => a.Kind is SkillActionKind.ReplaceCopy or SkillActionKind.RemoveCopy))
        {
            Console.WriteLine("Copies of catalog skills are backed up and replaced; the catalog version wins, files are not merged.");
        }
    }
}
