using System.Collections.ObjectModel;
using AgentKeel.Core.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>A catalog group with its reach and its folder on this machine.</summary>
public sealed partial class GroupRow(SettingsViewModel owner, string scope, bool allAgents, string? folder, string home) : ObservableObject
{
    [ObservableProperty] private int _reachIndex = allAgents ? 0 : 1;

    public string Scope { get; } = scope;

    public string Folder { get; } = folder is null ? L.NoFolder : Display.Tilde(folder, home);

    public bool HasFolder => folder is not null;

    public static IReadOnlyList<string> Reaches { get; } = [L.GroupAllAgents, L.GroupProjectsOnly];

    public bool ProjectsOnly => ReachIndex == 1;

    partial void OnReachIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ProjectsOnly));
        owner.SetReach(this);
    }
}

/// <summary>Settings: catalog folder, groups, automation and keel-run. Every change is saved right away.</summary>
public sealed partial class SettingsViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private string _catalogPath = string.Empty;
    [ObservableProperty] private bool _autoApply;
    [ObservableProperty] private bool _autoLink;
    [ObservableProperty] private bool _autostart = LinuxIntegration.AutostartEnabled;
    [ObservableProperty] private string _keelRunPath = string.Empty;
    [ObservableProperty] private string _keelRunState = string.Empty;
    [ObservableProperty] private string _settingsFile = string.Empty;
    [ObservableProperty] private bool _checkUpdates;
    [ObservableProperty] private int _languageIndex;
    [ObservableProperty] private string _instructions = string.Empty;
    [ObservableProperty] private bool _instructionsCustom;

    public static IReadOnlyList<string> LanguageNames { get; } = [L.LanguageSystem, "English", "Deutsch"];
    [ObservableProperty] private string _updateState = string.Empty;
    [ObservableProperty] private bool _hasUpdate;

    private bool _loading;

    public ObservableCollection<GroupRow> Groups { get; } = [];

    /// <summary>Autostart is offered where AgentKeel can set it up (the Linux AppImage).</summary>
    public static bool CanAutostart => LinuxIntegration.AppImage is not null;

    public void Refresh()
    {
        _loading = true;
        var settings = shell.Service.Settings;
        CatalogPath = settings.CatalogPath ?? string.Empty;
        AutoApply = settings.AutoApply;
        AutoLink = settings.AutoLink;
        KeelRunPath = settings.KeelRunPath ?? string.Empty;
        KeelRunState = shell.Service.KeelRunPath() is { } found ? L.KeelRunFound(found) : L.KeelRunMissing;
        SettingsFile = L.SettingsFile(shell.Service.Paths.SettingsFile);
        CheckUpdates = settings.CheckUpdates;
        var custom = shell.Service.Catalog?.ReadInstructions();
        InstructionsCustom = custom is not null;
        Instructions = custom ?? DefaultInstructions;
        LanguageIndex = Math.Max(0, L.Languages.ToList().IndexOf(settings.Language));
        HasUpdate = shell.Update is not null;
        UpdateState = shell.Update is { } update ? L.UpdateAvailable(update.Latest) : string.Empty;
        Groups.Clear();
        if (shell.Service.Catalog is { } store)
        {
            var global = store.GlobalScopes();
            foreach (var scope in store.Scopes().Where(s => s != CatalogServer.GlobalScope))
            {
                Groups.Add(new GroupRow(this, scope, global.Contains(scope), settings.Workspaces.GetValueOrDefault(scope), shell.Service.Env.Home));
            }
        }
        _loading = false;
    }

    partial void OnAutoApplyChanged(bool value) => Save(s => s with { AutoApply = value });

    partial void OnAutoLinkChanged(bool value) => Save(s => s with { AutoLink = value });

    partial void OnLanguageIndexChanged(int value) => Save(s => s with { Language = L.Languages[Math.Clamp(value, 0, L.Languages.Count - 1)] });

    partial void OnCheckUpdatesChanged(bool value) => Save(s => s with { CheckUpdates = value });

    public static string VersionText => L.VersionInstalled(MainWindowViewModel.VersionText);

    [RelayCommand]
    private Task CheckUpdatesNow() => shell.CheckForUpdatesAsync(asked: true);

    [RelayCommand]
    private void ShowUpdate() => shell.ShowUpdate();

    partial void OnAutostartChanged(bool value) => LinuxIntegration.SetAutostart(value);

    private void Save(Func<KeelSettings, KeelSettings> change)
    {
        if (_loading)
        {
            return;
        }
        shell.Service.SaveSettings(change(shell.Service.Settings));
        shell.Notify(L.SettingsSaved);
    }

    /// <summary>Connects an existing catalog folder or creates a new one there.</summary>
    public void UseCatalog(string path)
    {
        var full = Path.GetFullPath(path);
        switch (CatalogStore.Inspect(full))
        {
            case CatalogFolderKind.Catalog:
                Connect(full, created: false);
                break;
            case CatalogFolderKind.Empty:
                Connect(full, created: true);
                break;
            default:
                // A folder full of other things (Documents, the home folder) is rarely meant as the catalog itself.
                var inside = Path.Combine(full, "AgentKeel");
                shell.Ask(new DialogViewModel
                {
                    Title = L.CatalogOtherTitle,
                    Message = L.CatalogOtherText(full),
                    ConfirmText = null,
                    Choices =
                    [
                        new DialogChoice(L.CatalogOtherInside, inside, () => UseCatalog(inside)),
                        new DialogChoice(L.CatalogOtherHere, L.CatalogOtherHereTip, () => Connect(full, created: true)),
                    ],
                });
                break;
        }
    }

    private void Connect(string full, bool created)
    {
        var settings = shell.Service.Settings;
        var connected = shell.Try(() =>
        {
            new CatalogStore(full).Initialize();
            // The first catalog on this machine starts the guided steps on the Overview.
            shell.Service.SaveSettings(settings with { CatalogPath = full, SetupPending = settings.SetupPending || settings.CatalogPath is null });
        });
        shell.Refresh();
        if (connected)
        {
            shell.Notify(created ? L.CatalogCreated : L.CatalogConnected(shell.Catalog.Servers.Count));
        }
    }

    [RelayCommand]
    private void Quit() => shell.Quit?.Invoke();

    /// <summary>Takes AgentKeel off this machine after a confirmation, says what stays, and quits.</summary>
    [RelayCommand]
    private void AskUninstall() => shell.Ask(new DialogViewModel
    {
        Title = L.UninstallTitle,
        Message = L.UninstallText,
        ConfirmText = L.UninstallConfirm,
        IsDanger = true,
        OnConfirm = _ =>
        {
            var catalog = shell.Service.Settings.CatalogPath;
            var result = Core.Uninstall.Uninstaller.Run(shell.Service, Core.KeelService.Scan());
            var kept = catalog is null ? null : L.UninstallKept(catalog, shell.Service.Paths.BackupDirectory);
            shell.Ask(new DialogViewModel
            {
                Title = L.UninstallDoneTitle,
                Message = string.Join("\n\n", result.Errors.Append(kept).Append(L.UninstallDeleteApp).Where(line => line is not null)),
                ConfirmText = L.QuitApp,
                CancelText = null,
                OnConfirm = _ =>
                {
                    shell.Quit?.Invoke();
                    return null;
                },
            });
            return null;
        },
    });

    [RelayCommand]
    private async Task ChooseCatalog()
    {
        if (shell.PickFolder is not null && await shell.PickFolder(L.Catalog) is { } path)
        {
            UseCatalog(path);
        }
    }

    [RelayCommand]
    private void ShowCatalog() => Launcher.Open(CatalogPath);

    public void SetReach(GroupRow row)
    {
        if (_loading || shell.Service.Catalog is not { } store)
        {
            return;
        }
        var global = store.GlobalScopes().ToHashSet(StringComparer.Ordinal);
        if (row.ProjectsOnly)
        {
            global.Remove(row.Scope);
        }
        else
        {
            global.Add(row.Scope);
        }
        store.SetGlobalScopes(global);
        shell.Refresh();
    }

    [RelayCommand]
    private async Task ChooseGroupFolder(GroupRow row)
    {
        if (shell.PickFolder is null || await shell.PickFolder(row.Scope) is not { } path)
        {
            return;
        }
        var map = new Dictionary<string, string>(shell.Service.Settings.Workspaces) { [row.Scope] = Path.GetFullPath(path) };
        shell.Service.SaveSettings(shell.Service.Settings with { Workspaces = map });
        shell.Refresh();
    }

    [RelayCommand]
    private void RemoveGroupFolder(GroupRow row)
    {
        var map = shell.Service.Settings.Workspaces.Where(w => w.Key != row.Scope).ToDictionary(w => w.Key, w => w.Value);
        shell.Service.SaveSettings(shell.Service.Settings with { Workspaces = map });
        shell.Refresh();
    }

    private string DefaultInstructions =>
        shell.Service.Catalog is { } store ? Core.Skills.InstructionBlock.DefaultBody(store.SkillsDirectory) : string.Empty;

    /// <summary>Stores the text for the block in the agents' instruction files; the default text is not stored.</summary>
    [RelayCommand]
    private void SaveInstructions()
    {
        if (shell.Service.Catalog is not { } store)
        {
            shell.Notify(L.NoCatalog, true);
            return;
        }
        var text = Instructions.ReplaceLineEndings("\n").Trim();
        if (shell.Try(() => store.SaveInstructions(text == DefaultInstructions.Trim() ? null : text)))
        {
            shell.Refresh();
            shell.Notify(L.InstructionsSaved);
        }
    }

    [RelayCommand]
    private void ResetInstructions()
    {
        if (shell.Service.Catalog is { } store && shell.Try(() => store.SaveInstructions(null)))
        {
            shell.Refresh();
            shell.Notify(L.InstructionsSaved);
        }
    }

    [RelayCommand]
    private void AskRenameGroup(GroupRow row) => shell.Ask(new DialogViewModel
    {
        Title = L.Rename.TrimEnd('…'),
        Message = L.GroupRenameText,
        Fields = [new DialogField(L.Name, row.Scope)],
        ConfirmText = L.Rename.TrimEnd('…'),
        OnConfirm = d =>
        {
            var name = d[0].Trim();
            if (name == row.Scope)
            {
                return null;
            }
            shell.Service.RenameGroup(row.Scope, name);
            shell.Refresh();
            shell.Notify(L.GroupRenamed(row.Scope, name));
            return null;
        },
    });

    [RelayCommand]
    private void AskDeleteGroup(GroupRow row)
    {
        var servers = shell.Catalog.Servers.Count(s => s.Scope == row.Scope);
        var skills = shell.Linker?.Check().Skills.Count(s => s.Scope == row.Scope) ?? 0;
        if (servers + skills > 0)
        {
            shell.Notify(L.GroupNotEmpty(row.Scope, servers, skills), error: true);
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.GroupDeleteTitle(row.Scope),
            Message = L.GroupDeleteText,
            ConfirmText = L.Delete.TrimEnd('…'),
            IsDanger = true,
            OnConfirm = _ =>
            {
                shell.Service.DeleteGroup(row.Scope);
                shell.Refresh();
                shell.Notify(L.GroupDeleted(row.Scope));
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskNewGroup()
    {
        if (shell.Service.Catalog is not { } store)
        {
            shell.Notify(L.NoCatalog, true);
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.NewGroup.TrimEnd('…'),
            Message = L.GroupsIntro,
            Fields = [new DialogField(L.Name)],
            ConfirmText = L.Save,
            OnConfirm = d =>
            {
                var name = d[0].Trim();
                if (name.Length == 0 || name == CatalogServer.GlobalScope || !Core.Skills.SkillEditor.IsValidScope(name))
                {
                    return L.GroupNameInvalid;
                }
                Directory.CreateDirectory(Path.Combine(store.McpDirectory, name));
                Directory.CreateDirectory(Path.Combine(store.SkillsDirectory, name));
                shell.Refresh();
                return null;
            },
        });
    }

    [RelayCommand]
    private void SaveKeelRun()
    {
        var path = KeelRunPath.Trim();
        Save(s => s with { KeelRunPath = path.Length == 0 ? null : path });
        shell.Refresh();
    }
}
