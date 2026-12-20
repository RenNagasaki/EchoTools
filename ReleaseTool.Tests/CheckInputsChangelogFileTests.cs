using System.IO.Compression;
using System.Text;
using Echotools.ReleaseTool.Commands;
using Echotools.ReleaseTool.Tests.TestSupport;

namespace Echotools.ReleaseTool.Tests;

public sealed class CheckInputsChangelogFileTests : IDisposable
{
    private const string Tag = "1.0.0.1";
    private const string Plugin = "Echosync";
    private readonly TempDir _dir = new();
    private readonly ToolHarness _tool = new();
    private readonly string _changelog;
    private readonly string _envOut;

    public CheckInputsChangelogFileTests()
    {
        _dir.Write("Echosync.csproj",
            "<Project Sdk=\"Dalamud.NET.Sdk/15.0.0\">\n" +
            "  <PropertyGroup>\n" +
            $"    <Version>{Tag}</Version>\n" +
            "  </PropertyGroup>\n" +
            "</Project>\n");
        _dir.Write("Echosync.json",
            $"{{\n  \"InternalName\": \"Echosync\",\n  \"AssemblyVersion\": \"{Tag}\",\n  \"DalamudApiLevel\": 15\n}}\n");
        WriteZip("Echosync.dll", "Echosync.json", "Echosync.deps.json");
        _changelog = _dir.Write("Changelog.md", $"# Echosync {Tag}\n\n- Synced cutscene skip.\n");
        _envOut = _dir.File("release.env");
    }

    public void Dispose() => _dir.Dispose();

    private void WriteZip(params string[] entries)
    {
        var path = _dir.File("latest.zip");
        File.Delete(path);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(entry).Open());
            writer.Write("content of " + entry);
        }
    }

    private Task<int> RunAsync(params string[] changelogArgs)
    {
        string[] args =
        [
            "check-inputs", "--tag", Tag, "--plugin", Plugin, "--csproj", _dir.File("Echosync.csproj"),
            .. changelogArgs, "--manifest", _dir.File("Echosync.json"), "--zip", _dir.File("latest.zip"),
            "--env-out", _envOut,
        ];
        return _tool.RunAsync(new CheckInputsCommand(_tool.Output), args);
    }

    private Task<int> RunWithFileAsync() => RunAsync("--changelog", _changelog);

    private async Task AssertRefused(string expectedError, Task<int> run)
    {
        var exit = await run;

        Assert.Equal(1, exit);
        Assert.Equal($"error: {expectedError}\n", _tool.Stderr);
        Assert.False(File.Exists(_envOut));
    }

    [Fact]
    public async Task MatchingHeading_PassesWithoutChecklistAndWritesTheApiLevel()
    {
        var exit = await RunWithFileAsync();

        Assert.Equal(0, exit);
        Assert.Equal("RELEASE_API_LEVEL=15\n", File.ReadAllText(_envOut));
        Assert.Equal("inputs for 1.0.0.1 are consistent (Dalamud API level 15)\n", _tool.Stdout);
        Assert.Equal("", _tool.Stderr);
    }

    [Fact]
    public async Task HeadingOfAnOlderVersion_IsRefusedNamingBothVersions()
    {
        File.WriteAllText(_changelog, "# Echosync 1.0.0.0\n\n- Synced cutscene skip.\n");

        await AssertRefused($"changelog {_changelog} starts with '# Echosync 1.0.0.0', expected '# Echosync 1.0.0.1'",
            RunWithFileAsync());
    }

    [Fact]
    public async Task HeadingOfAnotherPlugin_IsRefused()
    {
        File.WriteAllText(_changelog, "# Echokraut 1.0.0.1\n\n- Something.\n");

        await AssertRefused($"changelog {_changelog} starts with '# Echokraut 1.0.0.1', expected '# Echosync 1.0.0.1'",
            RunWithFileAsync());
    }

    [Theory]
    [InlineData("# Echosync 1.0.0.1\n")]
    [InlineData("# Echosync 1.0.0.1\n\n  \n")]
    [InlineData("\n\n")]
    [InlineData("")]
    public async Task HeadingOnlyOrEmpty_IsRefusedAsBlank(string content)
    {
        File.WriteAllText(_changelog, content);

        await AssertRefused($"changelog {_changelog} is blank", RunWithFileAsync());
    }

    [Fact]
    public async Task MissingFile_IsRefused()
    {
        File.Delete(_changelog);

        await AssertRefused($"changelog {_changelog} does not exist", RunWithFileAsync());
    }

    [Fact]
    public async Task ByteOrderMarkAndCrLfLineEnds_Pass()
    {
        File.WriteAllText(_changelog, "\r\n# Echosync 1.0.0.1\r\n\r\n- Synced cutscene skip.\r\n", new UTF8Encoding(true));

        var exit = await RunWithFileAsync();

        Assert.Equal(0, exit);
        Assert.Equal("RELEASE_API_LEVEL=15\n", File.ReadAllText(_envOut));
    }

    [Fact]
    public async Task BothChangelogOptions_AreRefused()
    {
        var directory = Path.Combine(_dir.Path, "Changelogs");
        Directory.CreateDirectory(directory);

        await AssertRefused("check-inputs: give exactly one of --changelogs <dir> or --changelog <file.md>",
            RunAsync("--changelogs", directory, "--changelog", _changelog));
    }

    [Fact]
    public async Task NoChangelogOption_IsRefused()
    {
        await AssertRefused("check-inputs: give exactly one of --changelogs <dir> or --changelog <file.md>", RunAsync());
    }

    [Fact]
    public async Task ZipWithoutThePluginDll_IsRefusedNamingTheEntry()
    {
        WriteZip("Echosync.json", "Echokraut.dll");

        await AssertRefused($"zip {_dir.File("latest.zip")} has no Echosync.dll at its root", RunWithFileAsync());
    }

    [Fact]
    public async Task GivenChecklist_IsStillChecked()
    {
        var checklist = _dir.Write("checklist.json", "{\n  \"version\": \"1.0.0.0\"\n}\n");

        await AssertRefused("checklist \"version\" '1.0.0.0' does not match tag 1.0.0.1",
            RunAsync("--changelog", _changelog, "--checklist", checklist));
    }
}
