using System.Net;
using System.Security.Cryptography;
using Echotools.ReleaseTool.Commands;
using Echotools.ReleaseTool.GitHub;
using Echotools.ReleaseTool.Tests.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace Echotools.ReleaseTool.Tests;

public sealed class GitHubReleaseChangelogFileTests : IDisposable
{
    private const string Tag = "1.0.0.1";
    private const long ReleaseId = 11;
    private const string Body = "\nFirst release on Dalamud API 15.\n\n## Changes\n\n- Synced cutscene skip.\n- Native windows.\n";

    private readonly TempDir _dir = new();
    private readonly FakeGitHubHandler _github = new();
    private readonly ToolHarness _tool = new();
    private readonly string _about;
    private readonly string _changelog;
    private readonly string _zip;
    private readonly byte[] _zipBytes = Enumerable.Range(0, 512).Select(i => (byte)(i * 3)).ToArray();

    public GitHubReleaseChangelogFileTests()
    {
        _about = _dir.Write("about.json", $"{{\n  \"repository\": \"{GitHubJson.Repository}\"\n}}\n");
        _changelog = _dir.Write("Changelog.md", $"# Echosync {Tag}\n{Body}");
        _zip = _dir.File("latest.zip");
        File.WriteAllBytes(_zip, _zipBytes);
    }

    public void Dispose() => _dir.Dispose();

    private string LocalDigest => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(_zipBytes));

    private Task<int> RunAsync()
    {
        var factory = new GitHubReleaseClientFactory(_github, name => name == "GITHUB_PAT" ? "ghp_test" : null, new FakeTimeProvider());
        return _tool.RunAsync(new GitHubReleaseCommand(factory, _tool.Output),
            "github-release", "--about", _about, "--plugin", "Echosync", "--tag", Tag, "--zip", _zip, "--changelog", _changelog);
    }

    private void NewReleaseScenario()
    {
        _github.On(HttpMethod.Get, $"{GitHubJson.Api}/git/ref/tags/{Tag}", HttpStatusCode.OK, GitHubJson.TagRef(Tag));
        _github.On(HttpMethod.Get, $"{GitHubJson.Api}/releases?per_page=100", HttpStatusCode.OK, GitHubJson.List());
        _github.On(HttpMethod.Post, $"{GitHubJson.Api}/releases", HttpStatusCode.Created,
            GitHubJson.Release(ReleaseId, Tag, draft: true).ToJsonString());
        _github.On(HttpMethod.Post, GitHubJson.UploadUrl(ReleaseId), HttpStatusCode.Created,
            GitHubJson.Asset(21, "uploaded", _zipBytes.Length, LocalDigest).ToJsonString());
        _github.On(HttpMethod.Patch, $"{GitHubJson.Api}/releases/{ReleaseId}", HttpStatusCode.OK,
            GitHubJson.Release(ReleaseId, Tag, draft: false, GitHubJson.Asset(21, "uploaded", _zipBytes.Length, LocalDigest))
                .ToJsonString());
    }

    [Fact]
    public async Task NewRelease_DraftHasThePluginTitleAndTheFileWithoutItsHeadingAsBody()
    {
        NewReleaseScenario();

        var exit = await RunAsync();

        Assert.Equal(0, exit);
        var create = _github.Requests.Single(r => r.Method == HttpMethod.Post && r.Url == $"{GitHubJson.Api}/releases").BodyJson;
        Assert.Equal("Echosync - v.1.0.0.1", (string)create["name"]!);
        Assert.Equal(Body, (string)create["body"]!);
        Assert.Equal("", _tool.Stderr);
    }

    [Fact]
    public async Task CrLfFileWithByteOrderMark_GivesTheSameBody()
    {
        NewReleaseScenario();
        File.WriteAllText(_changelog, $"# Echosync {Tag}\n{Body}".Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));

        var exit = await RunAsync();

        Assert.Equal(0, exit);
        var create = _github.Requests.Single(r => r.Method == HttpMethod.Post && r.Url == $"{GitHubJson.Api}/releases").BodyJson;
        Assert.Equal(Body, (string)create["body"]!);
    }

    [Fact]
    public async Task HeadingMismatch_IsRefusedBeforeAnyRequest()
    {
        NewReleaseScenario();
        File.WriteAllText(_changelog, $"# Echosync 1.0.0.0\n{Body}");

        var exit = await RunAsync();

        Assert.Equal(1, exit);
        Assert.Equal($"error: changelog {_changelog} starts with '# Echosync 1.0.0.0', expected '# Echosync 1.0.0.1'\n",
            _tool.Stderr);
        Assert.Empty(_github.Requests);
    }

    [Fact]
    public async Task BodyOverTheLimit_IsRefusedBeforeAnyRequest()
    {
        File.WriteAllText(_changelog, $"# Echosync {Tag}\n" + new string('x', 125001));

        var exit = await RunAsync();

        Assert.Equal(1, exit);
        Assert.Equal("error: release body has 125001 characters, more than the 125000 GitHub accepts\n", _tool.Stderr);
        Assert.Empty(_github.Requests);
    }
}
