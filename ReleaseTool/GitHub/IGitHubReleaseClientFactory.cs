namespace Echotools.ReleaseTool.GitHub;

internal interface IGitHubReleaseClientFactory
{
    IGitHubReleaseClient Create(string repository);
}
