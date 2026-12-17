using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;
using Tomlyn.Model;

namespace AgentKeel.Core.Catalog;

/// <summary>What a folder is before it is used as the catalog.</summary>
public enum CatalogFolderKind
{
    /// <summary>Already a catalog: it is connected as it is.</summary>
    Catalog,

    /// <summary>Missing or empty: it becomes a new catalog.</summary>
    Empty,

    /// <summary>Holds other files: a catalog can be created there, but the user should know.</summary>
    Other,
}

/// <summary>
/// The shared catalog folder: <c>mcp/&lt;scope&gt;/&lt;name&gt;.toml</c>, one file per server so a sync
/// conflict touches a single server. Readable and editable without AgentKeel.
/// </summary>
public sealed partial class CatalogStore(string root)
{
    public string Root { get; } = root;

    public string McpDirectory => Path.Combine(Root, "mcp");

    public string SkillsDirectory => Path.Combine(Root, "skills");

    public string VaultDirectory => Path.Combine(Root, "vault");

    public string InstructionsDirectory => Path.Combine(Root, "instructions");

    /// <summary>Catalog-wide settings shared by every machine, e.g. which scopes act globally.</summary>
    public string SettingsFile => Path.Combine(Root, "keel.toml");

    /// <summary>Scopes whose servers go to every agent although they live in their own folder.</summary>
    public IReadOnlySet<string> GlobalScopes() =>
        File.Exists(SettingsFile)
            ? Toml.Strings(Toml.Parse(File.ReadAllText(SettingsFile)), "global_scopes").ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

    public void SetGlobalScopes(IEnumerable<string> scopes)
    {
        var list = scopes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        Sync.SafeFile.WriteShared(SettingsFile,
            "# Shared AgentKeel settings for every machine.\n" +
            "# Scopes listed here sort servers into their own folder but still go to every agent.\n" +
            $"global_scopes = {Toml.Array(list)}\n");
    }

