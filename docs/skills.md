---
layout: doc
title: C# Engineering Skills
description: Practical C# engineering skills served through AIO MCP for refactoring, testing, diagnostics, performance, security and architecture decisions.
permalink: /skills/
---

# C# Engineering Skills

AIO Code Intelligence — C# contributes 22 focused engineering skills through the existing AIO MCP skill registry. Each skill is retrieved individually with `search_skills` and `load_skill`, so an agent only loads guidance relevant to the task at hand.

Skills combine:
- Practical criteria for when a principle applies and when it does not.
- Common C# mistakes and anti-patterns.
- C# examples appropriate for the project's target framework and language version.
- A workflow for investigating existing code and validating the result.
- Recommended Code Intelligence capabilities for gathering facts before editing.

## Available skills

| Skill ID | Focus |
|---|---|
| `csharp-engineering` | Entry playbook and task routing across C# skills |
| `csharp-solid` | SRP, OCP, LSP, ISP, DIP with practical C# applications |
| `csharp-dry` | Genuine duplication vs coincidental similarity, abstraction trade-offs |
| `csharp-kiss` | Readable control flow, simpler abstractions, avoiding overengineering |
| `csharp-yagni` | Avoiding speculative features and unnecessary extensibility |
| `csharp-architecture` | Separation of concerns, layers, Clean/Hexagonal trade-offs, boundaries, dependency direction |
| `csharp-project-structure` | Solutions, projects, folders, namespaces, shared libraries, public surface, tests |
| `csharp-api-design` | Minimal public APIs, nullability, options, async contracts, versioning |
| `csharp-language-and-types` | Nullable reference types, records/structs/classes, generics, pattern matching, immutability |
| `csharp-linq-and-collections` | Collection selection, deferred execution, LINQ clarity vs allocation cost |
| `csharp-errors-and-resources` | Exception boundaries, meaningful errors, `IDisposable`/`IAsyncDisposable` |
| `csharp-async` | Async all the way, cancellation, `ValueTask` trade-offs, async disposal |
| `csharp-concurrency` | Races, locks, `SemaphoreSlim`, `Interlocked`, concurrent collections, safe publication |
| `csharp-dependency-injection` | Constructor injection, lifetimes, options validation, structured logging |
| `csharp-unit-testing` | Unit/integration/e2e testing, isolation, fixtures, fakes/mocks, async and error tests |
| `csharp-performance` | Hot path identification, profiling, BenchmarkDotNet, measured optimisation |
| `csharp-memory-management` | GC awareness, value/reference types, `Span<T>`, `Memory<T>`, pooling and allocations |
| `csharp-static-analysis` | Compiler warnings, analyzers, `.editorconfig`, `dotnet format`, warning management |
| `csharp-code-quality` | Code smells and complexity indicators as investigation prompts, not mandates |
| `csharp-security` | Trust boundaries, validation, injection, path traversal, deserialization, secrets, crypto |
| `csharp-build-and-ci` | Build configurations, multi-targeting, quality gates and CI workflow hygiene |
| `csharp-technical-debt` | Prioritisation, incremental refactoring, compatibility and documenting exceptions |

## Discover and load a skill

Search by task wording, category, file type or capability through MCP:

```json
{
  "name": "search_skills",
  "arguments": {
    "query": "refactor class with multiple responsibilities solid",
    "file_type": ".cs",
    "limit": 5
  }
}
```

Load one skill to receive its full instructions and metadata:

```json
{
  "name": "load_skill",
  "arguments": { "skill_id": "csharp-solid" }
}
```

Task awareness also works through `prepare_task`, which ranks relevant skills alongside capabilities from the task description:

```json
{
  "name": "prepare_task",
  "arguments": {
    "description": "Investigate slow C# method and allocations",
    "context": "Hot path in Calculator.Compute"
  }
}
```

## Task routing examples

| Task | Relevant skills |
|---|---|
| Refactor a class | `csharp-solid`, `csharp-kiss`, `csharp-dry`, `csharp-code-quality` |
| Investigate slow execution | `csharp-performance`, `csharp-memory-management`, `csharp-linq-and-collections` |
| Fix warnings or nullable issues | `csharp-static-analysis`, `csharp-language-and-types` |
| Add unit tests | `csharp-unit-testing`, `csharp-errors-and-resources` |
| Improve async code | `csharp-async`, `csharp-concurrency` |
| Review security | `csharp-security`, `csharp-errors-and-resources` |
| Prepare a release | `csharp-build-and-ci`, `csharp-static-analysis`, `csharp-technical-debt` |
| Review architecture/project layout | `csharp-architecture`, `csharp-project-structure`, `csharp-api-design` |

These mappings are guidance, not rigid rules. Use `search_skills` or `prepare_task` when the task spans several disciplines.

## Skills paired with C# tooling

The skills use the C# plugin's own capabilities in addition to generic Code Intelligence:

- `codeintelligence.csharp.project.inspect` — target frameworks, language version, nullable/analyzer settings, packages, project references, test projects and `.editorconfig` rules.
- `codeintelligence.csharp.diagnostics` — structured compiler/analyzer/MSBuild diagnostics from `dotnet build`.
- `codeintelligence.symbol.context` — declaration, enclosing containers, sibling members and cross-file references for a specific symbol.

All skills are trusted when the plugin is installed with `--trust` and are served through the standard AIO MCP skill registry.
