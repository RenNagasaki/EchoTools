# Echotools
<!-- developer-index: v1 -->
As of: 2026-12-20

- **Product:** shared libraries and a release tool for the Echokraut family of FFXIV Dalamud plugins.
- **Users:** plugin repos that carry this repo as the git submodule `Echotools` (and their CI).
- **Stack:** .NET 10, Dalamud.NET.Sdk 15 (`net10.0-windows`, x64) for Logging/UI, plain `net10.0` for the release tool, xUnit.
- **System boundary:** Dalamud API (`IPluginLog`, game UI via the KamiToolKit submodule); the release tool talks to the GitHub Releases API and a pluginmaster git repo.

## Units

| Unit | What | Depends on |
|---|---|---|
| `Logging` | `Echotools.Logging`: thread-safe `LogService`/`ILogService`, `TextSource`, `EchoEventId` | Dalamud |
| `UI` | `Echotools.UI`: KamiToolKit nodes (pagination, lists, progress bar), `NodeState`, `DropDownRegistry` | Dalamud, KamiToolKit |
| `Echotools.Tests` | xUnit tests for UI and Logging that run without the game | UI, Logging |
| `ReleaseTool` | `Echotools.ReleaseTool` console: `check-inputs`, `github-release`, `pluginmaster-beta`, `pluginmaster-promote` | GitHub API |
| `ReleaseTool.Tests` | xUnit tests for the release tool (fake HTTP handler, fixtures) | ReleaseTool |

## Commands

| Task | Command | Gotchas |
|---|---|---|
| Full check (build + all tests) | `node .claude/verify.js` | Needs the KamiToolKit submodule and `DALAMUD_HOME` (falls back to `~/DalamudRef/dev`); Apple Silicon needs an x64 dotnet in `~/.dotnet-x64` |
| Submodule | `git submodule update --init --recursive` | KamiToolKit is third-party: never edit it, only move the pointer |
| Release tool | `dotnet publish Echotools/ReleaseTool/ReleaseTool.csproj -c Release -o tool` | Runs from a plugin root (`.plugin-release-build`); the path is the plugin's `Echotools/` submodule |

## CI and GitHub mirror
ci-verify: full

- `.gitlab-ci.yml`: `verify` (`node .claude/verify.js`, every branch and tag, Dalamud from dalamud-distrib `latest.zip`)
  -> `privacy-gate` -> `mirror-to-github`, both from the shared templates of `private/claude`; the repo keys set only
  `needs:` (verify first). `github-about` runs in `.post` after all stages. Full-history mirror of `main` to
  the GitHub repo named in `.github/about.json`, fast-forward only.
- `ci/plugin-release.gitlab-ci.yml` is not a job of this repo: plugins include it with `ref:` = their Echotools
  submodule SHA (`.echotools-ref-check` enforces it). A change there reaches a plugin only when it moves the pointer.

## Conventions

- Logging/UI keep `PackageReference Remove="DalamudPackager"`; they are libraries, never packaged plugins.
- `UI` uses the plugin's `../../KamiToolKit` when it exists, otherwise this repo's submodule; never both.
- Release tool: commands implement `ICommand`, dependencies through constructors, `TimeProvider` injected.
- User-facing docs: [README.md](README.md); system overview and code routing: [docs/README.md](docs/README.md).

## Important for working in the repo

- No-go: `KamiToolKit/` (submodule), `bin/`, `obj/`.
- The repo is mirrored publicly: no personal names, hosts or local paths in tracked files (privacy gate).
- Recipe, new UI node: `UI/Nodes/<Name>.cs` -> test in `Echotools.Tests` if it runs without the game -> README section if public API.
- Recipe, new release command: `ReleaseTool/Commands/<Name>Command.cs` (`ICommand`) -> register in `ReleaseTool/Program.cs`
  -> tests in `ReleaseTool.Tests` -> README command table -> template job in `ci/plugin-release.gitlab-ci.yml` if CI uses it.
- Recipe, KamiToolKit bump: move the submodule pointer, fix UI against the new API, verify, commit `build: KamiToolKit <old> -> <new>`.
