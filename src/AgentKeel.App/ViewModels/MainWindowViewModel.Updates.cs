using System.Text;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Updates;

namespace AgentKeel.App.ViewModels;

/// <summary>The update check: whether a newer AgentKeel is released, and what it changed.</summary>
public sealed partial class MainWindowViewModel
{
    // Release notes can be long; the dialog shows the start and the download page has the rest.
    private const int NotesLimit = 2400;

    private readonly HttpClient _updateHttp = IntakeResolver.CreateHttpClient();
    private UpdateChecker? _updates;

    /// <summary>The newer release, once a check found one.</summary>
    public UpdateInfo? Update { get; private set; }

    private UpdateChecker Updates => _updates ??= new UpdateChecker(_updateHttp, Service.Paths.UpdateCheckFile);

    /// <summary>
    /// Looks for a newer version. On its own it asks GitHub at most once a day, only in a release
    /// build and only while the setting is on; <paramref name="asked"/> is the user's "Check now".
    /// </summary>
    public async Task CheckForUpdatesAsync(bool asked)
    {
        if (!asked && (AppVersion.IsDevelopmentBuild || !Service.Settings.CheckUpdates))
        {
            return;
        }
        if (asked || Updates.IsDue(DateTimeOffset.UtcNow))
        {
            var check = await Updates.CheckAsync(AppVersion.Current, DateTimeOffset.UtcNow, CancellationToken.None);
            if (check.Error is { } error)
            {
                if (asked)
                {
                    Notify(L.UpdateCheckFailed(error), error: true);
                }
                return;
            }
        }
        Update = Updates.Last(AppVersion.Current);
        Overview.Refresh();
        Settings.Refresh();
        if (asked)
        {
            Notify(Update is { } update ? L.UpdateAvailable(update.Latest) : L.UpdateNone);
        }
    }

    /// <summary>Shows what the newer release changed and offers its download page.</summary>
    public void ShowUpdate()
    {
        if (Update is not { } update)
        {
            return;
        }
        Ask(new DialogViewModel
        {
            Title = L.UpdateAvailable(update.Latest),
            Message = L.UpdateInstalled(VersionText) + "\n\n" + Notes(update),
            ConfirmText = L.UpdateDownload,
            CancelText = L.Close,
            OnConfirm = _ =>
            {
                Launcher.Open(update.Url);
                return null;
            },
        });
    }

    public static string VersionText => AppVersion.IsDevelopmentBuild ? L.VersionFromSource : AppVersion.Current.ToString();

    private static string Notes(UpdateInfo update)
    {
        var text = new StringBuilder();
        foreach (var note in update.Notes)
        {
            text.Append(L.Version(note.Version)).Append('\n')
                .Append(note.Notes.Length > 0 ? note.Notes : L.UpdateNoNotes).Append("\n\n");
        }
        var notes = text.ToString().TrimEnd();
        return notes.Length <= NotesLimit ? notes : notes[..NotesLimit].TrimEnd() + "\n…";
    }
}
