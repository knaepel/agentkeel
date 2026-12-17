using System.Collections.ObjectModel;
using AgentKeel.Core;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Sync;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>One server change or conflict in one agent file.</summary>
public sealed record ChangeLine(string Target, string AgentId, string Mark, string Name, string Text, string Details, bool IsConflict, bool CanAdopt)
{
    public bool HasDetails => Details.Length > 0;

    private Tone Tone => Mark switch
    {
        "+" => Tone.Info,
        "−" => Tone.Off,
        "~" => Tone.Accent,
        _ => IsConflict ? Tone.Warn : Tone.Danger,
    };

    public Avalonia.Media.IBrush MarkBackground => Tones.Background(Tone);

    public Avalonia.Media.IBrush MarkForeground => Tones.Foreground(Tone);

    public Avalonia.Media.IBrush MarkBorder => Tones.Border(Tone);
}

/// <summary>All pending changes of one file, or of the skill links.</summary>
public sealed record ChangeFile(string Title, string Path, IReadOnlyList<ChangeLine> Lines)
{
    public string ShortPath { get; init; } = Path;
}

/// <summary>What applying would change, file by file, with every conflict resolvable on its own.</summary>
public sealed partial class ChangesViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private bool _hasChanges;

    public ObservableCollection<ChangeFile> Files { get; } = [];

    public void Refresh()
    {
        Files.Clear();
        foreach (var plan in shell.Plans.Where(p => p.Changes.Count > 0 || p.Conflicts.Count > 0 || p.Error is not null))
        {
            var lines = new List<ChangeLine>();
            if (plan.Error is not null)
            {
                lines.Add(new ChangeLine(plan.Target, plan.Agent.Id, "!", string.Empty, plan.Error, string.Empty, false, false));
            }
            foreach (var change in plan.Changes)
            {
                var (mark, text) = change.Kind switch
                {
                    ChangeKind.Add => ("+", L.ChangeAdd),
                    ChangeKind.Remove => ("−", L.ChangeRemove),
                    _ => ("~", shell.Overwrite.Contains(KeelService.OverwriteKey(plan.Target, change.Name)) ? L.WillOverwrite : L.ChangeUpdate),
                };
                var details = change is { Before: { } before, After: { } after } ? string.Join('\n', ServerDiff.Describe(before, after)) : string.Empty;
                lines.Add(new ChangeLine(plan.Target, plan.Agent.Id, mark, change.Name, text, details, false, false));
            }
            foreach (var conflict in plan.Conflicts)
            {
                var details = conflict is { AgentVersion: { } agent, CatalogVersion: { } catalog }
                    ? string.Join('\n', ServerDiff.Describe(agent, catalog))
                    : string.Empty;
                lines.Add(new ChangeLine(plan.Target, plan.Agent.Id, "≠", conflict.Name, L.ConflictReason(conflict.Kind), details, true,
                    plan.ProjectPath is null && conflict.Kind != ConflictKind.RemovedButChanged));
            }
            var title = plan.ProjectPath is null ? plan.Agent.DisplayName : $"{plan.Agent.DisplayName} · {Path.GetFileName(plan.ProjectPath)}";
            Files.Add(new ChangeFile(title, plan.Path, lines) { ShortPath = Display.Tilde(plan.Path, shell.Service.Env.Home) });
        }
        if (shell.SkillPlan is { } skills && (skills.HasChanges || skills.Errors.Count > 0))
        {
            var lines = skills.Errors.Select(e => new ChangeLine(string.Empty, string.Empty, "!", string.Empty, e, string.Empty, false, false))
                .Concat(skills.Actions.Select(a => new ChangeLine(string.Empty, string.Empty, Mark(a.Kind), Path.GetFileName(a.Path), Display.Tilde(a.Path, shell.Service.Env.Home), string.Empty, false, false)))
                .ToList();
            Files.Add(new ChangeFile(L.SkillLinks, string.Empty, lines));
        }
        HasChanges = shell.HasPending;
    }

    private static string Mark(SkillActionKind kind) => kind switch
    {
        SkillActionKind.CreateLink or SkillActionKind.ReplaceLink or SkillActionKind.ReplaceCopy => "+",
        SkillActionKind.RemoveCopy => "−",
        _ => "~",
    };

    [RelayCommand]
    private void Overwrite(ChangeLine line)
    {
        shell.Overwrite.Add(KeelService.OverwriteKey(line.Target, line.Name));
        shell.Preview();
        Refresh();
    }

    [RelayCommand]
    private void Adopt(ChangeLine line)
    {
        var snapshot = shell.Snapshots.FirstOrDefault(s => s.Agent.Id == line.AgentId);
        if (snapshot is null)
        {
            return;
        }
        var before = shell.Catalog.Servers.FirstOrDefault(s => s.Name == line.Name);
        var sink = shell.Vault is { Exists: true, IsUnlocked: true } vault ? vault.Sink() : null;
        shell.Try(() =>
        {
            var after = shell.Service.Adopt(snapshot, line.Name, sink);
            shell.Remember(before, after);
            shell.Notify(L.TookIntoCatalog(line.Name, snapshot.Agent.DisplayName));
        });
        shell.Refresh();
    }

    [RelayCommand]
    private static void OpenFile(ChangeFile file) => Launcher.Reveal(file.Path);
}
