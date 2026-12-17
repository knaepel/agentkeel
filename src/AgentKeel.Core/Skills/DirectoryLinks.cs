using System.Diagnostics;

namespace AgentKeel.Core.Skills;

/// <summary>
/// Directory links on the running machine: symbolic links on Linux and macOS, directory junctions on
/// Windows (they need neither admin rights nor Developer Mode). Both report their target through
/// <see cref="FileSystemInfo.LinkTarget"/>.
/// </summary>
public static class DirectoryLinks
{
    /// <summary>True when something exists at <paramref name="path"/>, including a broken link.</summary>
    public static bool Exists(string path) => Target(path) is not null || Directory.Exists(path) || File.Exists(path);

    /// <summary>Absolute target of the link at <paramref name="path"/>, or null when it is no link.</summary>
    public static string? Target(string path)
    {
        try
        {
            var target = new FileInfo(path).LinkTarget;
            return target is null ? null : Normalize(Path.GetFullPath(target, Path.GetDirectoryName(Path.GetFullPath(path))!));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A real directory, not a link.</summary>
    public static bool IsRealDirectory(string path) => Target(path) is null && Directory.Exists(path);

    /// <summary>Whether the link at <paramref name="path"/> leads to <paramref name="target"/>, directly or via further links.</summary>
    public static bool PointsTo(string path, string target)
    {
        var current = Target(path);
        return current is not null && SamePath(current, target);
    }

    /// <summary>Compares two paths literally and after resolving links in their last component.</summary>
    public static bool SamePath(string a, string b) =>
        PathComparer.Equals(Normalize(a), Normalize(b)) || PathComparer.Equals(Canonical(a), Canonical(b));

    /// <summary>Whether <paramref name="path"/> is <paramref name="root"/> or inside it.</summary>
    public static bool IsInside(string path, string root)
    {
        foreach (var (p, r) in new[] { (Normalize(path), Normalize(root)), (Canonical(path), Canonical(root)) })
        {
            if (PathComparer.Equals(p, r) || p.StartsWith(r + Path.DirectorySeparatorChar, PathComparison))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The path with every link along it resolved, as far as the file system allows.</summary>
    public static string Canonical(string path)
    {
        var full = Normalize(path);
        try
        {
            var parent = Path.GetDirectoryName(full);
            var resolvedParent = parent is null ? null : Canonical(parent);
            var joined = resolvedParent is null ? full : Path.Combine(resolvedParent, Path.GetFileName(full));
            var target = new DirectoryInfo(joined).ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? joined : Normalize(target.FullName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return full;
        }
    }

    public static void Create(string path, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (OperatingSystem.IsWindows())
        {
            CreateJunction(path, target);
        }
        else
        {
            Directory.CreateSymbolicLink(path, target);
        }
    }

    /// <summary>Removes the link only, never what it points to.</summary>
    public static void Remove(string path)
    {
        if (Target(path) is null)
        {
            throw new IOException($"Not a link: {path}");
        }
        if (OperatingSystem.IsWindows())
        {
            Directory.Delete(path, recursive: false);
        }
        else
        {
            File.Delete(path);
        }
    }

    /// <summary>Copies a directory tree; links inside it are copied as links.</summary>
    public static void Copy(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            var to = Path.Combine(destination, entry.Name);
            if (entry.LinkTarget is { } linkTarget)
            {
                if (entry is DirectoryInfo)
                {
                    Directory.CreateSymbolicLink(to, linkTarget);
                }
                else
                {
                    File.CreateSymbolicLink(to, linkTarget);
                }
            }
            else if (entry is DirectoryInfo)
            {
                Copy(entry.FullName, to);
            }
            else
            {
                File.Copy(entry.FullName, to);
            }
        }
    }

    private static void CreateJunction(string path, string target)
    {
        using var process = Process.Start(JunctionCommand(path, target)) ?? throw new IOException("Could not start cmd.exe to create a junction.");
        var error = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new IOException($"mklink /J {path} failed: {error.Trim()}");
        }
    }

    /// <summary>
    /// The <c>mklink /J</c> call for a junction. <c>mklink</c> exists only inside cmd.exe, and cmd reads
    /// <c>&amp;</c>, <c>|</c> and <c>^</c> in a folder name as syntax. So the command line is a constant and both
    /// paths travel in environment variables: cmd expands them once, inside quotes, and never parses
    /// their content. <c>/D</c> skips AutoRun commands, <c>/V:OFF</c> keeps <c>!</c> literal.
    /// </summary>
    /// <exception cref="IOException">A path holds a quote, which would end the quoting. No Windows path can.</exception>
    internal static ProcessStartInfo JunctionCommand(string path, string target)
    {
        if (path.Contains('"', StringComparison.Ordinal) || target.Contains('"', StringComparison.Ordinal))
        {
            throw new IOException($"Cannot link {path}: a path contains a quote.");
        }
        var info = new ProcessStartInfo("cmd.exe")
        {
            Arguments = $"/D /V:OFF /C mklink /J \"%{LinkVariable}%\" \"%{TargetVariable}%\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.Environment[LinkVariable] = path;
        info.Environment[TargetVariable] = target;
        return info;
    }

    private const string LinkVariable = "AGENTKEEL_LINK";

    private const string TargetVariable = "AGENTKEEL_TARGET";

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
