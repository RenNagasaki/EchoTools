#!/usr/bin/env node
// .claude/verify.js - the ONE check command of this project (Echotools).
//
// Usage:  node .claude/verify.js      (no arguments, from the repo root; CI runs the same command)
//
// Contract:
//   exit 0      = build AND tests green
//   exit != 0   = broken; stdout/stderr hold the first real error
//   exit 3      = a precondition is missing (message says which)
//
// What is checked: Echotools.sln (Logging, UI, Echotools.Tests, ReleaseTool, ReleaseTool.Tests) built as
// Debug|x64, then the tests without a rebuild. Parallelism: 80 % of the cores, split across VERIFY_AGENTS
// parallel verify runs (default 1). VERIFY_LEVEL=quick runs the same check (no level split).
//
// Preconditions:
//   - KamiToolKit submodule checked out: git submodule update --init --recursive
//   - Dalamud reference assemblies: $DALAMUD_HOME (folder with Dalamud.dll, e.g. the unpacked
//     dalamud-distrib latest.zip); on macOS/Linux ~/DalamudRef/dev is used when it exists.
//   - Apple Silicon: an x64 dotnet in ~/.dotnet-x64 for the test host (DOTNET_ROOT_X64).

const { spawnSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");

const root = path.resolve(__dirname, "..");
const env = { ...process.env };

function step(cmd, args) {
  const r = spawnSync(cmd, args, { stdio: "inherit", cwd: root, env });
  if (r.error) {
    console.error(`verify: '${cmd}' cannot be run - ${r.error.message}`);
    process.exit(127);
  }
  if (r.status !== 0) process.exit(r.status === null ? 1 : r.status);
}

function precondition(msg) {
  console.error(`verify: precondition missing - ${msg}`);
  process.exit(3);
}

if (!fs.existsSync(path.join(root, "KamiToolKit/KamiToolKit.csproj"))) {
  precondition("KamiToolKit/KamiToolKit.csproj is missing. Run: git submodule update --init --recursive");
}

if (!env.DALAMUD_HOME && process.platform !== "win32") {
  const ref = path.join(os.homedir(), "DalamudRef", "dev");
  if (fs.existsSync(ref)) env.DALAMUD_HOME = ref + "/";
}
if (env.DALAMUD_HOME && !fs.existsSync(path.join(env.DALAMUD_HOME, "Dalamud.dll"))) {
  precondition(`no Dalamud.dll in DALAMUD_HOME=${env.DALAMUD_HOME}.`);
}

// Dalamud.NET.Sdk forces PlatformTarget=x64, so on Apple Silicon the test host runs x64 under Rosetta.
if (process.platform === "darwin" && os.arch() === "arm64" && !env.DOTNET_ROOT_X64) {
  const x64 = path.join(os.homedir(), ".dotnet-x64");
  if (!fs.existsSync(path.join(x64, "dotnet"))) {
    precondition("no x64 dotnet for the tests. Install: curl -sSL https://dot.net/v1/dotnet-install.sh " +
      "| bash -s -- --runtime dotnet --channel 10.0 --architecture x64 --install-dir ~/.dotnet-x64 --no-path");
  }
  env.DOTNET_ROOT_X64 = x64;
}

const agents = Math.max(1, Number(env.VERIFY_AGENTS) || 1);
const workers = Math.max(1, Math.floor((os.cpus().length * 0.8) / agents));

const sln = "Echotools.sln";
const common = ["--nologo", "-v", "quiet", "-c", "Debug", "-p:Platform=x64", `-m:${workers}`];
if (process.platform !== "win32") common.push("-p:EnableWindowsTargeting=true");

step("dotnet", ["build", sln, ...common]);
step("dotnet", ["test", sln, ...common, "--no-build", "--", `xUnit.MaxParallelThreads=${workers}`]);
console.log("verify: green");
