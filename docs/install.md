---
layout: doc
title: Installation
description: Install the C# language plugin globally for AIO Code Intelligence with aio-mcp and use it from any project.
permalink: /install/
---

# Installation

AIO Code Intelligence — C# is a global [AIO MCP](https://aio-mcp.github.io/core/) plugin for [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/). Install it once into the global AIO MCP extensions directory and use it from every C# project without project-level package references or scripts.

It is distributed on NuGet as `AioMcp.Plugins.CodeIntelligence.CSharp` and targets .NET 10.

## 1. Install the AIO MCP CLI

If you do not already have the `aio-mcp` command:

```bash
dotnet tool install --global AIO.Core
```

Update an existing installation with:

```bash
dotnet tool update --global AIO.Core
```

## 2. Install the plugins globally

Install the Code Intelligence plugin and the C# language plugin once:

```bash
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence@1.0.2 --grant --trust
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence.CSharp@1.1.0 --grant --trust
```

`aio-mcp` downloads the NuGet package, resolves its dependencies, and copies the plugin payload into the global AIO MCP home under `~/.aiomcp/extensions/`. The plugins load automatically on startup for every project. No project-level `dotnet add package`, `PackageReference` or helper script is required.

| Installed plugin | Purpose |
|---|---|
| `aio.code-intelligence` | Tokenisation, grammar AST, symbol search/read and precision edit capabilities. |
| `aio.code-intelligence.csharp` | C# syntax rules, declarative C# grammar, semantic symbols and `.cs`/`.csx` file handling. |

`--grant` grants the plugins their declared permissions (`FileSystemRead` and `FileSystemWrite` for Code Intelligence; `FileSystemRead` and `ProcessExecution` for the C# plugin so build diagnostics can run `dotnet build`). `--trust` marks the plugins and their skills as trusted.

To install the latest published version instead of pinning a version:

```bash
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence --grant --trust
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence.CSharp --grant --trust
```

Re-running the same command updates the globally installed plugin and replaces the previous version.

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

## Requirements

| Requirement | Version |
|---|---|
| .NET SDK / runtime | .NET 10 |
| AIO MCP CLI | `aio-mcp` (`AIO.Core`) with NuGet plugin source support |
| AIO Code Intelligence plugin | `aio.code-intelligence` `1.0.2` or later |
| Supported file extensions | `.cs`, `.csx` |

For contributor workflows that load an unpacked local build without installing it globally, see [Development & Testing]({{ '/development/' | relative_url }}).
