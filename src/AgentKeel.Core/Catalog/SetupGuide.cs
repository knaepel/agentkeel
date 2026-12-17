namespace AgentKeel.Core.Catalog;

/// <summary>The steps of the first start, in the order they are taken.</summary>
public enum SetupStepKind
{
    /// <summary>Choose or connect the catalog folder.</summary>
    Catalog,

    /// <summary>Create the vault, or unlock the one a connected catalog brings along.</summary>
    Vault,

    /// <summary>Bring in the servers the agents already have.</summary>
    Import,

    /// <summary>Write the catalog into the agents for the first time.</summary>
    Apply,
}

public enum SetupStepState
{
    Done,

    /// <summary>The one step to take now.</summary>
    Current,

    /// <summary>Comes after the current step.</summary>
    Waiting,
}

public sealed record SetupStep(SetupStepKind Kind, SetupStepState State);

/// <summary>What the first-start steps depend on. Skipped steps count as done.</summary>
public sealed record SetupFacts
{
    public bool HasCatalog { get; init; }

    public bool VaultUnlocked { get; init; }

    public bool VaultSkipped { get; init; }

    /// <summary>Servers in the catalog.</summary>
    public int CatalogServers { get; init; }

    /// <summary>Servers found in the agents' own files.</summary>
    public int AgentServers { get; init; }

    public bool ImportSkipped { get; init; }

    /// <summary>Changes and conflicts waiting for the agents.</summary>
    public int Pending { get; init; }
}

/// <summary>
/// Orders the first start. The vault comes before the import so tokens found in the agents go
/// straight into it and never sit in the synced catalog folder as plain text.
/// </summary>
public static class SetupGuide
{
    public static IReadOnlyList<SetupStep> Steps(SetupFacts facts)
    {
        (SetupStepKind Kind, bool Done)[] steps =
        [
            (SetupStepKind.Catalog, facts.HasCatalog),
            (SetupStepKind.Vault, facts.VaultUnlocked || facts.VaultSkipped),
            // Nothing to bring in is as good as brought in; so is a catalog that already has servers.
            (SetupStepKind.Import, facts.CatalogServers > 0 || facts.AgentServers == 0 || facts.ImportSkipped),
            (SetupStepKind.Apply, facts.Pending == 0),
        ];
        var open = Array.FindIndex(steps, s => !s.Done);
        return steps
            .Select((s, i) => new SetupStep(s.Kind, open < 0 || i < open ? SetupStepState.Done : i == open ? SetupStepState.Current : SetupStepState.Waiting))
            .ToList();
    }

    public static bool IsFinished(IReadOnlyList<SetupStep> steps) => steps.All(s => s.State == SetupStepState.Done);
}
