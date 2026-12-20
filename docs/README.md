# Echotools documentation
As of: 2026-12-20

Documentation lives in the repo and is derived from the code. When the code changes, the docs change in the
same commit.

## Contents

| Document | What |
|---|---|
| [../README.md](../README.md) | Usage of Logging, DropDownRegistry, the release tool and the CI template |
| [../CLAUDE.md](../CLAUDE.md) | AI index: units, commands, CI, conventions |
| This file | System overview, data flows, where is what in the code |

## System overview

```mermaid
flowchart LR
    Plugin[Dalamud plugin] -->|submodule Echotools| Logging
    Plugin --> UI
    UI --> KTK[KamiToolKit submodule]
    Logging --> Dalamud[Dalamud IPluginLog]
    PluginCI[Plugin GitLab CI] -->|include ci/plugin-release.gitlab-ci.yml| RT[ReleaseTool]
    RT --> GH[GitHub Releases API]
    RT --> PM[pluginmaster repo]
```

## Units

**Logging** (`Logging/`): `LogService` implements `ILogService`. Worker threads log into a concurrent buffer;
`UpdateMainThreadLogs()` drains it once per frame into per-`TextSource` lists and raises `LogUpdated`. Every
entry is also forwarded to Dalamud's `IPluginLog`.

**UI** (`UI/`): KamiToolKit-based nodes under `UI/Nodes/`, the enable/greyed-out helper `NodeState`
(`INodeEnableState`) and `DropDownRegistry`, which collapses the open dropdowns of a window.

**Echotools.Tests** (`Echotools.Tests/`): xUnit tests for `DropDownRegistry` and `NodeState`.

**ReleaseTool** (`ReleaseTool/`): console tool; `Program` wires the commands, `ReleaseApp` dispatches by name.

**ReleaseTool.Tests** (`ReleaseTool.Tests/`): xUnit tests per command and helper, with a fake GitHub handler
and temp-dir fixtures under `TestSupport/`.

## Data flows

1. Log entry: plugin code -> `LogService.Info/Debug/Error` (any thread) -> buffer -> `UpdateMainThreadLogs`
   (main thread) -> per-source list + `LogUpdated` event, and `IPluginLog`.
2. Dropdown collapse: window registers its dropdowns -> `DropDownRegistry.CollapseOpen(owner)` -> each open
   dropdown collapsed (disabled ones re-enabled for the collapse) -> result with collapsed and failed names.
3. Plugin release: plugin tag pipeline -> `.plugin-release-build` builds the plugin and the tool ->
   `check-inputs` -> manual `github-release` -> `pluginmaster-beta` (testing channel + rollout file) ->
   schedule `pluginmaster-promote` moves it to stable after `--min-age-days`.
4. This repo's pipeline: `verify` (`.claude/verify.js`) -> `privacy-gate` -> `mirror-to-github`.

## Where is what in the code

| Concern | Location |
|---|---|
| Logging service and interface | `Logging/Services/` |
| Log sources, log types | `Logging/Enums/` |
| Log data classes, event ids | `Logging/DataClasses/` |
| UI nodes | `UI/Nodes/` |
| Node enable state | `UI/NodeState.cs` |
| Dropdown collapse | `UI/DropDownRegistry.cs` |
| Release tool entry and dispatch | `ReleaseTool/Program.cs`, `ReleaseTool/ReleaseApp.cs` |
| Release commands | `ReleaseTool/Commands/` |
| Argument parsing | `ReleaseTool/Cli/` |
| GitHub release client | `ReleaseTool/GitHub/` |
| Changelog reading and release body | `ReleaseTool/Changelog/` |
| Pluginmaster and rollout files | `ReleaseTool/Pluginmaster/` |
| Plugin tag parsing | `ReleaseTool/Versioning/` |
| Plugin release CI template | `ci/plugin-release.gitlab-ci.yml` |
| This repo's pipeline | `.gitlab-ci.yml` |
| Check command | `.claude/verify.js` |
| Tests | `Echotools.Tests/`, `ReleaseTool.Tests/` |
