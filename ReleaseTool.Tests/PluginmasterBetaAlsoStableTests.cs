using System.Text.Json.Nodes;
using Echotools.ReleaseTool.Commands;
using Echotools.ReleaseTool.Tests.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace Echotools.ReleaseTool.Tests;

public sealed class PluginmasterBetaAlsoStableTests : IDisposable
{
    private const string Url = "https://github.com/RenNagasaki/Echosync/releases/download/1.0.0.1/latest.zip";
    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 6, 0, 0, TimeSpan.Zero));
    private readonly string _pluginmaster;
    private readonly string _rolloutDir;
    private readonly string _rolloutFile;
    private ToolHarness _tool = new();

    public PluginmasterBetaAlsoStableTests()
    {
        _pluginmaster = _dir.File("pluginmaster.json");
        File.Copy(Fixtures.PluginmasterPath, _pluginmaster);
        _rolloutDir = Path.Combine(_dir.Path, "rollout");
        _rolloutFile = Path.Combine(_rolloutDir, "Echosync.json");
    }

    public void Dispose() => _dir.Dispose();

    private Task<int> RunAsync(bool alsoStable = false, bool dryRun = false)
    {
        _tool = new ToolHarness();
        string[] args =
        [
            "pluginmaster-beta", "--pluginmaster", _pluginmaster, "--rollout-dir", _rolloutDir, "--plugin", "Echosync",
            "--tag", "1.0.0.1", "--api-level", "15", "--download-url", Url,
            .. alsoStable ? new[] { "--also-stable" } : [], .. dryRun ? new[] { "--dry-run" } : [],
        ];
        return _tool.RunAsync(new PluginmasterBetaCommand(_time, _tool.Output), args);
    }

    private static JsonArray Plugins(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsArray();

    private static JsonObject EntryOf(JsonArray plugins, string name) =>
        plugins.OfType<JsonObject>().Single(p => (string)p["InternalName"]! == name);

    private static string[] ChangedFields(JsonObject before, JsonObject after) =>
        after.Select(property => property.Key)
            .Where(name => !before.ContainsKey(name) || !JsonNode.DeepEquals(before[name], after[name]))
            .ToArray();

    private JsonObject EchosyncBefore => EntryOf(Plugins(Fixtures.PluginmasterPath), "Echosync");

    private JsonObject EchosyncAfter => EntryOf(Plugins(_pluginmaster), "Echosync");

    private void AssertOtherEntriesUnchanged()
    {
        var before = Plugins(Fixtures.PluginmasterPath);
        var after = Plugins(_pluginmaster);
        Assert.Equal(before.Count, after.Count);
        foreach (var name in new[] { "Echokraut", "Echorama", "ActionEffectRange" })
            Assert.True(JsonNode.DeepEquals(EntryOf(before, name), EntryOf(after, name)), name);
    }

    private static string Rollout(string betaSince) =>
        "{\n" +
        "  \"plugin\": \"Echosync\",\n" +
        "  \"version\": \"1.0.0.1\",\n" +
        "  \"apiLevel\": 15,\n" +
        $"  \"downloadUrl\": \"{Url}\",\n" +
        $"  \"betaSince\": \"{betaSince}\",\n" +
        "  \"hold\": false\n" +
        "}\n";

    [Fact]
    public async Task TestingOnly_ChangesExactlyTheThreeTestingFieldsOfTheRealEntry()
    {
        var exit = await RunAsync();

        Assert.Equal(0, exit);
        var after = EchosyncAfter;
        Assert.Equal(new[] { "TestingAssemblyVersion", "DownloadLinkTesting", "TestingDalamudApiLevel" },
            ChangedFields(EchosyncBefore, after));
        Assert.Equal("TestingDalamudApiLevel", after.Last().Key);
        Assert.Equal("1.0.0.1", (string)after["TestingAssemblyVersion"]!);
        Assert.Equal(15, (int)after["TestingDalamudApiLevel"]!);
        Assert.Equal(Url, (string)after["DownloadLinkTesting"]!);
        Assert.Equal("0.10.0.0", (string)after["AssemblyVersion"]!);
        Assert.Equal(14, (int)after["DalamudApiLevel"]!);
        AssertOtherEntriesUnchanged();
    }

    [Fact]
    public async Task AlsoStable_SetsBothChannelsToTheSameVersionAndWritesTheRolloutFile()
    {
        var exit = await RunAsync(alsoStable: true);

        Assert.Equal(0, exit);
        var after = EchosyncAfter;
        Assert.Equal(
            new[]
            {
                "AssemblyVersion", "TestingAssemblyVersion", "DalamudApiLevel", "DownloadLinkInstall", "DownloadLinkTesting",
                "DownloadLinkUpdate", "TestingDalamudApiLevel",
            },
            ChangedFields(EchosyncBefore, after));
        Assert.Equal("1.0.0.1", (string)after["AssemblyVersion"]!);
        Assert.Equal("1.0.0.1", (string)after["TestingAssemblyVersion"]!);
        Assert.Equal(15, (int)after["DalamudApiLevel"]!);
        Assert.Equal(15, (int)after["TestingDalamudApiLevel"]!);
        Assert.Equal(Url, (string)after["DownloadLinkInstall"]!);
        Assert.Equal(Url, (string)after["DownloadLinkTesting"]!);
        Assert.Equal(Url, (string)after["DownloadLinkUpdate"]!);
        AssertOtherEntriesUnchanged();
        Assert.Equal(Rollout("2026-12-10T06:00:00Z"), File.ReadAllText(_rolloutFile));
        Assert.Equal(
            "testing channel of Echosync set to 1.0.0.1 (Dalamud API level 15)\n" +
            "stable channel of Echosync set to 1.0.0.1 (Dalamud API level 15)\n" +
            $"rollout file {_rolloutFile}: betaSince 2026-12-10T06:00:00Z\n",
            _tool.Stdout);
    }

    [Fact]
    public async Task AlsoStable_ThenPromote_SaysAlreadyPromotedAndLeavesTheFileUnchanged()
    {
        await RunAsync(alsoStable: true);
        var afterBeta = File.ReadAllBytes(_pluginmaster);
        _time.Advance(TimeSpan.FromDays(4));
        var promote = new ToolHarness();

        var exit = await promote.RunAsync(new PluginmasterPromoteCommand(_time, promote.Output),
            "pluginmaster-promote", "--pluginmaster", _pluginmaster, "--rollout-dir", _rolloutDir, "--min-age-days", "3");

        Assert.Equal(0, exit);
        Assert.Equal("skip Echosync: 1.0.0.1 already promoted\nnothing to promote\n", promote.Stdout);
        Assert.Equal(afterBeta, File.ReadAllBytes(_pluginmaster));
    }

    [Fact]
    public async Task AlsoStable_Rerun_IsAlreadyPromotedAndWritesNothing()
    {
        await RunAsync(alsoStable: true);
        var afterFirst = File.ReadAllBytes(_pluginmaster);
        _time.Advance(TimeSpan.FromDays(1));

        var exit = await RunAsync(alsoStable: true);

        Assert.Equal(0, exit);
        Assert.Equal("already promoted\n", _tool.Stdout);
        Assert.Equal(afterFirst, File.ReadAllBytes(_pluginmaster));
        Assert.Equal(Rollout("2026-12-10T06:00:00Z"), File.ReadAllText(_rolloutFile));
    }

    [Fact]
    public async Task AlsoStable_AfterATestingOnlyRun_SetsStableAndKeepsBetaSince()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromDays(1));

        var exit = await RunAsync(alsoStable: true);

        Assert.Equal(0, exit);
        var after = EchosyncAfter;
        Assert.Equal("1.0.0.1", (string)after["AssemblyVersion"]!);
        Assert.Equal(15, (int)after["DalamudApiLevel"]!);
        Assert.Equal(Url, (string)after["DownloadLinkInstall"]!);
        Assert.Equal(Url, (string)after["DownloadLinkUpdate"]!);
        Assert.Equal(Rollout("2026-12-10T06:00:00Z"), File.ReadAllText(_rolloutFile));
    }

    [Fact]
    public async Task AlsoStable_DryRun_PrintsBothChannelsAndWritesNothing()
    {
        await RunAsync(alsoStable: true, dryRun: true);
        var dryOutput = _tool.Stdout;

        Assert.Equal(Fixtures.Bytes("pluginmaster.json"), File.ReadAllBytes(_pluginmaster));
        Assert.False(Directory.Exists(_rolloutDir));

        await RunAsync(alsoStable: true);
        Assert.Equal(_tool.Stdout, dryOutput);
        Assert.Contains("stable channel of Echosync set to 1.0.0.1 (Dalamud API level 15)\n", dryOutput);
    }
}
