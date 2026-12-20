# Echotools

Shared libraries for [Echotools](https://github.com/RenNagasaki) Dalamud plugins.

## Projects

### Logging (`Echotools.Logging`)

Thread-safe logging service designed for Dalamud plugins. Uses a dual-buffer pattern (ConcurrentBag → List) so worker threads can log freely while the UI reads safely on the main thread.

#### Features

- **Thread-safe** — log from any thread without locks
- **Per-source routing** — each `TextSource` gets its own log stream
- **Dual-buffer sync** — call `UpdateMainThreadLogs()` once per frame to drain worker-thread logs into main-thread lists
- **Event-driven UI updates** — subscribe to `LogUpdated` to know when new entries arrive
- **Dalamud integration** — all entries are also forwarded to Dalamud's `IPluginLog`
- **Tracked events** — `Start()`/`End()` pairs with auto-incrementing IDs for tracing operations

#### Setup

Add this repo as a git submodule in your plugin:

```bash
git submodule add https://github.com/RenNagasaki/Echotools.git Echotools
```

The GitHub repo mirrors `main` with its full history, fast-forward only, so you can pin the submodule
pointer to any `main` commit.

Reference the project in your `.csproj`:

```xml
<ProjectReference Include="..\Echotools\Logging\Logging.csproj" />
```

#### Usage

```csharp
using Echotools.Logging.DataClasses;
using Echotools.Logging.Enums;
using Echotools.Logging.Services;

// Create the service (pass Dalamud's IPluginLog)
var log = new LogService(pluginLog);

// Simple logging
var eventId = new EKEventId(0, TextSource.None);
log.Info(nameof(MyMethod), "Something happened", eventId);
log.Debug(nameof(MyMethod), "Debug details", eventId);
log.Error(nameof(MyMethod), "Something went wrong", eventId);

// Tracked events (auto-incrementing ID)
var eid = log.Start(nameof(MyMethod), TextSource.AddonTalk);
log.Info(nameof(MyMethod), "Processing dialogue", eid);
log.End(nameof(MyMethod), eid);

// In your UI update loop (once per frame)
log.UpdateMainThreadLogs();

// Read logs for display
List<LogMessage> entries = log.GetLogsForSource(TextSource.None);

// React to new log entries
log.LogUpdated += source => { /* mark UI dirty */ };

// Clear logs
log.ClearLogs(TextSource.None);
```

#### Log filter config

Use `LogSourceConfig` in your plugin's configuration to store per-source filter preferences:

```csharp
// In your Configuration class
public Dictionary<TextSource, LogSourceConfig> LogConfigs { get; set; } = new()
{
    [TextSource.None] = new LogSourceConfig(),
    [TextSource.Sync] = new LogSourceConfig(),
};
```

#### TextSource values

| Value | Used by |
|---|---|
| `None` | General / uncategorized logs |
| `Chat` | Chat message processing |
| `AddonTalk` | Dialogue addon hooks |
| `AddonBattleTalk` | Battle dialogue hooks |
| `AddonSelectString` | Selection menu hooks |
| `AddonCutsceneSelectString` | Cutscene selection hooks |
| `AddonBubble` | NPC bubble hooks |
| `VoiceTest` | Voice testing / preview |
| `Backend` | Backend / TTS service |
| `Sync` | Multiplayer synchronization |

Add new values to the enum as needed — unused sources cost nothing.

## DropDownRegistry

Opening a KamiToolKit dropdown reattaches its popup and a full-window collision node to the addon
root; only `Collapse` undoes that, and `Collapse` does nothing while the dropdown is disabled. A
window's node tree is internal, so register each dropdown per owner (the window) when it is built:

```csharp
registry.Register(this, "voice", voiceDropDown);   // DropDownNode<T>
var result = registry.CollapseOpen(this);          // also collapses disabled ones, re-disabling them
registry.Forget(this);                             // on setup and finalize, before the nodes go away
```

`CollapseOpen` returns the collapsed names and the failed ones with a reason; one failure does not
stop the others. Use one `DropDownRegistry` per plugin. Tests can register a fake
`IRegisteredDropDown`.

## Release tool (`Echotools.ReleaseTool`)

Console tool (`ReleaseTool/`, tests in `ReleaseTool.Tests/`) that releases a Dalamud plugin through
GitLab CI, a GitHub release and a pluginmaster testing channel. Run it as
`dotnet tool/Echotools.ReleaseTool.dll <command>` after `dotnet publish Echotools/ReleaseTool/ReleaseTool.csproj -c Release -o tool`.

| Command | What it does |
|---|---|
| `check-inputs` | Tag equals csproj `<Version>` and manifest `AssemblyVersion`; changelog present; `<plugin>.dll` and `<plugin>.json` at the zip root; writes `RELEASE_API_LEVEL` to `--env-out`. `--checklist` is optional. |
| `github-release` | Creates or finishes the GitHub release `<plugin> - v.<tag>` with `latest.zip` and the changelog as body, then publishes it as Latest. `--print-download-url` prints the asset URL only. |
| `pluginmaster-beta` | Writes the version into the pluginmaster testing channel and a rollout file. `--also-stable` writes the stable channel too; `--dry-run` writes nothing. |
| `pluginmaster-promote` | Moves every rollout file's version to stable once it has been in testing for `--min-age-days`. |

Changelogs: `--changelogs <dir>` reads `v<tag>_EN.txt` and `v<tag>_DE.txt` (and requires their
`EmbeddedResource` lines in the csproj); `--changelog <file.md>` reads one Markdown file whose first
line is `# <plugin> <tag>`, and the rest becomes the release body. Give exactly one of them.

### CI template

`ci/plugin-release.gitlab-ci.yml` holds hidden jobs for a plugin's `.gitlab-ci.yml`:
`.echotools-ref-check`, `.plugin-release-build`, `.plugin-github-release`,
`.plugin-pluginmaster-promote` and the shell helpers `.pluginmaster-git`. The variables it reads are
listed at the top of the file.

Include rule: the include `ref` is the literal full 40-character SHA of the commit the plugin's
`Echotools` submodule points to, and `ECHOTOOLS_REF` holds the same SHA. `.echotools-ref-check`
fails when the submodule commit, `ECHOTOOLS_REF` and the include line disagree, so the template and
the tool it builds always come from the same commit:

```yaml
include:
  - project: echotools/echotools
    ref: 0123456789abcdef0123456789abcdef01234567
    file: ci/plugin-release.gitlab-ci.yml
```

## Building and tests

```bash
git submodule update --init --recursive   # KamiToolKit, needed by UI
dotnet test Echotools.sln -c Debug -p:Platform=x64
```

`Echotools.Tests` (xUnit) covers the parts that run without the game. Inside a plugin, `UI`
uses the plugin's own `KamiToolKit` next to `Echotools/`; standalone it falls back to this
repo's `KamiToolKit` submodule.

## License

[GNU Affero General Public License v3.0](LICENSE)
