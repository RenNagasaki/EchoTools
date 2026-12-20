using Echotools.ReleaseTool.Cli;

namespace Echotools.ReleaseTool.Changelog;

internal abstract class ChangelogSource
{
    public const string DirectoryOption = "changelogs";
    public const string FileOption = "changelog";

    public abstract IReadOnlyList<string> RequiredEmbeddedResources { get; }

    public abstract void Check();

    public abstract string BuildReleaseBody();

    public static ChangelogSource FromArguments(CommandArguments arguments, string plugin, string tag)
    {
        var directory = arguments.Optional(DirectoryOption);
        var file = arguments.Optional(FileOption);
        if ((directory == null) == (file == null))
            throw new ReleaseToolException(
                $"{arguments.Command}: give exactly one of --{DirectoryOption} <dir> or --{FileOption} <file.md>");
        return directory != null
            ? new TextChangelogs(directory, tag)
            : new MarkdownChangelog(file!, plugin, tag);
    }
}

internal sealed class TextChangelogs(string directory, string tag) : ChangelogSource
{
    private static readonly string[] Languages = ["EN", "DE"];

    public override IReadOnlyList<string> RequiredEmbeddedResources =>
        Languages.Select(language => $"Resources\\Changelogs\\v{tag}_{language}.txt").ToList();

    public override void Check()
    {
        foreach (var language in Languages)
        {
            var path = ReleaseBodyBuilder.ChangelogPath(directory, tag, language);
            if (!File.Exists(path))
                throw new ReleaseToolException($"changelog {path} does not exist");
            if (ChangelogMarkdownConverter.IsBlank(File.ReadAllText(path)))
                throw new ReleaseToolException($"changelog {path} is blank");
        }
    }

    public override string BuildReleaseBody() => ReleaseBodyBuilder.Build(directory, tag);
}

internal sealed class MarkdownChangelog(string path, string plugin, string tag) : ChangelogSource
{
    private const char ByteOrderMark = (char)0xFEFF;

    public override IReadOnlyList<string> RequiredEmbeddedResources => [];

    public override void Check() => ReadBody();

    public override string BuildReleaseBody() => ReleaseBodyBuilder.EnsureLength(ReadBody());

    private string ReadBody()
    {
        if (!File.Exists(path))
            throw new ReleaseToolException($"changelog {path} does not exist");
        var text = File.ReadAllText(path).TrimStart(ByteOrderMark).Replace("\r\n", "\n", StringComparison.Ordinal);

        var lines = text.Split('\n');
        var headingIndex = Array.FindIndex(lines, line => line.Trim().Length > 0);
        if (headingIndex < 0)
            throw new ReleaseToolException($"changelog {path} is blank");

        var expected = $"# {plugin} {tag}";
        var heading = lines[headingIndex].TrimEnd();
        if (heading != expected)
            throw new ReleaseToolException($"changelog {path} starts with '{heading}', expected '{expected}'");

        var body = string.Join("\n", lines.Skip(headingIndex + 1));
        if (body.Trim().Length == 0)
            throw new ReleaseToolException($"changelog {path} is blank");
        return body;
    }
}
