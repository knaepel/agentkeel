using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentKeel.Core.Skills;

/// <summary>
/// Every skill link AgentKeel created on this machine: link path → target. A link is only ever replaced
/// or removed while it still points to the recorded target, so links made by hand stay untouched.
/// </summary>
public sealed class SkillLinkState
{
    public Dictionary<string, string> Links { get; set; } = [];

    public static SkillLinkState Load(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize(File.ReadAllText(path), SkillJsonContext.Default.SkillLinkState) ?? new SkillLinkState()
            : new SkillLinkState();

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, SkillJsonContext.Default.SkillLinkState));
        File.Move(temp, path, overwrite: true);
    }

}

/// <summary>One entry of a backup's <c>manifest.json</c>: what was saved where before it was changed.</summary>
public sealed record BackupEntry(string Path, string? Backup, string? LinkTarget);

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(SkillLinkState))]
[JsonSerializable(typeof(List<BackupEntry>))]
internal sealed partial class SkillJsonContext : JsonSerializerContext;