    /// <summary>
    /// Tells a catalog from an empty folder and from a folder full of something else, so choosing the
    /// home folder by mistake does not quietly turn it into a catalog.
    /// </summary>
    public static CatalogFolderKind Inspect(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return CatalogFolderKind.Empty;
        }
        var store = new CatalogStore(folder);
        if (Directory.Exists(store.McpDirectory) || Directory.Exists(store.SkillsDirectory) || File.Exists(store.SettingsFile))
        {
            return CatalogFolderKind.Catalog;
        }
        return Directory.EnumerateFileSystemEntries(folder).Any() ? CatalogFolderKind.Other : CatalogFolderKind.Empty;
    }

    /// <summary>Creates the folder layout and the global scope.</summary>
    public void Initialize()
    {
        Directory.CreateDirectory(Path.Combine(McpDirectory, CatalogServer.GlobalScope));
        Directory.CreateDirectory(Path.Combine(SkillsDirectory, CatalogServer.GlobalScope));
        Directory.CreateDirectory(InstructionsDirectory);
    }

    public IReadOnlyList<string> Scopes() =>
        Directory.Exists(McpDirectory) || Directory.Exists(SkillsDirectory)
            ? new[] { McpDirectory, SkillsDirectory }
                .Where(Directory.Exists)
                .SelectMany(Directory.EnumerateDirectories)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Append(CatalogServer.GlobalScope)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList()
            : [CatalogServer.GlobalScope];

    /// <summary>
    /// Renames a group: its folders under <c>mcp/</c> and <c>skills/</c> and its entry among the global
    /// scopes. Skill links follow on the next apply; other machines map their folder to the new name.
    /// </summary>
    public void RenameScope(string from, string to)
    {
        RequireGroup(from);
        if (to == CatalogServer.GlobalScope || !Skills.SkillEditor.IsValidScope(to))
        {
            throw new InvalidOperationException($"'{to}' is not a valid group name.");
        }
        var folders = ScopeFolders(from).Where(Directory.Exists).ToList();
        if (folders.Count == 0)
        {
            throw new InvalidOperationException($"There is no group '{from}'.");
        }
        if (ScopeFolders(to).Any(Directory.Exists))
        {
            throw new InvalidOperationException($"A group '{to}' already exists.");
        }
        foreach (var folder in folders)
        {
            Directory.Move(folder, Path.Combine(Path.GetDirectoryName(folder)!, to));
        }
        var global = GlobalScopes();
        if (global.Contains(from))
        {
            SetGlobalScopes(global.Where(s => s != from).Append(to));
        }
    }

    /// <summary>Removes an empty group. A group that still holds servers or skills is refused, never emptied.</summary>
    public void DeleteScope(string scope)
    {
        RequireGroup(scope);
        var folders = ScopeFolders(scope).Where(Directory.Exists).ToList();
        if (folders.Any(f => Directory.EnumerateFileSystemEntries(f).Any()))
        {
            var mcp = Path.Combine(McpDirectory, scope);
            var skillFolder = Path.Combine(SkillsDirectory, scope);
            var servers = Directory.Exists(mcp) ? Directory.EnumerateFiles(mcp, "*.toml").Count() : 0;
            var skills = Directory.Exists(skillFolder) ? Directory.EnumerateDirectories(skillFolder).Count() : 0;
            throw new InvalidOperationException(
                $"The group '{scope}' still holds {servers} servers and {skills} skills. Move or delete them first.");
        }
        foreach (var folder in folders)
        {
            Directory.Delete(folder);
        }
        var global = GlobalScopes();
        if (global.Contains(scope))
        {
            SetGlobalScopes(global.Where(s => s != scope));
        }
    }

    private string[] ScopeFolders(string scope) => [Path.Combine(McpDirectory, scope), Path.Combine(SkillsDirectory, scope)];

    private static void RequireGroup(string scope)
    {
        // Also keeps "..", "a/b" and the like from ever reaching a folder operation.
        if (scope == CatalogServer.GlobalScope || !Skills.SkillEditor.IsValidScope(scope))
        {
            throw new InvalidOperationException($"'{scope}' is not a group that can be renamed or deleted.");
        }
    }

    public CatalogLoadResult Load()
    {
        var servers = new List<CatalogServer>();
        var errors = new List<string>();
        var conflicts = new List<string>();
        if (!Directory.Exists(McpDirectory))
        {
            return new CatalogLoadResult(servers, errors, conflicts);
        }
        IReadOnlySet<string> globalScopes;
        try
        {
            globalScopes = GlobalScopes();
        }
        catch (McpConfigException e)
        {
            errors.Add($"{SettingsFile}: {e.Message}");
            globalScopes = new HashSet<string>();
        }

        foreach (var scopeDir in Directory.EnumerateDirectories(McpDirectory))
        {
            var scope = Path.GetFileName(scopeDir);
            foreach (var file in Directory.EnumerateFiles(scopeDir, "*.toml"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (ConflictCopy().IsMatch(name))
                {
                    conflicts.Add(file);
                    continue;
                }
                try
                {
                    servers.Add(Parse(name, scope, File.ReadAllText(file)) with { ScopeIsGlobal = globalScopes.Contains(scope) });
                }
                catch (McpConfigException e)
                {
                    errors.Add($"{file}: {e.Message}");
                }
            }
        }

        foreach (var duplicate in servers.GroupBy(s => s.Name).Where(g => g.Count() > 1))
        {
            errors.Add($"Server '{duplicate.Key}' exists in several scopes: {string.Join(", ", duplicate.Select(s => s.Scope))}");
        }

        return new CatalogLoadResult(servers.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList(), errors, conflicts);
    }

    public string PathOf(CatalogServer server) => Path.Combine(McpDirectory, server.Scope, server.Name + ".toml");

    /// <summary>The scope that holds a server of this name, or null.</summary>
    public string? ScopeOf(string name) =>
        Directory.Exists(McpDirectory)
            ? Directory.EnumerateDirectories(McpDirectory)
                .FirstOrDefault(dir => File.Exists(Path.Combine(dir, name + ".toml"))) is { } found ? Path.GetFileName(found) : null
            : null;

    /// <summary>
    /// Writes a server. With <paramref name="previous"/>, a changed name or scope renames or moves the file;
    /// it never overwrites another server.
    /// </summary>
    public void Save(CatalogServer server, CatalogServer? previous = null)
    {
        if (!Intake.ServerNames.IsFileSafe(server.Name))
        {
            throw new InvalidOperationException(
                $"'{server.Name}' cannot be a server name: it becomes a file name on every platform. Avoid / \\ : * ? \" < > | and a leading or trailing dot.");
        }
        if (!Skills.SkillEditor.IsValidScope(server.Scope))
        {
            throw new InvalidOperationException($"'{server.Scope}' cannot be a group name: it becomes a folder name.");
        }
        var path = PathOf(server);
        // Read before a rename or move deletes the old file: its comments travel with the server.
        var before = new[] { path, previous is null ? path : PathOf(previous) }.Where(File.Exists).Select(File.ReadAllText).FirstOrDefault();
        var moved = previous is not null && PathOf(previous) != path;
        if (moved && !string.Equals(previous!.Name, server.Name, StringComparison.Ordinal) && ScopeOf(server.Name) is { } taken)
        {
            throw new InvalidOperationException($"A server named '{server.Name}' already exists in {taken}.");
        }
        // A rename that only changes the case is the same file on Windows and macOS: remove it first there.
        var sameFile = moved && string.Equals(PathOf(previous!), path, StringComparison.OrdinalIgnoreCase);
        if (sameFile)
        {
            Delete(previous!);
        }
        var content = Serialize(server);
        Sync.SafeFile.WriteShared(path, before is null ? content : CatalogComments.Carry(before, CatalogUnknownKeys.Carry(before, content)));
        // The old file goes only once the new one is written, so a failed write loses nothing.
        if (moved && !sameFile)
        {
            Delete(previous!);
        }
    }

    /// <summary>The catalog's own text for the block in the agents' instruction files, or null for the default.</summary>
    public string InstructionsFile => Path.Combine(InstructionsDirectory, "global.md");

    public string? ReadInstructions() => File.Exists(InstructionsFile) ? File.ReadAllText(InstructionsFile) : null;

    /// <summary>Sets the block's text; null or blank text goes back to the default.</summary>
    public void SaveInstructions(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            File.Delete(InstructionsFile);
            return;
        }
        Directory.CreateDirectory(InstructionsDirectory);
        Sync.SafeFile.WriteShared(InstructionsFile, text.ReplaceLineEndings("\n").Trim() + "\n");
    }

    /// <summary>Removes the server's file; with <paramref name="backupDirectory"/> a copy is kept there first.</summary>
    public void Delete(CatalogServer server, string? backupDirectory = null)
    {
        var path = PathOf(server);
        if (!File.Exists(path))
        {
            return;
        }
        if (backupDirectory is not null)
        {
            var target = Path.Combine(backupDirectory, "catalog", "mcp", server.Scope);
            Directory.CreateDirectory(target);
            File.Copy(path, Path.Combine(target, Path.GetFileName(path)), overwrite: true);
        }
        File.Delete(path);
    }

    public static CatalogServer Parse(string name, string scope, string content)
    {
        var table = Toml.Parse(content);
        var transport = Toml.Text(table, "transport") switch
        {
            "http" => McpTransport.Http,
            "sse" => McpTransport.Sse,
            _ => McpTransport.Stdio,
        };
        var targets = table.TryGetValue("targets", out var t) && t is TomlTable tt ? tt : [];
        var client = ParseOAuthClient(table);

        return new CatalogServer
        {
            Scope = scope,
            Description = Toml.Text(table, "description"),
            Include = Toml.Strings(targets, "include"),
            Exclude = Toml.Strings(targets, "exclude"),
            Server = new McpServer
            {
                Name = name,
                Transport = transport,
                Command = Toml.Text(table, "command"),
                Args = Toml.Strings(table, "args"),
                Env = Toml.Map(table, "env"),
                Url = Toml.Text(table, "url"),
                Headers = Toml.Map(table, "headers"),
                Enabled = !table.TryGetValue("enabled", out var enabled) || enabled is not false,
                UsesOAuth = client is not null || (table.TryGetValue("oauth", out var oauth) && oauth is true),
                OAuthClient = client,
            },
        };
    }

    private static OAuthClient? ParseOAuthClient(TomlTable table)
    {
        var clientId = Toml.Text(table, "oauth_client_id");
        if (!table.ContainsKey("oauth_callback_port"))
        {
            return clientId is null ? null : new OAuthClient(clientId);
        }
        if (clientId is null)
        {
            throw new McpConfigException("oauth_callback_port needs oauth_client_id.");
        }
        return Toml.Number(table, "oauth_callback_port") is { } port and > 0 and <= ushort.MaxValue
            ? new OAuthClient(clientId, port)
            : throw new McpConfigException("oauth_callback_port must be a number from 1 to 65535.");
    }

    public static string Serialize(CatalogServer entry)
    {
        var s = entry.Server;
        var b = new StringBuilder();
        if (entry.Description is not null)
        {
            b.Append("description = ").Append(Toml.String(entry.Description)).Append('\n');
        }
        b.Append("transport = ").Append(Toml.String(s.Transport.ToString().ToLowerInvariant())).Append('\n');
        if (s.Command is not null)
        {
            b.Append("command = ").Append(Toml.String(s.Command)).Append('\n');
        }
        if (s.Args.Count > 0)
        {
            b.Append("args = ").Append(Toml.Array(s.Args)).Append('\n');
        }
        if (s.Url is not null)
        {
            b.Append("url = ").Append(Toml.String(s.Url)).Append('\n');
        }
        if (!s.Enabled)
        {
            b.Append("enabled = false\n");
        }
        if (s.UsesOAuth)
        {
            b.Append("oauth = true\n");
        }
        if (s.OAuthClient is { } client)
        {
            b.Append("oauth_client_id = ").Append(Toml.String(client.ClientId)).Append('\n');
            if (client.CallbackPort is { } port)
            {
                b.Append("oauth_callback_port = ").Append(port.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
        }
        AppendTable(b, "env", s.Env);
        AppendTable(b, "headers", s.Headers);
        if (entry.Include.Count > 0 || entry.Exclude.Count > 0)
        {
            b.Append("\n[targets]\n");
            if (entry.Include.Count > 0)
            {
                b.Append("include = ").Append(Toml.Array(entry.Include)).Append('\n');
            }
            if (entry.Exclude.Count > 0)
            {
                b.Append("exclude = ").Append(Toml.Array(entry.Exclude)).Append('\n');
            }
        }
        return b.ToString();
    }

    private static void AppendTable(StringBuilder b, string name, IReadOnlyDictionary<string, string> map)
    {
        if (map.Count == 0)
        {
            return;
        }
        b.Append('\n').Append('[').Append(name).Append("]\n");
        foreach (var (key, value) in map.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            b.Append(Toml.Key(key)).Append(" = ").Append(Toml.String(value)).Append('\n');
        }
    }

    /// <summary>Conflict copies made by Nextcloud, Dropbox, Syncthing and OneDrive.</summary>
    [GeneratedRegex(@"\([^)]*(conflict|konflikt)[^)]*\)|\.sync-conflict-", RegexOptions.IgnoreCase)]
    private static partial Regex ConflictCopy();
}

public sealed record CatalogLoadResult(
    IReadOnlyList<CatalogServer> Servers,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> ConflictCopies);
