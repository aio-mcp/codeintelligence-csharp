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

The C# module is a global AIO MCP plugin. Install it once and use it from every C# project — no project-level package reference is required:

```bash
dotnet tool install --global AIO.Core

aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence@1.2.0 --grant --trust
aio-mcp install nuget:AioMcp.Plugins.CodeIntelligence.CSharp@1.3.0 --grant --trust
```

`aio-mcp` downloads the NuGet packages, resolves dependencies and installs the plugins into the global `~/.aiomcp/extensions/` directory. The C# plugin declares a dependency on `aio.code-intelligence`, so both are installed globally once. See the [installation guide](https://aio-mcp.github.io/codeintelligence-csharp/install/) for details.

## Features

- **C# engineering skills** — 39 focused, individually loadable skills covering SOLID, DRY, KISS, YAGNI, architecture, project structure, API design, modern C#, LINQ/collections, async, concurrency, DI/logging, testing, performance, memory, static analysis, code quality, security, build/CI and technical debt, plus advanced .NET runtime and engineering expertise: CIL/IL inspection, dynamic method generation, JIT compilation, reflection/metadata, GC internals, unsafe code/memory layout, SIMD/hardware intrinsics, DI internals/architecture/performance, async internals, collections internals, source generators, native interop, benchmarking, Kestrel backend engineering and pooled response writers. All are exposed through the existing AIO MCP skill registry.
- **C# project inspection** — `codeintelligence.csharp.project.inspect` reports target frameworks, language version, nullable/analyzer settings, packages, project references, test projects and `.editorconfig` diagnostics.
- **Structured build diagnostics** — `codeintelligence.csharp.diagnostics` runs `dotnet build` and returns compiler/analyzer/MSBuild diagnostics with id, severity, file, line, column, origin and suggested remediation.
- **Targeted symbol context** — generic `codeintelligence.symbol.context` returns a symbol declaration, enclosing containers, sibling members and cross-file references for focused investigation.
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

The project references the published NuGet package `AioMcp.Plugins.CodeIntelligence.Sdk` `1.1.0` by default. When the sibling `../codeintelligence` repository is present, tests use its local plugin project automatically; to use the local SDK explicitly:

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
- [Features](https://aio-mcp.github.io/codeintelligence-csharp/features/) — tokenisation, grammar, symbols, reads, edits, project inspection and diagnostics.
- [C# Engineering Skills](https://aio-mcp.github.io/codeintelligence-csharp/skills/) — the 39 skills (including runtime internals, DI, async, interop, benchmarking, Kestrel backends and pooled response writers) and how to discover/load them through MCP.
- [Development & Testing](https://aio-mcp.github.io/codeintelligence-csharp/development/) — build, tests, local workflows and releases.
- [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/) — the host plugin and SDK documentation.

## GitHub workflows

- `.github/workflows/ci.yml` — restores, builds and packs the solution in Release.
- `.github/workflows/pages.yml` — builds the Jekyll docs from `docs/` and deploys to GitHub Pages.
- `.github/workflows/publish-nuget.yml` — runs on GitHub releases, derives the version from the tag, packs and publishes the NuGet package using trusted publishing. Add the `NUGET_USER` repository secret before creating a release.
