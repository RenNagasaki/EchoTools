using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Echotools.ReleaseTool.Changelog;
using Echotools.ReleaseTool.Cli;
using Echotools.ReleaseTool.Json;
using Echotools.ReleaseTool.Output;
using Echotools.ReleaseTool.Versioning;

namespace Echotools.ReleaseTool.Commands;

internal sealed class CheckInputsCommand(IToolOutput output) : ICommand
{
    public string Name => "check-inputs";

    public IReadOnlyCollection<string> Options { get; } =
        ["tag", "plugin", "csproj", ChangelogSource.DirectoryOption, ChangelogSource.FileOption, "checklist", "manifest", "zip",
         "env-out"];

    public Task<int> RunAsync(CommandArguments arguments, CancellationToken cancellationToken)
    {
        var tag = arguments.Required("tag");
        var plugin = arguments.Required("plugin");
        var csproj = arguments.Required("csproj");
        var checklist = arguments.Optional("checklist");
        var manifest = arguments.Required("manifest");
        var zip = arguments.Required("zip");
        var envOut = arguments.Required("env-out");
        var changelog = ChangelogSource.FromArguments(arguments, plugin, tag);

        PluginTag.Parse(tag);
        CheckCsproj(csproj, tag, changelog.RequiredEmbeddedResources);
        changelog.Check();
        if (checklist != null)
            CheckChecklist(checklist, tag);
        var apiLevel = CheckManifest(manifest, tag);
        CheckZip(zip, plugin);

        EnvFile.Write(envOut, [new("RELEASE_API_LEVEL", apiLevel.ToString(System.Globalization.CultureInfo.InvariantCulture))]);
        output.Line($"inputs for {tag} are consistent (Dalamud API level {apiLevel})");
        return Task.FromResult(0);
    }

    private static void CheckCsproj(string path, string tag, IReadOnlyList<string> requiredEmbeddedResources)
    {
        if (!File.Exists(path))
            throw new ReleaseToolException($"csproj {path} does not exist");
        XDocument project;
        try
        {
            project = XDocument.Load(path);
        }
        catch (XmlException e)
        {
            throw new ReleaseToolException($"csproj {path} is not valid XML: {e.Message}");
        }

        var version = project.Descendants().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value.Trim();
        if (version != tag)
            throw new ReleaseToolException($"tag {tag} does not match the csproj <Version> '{version ?? "(missing)"}'");

        var embedded = project.Descendants()
            .Where(e => e.Name.LocalName == "EmbeddedResource")
            .Select(e => e.Attribute("Include")?.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var include in requiredEmbeddedResources)
        {
            if (!embedded.Contains(include))
                throw new ReleaseToolException($"csproj has no <EmbeddedResource Include=\"{include}\" />");
        }
    }

    private static void CheckChecklist(string path, string tag)
    {
        var json = JsonRead.ParseFile(path, "checklist") as JsonObject
                   ?? throw new ReleaseToolException($"checklist {path} is not a JSON object");
        var version = JsonRead.String(json, "version");
        if (version != tag)
            throw new ReleaseToolException($"checklist \"version\" '{version ?? "(missing)"}' does not match tag {tag}");
    }

    private static int CheckManifest(string path, string tag)
    {
        var json = JsonRead.ParseFile(path, "manifest") as JsonObject
                   ?? throw new ReleaseToolException($"manifest {path} is not a JSON object");
        var version = JsonRead.String(json, "AssemblyVersion");
        if (version != tag)
            throw new ReleaseToolException($"manifest AssemblyVersion '{version ?? "(missing)"}' does not match tag {tag}");
        return JsonRead.Int(json, "DalamudApiLevel")
               ?? throw new ReleaseToolException($"manifest {path} has no numeric DalamudApiLevel");
    }

    private static void CheckZip(string path, string plugin)
    {
        if (!File.Exists(path))
            throw new ReleaseToolException($"zip {path} does not exist");
        HashSet<string> entries;
        try
        {
            using var archive = ZipFile.OpenRead(path);
            entries = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
        }
        catch (InvalidDataException e)
        {
            throw new ReleaseToolException($"zip {path} is not a valid zip: {e.Message}");
        }

        foreach (var required in new[] { $"{plugin}.dll", $"{plugin}.json" })
        {
            if (!entries.Contains(required))
                throw new ReleaseToolException($"zip {path} has no {required} at its root");
        }
    }
}
