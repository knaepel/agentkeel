using System.Diagnostics;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

/// <summary>A throwaway home folder, catalog and workspaces on the real file system.</summary>
internal sealed class TempMachine : IDisposable
{
    private static readonly string[] GitIdentity = ["-c", "user.name=Test", "-c", "user.email=test@example.org", "-c", "init.defaultBranch=main"];

    // Resolved, because macOS temp folders sit behind the /var → /private/var link and git reports resolved paths.
    private readonly DirectoryInfo _root = new(DirectoryLinks.Canonical(Directory.CreateTempSubdirectory("agentkeel-test-").FullName));

    public TempMachine()
    {
        Home = Dir("home");
        Catalog = Dir("catalog");
        // The real platform: links and path separators are exercised as they are on this machine.
        var platform = OperatingSystem.IsWindows() ? HostPlatform.Windows : OperatingSystem.IsMacOS() ? HostPlatform.MacOS : HostPlatform.Linux;
        Env = new HostEnvironment(platform, Home, _ => null);
        Paths = new KeelPaths(Env);
        Directory.CreateDirectory(System.IO.Path.Combine(Home, ".claude"));
        Directory.CreateDirectory(System.IO.Path.Combine(Home, ".vibe"));
        Directory.CreateDirectory(System.IO.Path.Combine(Catalog, "skills", "common"));
    }

    public string Home { get; }

    public string Catalog { get; }

    public HostEnvironment Env { get; }

    public KeelPaths Paths { get; }

    public Dictionary<string, string> Workspaces { get; } = new(StringComparer.Ordinal);

    public List<string> DisabledAgents { get; } = [];

    public string ClaudeSkills => Path("home", ".claude", "skills");

    public string AgentsSkills => Path("home", ".agents", "skills");

    public string VibeSkills => Path("home", ".vibe", "skills");

    public string Path(params string[] parts) => System.IO.Path.Combine([_root.FullName, .. parts]);

    public string Dir(params string[] parts) => Directory.CreateDirectory(Path(parts)).FullName;

    public SkillLinker Linker() => new(Env, Paths, Catalog, Workspaces, DisabledAgents);

    /// <summary>Adds a valid skill to the catalog and returns its folder.</summary>
    public string AddSkill(string scope, string name)
    {
        var folder = Directory.CreateDirectory(System.IO.Path.Combine(Catalog, "skills", scope, name)).FullName;
        File.WriteAllText(System.IO.Path.Combine(folder, "SKILL.md"), TestData.SkillFile(name));
        return folder;
    }

    /// <summary>A real skill folder outside the catalog, as an agent or a user would create it.</summary>
    public static string WriteNativeSkill(string folder, string name)
    {
        var path = Directory.CreateDirectory(System.IO.Path.Combine(folder, name)).FullName;
        File.WriteAllText(System.IO.Path.Combine(path, "SKILL.md"), TestData.SkillFile(name, "Native copy."));
        return path;
    }

    public string AddWorkspace(string scope)
    {
        var folder = Dir("workspaces", scope);
        Workspaces[scope] = folder;
        return folder;
    }

    /// <summary>Plans and applies, failing the test on any apply error.</summary>
    public SkillPlan ApplyAll()
    {
        var linker = Linker();
        var plan = linker.Plan();
        var result = linker.Apply(plan);
        Assert.Empty(result.Errors);
        return plan;
    }

    public static void Git(string workingDirectory, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in GitIdentity.Concat(args))
        {
            info.ArgumentList.Add(arg);
        }
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', args)} failed: {error}");
    }

    public void Dispose()
    {
        try
        {
            // git marks its object files read-only, which blocks deleting them on Windows.
            foreach (var file in _root.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.Attributes = FileAttributes.Normal;
            }
            _root.Delete(recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort; the OS cleans the temp folder eventually.
        }
    }
}
