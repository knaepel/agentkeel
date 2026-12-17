using System.Diagnostics;
using AgentKeel.Core;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;

namespace AgentKeel.Cli;

/// <summary>
/// <c>keel add &lt;anything&gt;</c>: put <c>keel add</c> in front of a README's install command, or pass a snippet,
/// link, URL, package, repository or skill source. Without arguments it reads stdin or the clipboard.
/// </summary>
internal static class AddCommand
{
    public const string Usage =
        "Usage: keel add [--scope <scope>] [--name <name>] [--yes] [--no-test] [--] <command, snippet, link, URL, package or repository>\n" +
        "       keel add [--source registry|docker|skills|curated] [--pick <n>] --search <words>\n" +
        "Without arguments, keel add reads stdin or the clipboard.";

    private sealed record Options(string? Scope, string? Name, bool Yes, bool Test, IReadOnlyList<LibrarySource> Sources, int? Pick);

    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        var store = service.Catalog ?? throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");
        var (options, rest, search) = Parse(args);
        var work = service.Env.Combine(service.Paths.StateDirectory, "intake");
        using var http = IntakeResolver.CreateHttpClient();
        var resolver = new IntakeResolver(http, work);

        if (search is not null)
        {
            var library = new Library(http, service.Env.Combine(service.Paths.StateDirectory, "library"));
            return Search(service, store, resolver, library, search, options);
        }

