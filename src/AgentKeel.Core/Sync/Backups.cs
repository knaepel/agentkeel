using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentKeel.Core.Sync;

/// <summary>
/// The backup folder on this machine. Every run that writes or deletes something puts the previous
/// files into its own timestamped folder there. Those copies hold what the agent files held, tokens
/// included, so they are private and do not stay forever.
/// </summary>
public static partial class Backups
{
    /// <summary>How long a run's backups are kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>
    /// Creates the backup folder if needed, limits it to its owner and removes the runs older than
    /// <see cref="Retention"/>.
    /// Only folders named by AgentKeel's own timestamps are removed; anything else is left alone.
    /// </summary>
    /// <returns>The folders that were removed.</returns>
    public static IReadOnlyList<string> Tidy(string backupDirectory, DateTime utcNow)
    {
        var removed = new List<string>();
        try
        {
            // One closed door covers every run inside, whoever creates it later.
            SafeFile.CreatePrivateDirectory(backupDirectory);
            if (!OperatingSystem.IsWindows())
            {
                // A folder from before backups were private keeps its old permissions otherwise.
                File.SetUnixFileMode(backupDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            foreach (var run in Directory.GetDirectories(backupDirectory))
            {
                if (TakenAt(Path.GetFileName(run)) is { } taken && utcNow - taken > Retention)
                {
                    Directory.Delete(run, recursive: true);
                    removed.Add(run);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Tidying is housekeeping: a locked or foreign file must not stop the apply that asked for it.
        }
        return removed;
    }

    /// <summary>When the run folder was made, read from its name; null for a name AgentKeel does not use.</summary>
    internal static DateTime? TakenAt(string folderName) =>
        RunFolder().Match(folderName) is { Success: true } match
        && DateTime.TryParseExact(match.Groups["at"].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var taken)
            ? taken
            : null;

    [GeneratedRegex(@"^(skills-)?(?<at>\d{8}-\d{6})(-\d{3})?$")]
    private static partial Regex RunFolder();
}
