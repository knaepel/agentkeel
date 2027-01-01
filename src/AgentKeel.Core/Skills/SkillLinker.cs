using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Skills;

/// <summary>Skill operations on one machine: check the catalog, plan and apply links, show the matrix.</summary>
/// <param name="disabledAgents">Agents to leave alone: their folders and instruction files are neither written nor cleaned.</param>
public sealed class SkillLinker(
    HostEnvironment env, KeelPaths paths, string catalogRoot, IReadOnlyDictionary<string, string> workspaces, IReadOnlyList<string>? disabledAgents = null)
{
    public SkillSetup Setup { get; } = new(env, catalogRoot, workspaces) { DisabledAgents = disabledAgents ?? [] };

    public string StateFile => SkillLocations.StateFile(paths, env);

    public SkillLoadResult Check() => SkillCatalog.Load(Setup.SkillsDirectory);

    /// <summary>Plans against the links recorded on this machine.</summary>
    public SkillPlan Plan() => SkillPlanner.Plan(Setup, SkillLinkState.Load(StateFile));

    public ApplyResult Apply(SkillPlan plan) => SkillApplier.Apply(plan, paths.BackupDirectory, StateFile);

    public IReadOnlyList<SkillMatrixRow> Matrix() => SkillMatrix.Build(SkillMatrix.Columns(env, Setup.DisabledAgents), Check().Skills);
}
