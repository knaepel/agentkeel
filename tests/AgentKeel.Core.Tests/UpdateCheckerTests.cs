using System.Net;
using System.Text;
using System.Text.Json;
using AgentKeel.Core.Updates;

namespace AgentKeel.Core.Tests;

public sealed class UpdateCheckerTests : IDisposable
{
    private static readonly Version Installed = new(0, 3, 5);
    private static readonly DateTimeOffset Now = new(2026, 6, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("agentkeel-test-").FullName;
    private readonly StubHandler _github = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private UpdateChecker Checker() => new(new HttpClient(_github), Path.Combine(_root, "state", "update-check.json"));

    [Fact]
    public void Newer_NewerReleases_ReturnsLatestWithEveryNoteInBetween()
    {
        var releases = TestData.Releases(
            TestData.Release("v0.3.5", "installed"),
            TestData.Release("v0.4.0", "\n### Added\n\n- Update check\n"),
            TestData.Release("v0.10.0", "### Fixed\n\n- A crash"),
            TestData.Release("v0.3.4", "older"));

        var update = UpdateChecker.Newer(Installed, releases);

        Assert.NotNull(update);
        Assert.Equal(new Version(0, 10, 0), update.Latest);
        Assert.Equal("https://github.com/knaepel/agentkeel/releases/tag/v0.10.0", update.Url);
        Assert.Equal(
            [new ReleaseNote(new Version(0, 10, 0), "### Fixed\n\n- A crash"), new ReleaseNote(new Version(0, 4, 0), "### Added\n\n- Update check")],
            update.Notes);
    }

    [Fact]
    public void Newer_OnlyInstalledAndOlderReleases_ReturnsNull()
    {
        var releases = TestData.Releases(TestData.Release("v0.3.5"), TestData.Release("v0.3.4"));

        Assert.Null(UpdateChecker.Newer(Installed, releases));
    }

    [Fact]
    public void Newer_DraftsPreReleasesAndForeignTags_AreIgnored()
    {
        var releases = TestData.Releases(
            TestData.Release("v0.5.0", draft: true),
            TestData.Release("v0.6.0", prerelease: true),
            TestData.Release("v0.7.0-rc1"),
            TestData.Release("nightly"),
            TestData.Release("v1"));

        Assert.Null(UpdateChecker.Newer(Installed, releases));
    }

    [Fact]
    public void Newer_NoReleases_ReturnsNull()
    {
        Assert.Null(UpdateChecker.Newer(Installed, "[]"));
    }

    [Theory]
    [InlineData("{\"message\":\"Not Found\"}")]
    [InlineData("<html>")]
    public void Newer_NotAReleaseList_Throws(string body)
    {
        Assert.ThrowsAny<JsonException>(() => UpdateChecker.Newer(Installed, body));
    }

    [Fact]
    public async Task Check_NewerRelease_ReportsItAndRemembersTheList()
    {
        _github.Body = TestData.Releases(TestData.Release("v0.4.0", "notes"));
        var checker = Checker();

        var check = await checker.CheckAsync(Installed, Now, TestContext.Current.CancellationToken);

        Assert.Null(check.Error);
        Assert.Equal(new Version(0, 4, 0), check.Update?.Latest);
        Assert.Equal(UpdateChecker.ReleasesApi, _github.Requested);
        Assert.Equal(new Version(0, 4, 0), Checker().Last(Installed)?.Latest);
        Assert.Null(Checker().Last(new Version(0, 4, 0)));
    }

    [Fact]
    public async Task Check_Fetched_IsDueAgainAfterADay()
    {
        _github.Body = TestData.Releases();
        var checker = Checker();
        Assert.True(checker.IsDue(Now));

        await checker.CheckAsync(Installed, Now, TestContext.Current.CancellationToken);

        Assert.False(checker.IsDue(Now.AddHours(23)));
        Assert.True(checker.IsDue(Now.AddHours(24)));
    }

    [Fact]
    public async Task Check_GitHubRefuses_ReportsTheStatusAndStaysDue()
    {
        _github.Status = HttpStatusCode.Forbidden;
        var checker = Checker();

        var check = await checker.CheckAsync(Installed, Now, TestContext.Current.CancellationToken);

        Assert.Null(check.Update);
        Assert.Equal("GitHub answered 403.", check.Error);
        Assert.True(checker.IsDue(Now));
    }

    [Fact]
    public async Task Check_NoNetwork_ReportsTheError()
    {
        _github.Failure = new HttpRequestException("No route to host.");

        var check = await Checker().CheckAsync(Installed, Now, TestContext.Current.CancellationToken);

        Assert.Null(check.Update);
        Assert.Equal("No route to host.", check.Error);
    }

    [Fact]
    public async Task Check_UnreadableAnswer_ReportsAnErrorAndKeepsTheLastList()
    {
        var checker = Checker();
        _github.Body = TestData.Releases(TestData.Release("v0.4.0"));
        await checker.CheckAsync(Installed, Now, TestContext.Current.CancellationToken);
        _github.Body = "<html>";

        var check = await checker.CheckAsync(Installed, Now.AddDays(1), TestContext.Current.CancellationToken);

        Assert.NotNull(check.Error);
        Assert.Equal(new Version(0, 4, 0), checker.Last(Installed)?.Latest);
    }

    [Fact]
    public void Last_DamagedStateFile_CountsAsNeverChecked()
    {
        Directory.CreateDirectory(Path.Combine(_root, "state"));
        File.WriteAllText(Path.Combine(_root, "state", "update-check.json"), "{ not json");
        var checker = Checker();

        Assert.Null(checker.Last(Installed));
        Assert.True(checker.IsDue(Now));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v0.10.0", "0.10.0")]
    public void FromTag_ReleaseTag_IsItsVersion(string tag, string expected)
    {
        Assert.Equal(Version.Parse(expected), AppVersion.FromTag(tag));
    }

    [Theory]
    [InlineData("v1.2.3-rc1")]
    [InlineData("v1.2")]
    [InlineData("v1.2.3.4")]
    [InlineData("nightly")]
    [InlineData("")]
    [InlineData(null)]
    public void FromTag_AnythingElse_IsNull(string? tag)
    {
        Assert.Null(AppVersion.FromTag(tag));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public string Body { get; set; } = "[]";

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public HttpRequestException? Failure { get; set; }

        public string? Requested { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri!.AbsoluteUri;
            return Failure is not null
                ? Task.FromException<HttpResponseMessage>(Failure)
                : Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8) });
        }
    }
}
