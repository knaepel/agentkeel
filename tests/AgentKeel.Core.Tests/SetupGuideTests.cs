using AgentKeel.Core.Catalog;
using static AgentKeel.Core.Catalog.SetupStepState;

namespace AgentKeel.Core.Tests;

public class SetupGuideTests
{
    private static SetupStepState[] States(SetupFacts facts) => SetupGuide.Steps(facts).Select(s => s.State).ToArray();

    [Fact]
    public void Steps_AlwaysCatalogVaultImportApply()
    {
        Assert.Equal(
            [SetupStepKind.Catalog, SetupStepKind.Vault, SetupStepKind.Import, SetupStepKind.Apply],
            SetupGuide.Steps(new SetupFacts()).Select(s => s.Kind));
    }

    [Fact]
    public void Steps_NoCatalog_StartWithTheCatalog()
    {
        // Later facts must not let a step overtake the catalog.
        var facts = new SetupFacts { VaultUnlocked = true, CatalogServers = 3 };

        Assert.Equal([Current, Waiting, Waiting, Waiting], States(facts));
    }

    [Fact]
    public void Steps_NewCatalog_AskForTheVaultBeforeTheImport()
    {
        var facts = new SetupFacts { HasCatalog = true, AgentServers = 5 };

        Assert.Equal([Done, Current, Waiting, Waiting], States(facts));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Steps_VaultUnlockedOrSkipped_MoveOnToTheImport(bool unlocked, bool skipped)
    {
        var facts = new SetupFacts { HasCatalog = true, VaultUnlocked = unlocked, VaultSkipped = skipped, AgentServers = 5 };

        Assert.Equal([Done, Done, Current, Waiting], States(facts));
    }

    [Fact]
    public void Steps_ConnectedCatalogWithServers_SkipTheImport()
    {
        var facts = new SetupFacts { HasCatalog = true, VaultUnlocked = true, CatalogServers = 12, AgentServers = 5, Pending = 4 };

        Assert.Equal([Done, Done, Done, Current], States(facts));
    }

    [Fact]
    public void Steps_AgentsWithoutServers_HaveNothingToImport()
    {
        var facts = new SetupFacts { HasCatalog = true, VaultSkipped = true };

        Assert.True(SetupGuide.IsFinished(SetupGuide.Steps(facts)));
    }

    [Fact]
    public void Steps_ImportSkippedAndNothingPending_AreFinished()
    {
        var facts = new SetupFacts { HasCatalog = true, VaultSkipped = true, AgentServers = 5, ImportSkipped = true };

        Assert.True(SetupGuide.IsFinished(SetupGuide.Steps(facts)));
    }

    [Fact]
    public void Steps_ChangesWaiting_AreNotFinished()
    {
        var facts = new SetupFacts { HasCatalog = true, VaultUnlocked = true, CatalogServers = 2, Pending = 1 };

        Assert.False(SetupGuide.IsFinished(SetupGuide.Steps(facts)));
    }
}
