using System.Collections.ObjectModel;
using AgentKeel.Core;
using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>Something that needs the user: a sentence and, where possible, the button that fixes it.</summary>
public sealed record Issue(string Text, bool IsWarning, string? ActionText = null, Action? Action = null)
{
    public bool HasAction => ActionText is not null;

    public string Mark => IsWarning ? "!" : "i";

    public Avalonia.Media.IBrush MarkBackground => Tones.Background(IsWarning ? Tone.Warn : Tone.Info);

    public Avalonia.Media.IBrush MarkForeground => Tones.Foreground(IsWarning ? Tone.Warn : Tone.Info);
}

/// <summary>A button on a first-start step.</summary>
public sealed record SetupAction(string Text, Action Run, bool IsAccent = false);

/// <summary>One first-start step as the Overview shows it.</summary>
public sealed record SetupCard(int Number, string Title, string Text, SetupStepState State, IReadOnlyList<SetupAction> Actions)
{
    public string Mark => Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsDone => State == SetupStepState.Done;

    public bool IsCurrent => State == SetupStepState.Current;

    public bool IsWaiting => State == SetupStepState.Waiting;

    public double Opacity => IsWaiting ? 0.6 : 1;
}

/// <summary>Start page: first-time setup without a catalog, otherwise the state and everything that needs attention.</summary>
public sealed partial class OverviewViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private bool _hasCatalog;
    [ObservableProperty] private string _catalogPath = string.Empty;
    [ObservableProperty] private string _catalogDisplay = string.Empty;
    [ObservableProperty] private string _catalogSummary = string.Empty;
    [ObservableProperty] private string _vaultState = string.Empty;
    [ObservableProperty] private bool _testing;
    [ObservableProperty] private string? _preferAgent;
    [ObservableProperty] private bool _imported;
    [ObservableProperty] private bool _showSetup = true;

    // Skipping a step lasts for this run; "Hide these steps" ends the guide for good.
    private bool _vaultSkipped;
    private bool _importSkipped;

    public ObservableCollection<SetupCard> Setup { get; } = [];

    public ObservableCollection<Issue> Issues { get; } = [];

    public ObservableCollection<string> AgentNames { get; } = [];

    public bool HasIssues => Issues.Count > 0;

    public void Refresh()
    {
        HasCatalog = shell.HasCatalog;
        CatalogPath = shell.Service.Settings.CatalogPath ?? string.Empty;
        CatalogDisplay = Display.Tilde(CatalogPath, shell.Service.Env.Home);
        AgentNames.Clear();
        foreach (var s in shell.Snapshots)
        {
            AgentNames.Add(s.Agent.DisplayName);
        }
        RefreshSetup();
        if (!HasCatalog)
        {
            Issues.Clear();
            return;
        }
        Imported = shell.Catalog.Servers.Count > 0;
        var skills = shell.Linker?.Check();
        var groups = shell.Service.Catalog?.Scopes().Count ?? 1;
        CatalogSummary = L.CatalogSummary(shell.Catalog.Servers.Count, skills?.Skills.Count ?? 0, groups);
        var vault = shell.Vault;
        VaultState = vault is not { Exists: true } ? L.VaultNone : IsUnlocked(vault) ? L.VaultUnlocked : L.VaultLocked;

        Issues.Clear();
        foreach (var issue in Collect())
        {
            Issues.Add(issue);
        }
        OnPropertyChanged(nameof(HasIssues));
    }

    /// <summary>Builds the first-start steps, or ends the guide once nothing is left to do.</summary>
    private void RefreshSetup()
    {
        Setup.Clear();
        var settings = shell.Service.Settings;
        if (HasCatalog && !settings.SetupPending)
        {
            ShowSetup = false;
            return;
        }
        var vault = HasCatalog ? shell.Vault : null;
        var unlocked = vault is { Exists: true } && IsUnlocked(vault);
        var agentServers = shell.Snapshots.SelectMany(s => s.Servers).Select(s => s.Name).Distinct(StringComparer.Ordinal).Count();
        var catalogServers = HasCatalog ? shell.Catalog.Servers.Count : 0;
        var steps = SetupGuide.Steps(new SetupFacts
        {
            HasCatalog = HasCatalog,
            VaultUnlocked = unlocked,
            VaultSkipped = _vaultSkipped,
            CatalogServers = catalogServers,
            AgentServers = agentServers,
            ImportSkipped = _importSkipped,
            Pending = shell.HasPending ? 1 : 0,
        });
        if (HasCatalog && SetupGuide.IsFinished(steps))
        {
            EndSetup();
            return;
        }
        ShowSetup = true;
        foreach (var step in steps)
        {
            Setup.Add(step.Kind switch
            {
                SetupStepKind.Catalog => new SetupCard(1, L.SetupStep1, HasCatalog ? CatalogDisplay : L.SetupStep1Text, step.State,
                    [new SetupAction(L.ChooseFolder, () => ChooseCatalogCommand.Execute(null), true)]),
                SetupStepKind.Vault => new SetupCard(2, L.SetupVault, VaultText(step.State, vault, unlocked), step.State,
                [
                    vault is { Exists: true }
                        ? new SetupAction(L.Unlock, shell.Secrets.AskUnlock, true)
                        : new SetupAction(L.CreateVault, shell.Secrets.AskCreate, true),
                    new SetupAction(L.SetupVaultSkip, () => Skip(ref _vaultSkipped)),
                ]),
                SetupStepKind.Import => new SetupCard(3, L.SetupStep2, ImportText(step.State, catalogServers, agentServers), step.State, ImportActions()),
                _ => new SetupCard(4, L.SetupApply, step.State == SetupStepState.Current ? L.SetupApplyText + " " + shell.PendingText : L.SetupApplyText, step.State,
                [
                    new SetupAction(L.Review, () => shell.ShowPage(shell.Changes)),
                    new SetupAction(L.ApplyNow, shell.Apply, true),
                ]),
            });
        }
    }

    private static string VaultText(SetupStepState state, VaultService? vault, bool unlocked) =>
        state == SetupStepState.Done ? (unlocked ? L.VaultUnlocked : L.SetupVaultSkipped)
        : vault is { Exists: true } ? L.SetupVaultLocked
        : L.SetupVaultText;

    private string ImportText(SetupStepState state, int catalogServers, int agentServers) =>
        state != SetupStepState.Done ? (agentServers > 0 ? L.SetupImportText(agentServers) : L.SetupStep2Preview)
        : catalogServers > 0 ? L.SetupImportDone(catalogServers)
        : _importSkipped ? L.SetupImportSkipped
        : L.SetupImportNothing;

    private List<SetupAction> ImportActions()
    {
        var actions = new List<SetupAction>
        {
            new(L.ImportKeep, () => Import("keep"), true),
            new(L.ImportEverywhere, () => Import("everywhere")),
        };
        if (AgentNames.Count > 1)
        {
            actions.Add(new SetupAction(L.ImportPreferOne, AskPreferred));
        }
        actions.Add(new SetupAction(L.SetupSkip, () => Skip(ref _importSkipped)));
        return actions;
    }

    private void AskPreferred() => shell.Ask(new DialogViewModel
    {
        Title = L.ImportPreferOne.TrimEnd('…'),
        Message = L.ImportPreferText,
        ConfirmText = null,
        Choices = AgentNames.Select(name => new DialogChoice(name, string.Empty, () =>
        {
            PreferAgent = name;
            Import("prefer");
        })).ToList(),
    });

    private void Skip(ref bool step)
    {
        step = true;
        shell.Refresh();
    }

    [RelayCommand]
    private void EndSetup()
    {
        ShowSetup = false;
        Setup.Clear();
        if (shell.Service.Settings.SetupPending)
        {
            shell.Service.SaveSettings(shell.Service.Settings with { SetupPending = false });
        }
    }

    [RelayCommand]
    private static void RunSetup(SetupAction action) => action.Run();

    public int CountIssues() => shell.HasCatalog ? Collect().Count(i => i.IsWarning) : 0;

    private List<Issue> Collect()
    {
        var issues = new List<Issue>();
        var service = shell.Service;

        if (shell.Update is { } update)
        {
            issues.Add(new Issue(L.UpdateAvailable(update.Latest), false, L.WhatsNew, shell.ShowUpdate));
        }

        foreach (var s in shell.AllSnapshots.Where(s => s.Error is not null))
        {
            issues.Add(new Issue(L.IssueAgentError(s.Agent.DisplayName, s.Error!), true, L.OpenFile, () => Launcher.Open(s.Detected.ConfigPath)));
        }
        foreach (var plan in shell.Plans)
        {
            foreach (var conflict in plan.Conflicts)
            {
                issues.Add(new Issue(L.IssueConflict(plan.Agent.DisplayName, conflict.Name, conflict.Kind), true, L.Resolve, () => shell.ShowPage(shell.Changes)));
            }
        }
        foreach (var error in shell.Catalog.Errors)
        {
            issues.Add(new Issue(L.IssueCatalogError(error), true));
        }
        foreach (var copy in shell.Catalog.ConflictCopies)
        {
            issues.Add(new Issue(L.IssueConflictCopy(copy), true, L.ShowInFolder, () => Launcher.Reveal(copy)));
        }
        if (shell.Linker?.Check() is { } skills)
        {
            foreach (var problem in skills.Problems.GroupBy(p => p.Name))
            {
                issues.Add(new Issue(L.IssueSkill(problem.Key, string.Join("; ", problem.Select(p => p.Message))), true, L.Show, () =>
                {
                    shell.ShowPage(shell.Skills);
                    shell.Skills.Select(problem.Key);
                }));
            }
        }

        var uses = SecretUsage.Uses(shell.Catalog.Servers);
        if (uses.Count > 0 && service.KeelRunPath() is null)
        {
            issues.Add(new Issue(L.IssueNoKeelRun, true, L.ChoosePath, () => shell.ShowPage(shell.Settings)));
        }
        if (shell.Vault is { Exists: true } vault)
        {
            if (!IsUnlocked(vault) && uses.Count > 0)
            {
                issues.Add(new Issue(L.IssueLocked(uses.Select(u => u.Server).Distinct().Count()), true, L.Unlock, shell.Secrets.AskUnlock));
            }
            else if (IsUnlocked(vault))
            {
                var stored = vault.List().ToHashSet(StringComparer.Ordinal);
                foreach (var missing in uses.Select(u => u.Reference).Distinct().Where(r => !stored.Contains(r)))
                {
                    issues.Add(new Issue(L.IssueSecretMissing(missing), true, L.Show, () => shell.ShowPage(shell.Secrets)));
                }
            }
        }

        foreach (var scope in shell.Catalog.Servers.Where(s => !s.IsGlobal).Select(s => s.Scope).Distinct()
                     .Where(scope => !service.Settings.Workspaces.ContainsKey(scope)))
        {
            issues.Add(new Issue(L.IssueNoGroupFolder(scope), true, L.ChooseFolder, () => shell.ShowPage(shell.Settings)));
        }

        foreach (var (name, result) in shell.TestResults.Where(r => !r.Value.Ok && r.Value.Status != DoctorStatus.NeedsAuth))
        {
            issues.Add(new Issue(L.IssueTestFailed(name, result.Error ?? result.Status.ToString()), true, L.Show, () =>
            {
                shell.ShowPage(shell.Servers);
                shell.Servers.Select(name, tab: 2);
            }));
        }

        var plain = SecretUsage.Plain(shell.Catalog.Servers).Select(p => p.Server).Distinct().Count();
        if (plain > 0)
        {
            issues.Add(shell.Vault is { Exists: true } v && IsUnlocked(v)
                ? new Issue(L.IssuePlain(plain), false, L.MoveToVault, shell.Secrets.Migrate)
                : new Issue(L.IssuePlain(plain), false, L.Show, () => shell.ShowPage(shell.Secrets)));
        }
        // While the catalog is empty the import card covers this; later, servers set up in an agent by hand show here.
        var onlyInAgents = shell.Catalog.Servers.Count == 0 ? 0
            : Core.Intake.Targets.Discover(shell.Snapshots, shell.Catalog, Core.Intake.Targets.LoadIgnored(service))
                .Select(d => d.Server.Name).Distinct(StringComparer.Ordinal).Count();
        if (onlyInAgents > 0)
        {
            issues.Add(new Issue(L.IssueOnlyInAgents(onlyInAgents), false, L.Show, () => shell.ShowPage(shell.Servers)));
        }
        foreach (var pair in DuplicateFinder.Find(shell.Catalog.Servers))
        {
            issues.Add(new Issue(L.IssueDuplicate(pair.First.Name, pair.Second.Name), false, L.Compare, () => shell.Servers.Compare(pair)));
        }
        return issues;
    }

    private static bool IsUnlocked(VaultService vault)
    {
        try
        {
            return vault.IsUnlocked;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    [RelayCommand]
    private static void RunIssue(Issue issue) => issue.Action?.Invoke();

    [RelayCommand]
    private void OpenCatalog() => Launcher.Open(CatalogPath);

    [RelayCommand]
    private async Task ChooseCatalog()
    {
        if (shell.PickFolder is null || await shell.PickFolder(L.SetupStep1) is not { } path)
        {
            return;
        }
        shell.Settings.UseCatalog(path);
    }

    [RelayCommand]
    private void Import(string mode)
    {
        if (!shell.HasCatalog)
        {
            return;
        }
        var vault = shell.Vault;
        if (vault is { Exists: true } && IsUnlocked(vault))
        {
            RunImport(mode, vault.Sink());
            return;
        }

        // The catalog folder syncs to other machines, so tokens never go there in plain text unasked.
        var plain = SecretUsage.Plain(shell.Snapshots.SelectMany(s => s.Servers).Select(s => new CatalogServer { Server = s }))
            .Select(p => p.Server).Distinct().Count();
        if (plain == 0)
        {
            RunImport(mode, null);
            return;
        }
        var exists = vault is { Exists: true };
        shell.Ask(new DialogViewModel
        {
            Title = L.ImportPlainTitle,
            Message = L.ImportPlainText(plain),
            ConfirmText = null,
            Choices =
            [
                new DialogChoice(exists ? L.Unlock : L.CreateVault, L.ImportPlainVaultTip, () =>
                {
                    shell.ShowPage(shell.Secrets);
                    if (exists)
                    {
                        shell.Secrets.AskUnlock();
                    }
                    else
                    {
                        shell.Secrets.AskCreate();
                    }
                }),
                new DialogChoice(L.ImportPlainAnyway, L.ImportPlainAnywayTip, () => RunImport(mode, null)),
            ],
        });
    }

    private void RunImport(string mode, SecretSink? sink)
    {
        var prefer = mode == "prefer" ? shell.Snapshots.FirstOrDefault(s => s.Agent.DisplayName == PreferAgent)?.Agent.Id : null;
        shell.Try(() =>
        {
            var imported = shell.Service.Import(shell.Snapshots, prefer, sink, mode == "everywhere");
            shell.Notify(L.Imported(imported.Count));
        });
        shell.Refresh();
    }

    [RelayCommand]
    private void ShowSecrets() => shell.ShowPage(shell.Secrets);

    [RelayCommand]
    private void AskTestAll() => shell.Ask(new DialogViewModel
    {
        Title = L.TestAll,
        Message = L.TestAllConfirm,
        ConfirmText = L.TestAllStart,
        OnConfirm = dialog =>
        {
            _ = TestAll();
            return null;
        },
    });

    private async Task TestAll()
    {
        Testing = true;
        shell.Notify(L.Testing);
        var servers = shell.Catalog.Servers.Where(s => s.Server.Enabled).Select(s => s.Server).ToList();
        var vault = shell.Vault is { Exists: true } v && IsUnlocked(v) ? v : null;
        var results = await Task.Run(() => McpDoctor.CheckAllAsync(servers, TimeSpan.FromSeconds(30), 4, CancellationToken.None,
            vault is null ? null : vault.Resolve));
        foreach (var result in results)
        {
            shell.TestResults[result.Name] = result;
        }
        Testing = false;
        shell.Notify(L.TestedAll(results.Count(r => r.Ok), results.Count));
        shell.Refresh();
    }
}
