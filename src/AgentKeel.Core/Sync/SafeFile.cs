namespace AgentKeel.Core.Sync;

/// <summary>
/// Backed-up, atomic file replacement that keeps the original file's permissions. Backups and
/// AgentKeel's own state hold what agent files hold, tokens included, so on Linux and macOS only the
/// owner can read them. On Windows they live in the user's profile, which other users cannot read.
/// </summary>
public static class SafeFile
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    /// <returns>Path of the backup, or null when the file did not exist.</returns>
    public static string? Write(string path, string content, string backupDirectory, string label)
    {
        string? backup = null;
        if (File.Exists(path))
        {
            CreatePrivateDirectory(backupDirectory);
            // Many files share a name (every repository's info/exclude), so keep each backup apart.
            var stem = Path.Combine(backupDirectory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{label}-{Path.GetFileName(path)}");
            backup = stem;
            for (var n = 2; File.Exists(backup); n++)
            {
                backup = $"{stem}.{n}";
            }
            File.Copy(path, backup, overwrite: false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(backup, OwnerFile);
            }
        }

        Replace(path, content, File.Exists(path) && !OperatingSystem.IsWindows() ? File.GetUnixFileMode(path) : OwnerFile);
        return backup;
    }

    /// <summary>
    /// Replaces a file that is meant to be shared, such as a catalog file in a synced folder: atomically,
    /// so a crash or a sync client reading at that moment never sees half a file, and with the
    /// permissions the file had, or the default ones for a new file.
    /// </summary>
    public static void WriteShared(string path, string content)
    {
        path = Target(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".agentkeel-tmp";
        File.WriteAllText(temp, content);
        if (!OperatingSystem.IsWindows() && File.Exists(path))
        {
            File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Replaces a file of AgentKeel's own state atomically; only the owner can read it.</summary>
    public static void WritePrivate(string path, string content)
    {
        CreatePrivateDirectory(Path.GetDirectoryName(path)!);
        Replace(path, content, OwnerFile);
    }

    /// <summary>
    /// Creates the folder for the owner only. Missing parents get the default permissions, and an
    /// existing folder keeps its own.
    /// </summary>
    public static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, OwnerDirectory);
        }
    }

    /// <summary>
    /// The file a link points at. Dotfile managers link agent files into a repository; replacing the
    /// link itself would cut that connection without a word.
    /// </summary>
    private static string Target(string path) =>
        new FileInfo(path) is { LinkTarget: not null } link && link.ResolveLinkTarget(returnFinalTarget: true) is { } target
            ? target.FullName
            : path;

    private static void Replace(string path, string content, UnixFileMode mode)
    {
        path = Target(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".agentkeel-tmp";
        // A leftover from a crashed run would keep its own permissions; the create mode only applies to a new file.
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            // Private from the first byte: the content never sits in a file others can read.
            options.UnixCreateMode = OwnerFile;
        }
        using (var writer = new StreamWriter(new FileStream(temp, options)))
        {
            writer.Write(content);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temp, mode);
        }
        File.Move(temp, path, overwrite: true);
    }
}
