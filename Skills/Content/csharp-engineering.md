# C# Engineering Playbook

Use this skill as the routing layer for C# work. It tells you how to combine focused skills with code intelligence instead of trying to apply every principle at once.

## What good C# engineering looks like

Professional C# code is:
- **Correct and explicit** about nullability, errors, cancellation and ownership.
- **Readable** at the point of change: names express intent and control flow is easy to follow.
- **Right-sized**: abstractions exist because a real variation or boundary exists.
- **Verifiable**: behaviour is protected by deterministic tests and a reproducible build.
- **Measured** when performance matters; optimisation is justified by evidence.

## Task routing

| Task | Load these skills |
|---|---|
| Refactor a class or method | `csharp-solid`, `csharp-kiss`, `csharp-dry`, `csharp-yagni`, `csharp-code-quality` |
| Review architecture or project layout | `csharp-architecture`, `csharp-project-structure`, `csharp-api-design` |
| Fix warnings or analyzer diagnostics | `csharp-static-analysis`, `csharp-language-and-types` |
| Add or improve tests | `csharp-unit-testing`, `csharp-code-quality` |
| Async or threading problem | `csharp-async`, `csharp-concurrency` |
| Slow execution or allocation problem | `csharp-performance`, `csharp-memory-management`, `csharp-linq-and-collections` |
| Security review | `csharp-security`, `csharp-errors-and-resources` |
| Prepare CI or release | `csharp-build-and-ci`, `csharp-static-analysis` |
| Legacy code / risky change | `csharp-technical-debt`, `csharp-unit-testing` |
| Understand IL, JIT output or runtime codegen | `csharp-il`, `csharp-jit-compilation`, `csharp-dynamic-methods`, `csharp-source-generators` |
| Reflection, metadata, trimming or AOT | `csharp-reflection-and-metadata`, `csharp-source-generators`, `csharp-native-interop` |
| GC, unsafe memory, layout or SIMD | `csharp-gc-internals`, `csharp-unsafe-memory-layout`, `csharp-simd-intrinsics` |
| Advanced DI composition or performance | `csharp-di-internals`, `csharp-di-architecture`, `csharp-di-performance` |
| Async/threading internals or collections internals | `csharp-async-internals`, `csharp-collections-internals` |
| Native interop or deep benchmarking/profiling | `csharp-native-interop`, `csharp-benchmarking` |
| Build an ASP.NET Core backend on Kestrel | `csharp-kestrel-backends`, `csharp-kestrel-response-writers`, `csharp-dependency-injection`, `csharp-security` |
| High-performance Kestrel responses or streaming | `csharp-kestrel-response-writers`, `csharp-memory-management`, `csharp-async-internals`, `csharp-benchmarking` |

Load only the skills that fit the task. When a task spans disciplines, load the smallest useful set and resolve conflicts using the project's actual constraints.

## Workflow for a C# change

1. **Establish context** with code intelligence: search symbols relevant to the task, read the target implementation and use `csharp-project-inspect` to check target framework, nullable settings and test projects.
2. **Find the bounded change**: identify the smallest behaviour-preserving refactor or implementation step.
3. **Protect behaviour**: add or run the focused tests that cover the behaviour before risky refactors.
4. **Apply the change** with targeted edits where possible, keeping public APIs deliberate.
5. **Verify**: build, run relevant tests, and check compiler/analyzer diagnostics (`csharp-diagnostics`) for files you changed.
6. **Explain trade-offs** briefly: what changed, why, what was intentionally not changed.

## Conflict resolution between principles

Principles are lenses, not laws:
- **DRY vs KISS**: if extracting shared code creates a configuration-heavy abstraction for two slightly similar methods, prefer readable duplication until the rule truly changes together.
- **SOLID vs YAGNI**: do not introduce interfaces for every class. Introduce an abstraction where a real dependency boundary, alternate implementation or testing seam exists.
- **Performance vs readability**: keep clear code unless profiling identifies a hot path. Then optimise locally and document the measured reason.
- **Architecture vs project size**: a 5-class CLI tool does not need Clean Architecture layers; a long-lived multi-team system may need explicit boundaries.

## Validation

Minimum verification checklist:

- Target framework and language version are known before using new syntax.
- The change compiles with nullable annotations respected.
- Relevant tests pass; new behaviour has meaningful tests.
- No unrequested public API breaks.
- No broad warning suppression or unrelated formatting churn.
- Performance claims have measurements; security claims consider trust boundaries.
