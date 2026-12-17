using AgentKeel.Core;
using AgentKeel.Core.Matrix;

namespace AgentKeel.Cli;

internal static class MatrixCommand
{
    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        var all = args.Contains("--all");
        var snapshots = KeelService.Scan().Where(s => s.Detected.ConfigExists && (all || service.Syncs(s.Agent))).ToList();
        var catalog = service.LoadCatalog();
        var rows = service.Matrix(snapshots, catalog);
        var onlyDrift = args.Contains("--drift");

        var nameWidth = Math.Max(6, rows.Count == 0 ? 0 : rows.Max(r => r.Name.Length));
        var columns = snapshots.Select(s => s.Agent.ShortName).ToList();
        var widths = columns.Select(c => Math.Max(c.Length, 5)).ToList();

        Console.Write("Server".PadRight(nameWidth) + "  Cat ");
        for (var i = 0; i < columns.Count; i++)
        {
            Console.Write("  " + columns[i].PadRight(widths[i]));
        }
        Console.WriteLine();

        foreach (var row in rows.Where(r => !onlyDrift || r.HasDrift))
        {
            Console.Write(row.Name.PadRight(nameWidth) + (row.InCatalog ? "  ●   " : "      "));
            for (var i = 0; i < row.Cells.Count; i++)
            {
                Console.Write("  " + McpMatrix.Symbol(row.Cells[i].State).PadRight(widths[i]));
            }
            Console.WriteLine();
        }

        Console.WriteLine();
        Console.WriteLine("✓ matches  ≠ differs  – missing  off disabled  n/a not possible  · kept away  proj only in the projects of its group  ● in catalog");
        var drift = rows.Count(r => r.HasDrift);
        Console.WriteLine($"{rows.Count} servers, {drift} with drift.");
        foreach (var error in catalog.Errors)
        {
            Console.Error.WriteLine($"catalog: {error}");
        }
        foreach (var conflict in catalog.ConflictCopies)
        {
            Console.Error.WriteLine($"catalog: sync conflict copy {conflict}");
        }
        return 0;
    }
}
