using System.Collections.ObjectModel;
using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>One known agent: whether it is installed and synced, and where its file is.</summary>
public sealed record AgentRow(AgentDefinition Agent, string State, string Path, string Counts, bool Installed, bool Synced)
{
    public string ShortPath { get; init; } = Path;

    public bool HasFile { get; init; }

    public string Name => Agent.DisplayName;

    /// <summary>Switched on, even while the agent has no file yet.</summary>
    public bool On { get; init; }

    public bool CanStart => Installed && !On;

    public bool CanStop => Installed && On;

    private Tone Tone => Synced ? Tone.Ok : Installed ? Tone.Neutral : Tone.None;

    public Avalonia.Media.IBrush StateBackground => Tones.Background(Tone);

    public Avalonia.Media.IBrush StateForeground => Tones.Foreground(Tone);
}

/// <summary>A catalog server as one agent sees it.</summary>
public sealed record AgentServerRow(string Name, string State);

/// <summary>Agents: who is kept up to date, which agents to switch on or off, and what each agent gets and why.</summary>
public sealed partial class AgentsViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private AgentRow? _selected;

    public ObservableCollection<AgentRow> Rows { get; } = [];

    public ObservableCollection<AgentServerRow> Servers { get; } = [];

    public bool HasSelection => Selected is not null;

    partial void OnSelectedChanged(AgentRow? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        FillServers(value);
    }

    public void Refresh()
    {
        var keep = Selected?.Agent.Id;
        Rows.Clear();
        var detected = AgentDetector.DetectCurrent();
        foreach (var d in detected.OrderBy(d => d.Agent.Core ? 0 : d.Installed ? 1 : 2))
        {
            var on = shell.Service.Syncs(d.Agent);
            var synced = d.ConfigExists && on;
            var state = !d.Installed ? L.AgentMissing
                : !on ? L.AgentInstalled
                : synced ? L.AgentSynced
                : L.AgentNoFile;
            var snapshot = shell.AllSnapshots.FirstOrDefault(s => s.Agent.Id == d.Agent.Id);
            Rows.Add(new AgentRow(
                d.Agent,
                state,
                d.ConfigPath,
                snapshot is null ? string.Empty : L.AgentCounts(snapshot.Servers.Count),
                d.Installed,
                synced) { ShortPath = Display.Tilde(d.ConfigPath, shell.Service.Env.Home), HasFile = d.ConfigExists, On = on });
        }
        Selected = Rows.FirstOrDefault(r => r.Agent.Id == keep);
    }

    private void FillServers(AgentRow? row)
    {
        Servers.Clear();
        if (row is null)
        {
            return;
        }
        foreach (var entry in shell.Catalog.Servers)
        {
            var assignment = shell.Service.Assignment(entry, row.Agent);
            Servers.Add(new AgentServerRow(entry.Name, assignment == ServerAssignment.Gets ? L.AgentGets : L.Reason(assignment, entry.Scope)));
        }
    }

    [RelayCommand]
    private void StartSyncing(AgentRow row) => SetSynced(row, true);

    [RelayCommand]
    private void StopSyncing(AgentRow row) => SetSynced(row, false);

    private void SetSynced(AgentRow row, bool on)
    {
        shell.Service.SetSyncs(row.Agent, on);
        shell.Refresh();
    }

    [RelayCommand]
    private static void OpenFile(AgentRow row) => Launcher.Reveal(row.Path);

    [RelayCommand]
    private void ShowBackups() => Launcher.Open(shell.Service.Paths.BackupDirectory);
}
