using System.Text.Json.Nodes;

namespace AgentKeel.Core.Tests;

internal static partial class TestData
{
    /// <summary>One entry of GitHub's release list, as far as the update check reads it.</summary>
    public static JsonObject Release(string tag, string notes = "", bool prerelease = false, bool draft = false) => new()
    {
        ["tag_name"] = tag,
        ["name"] = tag,
        ["html_url"] = $"https://github.com/knaepel/agentkeel/releases/tag/{tag}",
        ["body"] = notes,
        ["draft"] = draft,
        ["prerelease"] = prerelease,
    };

    public static string Releases(params JsonObject[] releases) => new JsonArray([.. releases]).ToJsonString();
}
