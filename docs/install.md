---
layout: doc
title: Installation
description: Install AIO Code Intelligence — C# from NuGet and enable C# language support in Code Intelligence.
permalink: /install/
---

# Installation

AIO Code Intelligence — C# is distributed on NuGet as `AioMcp.Plugins.CodeIntelligence.CSharp`. It targets .NET 10 and references `AioMcp.Plugins.CodeIntelligence.Sdk` `1.0.0`.

## Install the NuGet package

Add the package to the project or host that loads AIO Code Intelligence:

```bash
dotnet add package AioMcp.Plugins.CodeIntelligence.CSharp
```

Or add the package reference directly to the project file:

```xml
<ItemGroup>
  <PackageReference Include="AioMcp.Plugins.CodeIntelligence.CSharp" Version="1.0.0" />
</ItemGroup>
```

Package Manager console:

```powershell
Install-Package AioMcp.Plugins.CodeIntelligence.CSharp
```

The package exposes three public contribution types:

| Type | Contract | Purpose |
|---|---|---|
| `CSharpSyntaxContributor` | `ISyntaxContributor` | C# keywords, built-in types, strings and comments. |
| `CSharpGrammarContributor` | `IGrammarContributor` | Declarative C# grammar and semantic AST nodes. |
| `CSharpFileExtensionHandler` | `IFileExtensionHandler` | `.cs` and `.csx` file support. |

## How it gets loaded

Code Intelligence discovers public implementations of `ISyntaxContributor`, `IGrammarContributor` and `IFileExtensionHandler` from loaded assemblies. When an application or plugin assembly that references the C# package is loaded by the host, Code Intelligence automatically registers the C# syntax contributor, grammar contributor and file extension handler.

Install the Code Intelligence plugin itself alongside this module. See the [AIO Code Intelligence documentation](https://aio-mcp.github.io/code-intelligence/) for host setup and MCP configuration.

## Verify it works

With a C# project open in the host, search for C# classes:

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

Or run the direct CLI form during development:

```bash
aio-mcp --this call-capability codeintelligence.symbol.search '{"kind":"class"}'
```

If C# is active, `.cs` and `.csx` files are accepted by symbol search, symbol reads and editing operations.

## Loading a local build instead of NuGet

During development you can load this repository without publishing a package. Build the project, then point Code Intelligence at its project directory, build-output directory, `.csproj` or DLL:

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

## Requirements

| Requirement | Version |
|---|---|
| .NET SDK / runtime | .NET 10 |
| AIO Code Intelligence plugin | Uses the public SDK `1.0.0` contracts |
| Supported file extensions | `.cs`, `.csx` |
