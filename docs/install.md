---
layout: doc
title: Installation
description: Install the C# language plugin globally for AIO Code Intelligence with aio-mcp and use it from any project.
permalink: /install/
---

# Installation

AIO Code Intelligence — C# is a global [AIO MCP](https://aio-mcp.github.io/core/) plugin for [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/). Install it once into the global AIO MCP extensions directory and use it from every C# project without adding package references to each repository.

It is distributed on NuGet as `AioMcp.Plugins.CodeIntelligence.CSharp` and targets .NET 10.

## 1. Install the AIO MCP CLI

If you do not already have the `aio-mcp` command:

```bash
dotnet tool install --global AIO.Core
```

## 2. Install the plugins globally

Install the Code Intelligence plugin and the C# language plugin once:

```bash
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence@1.0.0 --grant --trust
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence.CSharp@1.0.0 --grant --trust
```

The plugins are copied into the global AIO MCP home under `~/.aiomcp/extensions/` and loaded automatically on startup for every project. No project-level `dotnet add package` or `PackageReference` is required.

<div class="callout warn">
If your installed <code>aio-mcp</code> version cannot resolve <code>nuget:</code> sources yet, use the source install below or update the AIO MCP CLI.
</div>

Both plugins are installed globally, not into the current project:

| Installed plugin | Purpose |
|---|---|
| `aio.code-intelligence` | Tokenisation, grammar AST, symbol search/read and precision edit capabilities. |
| `aio.code-intelligence.csharp` | C# syntax rules, declarative C# grammar, semantic symbols and `.cs`/`.csx` file handling. |

`--grant` grants the plugins their declared permissions (`FileSystemRead` and `FileSystemWrite` for Code Intelligence). `--trust` marks the plugins and their skills as trusted.

## Install from source

If you are working from a clone or before the package is published, install the plugin globally from its build output.

For the C# plugin, run the install script from this repository:

```bash
./scripts/install.sh
```

It builds `AioMcp.Plugins.CodeIntelligence.CSharp` in Release and installs `bin/Release/net10.0` globally into `~/.aiomcp/extensions/`.

Install the core Code Intelligence plugin the same way from the [code-intelligence repository](https://github.com/aio-mcp/codeintelligence):

```bash
dotnet build modules/AioPlugin/Source/AioMcp.Plugins.CodeIntelligence.csproj -c Release
aio-mcp install modules/AioPlugin/Source/bin/Release/net10.0 --grant --trust
```

To reinstall after rebuilding, run the same install command again; it replaces the previous version for that plugin id.

## Verify it works

Start the MCP host normally for any C# project (no `--plugin` needed once installed globally) and ask Code Intelligence to search classes:

```json
{
  "capability_id": "codeintelligence.symbol.search",
  "arguments": { "kind": "class" }
}
```

Read a C# method, including its preceding XML documentation comment:

```json
{
  "capability_id": "codeintelligence.symbol.read",
  "arguments": {
    "path": "Program.cs",
    "name": "Sample.App.Program.Main"
  }
}
```

You can also check installed plugin status with `get_platform_status`, or inspect plugin diagnostics in `~/.aiomcp/logs/aio.log`.

## Install a local development build without installing globally

During development you can load the repository directly without copying it into the global extensions directory. Point Code Intelligence at its project directory, build-output directory, `.csproj` or DLL:

```bash
dotnet build CodeIntelligence.CSharp.slnx

CODE_INTELLIGENCE_LOCAL_PLUGINS="../codeintelligence-csharp" \
aio-mcp --plugin ../codeintelligence/modules/AioPlugin/Source --project ./sample-project
```

The same paths can be configured in `aio.config`:

```json
{
  "plugins": {
    "aio.code-intelligence": {
      "settings": {
        "languagePlugins": ["../codeintelligence-csharp"]
      }
    }
  }
}
```

Code Intelligence finds the latest assembly under the project's `bin` folder and registers its contributors. See [Development & Testing]({{ '/development/' | relative_url }}) for local build and test commands.

## Plugin contents

The NuGet package and global plugin payload include:

| Item | Description |
|---|---|
| `aio.plugin.json` | Global AIO MCP plugin manifest (`aio.code-intelligence.csharp`). |
| `AioMcp.Plugins.CodeIntelligence.CSharp.dll` | `CSharpPlugin`, `CSharpSyntaxContributor`, `CSharpGrammarContributor` and `CSharpFileExtensionHandler`. |
| README and XML documentation | Package usage and API documentation. |

The C# plugin depends on the `aio.code-intelligence` plugin; install both globally.

## Requirements

| Requirement | Version |
|---|---|
| .NET SDK / runtime | .NET 10 |
| AIO MCP CLI | `aio-mcp` (`AIO.Core`) |
| AIO Code Intelligence plugin | `aio.code-intelligence` `1.0.0` or later |
| Supported file extensions | `.cs`, `.csx` |
