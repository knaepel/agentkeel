using AgentKeel.Core;
using AgentKeel.Core.Intake;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>A server someone added directly in an agent, offered for the catalog.</summary>
public sealed record DiscoveredNotice(DiscoveredServer Server, string Title, string Text, string OnlyLabel);

/// <summary>Adding by paste, rolling out one server, and noticing servers added directly in an agent.</summary>
public sealed partial class MainWindowViewModel
{
    private AddViewModel? _add;
    private HashSet<string>? _seenServers;
    private readonly Queue<DiscoveredNotice> _discovered = new();

    /// <summary>The Add page, created on first use.</summary>
    public AddViewModel Add => _add ??= new AddViewModel(this);

    /// <summary>Opens the Add page, empty, and remembers where to go back to.</summary>
    [RelayCommand]
    public void OpenAdd()
    {
        if (CurrentPage != Add)
        {
            Add.Previous = CurrentPage;
        }
        Add.Start();
        ShowPage(Add);
    }

    /// <summary>
    /// Writes a server into the agents right away when it is the only pending change. Anything else pending is
    /// shown in the review first, so nothing is written unseen.
    /// </summary>
    public void RollOut(string name)
    {
        Preview();
        var onlyThis = Plans.All(p => p.Error is null && p.Conflicts.Count == 0 && p.Changes.All(c => c.Name == name))
            && SkillPlan is not { HasChanges: true };
        if (onlyThis)
        {
            Apply();
        }
        else
        {
            ShowPage(Changes);
            Notify(LA.MoreChanges);
        }
    }

    /// <summary>
    /// Looks for servers added directly in an agent. The first call only remembers what is there; later calls
    /// return what is new since then and ask about it in a dialog, one at a time.
    /// </summary>
    public IReadOnlyList<DiscoveredNotice> CheckForNewServers()
    {
        if (!HasCatalog)
        {
            return [];
        }
        var snapshots = KeelService.Scan().Where(s => Service.Syncs(s.Agent)).ToList();
        var found = Targets.Discover(snapshots, Service.LoadCatalog(), Targets.LoadIgnored(Service));
        var keys = found.Select(Targets.Key).ToHashSet(StringComparer.Ordinal);
        if (_seenServers is null)
        {
            _seenServers = keys;
            return [];
        }
        var notices = found
            .Where(d => !_seenServers.Contains(Targets.Key(d)))
            .Select(d => new DiscoveredNotice(d, LA.DiscoveredTitle(d.AgentName), LA.DiscoveredText(d.Server.Name, d.AgentName), LA.OnlyIn(d.AgentName)))
            .ToList();
        _seenServers.UnionWith(keys);
        foreach (var notice in notices)
        {
            _discovered.Enqueue(notice);
        }
        AskNextDiscovered();
        return notices;
    }

    /// <summary>True while the notice still waits for an answer (in a dialog or in the queue).</summary>
    public bool IsOpen(DiscoveredNotice notice) => _discovered.Contains(notice) || Dialog?.Title == notice.Title;

    private void AskNextDiscovered()
    {
        if (Dialog is not null || !_discovered.TryDequeue(out var notice))
        {
            return;
        }
        Ask(new DialogViewModel
        {
            Title = notice.Title,
            Message = notice.Text,
            ConfirmText = null,
            CancelText = L.T("Later", "Später"),
            Choices =
            [
                new DialogChoice(LA.RollOutEverywhere, string.Empty, () => AdoptDiscovered(notice, everywhere: true)),
                new DialogChoice(notice.OnlyLabel, string.Empty, () => AdoptDiscovered(notice, everywhere: false)),
                new DialogChoice(LA.Ignore, string.Empty, () => IgnoreDiscovered(notice)),
            ],
        });
    }

    public void AdoptDiscovered(DiscoveredNotice notice, bool everywhere)
    {
        if (Dialog?.Title == notice.Title)
        {
            Dialog = null;
        }
        if (!HasCatalog)
        {
            return;
        }
        if (Try(() => Targets.Adopt(Service, KeelService.Scan(), notice.Server, everywhere, Vault is { IsUnlocked: true } vault ? vault.Sink() : null)))
        {
            Refresh();
            Notify(LA.Saved(notice.Server.Server.Name));
            if (everywhere)
            {
                RollOut(notice.Server.Server.Name);
            }
        }
        AskNextDiscovered();
    }

    public void IgnoreDiscovered(DiscoveredNotice notice)
    {
        if (Dialog?.Title == notice.Title)
        {
            Dialog = null;
        }
        Targets.Ignore(Service, notice.Server);
        AskNextDiscovered();
    }
}
