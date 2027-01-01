using AgentKeel.Core.Catalog;

namespace AgentKeel.Core.Tests;

public class KeelSettingsTests
{
    [Fact]
    public void Parse_NoUpdateKey_ChecksForUpdates()
    {
        Assert.True(KeelSettings.Parse("catalog = \"/home/alex/catalog\"\n").CheckUpdates);
    }

    [Fact]
    public void Serialize_UpdateCheckOff_SurvivesTheRoundTrip()
    {
        var settings = new KeelSettings { CatalogPath = "/home/alex/catalog", CheckUpdates = false };

        var loaded = KeelSettings.Parse(settings.Serialize());

        Assert.False(loaded.CheckUpdates);
        Assert.Equal("/home/alex/catalog", loaded.CatalogPath);
    }

    [Fact]
    public void Serialize_SetupPending_SurvivesTheRoundTrip()
    {
        var settings = new KeelSettings { CatalogPath = "/home/alex/catalog", SetupPending = true };

        Assert.True(KeelSettings.Parse(settings.Serialize()).SetupPending);
    }

    [Fact]
    public void Serialize_SetupFinished_LeavesNoKeyBehind()
    {
        var settings = new KeelSettings { CatalogPath = "/home/alex/catalog" };

        Assert.DoesNotContain("setup_pending", settings.Serialize(), StringComparison.Ordinal);
        Assert.False(KeelSettings.Parse(settings.Serialize()).SetupPending);
    }

    [Fact]
    public void Serialize_Language_SurvivesTheRoundTrip()
    {
        var settings = new KeelSettings { Language = "de" };

        Assert.Equal("de", KeelSettings.Parse(settings.Serialize()).Language);
    }

    [Fact]
    public void Serialize_DisabledAgents_SurviveTheRoundTrip()
    {
        var settings = new KeelSettings { DisabledAgents = ["vibe"] };

        Assert.Equal(["vibe"], KeelSettings.Parse(settings.Serialize()).DisabledAgents);
    }

    [Fact]
    public void Parse_NoLanguage_FollowsTheSystem()
    {
        Assert.Null(KeelSettings.Parse("auto_apply = false\n").Language);
    }
}
