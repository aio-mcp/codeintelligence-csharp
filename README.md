<div align="center">

<img src="docs/assets/images/logo.svg" width="400" alt="AIO Code Intelligence — C#" />

### C# language support for AIO Code Intelligence

[![Build](https://github.com/aio-mcp/codeintelligence-csharp/actions/workflows/ci.yml/badge.svg)](https://github.com/aio-mcp/codeintelligence-csharp/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/AioMcp.Plugins.CodeIntelligence.CSharp?label=AioMcp.Plugins.CodeIntelligence.CSharp&logo=nuget&color=004880)](https://www.nuget.org/packages/AioMcp.Plugins.CodeIntelligence.CSharp)
[![Docs](https://img.shields.io/badge/docs-aio--mcp.github.io%2Fcodeintelligence--csharp-0f766e?logo=readthedocs&logoColor=white)](https://aio-mcp.github.io/codeintelligence-csharp/)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)

[Documentation](https://aio-mcp.github.io/codeintelligence-csharp/) · [Installation](https://aio-mcp.github.io/codeintelligence-csharp/install/) · [Features](https://aio-mcp.github.io/codeintelligence-csharp/features/) · [Development](https://aio-mcp.github.io/codeintelligence-csharp/development/) · [Code Intelligence](https://aio-mcp.github.io/code-intelligence/)

</div>

---

AIO Code Intelligence — C# is the C# language module for the [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/) plugin. It implements the public `AioMcp.Plugins.CodeIntelligence.Sdk` contracts:

- `ISyntaxContributor` — registers C# keywords, built-in type keywords, strings and comments.
- `IGrammarContributor` — registers a declarative C# grammar producing AST nodes with semantic `AstNodeType` values.
- `IFileExtensionHandler` — advertises `.cs` and `.csx` support.

## Install globally

The C# module is a global AIO MCP plugin. Install it once and use it from every C# project — no project-level package reference is required.

Install the AIO MCP CLI and the core plugin globally first:

```bash
dotnet tool install --global AIO.Core
git clone https://github.com/aio-mcp/codeintelligence.git
cd codeintelligence
./scripts/install.sh
cd ..
```

Install the C# plugin globally from its published NuGet package:

```bash
curl -fsSL https://raw.githubusercontent.com/aio-mcp/codeintelligence-csharp/main/scripts/install.sh | bash -s -- --nuget
```

Or install from a clone (builds Release and installs `bin/Release/net10.0`):

```bash
git clone https://github.com/aio-mcp/codeintelligence-csharp.git
cd codeintelligence-csharp
./scripts/install.sh
```

The installer downloads the NuGet package (or builds locally), extracts the plugin payload and calls `aio-mcp install` into the global `~/.aiomcp/extensions/` directory. The C# plugin declares a dependency on `aio.code-intelligence`, so install the core plugin globally too. See the [installation guide](https://aio-mcp.github.io/codeintelligence-csharp/install/) for details.

## Features

- **C# tokenisation** — C# keywords, built-in type keywords, strings and line/block/documentation comments.
- **Declarative grammar** — file-scoped and block namespaces, using directives, classes, interfaces, structs, records, enums, delegates, modifiers, attributes, constructors, destructors, methods, expression bodies, properties, fields, events, generics, nullable/array/pointer types and parameters with default values.
- **`codeintelligence.symbol.search`** — wildcard/kind/path searches for C# declarations and parameters with qualified names and source positions.
- **`codeintelligence.symbol.read`** — returns complete C# declarations and XML documentation comment blocks directly preceding them.
- **`codeintelligence.code.edit`** — rename symbols with project dependency lookup, add methods, get/add/rename/edit/delete parameters, and replace full declarations with or without comments.
- **File handling** — supports `.cs` and `.csx`, with actionable guidance for unsupported extensions.
- **End-to-end tested** — the integration test creates a multi-file C# project, performs all edits through Code Intelligence capabilities, then compiles and runs the edited project and asserts its output.

Full feature details are on the [documentation site](https://aio-mcp.github.io/codeintelligence-csharp/features/).

## Build and test

```bash
dotnet build CodeIntelligence.CSharp.slnx
dotnet test CodeIntelligence.CSharp.slnx
```

Run the complex end-to-end test with visible logs:

```bash
dotnet test CodeIntelligence.CSharp.slnx \
  --filter "FullyQualifiedName~CSharpEndToEndTests" \
  --logger "console;verbosity=detailed"
```

The project references the published NuGet package `AioMcp.Plugins.CodeIntelligence.Sdk` `1.0.0` by default. When the sibling `../codeintelligence` repository is present, tests use its local plugin project automatically; to use the local SDK explicitly:

```bash
dotnet test CodeIntelligence.CSharp.slnx -p:UseLocalCodeIntelligenceSdk=true
```

## Load locally in Code Intelligence

Code Intelligence can load local language plugins by assembly DLL, build-output directory, `.csproj` or project directory without installing or publishing anything to NuGet. Point either `CODE_INTELLIGENCE_LOCAL_PLUGINS` or `aio.config` settings at this repository:

```bash
CODE_INTELLIGENCE_LOCAL_PLUGINS="../codeintelligence-csharp" \
aio-mcp --plugin ../codeintelligence/modules/AioPlugin/Source --project ./sample-project
```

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

## Documentation

- [Introduction](https://aio-mcp.github.io/codeintelligence-csharp/) — overview and quick start.
- [Installation](https://aio-mcp.github.io/codeintelligence-csharp/install/) — NuGet install and local loading.
- [Features](https://aio-mcp.github.io/codeintelligence-csharp/features/) — tokenisation, grammar, symbols, reads and edits.
- [Development & Testing](https://aio-mcp.github.io/codeintelligence-csharp/development/) — build, tests, local workflows and releases.
- [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/) — the host plugin and SDK documentation.

## GitHub workflows

- `.github/workflows/ci.yml` — restores, builds and packs the solution in Release.
- `.github/workflows/pages.yml` — builds the Jekyll docs from `docs/` and deploys to GitHub Pages.
- `.github/workflows/publish-nuget.yml` — runs on GitHub releases, derives the version from the tag, packs and publishes the NuGet package using trusted publishing. Add the `NUGET_USER` repository secret before creating a release.
