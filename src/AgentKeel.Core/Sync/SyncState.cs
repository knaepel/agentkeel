using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentKeel.Core.Sync;

/// <summary>
/// What AgentKeel last wrote into each agent file on this machine: server name → definition key.
/// The base of the three-way comparison that tells "the agent changed it" from "the catalog changed it".
/// </summary>
public sealed class SyncState
{
    /// <summary>Key: agent id, or <c>agent-id@project-path</c> for project-level files.</summary>
    public Dictionary<string, Dictionary<string, string>> Written { get; set; } = [];

    public Dictionary<string, string> For(string target)
    {
        if (!Written.TryGetValue(target, out var servers))
        {
            servers = [];
            Written[target] = servers;
        }
        return servers;
    }

    public static SyncState Load(string path)
    {
        if (!File.Exists(path))
        {
            return new SyncState();
        }
        return JsonSerializer.Deserialize(File.ReadAllText(path), SyncStateContext.Default.SyncState) ?? new SyncState();
    }

    public void Save(string path)
    {
        // Definition keys carry environment and header values, so the file is as private as an agent file.
        SafeFile.WritePrivate(path, JsonSerializer.Serialize(this, SyncStateContext.Default.SyncState));
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(SyncState))]
internal sealed partial class SyncStateContext : JsonSerializerContext;
