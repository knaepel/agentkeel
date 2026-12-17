using System.Globalization;
using System.Text.Json;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Skills;

/// <summary>
/// Carries out a <see cref="SkillPlan"/>. Every replaced or removed copy and every changed file is backed up
/// first into one timestamped folder whose <c>manifest.json</c> is updated before each step, so a run that
/// fails halfway can still be undone by hand.
/// </summary>
public static class SkillApplier
{
    public static ApplyResult Apply(SkillPlan plan, string backupRoot, string stateFile)
    {
        if (plan.Errors.Count > 0)
        {
            return new ApplyResult([], [], ["The plan has errors; nothing was changed.", .. plan.Errors]);
        }

        var written = new List<string>();
        var backups = new List<string>();
        var errors = new List<string>();
        var backupDir = Path.Combine(backupRoot, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
        var manifest = new List<BackupEntry>();

        for (var index = 0; index < plan.Actions.Count; index++)
        {
            var action = plan.Actions[index];
            try
            {
                switch (action.Kind)
                {
                    case SkillActionKind.CreateLink:
                        DirectoryLinks.Create(action.Path, action.Target!);
                        break;
                    case SkillActionKind.ReplaceLink:
                    case SkillActionKind.RemoveLink:
                        Record(manifest, backupDir, new BackupEntry(action.Path, null, DirectoryLinks.Target(action.Path)));
                        DirectoryLinks.Remove(action.Path);
                        if (action.Kind == SkillActionKind.ReplaceLink)
                        {
                            DirectoryLinks.Create(action.Path, action.Target!);
                        }
                        break;
                    case SkillActionKind.ReplaceCopy:
                    case SkillActionKind.RemoveCopy:
                        var saved = Path.Combine(backupDir, $"{index:D3}-{Path.GetFileName(action.Path)}");
                        DirectoryLinks.Copy(action.Path, saved);
                        Record(manifest, backupDir, new BackupEntry(action.Path, saved, null));
                        backups.Add(saved);
                        Directory.Delete(action.Path, recursive: true);
                        if (action.Kind == SkillActionKind.ReplaceCopy)
                        {
                            DirectoryLinks.Create(action.Path, action.Target!);
                        }
                        break;
                    case SkillActionKind.WriteFile:
                        var current = File.Exists(action.Path) ? File.ReadAllText(action.Path) : null;
                        if (current != action.OldContent)
                        {
                            errors.Add($"{action.Path} changed since the plan was made; run again.");
                            continue;
                        }
                        if (SafeFile.Write(action.Path, action.Content!, backupDir, "skills") is { } backup)
                        {
                            Record(manifest, backupDir, new BackupEntry(action.Path, backup, null));
                            backups.Add(backup);
                        }
                        break;
                }
                written.Add(action.Path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{action.Kind} {action.Path}: {e.Message}");
            }
        }

        var state = new SkillLinkState { Links = new Dictionary<string, string>(plan.Carried) };
        foreach (var (path, target) in plan.Links)
        {
            if (DirectoryLinks.PointsTo(path, target))
            {
                state.Links[path] = target;
            }
        }
        state.Save(stateFile);
        return new ApplyResult(written, backups, errors);
    }

    private static void Record(List<BackupEntry> manifest, string backupDir, BackupEntry entry)
    {
        manifest.Add(entry);
        Directory.CreateDirectory(backupDir);
        File.WriteAllText(Path.Combine(backupDir, "manifest.json"), JsonSerializer.Serialize(manifest, SkillJsonContext.Default.ListBackupEntry));
    }
}
