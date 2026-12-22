---
layout: doc
title: Introduction
description: AIO Code Intelligence — C# adds C# syntax, grammar, symbol discovery, full-symbol reads and precision edits to AIO MCP.
permalink: /
---

# AIO Code Intelligence — C#

AIO Code Intelligence — C# is the C# language module for [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/) and [AIO MCP](https://aio-mcp.github.io/core/). It plugs into Code Intelligence through the public `AioMcp.Plugins.CodeIntelligence.Sdk` contracts and adds full C# language support for `.cs` and `.csx` files.

The module is published on NuGet as a global AIO MCP plugin. Install it once and use it from any C# project.

## Install globally

```bash
dotnet tool install --global AIO.Core

# Install the core Code Intelligence plugin globally
git clone https://github.com/aio-mcp/codeintelligence.git
cd codeintelligence && ./scripts/install.sh && cd ..

# Install the C# plugin globally from NuGet
curl -fsSL https://raw.githubusercontent.com/aio-mcp/codeintelligence-csharp/main/scripts/install.sh | bash -s -- --nuget
```

No project-level package reference is needed. The plugins live in the global AIO MCP extensions directory and load automatically for every project. See [Installation]({{ '/install/' | relative_url }}) for source installs and verification.

## What it does

- **C# syntax rules** — registers C# keywords, built-in type keywords, string forms, line comments and block/documentation comments with the Code Intelligence tokeniser.
- **Declarative C# grammar** — parses namespaces, using directives, classes, interfaces, structs, records, enums, delegates, constructors, destructors, methods, properties, fields, events, attributes, generics and parameters into AST nodes.
- **Symbol search** — finds C# declarations by wildcard, kind, path and name through `codeintelligence.symbol.search`.
- **Full-symbol reads** — returns complete declarations together with directly preceding XML documentation comments through `codeintelligence.symbol.read`.
- **Precision editing** — renames symbols across files, adds methods, gets/adds/renames/edits/deletes parameters and replaces function bodies through `codeintelligence.code.edit`.
- **File extension handling** — advertises `.cs` and `.csx` and returns actionable guidance for unsupported file types.

## Quick start

After installing the plugins globally, start the MCP host in any C# project and search for classes:

```json
{
  "capability_id": "codeintelligence.symbol.search",
  "arguments": { "kind": "class" }
}
```

Read a method with its XML documentation comment:

```json
{
  "capability_id": "codeintelligence.symbol.read",
  "arguments": {
    "path": "Models/Calculator.cs",
    "name": "Sample.Models.Calculator.Add"
  }
}
```

Rename a symbol across the project:

```json
{
  "capability_id": "codeintelligence.code.edit",
  "arguments": {
    "operation": "rename_symbol",
    "path": "Models/Calculator.cs",
    "name": "Add",
    "new_name": "Sum"
  }
}
```

## Documentation

- [Installation]({{ '/install/' | relative_url }}) — install from NuGet, configure package references and load local builds.
- [Features]({{ '/features/' | relative_url }}) — tokenisation, grammar, symbols, reads, edits and end-to-end validation.
- [Development & Testing]({{ '/development/' | relative_url }}) — build, test, local SDK/plugin workflows and GitHub Actions.
- [AIO Code Intelligence Documentation](https://aio-mcp.github.io/code-intelligence/) — the host plugin, SDK and language contributor guide.
- [AIO MCP Documentation](https://aio-mcp.github.io/core/) — the host platform, plugin loading and capabilities.