        var text = rest.Length > 0 ? Join(rest) : ReadInput();
        if (string.IsNullOrWhiteSpace(text))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var recognition = Recognizer.Recognize(text);
        if (recognition.IsEmpty)
        {
            Console.Error.WriteLine("keel: nothing recognised. Paste an install command, a JSON or TOML snippet, an install link, a URL, a package or a repository.");
            return 1;
        }
        Console.WriteLine($"Recognised: {recognition.Label}");
        return Handle(service, store, resolver, recognition, options);
    }

    private static int Handle(KeelService service, CatalogStore store, IntakeResolver resolver, Recognition recognition, Options options)
    {
        var drafts = recognition.Servers;
        SkillSet? skills = null;
        if (recognition.Source is { } source)
        {
            Console.WriteLine($"Looking up {source.Value} …");
            var resolution = resolver.ResolveAsync(source, ExistingSkills(service), CancellationToken.None).GetAwaiter().GetResult();
            if (resolution.IsEmpty)
            {
                Console.Error.WriteLine("keel: " + (resolution.Message ?? "nothing found."));
                resolution.Skills?.Clean();
                return 1;
            }
            drafts = resolution.Servers;
            skills = resolution.Skills;
        }

        try
        {
            var code = 0;
            if (skills is { Skills.Count: > 0 })
            {
                code = AddSkills(service, skills, options);
            }
            if (drafts.Count > 0)
            {
                code = Math.Max(code, AddServer(service, store, resolver, Pick(drafts, options), options));
            }
            return code;
        }
        finally
        {
            skills?.Clean();
        }
    }

    private static int Search(KeelService service, CatalogStore store, IntakeResolver resolver, Library library, string words, Options options)
    {
        var result = library.SearchAsync(words, options.Sources, CancellationToken.None).GetAwaiter().GetResult();
        foreach (var source in result.Failed)
        {
            Console.Error.WriteLine($"keel: {LibraryCommand.Label(source)} could not be reached.");
        }
        var hits = result.Hits.Take(40).ToList();
        if (hits.Count == 0)
        {
            Console.WriteLine("Nothing found in the library.");
            return 1;
        }
        LibraryCommand.Print(hits);
        var choice = options.Pick?.ToString(System.Globalization.CultureInfo.InvariantCulture)
            ?? (Console.IsInputRedirected ? string.Empty : Ask("Add which (number, Enter to stop)", string.Empty));
        if (!int.TryParse(choice, out var n) || n < 1 || n > hits.Count)
        {
            return options.Pick is null ? 0 : 2;
        }
        Console.WriteLine($"Adding {hits[n - 1].Title} from {LibraryCommand.Label(hits[n - 1].Source)}");
        return Handle(service, store, resolver, hits[n - 1].ToRecognition(), options);
    }

    private static ServerDraft Pick(IReadOnlyList<ServerDraft> drafts, Options options)
    {
        if (drafts.Count == 1 || options.Yes || Console.IsInputRedirected)
        {
            return drafts[0];
        }
        Console.WriteLine("Found several ways to set it up:");
        for (var i = 0; i < drafts.Count; i++)
        {
            Console.WriteLine($"{i + 1,3}  {drafts[i].Server.Name}  {Summary(drafts[i].Server)}");
        }
        var choice = Ask("Use which", "1");
        return int.TryParse(choice, out var n) && n >= 1 && n <= drafts.Count ? drafts[n - 1] : drafts[0];
    }

    private static int AddServer(KeelService service, CatalogStore store, IntakeResolver resolver, ServerDraft draft, Options options)
    {
        draft = Enrich(resolver, draft);
        if (draft.Server.Transport != McpTransport.Stdio && draft.Missing.All(m => m.Kind != SlotKind.Url))
        {
            var probe = RemoteProbe.ProbeAsync(draft, null, CancellationToken.None).GetAwaiter().GetResult();
            draft = RemoteProbe.Apply(draft, probe);
            Console.WriteLine("  Sign-in    " + probe.Outcome switch
            {
                ProbeOutcome.OAuth => "OAuth, each agent signs in itself",
                ProbeOutcome.NeedsToken => "token in a header",
                ProbeOutcome.Works => "none needed",
                _ => "unknown (" + (probe.Check.Error ?? "no answer") + ")",
            });
        }

        var catalog = store.Load();
        var taken = catalog.Servers.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var name = options.Name ?? (options.Yes ? draft.Server.Name : Ask("  Name      ", draft.Server.Name));
        name = ServerNames.Clean(name);
        var previous = catalog.Servers.FirstOrDefault(s => s.Name == name);
        if (previous is not null && !options.Yes && !Confirm($"  {name} exists in scope {previous.Scope}. Replace it?"))
        {
            name = ServerNames.Unique(name, taken);
            previous = null;
            Console.WriteLine($"  Name       {name}");
        }
        var scope = options.Scope ?? (store.Scopes().Count > 1 && !options.Yes ? Ask("  Scope     ", previous?.Scope ?? CatalogServer.GlobalScope) : CatalogServer.GlobalScope);

        var vault = VaultService.For(service);
        SecretSink? sink = vault is { IsUnlocked: true } ? vault.Sink() : null;
        if (sink is null && draft.Missing.Any(m => m.Secret && !m.Optional))
        {
            Console.Error.WriteLine("keel: this server needs a secret and the vault is locked. Run 'keel vault unlock' (or 'keel vault init') first.");
            return 1;
        }

        var values = new List<string?>();
        foreach (var missing in draft.Missing)
        {
            var label = $"  {missing.Name}" + (missing.Description is { } d ? $" ({d})" : string.Empty);
            if (missing.Optional)
            {
                label += $" [Enter keeps {missing.Found}]";
            }
            var value = missing.Secret ? VaultCommands.ReadSecret(label + ": ") : Ask(label, string.Empty);
            values.Add(value.Length == 0 ? null : value);
        }
        if (Drafts.StillMissing(draft, values) is { Count: > 0 } open)
        {
            Console.Error.WriteLine($"keel: still missing: {string.Join(", ", open.Select(m => m.Name))}");
            return 1;
        }

        var server = Drafts.Complete(draft, name, values, sink);
        foreach (var target in Targets.For(service, server, KeelService.Scan()))
        {
            if (!target.Supported)
            {
                Console.WriteLine($"  {target.Name}: " + (target.Note == "connectors" ? "only through its Connectors" : "cannot run this server"));
            }
            else if (target.Note is { } note)
            {
                Console.WriteLine($"  {target.Name}: afterwards {note}");
            }
        }

        if (options.Test && !(draft.Server.Transport != McpTransport.Stdio && server.UsesOAuth))
        {
            var check = McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(45), CancellationToken.None, vault is { IsUnlocked: true } v ? v.Resolve : null)
                .GetAwaiter().GetResult();
            Console.WriteLine(check.Ok
                ? $"✓ Test: works, {check.ToolCount} tools, about {check.ToolTokens} tokens"
                : $"! Test: {check.Status} {check.Error}");
        }

        var entry = (previous ?? new CatalogServer { Server = server }) with { Server = server, Scope = scope };
        store.Save(entry, previous);
        Console.WriteLine($"✓ {Path.GetRelativePath(store.Root, store.PathOf(entry))} written. Next: keel sync");
        return 0;
    }

    private static ServerDraft Enrich(IntakeResolver resolver, ServerDraft draft)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var enriched = resolver.Registry.EnrichAsync(draft, cts.Token).GetAwaiter().GetResult();
            if (enriched.Notes.LastOrDefault(n => n.StartsWith("registry:", StringComparison.Ordinal) && n.Contains('/', StringComparison.Ordinal)) is { } note
                && !draft.Notes.Contains(note))
            {
                Console.WriteLine($"  Registry   {note["registry:".Length..]}");
            }
            return enriched;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            return draft;
        }
    }

    private static int AddSkills(KeelService service, SkillSet set, Options options)
    {
        if (set.Origin is { } origin)
        {
            Console.WriteLine($"Source: {origin.Describe()}");
        }
        var skills = set.Skills;
        for (var i = 0; i < skills.Count; i++)
        {
            var s = skills[i];
            var mark = s.Preselected ? "*" : " ";
            var note = s.Problem ?? (s.ExistingScope is { } scope ? $"exists in {scope}, taking it replaces that one" : s.Description);
            if (note is { Length: > 90 })
            {
                note = note[..89] + "…";
            }
            Console.WriteLine($"{i + 1,3}{mark} {s.Name}  {note}");
        }
        var preselected = skills.Select((s, i) => (s, i)).Where(x => x.s.Preselected).Select(x => x.i + 1).ToList();
        var answer = options.Yes || Console.IsInputRedirected
            ? string.Join(',', preselected)
            : Ask("Take which (numbers, 'all', Enter for the marked ones)", string.Join(',', preselected));
        var chosen = answer.Trim() == "all"
            ? skills.Where(s => s.CanTake).ToList()
            : answer.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)
                .Select(a => int.TryParse(a, out var n) && n >= 1 && n <= skills.Count ? skills[n - 1] : null)
                .OfType<SkillCandidate>()
                .Where(s => s.CanTake)
                .ToList();
        if (chosen.Count == 0)
        {
            Console.WriteLine("No skill taken.");
            return 0;
        }

        var linker = SkillCommands.Linker(service);
        var scopeName = options.Scope ?? (options.Yes || Console.IsInputRedirected ? CatalogServer.GlobalScope : Ask("Scope", CatalogServer.GlobalScope));
        if (!AgentKeel.Core.Skills.SkillEditor.IsValidScope(scopeName))
        {
            throw new InvalidOperationException($"'{scopeName}' cannot be a scope: it becomes a folder name.");
        }
        var backups = service.Env.Combine(service.Paths.BackupDirectory, "skills-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var skill in chosen)
        {
            SkillImport.Install(skill, linker.Setup.SkillsDirectory, scopeName, set.Origin, backups);
            Console.WriteLine($"✓ skills/{scopeName}/{skill.Name}");
        }
        var result = linker.Apply(linker.Plan());
        Console.WriteLine(result.Errors.Count == 0
            ? $"Linked ({result.Written.Count} changes). Restart agent sessions to see new skills."
            : "Link errors: " + string.Join("; ", result.Errors));
        return result.Errors.Count == 0 ? 0 : 1;
    }

    private static Dictionary<string, string> ExistingSkills(KeelService service) =>
        service.Settings.CatalogPath is { } catalog
            ? Core.Skills.SkillCatalog.Load(Path.Combine(catalog, "skills")).Skills.ToDictionary(s => s.Name, s => s.Scope, StringComparer.Ordinal)
            : [];

    private static (Options Options, string[] Words, string? Search) Parse(string[] args)
    {
        string? scope = null, name = null, search = null;
        bool yes = false, test = true;
        int? pick = null;
        var sources = new List<LibrarySource>();
        var i = 0;
        for (; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--scope" when i + 1 < args.Length:
                    scope = args[++i];
                    continue;
                case "--name" when i + 1 < args.Length:
                    name = args[++i];
                    continue;
                case "--yes" or "-y":
                    yes = true;
                    continue;
                case "--no-test":
                    test = false;
                    continue;
                case "--pick" when i + 1 < args.Length && int.TryParse(args[i + 1], out var number):
                    pick = number;
                    i++;
                    continue;
                case "--source" when i + 1 < args.Length:
                    foreach (var part in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        sources.Add(LibraryCommand.ParseSource(part));
                    }
                    continue;
                case "--search":
                    search = string.Join(' ', args.Skip(i + 1));
                    i = args.Length;
                    break;
                case "--":
                    i++;
                    break;
            }
            break;
        }
        return (new Options(scope, name, yes, test, sources, pick), args[Math.Min(i, args.Length)..], search);
    }

    /// <summary>Puts the words back together the way the shell split them, quoting where needed.</summary>
    private static string Join(string[] words) =>
        words.Length == 1 ? words[0] : string.Join(' ', words.Select(w => w.Length == 0 || w.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'' or '\\' or '$') ? "'" + w.Replace("'", "'\\''", StringComparison.Ordinal) + "'" : w));

    private static string ReadInput()
    {
        if (Console.IsInputRedirected)
        {
            return Console.In.ReadToEnd();
        }
        var clipboard = Clipboard();
        if (!string.IsNullOrWhiteSpace(clipboard))
        {
            Console.WriteLine("(from the clipboard)");
        }
        return clipboard ?? string.Empty;
    }

    /// <summary>The clipboard through the platform's own tool, if one is installed.</summary>
    private static string? Clipboard()
    {
        (string File, string Args)[] tools = OperatingSystem.IsWindows() ? [("powershell", "-NoProfile -Command Get-Clipboard -Raw")]
            : OperatingSystem.IsMacOS() ? [("pbpaste", string.Empty)]
            : [("wl-paste", "--no-newline"), ("xclip", "-selection clipboard -o"), ("xsel", "--clipboard --output")];
        foreach (var (file, arguments) in tools)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
                if (process is null)
                {
                    continue;
                }
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(3000);
                if (process.ExitCode == 0)
                {
                    return output;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // tool not installed; try the next one
            }
        }
        return null;
    }

    private static string Ask(string label, string fallback)
    {
        if (Console.IsInputRedirected)
        {
            return fallback;
        }
        Console.Write(fallback.Length > 0 ? $"{label} [{fallback}]: " : $"{label}: ");
        var line = Console.ReadLine()?.Trim();
        return string.IsNullOrEmpty(line) ? fallback : line;
    }

    private static bool Confirm(string question) =>
        !Console.IsInputRedirected && Ask(question + " (y/N)", "n").StartsWith('y');

    private static string Summary(McpServer s) => s.Transport == McpTransport.Stdio
        ? $"{s.Command} {string.Join(' ', s.Args)}"
        : $"{s.Transport.ToString().ToUpperInvariant()} {s.Url}";
}
