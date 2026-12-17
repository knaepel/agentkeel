namespace AgentKeel.Core.Skills;

/// <summary>
/// Notices new repositories and worktrees in workspace folders (a clone, <c>git init</c>, a new worktree)
/// and raises <see cref="RepositoriesChanged"/>, so the tray app can link skills again.
/// </summary>
/// <remarks>
/// It polls the repository list instead of watching files: a recursive file watcher over a developer's
/// repositories needs one inotify watch per folder (often more than 100 000, including dependency
/// folders) and exhausts the system limit. The poll only lists the folders above repositories, which
/// is cheap. The first scan runs on the timer, not in the constructor, so a slow workspace (a network
/// mount) never blocks the app's start, and a scan still running skips the next tick instead of queuing.
/// </remarks>
public sealed class SkillWatcher : IDisposable
{
    private readonly string[] _workspaces;
    private readonly Timer _timer;
    private readonly Lock _gate = new();
    private HashSet<string>? _known;

    /// <param name="interval">How often to look for new repositories; 30 seconds by default.</param>
    public SkillWatcher(IEnumerable<string> workspaces, TimeSpan? interval = null)
    {
        _workspaces = workspaces.Where(Directory.Exists).ToArray();
        var period = interval ?? TimeSpan.FromSeconds(30);
        _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, period);
    }

    /// <summary>Raised on a thread-pool thread when the set of repositories changed.</summary>
    public event EventHandler? RepositoriesChanged;

    /// <summary>Whether a change at <paramref name="path"/> can mean a new repository or worktree.</summary>
    public static bool IsRepositoryMarker(string? path) =>
        path is not null && Path.GetFileName(path) == ".git";

    public void Dispose() => _timer.Dispose();

    private HashSet<string> Scan() =>
        _workspaces.SelectMany(GitRepositories.Find).ToHashSet(StringComparer.Ordinal);

    private void Poll()
    {
        if (!_gate.TryEnter())
        {
            return;
        }
        bool changed;
        try
        {
            var current = Scan();
            changed = _known is not null && !current.SetEquals(_known);
            _known = current;
        }
        finally
        {
            _gate.Exit();
        }
        if (changed)
        {
            RepositoriesChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
