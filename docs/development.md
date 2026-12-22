---
layout: doc
title: Development & Testing
description: Build and test AIO Code Intelligence — C#, load local builds, run the end-to-end C# test and understand the GitHub workflows.
permalink: /development/
---

# Development & Testing

## Build

Build the module and tests:

```bash
dotnet restore CodeIntelligence.CSharp.slnx
dotnet build CodeIntelligence.CSharp.slnx
```

## Test

Run the full test suite:

```bash
dotnet test CodeIntelligence.CSharp.slnx
```

The tests cover syntax and file extension contributions, symbol search/read capabilities, precision edits and a complex end-to-end scenario that compiles and executes the edited C# project.

### Complex end-to-end test

Watch every step and inspect the edited source files:

```bash
dotnet test CodeIntelligence.CSharp.slnx \
  --filter "FullyQualifiedName~CSharpEndToEndTests" \
  --logger "console;verbosity=detailed"
```

The test prints the temporary project path, initial and edited files, symbol search results, rename counts, parameter snapshots and final `dotnet run` output.

### Local Code Intelligence projects

By default the module references the published `AioMcp.Plugins.CodeIntelligence.Sdk` `1.0.0` NuGet package. When the sibling `../codeintelligence` repository is present, the test project references the local Code Intelligence plugin project automatically. You can also force local SDK/project references explicitly:

```bash
dotnet test CodeIntelligence.CSharp.slnx -p:UseLocalCodeIntelligenceSdk=true
```

Without the sibling repository, the test project references the published `AioMcp.Plugins.CodeIntelligence` package so the solution still restores, builds and packs standalone.

## Global plugin install

Install the built module globally into `~/.aiomcp/extensions/` with the helper script:

```bash
./scripts/install.sh
```

It builds the Release configuration and runs `aio-mcp install ./bin/Release/net10.0 --grant --trust`. Once installed, Code Intelligence loads the C# plugin automatically from the global extensions directory in every project. The core `aio.code-intelligence` plugin must also be installed globally (the C# plugin declares a dependency on it).

Install directly from the published NuGet package (the script downloads the `.nupkg`, extracts `lib/net10.0`, and calls `aio-mcp install`):

```bash
./scripts/install.sh --nuget          # latest version
./scripts/install.sh --nuget 1.0.0    # specific version
```

Or from any machine without cloning:

```bash
curl -fsSL https://raw.githubusercontent.com/aio-mcp/codeintelligence-csharp/main/scripts/install.sh | bash -s -- --nuget
```

The script works with the current `aio-mcp` CLI; it does not rely on the `<code>nuget:</code>` reference syntax.

## Local plugin loading

Code Intelligence can also load this module without installing it globally. Point `CODE_INTELLIGENCE_LOCAL_PLUGINS` at the project directory, build-output directory, `.csproj` or DLL:

```bash
dotnet build CodeIntelligence.CSharp.slnx

CODE_INTELLIGENCE_LOCAL_PLUGINS="../codeintelligence-csharp" \
aio-mcp --plugin ../codeintelligence/modules/AioPlugin/Source --project ./sample-project
```

Or configure `plugins["aio.code-intelligence"].settings.languagePlugins` in `aio.config`. Paths can be separated by the platform path separator. Already loaded assemblies are also scanned for C# contributors automatically.

## Repository layout

| Path | Purpose |
|---|---|
| `CSharpPlugin.cs` | Global AIO MCP plugin entry point (`aio.code-intelligence.csharp`). |
| `aio.plugin.json` | Global plugin manifest installed with `aio-mcp install`. |
| `CSharpSyntaxContributor.cs` | C# keyword, string and comment rules. |
| `CSharpGrammarContributor.cs` | Declarative C# grammar and AST node builders. |
| `CSharpFileExtensionHandler.cs` | `.cs` and `.csx` extension support. |
| `AioMcp.Plugins.CodeIntelligence.CSharp.csproj` | NuGet library package configuration. |
| `scripts/install.sh` | Builds Release and installs the plugin globally with `aio-mcp install`. |
| `tests/` | xUnit unit, capability and end-to-end tests. |
| `docs/` | Jekyll documentation site published to GitHub Pages. |
| `.github/workflows/` | CI, Pages deployment and NuGet publishing workflows. |

## GitHub workflows

- **CI** (`.github/workflows/ci.yml`) restores, builds and packs `CodeIntelligence.CSharp.slnx` in Release on pushes to `main` and pull requests.
- **Deploy Documentation** (`.github/workflows/pages.yml`) builds the Jekyll site from `docs/` and deploys it to GitHub Pages on changes to `docs/**` or the workflow.
- **Publish NuGet Packages** (`.github/workflows/publish-nuget.yml`) runs when a GitHub release is created. It reads the package version from the release tag (for example `v1.0.0` or `1.0.0`), builds and packs in Release, obtains a short-lived NuGet API key through NuGet trusted publishing (OIDC) and pushes the `.nupkg` to nuget.org.

## Publishing a release

1. Configure trusted publishing for `AioMcp.Plugins.CodeIntelligence.CSharp` on nuget.org for the `aio-mcp/codeintelligence-csharp` repository.
2. Add the repository secret `NUGET_USER` with your nuget.org username.
3. Push the `main` branch so CI and Pages build successfully.
4. Create a GitHub release with a semantic version tag such as `v1.0.0`.
5. The **Publish NuGet Packages** workflow packs the module, pushes it to nuget.org and publishes the documentation version.

Artifacts are written to `artifacts/packages` when packing locally:

```bash
dotnet pack CodeIntelligence.CSharp.slnx --configuration Release --output artifacts/packages
```
