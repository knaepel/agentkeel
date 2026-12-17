using AgentKeel.Core.Launch;

namespace AgentKeel.Core.Tests;

public class CommandLineTests
{
    private const string WindowsPath = @"C:\Windows\system32;C:\Program Files\nodejs\";
    private const string PathExt = ".COM;.EXE;.BAT;.CMD";

    [Fact]
    public void Resolve_WindowsNpx_FindsCmdShimThroughPathExt()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Program Files\nodejs\npx.cmd" };

        var resolved = CommandLine.Resolve("npx", WindowsPath, PathExt, windows: true, existing.Contains);

        Assert.Equal(@"C:\Program Files\nodejs\npx.cmd", resolved, ignoreCase: true);
    }

    [Fact]
    public void Resolve_WindowsFileWithoutExecutableExtension_IsIgnored()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Program Files\nodejs\npx", @"C:\Program Files\nodejs\npx.cmd" };

        var resolved = CommandLine.Resolve("npx", WindowsPath, PathExt, windows: true, existing.Contains);

        Assert.Equal(@"C:\Program Files\nodejs\npx.cmd", resolved, ignoreCase: true);
    }

    [Fact]
    public void Resolve_LinuxCommand_SearchesPathInOrder()
    {
        var existing = new HashSet<string>(StringComparer.Ordinal) { "/usr/bin/uvx", "/home/alex/.local/bin/uvx" };

        var resolved = CommandLine.Resolve("uvx", "/home/alex/.local/bin:/usr/bin", null, windows: false, existing.Contains);

        Assert.Equal("/home/alex/.local/bin/uvx", resolved);
    }

    [Fact]
    public void Resolve_Unknown_ReturnsNull()
    {
        Assert.Null(CommandLine.Resolve("missing", "/usr/bin", null, windows: false, _ => false));
    }

    [Fact]
    public void CmdArguments_SpacesAndMetacharacters_QuotedAndCaretEscaped()
    {
        var result = CommandLine.CmdArguments(@"C:\Program Files\nodejs\npx.cmd", ["-y", "a&b", "say \"hi\""]);

        Assert.Equal(@"/d /s /c ""C:\Program^ Files\nodejs\npx.cmd ^""-y^"" ^""a^&b^"" ^""say^ \^""hi\^""^""""", result);
    }

    [Fact]
    public void CmdArguments_NpmBinShim_EscapesTwice()
    {
        var result = CommandLine.CmdArguments(@"C:\work\node_modules\.bin\server.cmd", ["a&b"]);

        Assert.EndsWith(@" ^^^""a^^^&b^^^""""", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("${PORT:-8080}", "8080")]
    [InlineData("${HOME:-/tmp}/data", "/home/alex/data")]
    [InlineData("${EMPTY:-}", "")]
    public void Expand_VariableWithDefault_UsesTheValueOrTheDefault(string value, string expected) =>
        Assert.Equal(expected, CommandLine.Expand(value, name => name == "HOME" ? "/home/alex" : null));

    [Fact]
    public void Expand_KnownAndUnknownVariables_ReplacesOnlyKnown()
    {
        var result = CommandLine.Expand("${HOME}/data:${MISSING}", name => name == "HOME" ? "/home/alex" : null);

        Assert.Equal("/home/alex/data:${MISSING}", result);
    }
}
