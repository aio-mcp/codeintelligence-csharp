using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AIO.Sdk.Skills;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Skills
{
    /// <summary>
    /// Single source of truth for the C# engineering skills contributed by this plugin. Each skill
    /// keeps its metadata in code for discoverability and its detailed guidance in an embedded
    /// Markdown resource so individual skills can be loaded without loading the entire collection.
    /// </summary>
    internal static class CSharpSkillCatalog
    {
        private const string ResourcePrefix = "AioMcp.Plugins.CodeIntelligence.CSharp.Skills.Content.";
        private const string SkillVersion = "1.0.0";
        private static readonly string[] CSharpFileTypes = [".cs", ".csx"];
        private static readonly string[] AnalysisCapabilities =
            ["codeintelligence.symbol.search", "codeintelligence.symbol.read"];
        private static readonly string[] EditCapabilities = ["codeintelligence.code.edit"];
        private static readonly string[] ProjectCapabilities = ["codeintelligence.csharp.project.inspect"];
        private static readonly string[] DiagnosticCapabilities =
            ["codeintelligence.csharp.diagnostics", "codeintelligence.csharp.project.inspect"];

        private static readonly IReadOnlyList<CSharpSkillDefinition> Definitions =
        [
            Define(
                "csharp-engineering",
                "C# Engineering Playbook",
                "Entry point for professional C# engineering. Routes tasks such as refactoring, debugging, testing, performance, security, diagnostics and release preparation to the relevant focused C# skills, and explains how to combine code intelligence with engineering judgement.",
                ["csharp", "software-engineering", "workflow"],
                ["Review this C# project and decide what engineering guidance applies", "Refactor a C# class safely", "Investigate a C# method before changing it", "Prepare a C# change for review"],
                ["Start by identifying the task type and loading only the focused skills that apply.", "Gather facts with code intelligence before proposing edits.", "Use the smallest justified change and verify it with tests/builds."],
                ["Know the project's target framework and language version before applying language-specific advice."],
                [],
                AnalysisCapabilities,
                []),

            Define(
                "csharp-solid",
                "SOLID in C#",
                "Practical application of SRP, OCP, LSP, ISP and DIP in C#: spotting real violations, choosing composition or interfaces only when justified, organising dependency direction and refactoring safely.",
                ["csharp", "design", "solid", "architecture"],
                ["Refactor a class with multiple unrelated responsibilities", "Review an interface with too many members", "Fix a Liskov substitution violation in an inheritance hierarchy", "Decide whether a class should depend on an interface"],
                ["Use SRP, OCP, LSP, ISP and DIP as diagnostic lenses, not automatic reasons to add interfaces.", "Prefer composition and small role-based interfaces over deep inheritance.", "Verify refactors with focused tests and code intelligence symbol context."],
                ["Identify actual change pressure and ownership before splitting classes or introducing abstractions."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-dry",
                "DRY in C#",
                "Distinguishes duplicated knowledge from coincidentally similar code, guides extraction of shared abstractions or helpers, and explains when small duplication is cheaper than coupling.",
                ["csharp", "design", "dry", "maintainability"],
                ["Two methods duplicate validation rules that change together- should they share code?", "Find repeated logic in a C# service", "Review whether a shared base class is justified"],
                ["Check whether duplicated fragments encode the same rule or merely look alike.", "Extract shared knowledge into a cohesive type or method with a meaningful name.", "Avoid generalising until at least two or three real callers vary along the same axis."],
                ["Do not merge code that is expected to evolve for different reasons."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-kiss",
                "KISS in C#",
                "Reduces accidental complexity in C#: flattens control flow, removes needless abstraction layers, simplifies expressions and keeps intent obvious while preserving behaviour.",
                ["csharp", "design", "kiss", "readability"],
                ["Simplify a hard-to-read C# method", "Remove unnecessary layers around a repository", "Make control flow explicit in a method with nested conditions"],
                ["Prefer straightforward control flow and named intermediate values.", "Remove abstractions that do not hide real variability.", "Keep behaviour identical and use tests as regression protection."],
                ["Do not simplify away required invariants, validation or asynchronous boundaries."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-yagni",
                "YAGNI in C#",
                "Prevents speculative abstractions, unused extension points and unnecessary configurability in C#, while explaining how to recognise when a real near-term requirement justifies design for change.",
                ["csharp", "design", "yagni", "maintainability"],
                ["Remove speculative interfaces and extension points", "Decide whether to add a plugin architecture now", "Review an options class with unused settings"],
                ["Implement against current requirements and evidence of change.", "Delete or defer unused layers, flags and abstractions.", "Introduce extensibility only when a second concrete variation exists."],
                ["Do not remove public compatibility surfaces or documented extension points without checking consumers."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-architecture",
                "C# Software Architecture",
                "Trade-off-driven architecture guidance for C#: separation of concerns, layering, Clean/Hexagonal/Ports and Adapters, dependency direction, domain modelling, service boundaries, modularisation, API visibility, package boundaries and circular dependency avoidance.",
                ["csharp", "architecture", "design", "boundaries"],
                ["Review the layers and dependency direction of a C# solution", "Decide whether Clean Architecture is justified for this app", "Find circular dependencies between projects", "Design a port and adapter for an external service"],
                ["Expose accurate structural facts first, then apply only the architectural pattern the project's complexity warrants.", "Document dependency direction and enforce it with project references, tests or analyzers.", "Prefer simple layer boundaries and explicit contracts over ceremonial abstractions."],
                ["Assess team size, deployment model, change frequency and domain complexity before recommending Clean Architecture or DDD."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-project-structure",
                "C# Project Structure & Organisation",
                "Practical C# solution, project, directory and namespace organisation for small, medium and larger applications: feature vs layer folders, shared libraries, internal component boundaries, public API visibility, naming, tests and project dependency management.",
                ["csharp", "architecture", "project-structure", "organisation"],
                ["Organise a new C# solution with API, domain and tests projects", "Review namespaces and folders in a growing C# repository", "Find internal types that leak into public APIs", "Decide where shared utilities and test projects belong"],
                ["Inspect actual projects and references with project metadata before proposing moves.", "Optimise structure for navigation, ownership and dependency clarity.", "Keep small solutions simple; split projects only for real boundaries."],
                ["Check solution filters, packaging, InternalsVisibleTo and build scripts before moving projects."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-api-design",
                "C# Public API Design",
                "Designs deliberate, minimal and maintainable public C# APIs: choosing public vs internal types, naming, nullability contracts, overloads, options objects, records, generics, versioning and avoiding accidental coupling.",
                ["csharp", "design", "api", "public-api"],
                ["Review a public library API before release", "Reduce accidental public surface in a C# assembly", "Improve nullability annotations and overloads on a service interface"],
                ["Minimise public surface and make contracts explicit.", "Favour clear names, small interfaces and options objects over optional-parameter explosion.", "Check compatibility and XML documentation for public members."],
                ["Do not break published API signatures without a versioning and compatibility plan."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-language-and-types",
                "Modern C# Language & Type Design",
                "Applies modern C# idioms safely based on target framework and language version: nullable reference types, records vs structs vs classes, generics and constraints, interfaces and composition, extension methods, pattern matching and immutability.",
                ["csharp", "language", "types", "nullability", "idioms"],
                ["Choose between record, struct and class for a domain value", "Fix nullable reference type warnings in a model", "Apply pattern matching to simplify type checks", "Decide whether to add a generic constraint"],
                ["Confirm TargetFramework and LangVersion from project metadata before using newer syntax.", "Prefer the smallest type and abstraction that expresses the invariants.", "Keep public contracts nullability-correct and test edge cases."],
                ["Features such as required members, primary constructors, collection expressions and raw string literals require suitable language/framework versions."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-linq-and-collections",
                "LINQ & Collection Selection",
                "Selects appropriate .NET collections and uses LINQ deliberately: avoiding accidental multiple enumeration, understanding deferred execution and allocation costs, and choosing arrays, lists, dictionaries, sets or immutable collections for the access pattern.",
                ["csharp", "language", "linq", "collections", "performance"],
                ["Review a LINQ query in a hot path", "Choose between List, HashSet, Dictionary and ImmutableArray", "Find accidental multiple enumeration in C#"],
                ["Match the collection to lookup, ordering and mutation needs.", "Know when LINQ improves clarity and when a loop or pre-sized collection is clearer or cheaper.", "Measure before rewriting readable LINQ for performance."],
                ["Readability usually wins unless profiling shows allocation or CPU cost on a hot path."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-errors-and-resources",
                "C# Errors, Exceptions & Resource Management",
                "Robust C# error handling and deterministic cleanup: exception boundaries, meaningful exception types, avoid-and/rethrow patterns, Result alternatives, IDisposable, IAsyncDisposable, using declarations and disposal ownership.",
                ["csharp", "reliability", "exceptions", "resources"],
                ["Review exception handling in a C# service", "Fix a resource leak around streams or HttpClient responses", "Replace swallowed exceptions with actionable handling"],
                ["Preserve context and only catch exceptions you can handle or translate meaningfully.", "Use using/await using and explicit ownership rules for IDisposable and IAsyncDisposable.", "Test error paths and cleanup."],
                ["Do not catch Exception to hide failures or expose stack traces and secrets to untrusted callers."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-async",
                "Async/Await in C#",
                "Correct and efficient async C#: async all the way, CancellationToken propagation, ConfigureAwait where relevant, avoiding async void/blocking, async I/O, ValueTask trade-offs and async disposal.",
                ["csharp", "async", "reliability", "performance"],
                ["Review async/await usage in a C# service", "Add cancellability to an async method", "Fix a sync-over-async deadlock risk"],
                ["Keep asynchronous code asynchronous end to end and propagate cancellation tokens.", "Use Task for ordinary async APIs; consider ValueTask only with measured or allocation-sensitive semantics.", "Distinguish I/O concurrency from CPU parallelism."],
                ["Avoid shared mutable state across concurrent awaits unless synchronised deliberately."],
                [],
                AnalysisCapabilities.Concat(DiagnosticCapabilities).ToArray(),
                []),

            Define(
                "csharp-concurrency",
                "C# Concurrency & Thread Safety",
                "Thread-safety and concurrency guidance for C#: races, deadlocks, locks and Monitor, SemaphoreSlim, Interlocked, concurrent collections, safe publication, cancellation and deciding when concurrency is not worth the complexity.",
                ["csharp", "concurrency", "threading", "reliability"],
                ["Review shared mutable state accessed by multiple tasks", "Choose between lock, SemaphoreSlim, Interlocked and ConcurrentDictionary", "Investigate a potential deadlock in async C# code"],
                ["Identify ownership and sharing boundaries before choosing a primitive.", "Lock for short in-memory critical sections; use async-aware synchronisation for async paths.", "Prefer immutability and message passing when they remove locking."],
                ["Do not use async/await advice and thread-safety advice interchangeably; they solve different problems."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-dependency-injection",
                "C# Dependency Injection, Configuration & Logging",
                "Practical .NET dependency injection and runtime configuration: constructor injection, lifetimes and captive dependencies, composition roots, options pattern validation, structured logging and diagnostics without leaking implementation details.",
                ["csharp", "dependency-injection", "configuration", "logging", "architecture"],
                ["Review DI lifetimes in a C# application", "Add validated IOptions configuration", "Replace service locator usage and improve structured logging"],
                ["Inject explicit dependencies through constructors and keep the composition root near startup.", "Validate configuration at startup and use structured logging with appropriate levels.", "Avoid resolving services from the container inside domain logic."],
                ["Keep simple constructors and manual wiring for small tools when a container adds no value."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-unit-testing",
                "C# Testing Strategy",
                "Behaviour-focused .NET testing: unit, integration and end-to-end tests, test isolation, fixtures, parameterised tests, test doubles and mocking trade-offs, DI in tests, async/error/boundary/regression testing, deterministic naming and coverage limitations using xUnit conventions.",
                ["csharp", "testing", "quality"],
                ["Add unit tests for a C# service", "Test an async method with cancellation", "Decide whether to mock a dependency", "Fix flaky or order-dependent C# tests"],
                ["Describe observable behaviour in test names and arrange explicit dependencies.", "Prefer real lightweight fakes when they are clearer than mocking frameworks.", "Cover success, boundaries, errors and cancellation deterministically."],
                ["Match the testing framework already used by the project, such as xUnit, NUnit or MSTest."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-performance",
                "C# Performance & Hot Paths",
                "Measurement-led performance engineering for hot paths: identifying frequent or latency-sensitive operations, reducing allocations and redundant work, choosing efficient collections, using BenchmarkDotNet/profilers, and avoiding speculative micro-optimisation that harms maintainability.",
                ["csharp", "performance", "profiling", "hot-paths"],
                ["Investigate slow C# execution", "Optimise allocations in a hot loop", "Write a BenchmarkDotNet benchmark to compare implementations", "Review if LINQ is costing performance in a request path"],
                ["Measure before optimising and confirm the path is actually hot.", "Change one variable at a time and compare with benchmarks or profiles.", "Keep readability unless the measured gain justifies complexity."],
                ["Do not claim performance improvements without measurements or a confirmed performance requirement."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-memory-management",
                "C# Memory, Span & Low-Allocation Techniques",
                "Allocation-aware C# engineering: GC behaviour, value vs reference types, struct copying and sizing, Span<T>, Memory<T>, stackalloc, ArrayPool, avoiding hidden allocations and using low-allocation APIs when measurement justifies them.",
                ["csharp", "performance", "memory", "span", "allocations"],
                ["Reduce allocations in a C# parser or hot path", "Decide when Span<T> is appropriate", "Pool buffers with ArrayPool in C#"],
                ["Measure allocations with profiling or benchmarks first.", "Prefer simple idiomatic code unless a hot path needs Span/Memory/pooling.", "Keep lifetimes of spans and pooled buffers strictly scoped."],
                ["Do not store Span<T> in async methods or long-lived fields or return stackalloc memory."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-static-analysis",
                "C# Static Analysis, Warnings & Formatting",
                "Interprets and resolves compiler warnings and .NET/Roslyn analyzers, manages nullable diagnostics and severities, configures .editorconfig and dotnet format, integrates linting into CI and discourages unjustified warning suppression.",
                ["csharp", "static-analysis", "diagnostics", "linting", "warnings"],
                ["Fix compiler and nullable warnings in a C# project", "Configure analyzers and .editorconfig", "Investigate a CA/IDE diagnostic", "Verify formatting with dotnet format"],
                ["Read the diagnostic id, severity and context before changing code.", "Fix root causes; suppress only narrowly with justification.", "Run build and format verification through project tooling."],
                ["Use the capabilities and analyzers already configured rather than adding duplicate tooling."],
                [],
                DiagnosticCapabilities.Concat(AnalysisCapabilities).ToArray(),
                []),

            Define(
                "csharp-code-quality",
                "C# Code Quality & Maintainability",
                "Uses code smells and complexity indicators as investigation prompts rather than mandates: large classes/methods, deep nesting, high complexity, long parameter lists, many dependencies, god objects, feature envy, primitive obsession, inappropriate inheritance, tight coupling, low cohesion, duplication and dead code.",
                ["csharp", "quality", "code-quality", "refactoring", "maintainability"],
                ["Review a large C# class for maintainability problems", "Decide whether a long method needs refactoring", "Find dead code and excessive coupling in a C# project"],
                ["Treat metrics and smells as signals to inspect, not automatic refactor instructions.", "Prioritise changes that improve comprehension or reduce real risk.", "Preserve behaviour with tests and avoid cosmetic churn."],
                ["A cohesive straightforward method can be long; splitting it into many tiny methods may hurt comprehension."],
                [],
                AnalysisCapabilities.Concat(DiagnosticCapabilities).Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-security",
                "C# Security & Defensive Programming",
                "Secure C# implementation: input validation, trust boundaries, safe deserialisation, injection risks, path traversal, secret handling, authentication/authorization boundaries, cryptographic APIs, sensitive data, exception leakage, secure configuration and dependency vulnerability awareness.",
                ["csharp", "security", "defensive-programming"],
                ["Review a C# endpoint for input validation and injection risks", "Check file path handling for traversal", "Review secrets, crypto and auth boundaries in C# code"],
                ["Validate at trust boundaries and use platform security primitives instead of custom crypto or parsers.", "Apply least privilege and avoid leaking internals in errors/logs.", "Check dependency versions and configuration defaults."],
                ["Security review requires knowing the threat model and trust boundaries; do not assume every internal API needs hardening."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-build-and-ci",
                "C# Build, CI & Quality Gates",
                "Practical .NET build and verification pipelines: restore, build, analyzers, dotnet format verification, unit/integration tests, coverage where configured, Release builds, multi-targeting, benchmark/dependency checks and CI quality gates without duplicating existing tooling.",
                ["csharp", "build", "ci", "quality-gates", "release"],
                ["Prepare a C# release verification pipeline", "Review CI steps for a .NET solution", "Add build, format and analyzer checks to a C# project"],
                ["Inspect existing CI, SDK pinning, solution files and analyzer configuration first.", "Run the repository's real build/test/format commands in a deterministic order.", "Gate on actionable failures and avoid adding redundant tools."],
                ["Respect repository-specific build scripts and only add gates that match project requirements."],
                [],
                DiagnosticCapabilities.Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-technical-debt",
                "C# Technical Debt & Refactoring Strategy",
                "Managing C# technical debt deliberately: distinguishing intentional trade-offs from accidental complexity, prioritising by impact and risk, incremental refactoring, regression protection, avoiding rewrites, deprecating APIs, preserving compatibility and documenting justified exceptions.",
                ["csharp", "refactoring", "technical-debt", "maintenance"],
                ["Plan a safe refactoring sequence for a legacy C# class", "Prioritise technical debt in a C# codebase", "Modernise a deprecated C# API without breaking callers"],
                ["Assess blast radius and establish regression tests before changing risky code.", "Refactor in small verifiable steps and preserve compatibility where required.", "Document intentional compromises and deferred work."],
                ["Prefer targeted improvements over large rewrites unless the current design is demonstrably unmaintainable."],
                [],
                AnalysisCapabilities.Concat(DiagnosticCapabilities).Concat(EditCapabilities).ToArray(),
                []),

            Define(
                "csharp-il",
                "CIL, Evaluation Stack & IL Inspection",
                "Explains CIL/MSIL instruction sets, evaluation stack mechanics, calls and metadata tokens, branching, exception regions, boxing, generics, compiler-generated IL and practical inspection/verification workflows.",
                ["csharp", "il", "runtime", "jit", "internals"],
                ["Trace the evaluation stack for a C# method's IL", "Explain compiler-generated async or closure IL", "Verify emitted IL and diagnose InvalidProgramException", "Compare Release IL for two C# implementations"],
                ["Inspect Release IL and annotate stack transitions at every instruction and branch target.", "Connect IL patterns to metadata tokens, calling conventions and compiler lowering.", "Use IL inspection and verification tools, testing generated IL on the target runtime."],
                ["Know the target framework, compiler version and build configuration; inspect Release IL for optimization questions."],
                [],
                AnalysisCapabilities,
                []),

            Define(
                "csharp-dynamic-methods",
                "Dynamic Method Generation & Reflection.Emit",
                "Guides runtime IL generation with DynamicMethod, ILGenerator and AssemblyBuilder: delegates, locals, branches, exception blocks, closures, collectible assemblies, persistence and trimming/AOT limitations.",
                ["csharp", "reflection-emit", "dynamic-code", "runtime", "performance"],
                ["Generate a method at runtime with DynamicMethod", "Cache a delegate created from emitted IL", "Decide between expression trees, emit and source generators", "Persist an emitted assembly in .NET 9+"],
                ["Choose the simplest generation mechanism that meets the requirement; prefer source generators for compile-time-known shapes.", "Emit IL with explicit locals, labels and stack management; cache delegates and test every path.", "Verify dynamic code availability and trimming/AOT behavior before relying on emit."],
                ["RuntimeFeature.IsDynamicCodeSupported must be true for Reflection.Emit paths; never assume emit works under Native AOT."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                ["csharp-il"]),

            Define(
                "csharp-jit-compilation",
                "JIT Compilation & Runtime Optimisation",
                "Explains RyuJIT compilation, tiered compilation, dynamic PGO/OSR, inlining and devirtualization, bounds-check elimination, constant propagation, loop/register optimizations, intrinsics, ReadyToRun/Native AOT trade-offs and inspecting native assembly.",
                ["csharp", "jit", "runtime", "performance", "internals"],
                ["Explain why two similar C# loops compile to different native code", "Investigate tiered compilation and PGO effects", "Check whether a bounds check or virtual call was eliminated", "Compare JIT, ReadyToRun and Native AOT deployment models"],
                ["Reason from IL, native disassembly and runtime configuration rather than assuming source-to-machine-code equivalence.", "Benchmark cold and warm behavior separately and inspect generated code for the claimed optimization.", "Treat JIT heuristics and optimization decisions as version/architecture-dependent implementation details."],
                ["Know the target .NET runtime, architecture and configuration switches before interpreting JIT output."],
                [],
                AnalysisCapabilities,
                ["csharp-il"]),

            Define(
                "csharp-reflection-and-metadata",
                "Reflection, Metadata & Runtime Handles",
                "Covers .NET metadata and reflection internals: type/member discovery, generic inspection, attributes, invocation costs, cached delegates, method/runtime handles, UnsafeAccessor, source-generation alternatives and trimming/Native AOT compatibility.",
                ["csharp", "reflection", "metadata", "runtime", "performance"],
                ["Investigate slow reflection invocation and replace it with cached delegates", "Inspect generic types and attributes safely", "Make a reflection-based library trim/AOT compatible", "Choose between reflection, expression trees and source generators"],
                ["Prefer cached delegates, expression trees, source generation or UnsafeAccessor over repeated MethodInfo.Invoke.", "Use CustomAttributeData/MetadataLoadContext for discovery and annotate dynamic reflection paths for trimming.", "Validate behavior under trimming and Native AOT when reflection is required."],
                ["Reflection requirements depend on target framework, trimming/AOT publish settings and whether runtime-only types must be discovered."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                []),

            Define(
                "csharp-gc-internals",
                "Garbage Collection Internals",
                "Explains generational GC, allocation contexts, write barriers/card tables, LOH and POH, promotion, finalization/resurrection, workstation vs server and background GC, pinning/fragmentation, pooling and diagnosing pauses and allocation pressure.",
                ["csharp", "gc", "memory", "runtime", "internals"],
                ["Diagnose high allocation rate or Gen2 GC pauses", "Choose between workstation and server GC for a workload", "Explain LOH fragmentation from large arrays", "Fix a leak caused by finalization or pinning"],
                ["Measure allocation rates, generation counts, live heap and pause durations before tuning.", "Reduce allocations and long-lived pinning first; treat GC configuration and runtime switches as measured trade-offs.", "Verify finalization/disposal/pooling lifetimes and test under real memory/container limits."],
                ["GC modes, thresholds and tuning switches vary by runtime version and host; validate on the deployment target."],
                [],
                AnalysisCapabilities,
                []),

            Define(
                "csharp-unsafe-memory-layout",
                "Unsafe Code, Pointers & Memory Layout",
                "Covers unsafe pointers and fixed pinning, stackalloc/span lifetimes, ref/in/out and ref returns, Unsafe/MemoryMarshal, struct layout/alignment/packing, explicit unions, fixed buffers, InlineArray and interop lifetime safety.",
                ["csharp", "unsafe", "memory", "layout", "interop"],
                ["Review unsafe pointer or fixed code for lifetime bugs", "Explain struct padding/alignment and explicit layout", "Choose between Unsafe.As, MemoryMarshal and safe APIs", "Return a ref safely or diagnose a ref lifetime error"],
                ["Keep unsafe blocks small behind safe APIs and prove pointer/ref lifetimes and alignment.", "Use Marshal.SizeOf/Unsafe.SizeOf/Marshal.OffsetOf deliberately and test layouts against native headers.", "Measure whether removing checks/copies actually helps before accepting unsafe complexity."],
                ["AllowUnsafeBlocks and the required language/framework versions must be confirmed; layout rules are platform/architecture-sensitive."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                ["csharp-memory-management", "csharp-gc-internals"]),

            Define(
                "csharp-simd-intrinsics",
                "SIMD & Hardware Intrinsics",
                "Guides portable Vector<T>, fixed-width Vector128/256/512 and ISA intrinsics (SSE/AVX/AVX2/AVX-512 and ARM64 AdvSimd): acceleration checks, vector-friendly layouts, alignment, scalar tails, fallbacks and SIMD benchmarking.",
                ["csharp", "simd", "intrinsics", "performance", "runtime"],
                ["Vectorise a numeric hot loop safely", "Decide between Vector<T> and hardware intrinsics", "Add an ARM64 AdvSimd fallback path", "Benchmark SIMD code and inspect disassembly"],
                ["Confirm the loop is data-parallel and hot, then choose the smallest portable API that fits.", "Guard ISA paths with IsSupported/IsHardwareAccelerated, handle scalar tails and test fallback paths.", "Benchmark realistic sizes and inspect disassembly; verify floating-point and overflow semantics."],
                ["Vector width/acceleration depends on hardware, OS and runtime; target framework must support the chosen intrinsics APIs."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                ["csharp-jit-compilation", "csharp-benchmarking"]),

            Define(
                "csharp-di-internals",
                "Microsoft.Extensions.DependencyInjection Internals",
                "Explains Microsoft.Extensions.DependencyInjection mechanics: service descriptors, call-site/resolution model, root/scoped providers and caches, lifetimes, open generics, factories, keyed services, disposal tracking and validation.",
                ["csharp", "dependency-injection", "runtime", "internals"],
                ["Diagnose a captive dependency in Microsoft.Extensions.DependencyInjection", "Explain keyed services and resolution order", "Understand scope/provider disposal and async disposal", "Use ValidateScopes and ValidateOnBuild effectively"],
                ["Reason from descriptors, lifetimes and scope ownership rather than treating the container as a black box.", "Use validation in tests and trace factories/scopes when diagnosing resolution or disposal bugs.", "Treat resolver internals as implementation details and verify performance with measurements."],
                ["Target framework determines available features such as keyed services (.NET 8+)."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                ["csharp-dependency-injection"]),

            Define(
                "csharp-di-architecture",
                "Advanced DI Architecture & Runtime Composition",
                "Covers composition roots and modules, decorators, factory/strategy patterns, multiple implementations, conditional registration, assembly scanning, plugin load contexts, circular dependency design and testable manual/runtime composition.",
                ["csharp", "dependency-injection", "architecture", "composition"],
                ["Design a decorator registration without double disposal", "Choose between IEnumerable<T> strategies and keyed services", "Load plugin services from a collectible AssemblyLoadContext", "Break a circular DI dependency cleanly"],
                ["Keep composition roots explicit and module boundaries pure; select patterns that fit real variation.", "Control registration/ownership order for decorators and multiple implementations; validate the graph in tests.", "Isolate plugins with care for load-context/type identity, disposal and unloading."],
                ["Decorator/plugin/AOT constraints depend on the chosen framework and target deployment mode."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                ["csharp-dependency-injection", "csharp-di-internals"]),

            Define(
                "csharp-di-performance",
                "DI Performance & Composition Alternatives",
                "Covers DI cost modelling and benchmarking, scope/disposal allocation costs, avoiding resolution in hot paths, manual composition and compile-time DI alternatives, trimming/AOT considerations and choosing a composition strategy.",
                ["csharp", "dependency-injection", "performance", "composition"],
                ["Benchmark manual composition versus Microsoft.Extensions.DependencyInjection", "Find unnecessary DI allocations in a request path", "Choose a compile-time DI or manual composition strategy", "Measure provider startup and scope creation costs"],
                ["Measure build, resolution, scope/disposal and end-to-end latency separately before optimizing.", "Prefer direct constructor injection and longest safe lifetimes; resolve once per scope instead of in loops.", "Compare manual composition, built-in DI and third-party compile-time containers on features, startup, AOT and maintainability."],
                ["Built-in MEDI has no documented general source generator for arbitrary registrations; AOT/trimming support depends on annotations and runtime version."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                ["csharp-di-internals", "csharp-benchmarking"]),

            Define(
                "csharp-async-internals",
                "Async/Await Internals & Execution Context",
                "Explains compiler async state machines and awaiter protocol, Task/ValueTask/IValueTaskSource, SynchronizationContext and ExecutionContext flow, ThreadPool scheduling/work stealing, continuations, custom awaiters and async diagnostics.",
                ["csharp", "async", "threading", "runtime", "internals"],
                ["Explain generated async state-machine code", "Diagnose ExecutionContext or ConfigureAwait behavior", "Implement or review a custom awaiter/IValueTaskSource", "Investigate thread-pool starvation and continuation scheduling"],
                ["Trace the state machine/awaiter flow and distinguish synchronous completion from asynchronous continuation.", "Respect ExecutionContext/SynchronizationContext semantics and avoid blocking thread-pool workers.", "Measure allocation patterns before choosing ValueTask/IValueTaskSource over Task."],
                ["Compiler lowering and Task/ThreadPool internals vary by runtime version; check target TFM for ValueTask/IValueTaskSource APIs."],
                [],
                AnalysisCapabilities,
                ["csharp-async", "csharp-concurrency"]),

            Define(
                "csharp-collections-internals",
                "Collections & Data Structure Internals",
                "Explains List<T>, Dictionary/HashSet hashing and resizing, ordered/immutable/frozen/concurrent collections, cache-friendly layouts, custom collection invariants and benchmarking collection performance.",
                ["csharp", "collections", "data-structures", "runtime", "performance"],
                ["Explain why Dictionary lookups degrade under a custom key", "Choose between List, Dictionary, FrozenDictionary and ConcurrentDictionary", "Implement a cache-friendly custom buffer or ring buffer", "Benchmark collection alternatives for real access patterns"],
                ["Match data structure to dominant operations and memory/cache constraints.", "Validate equality/hash contracts and custom collection invariants, including mutation and concurrency.", "Measure realistic sizes/hit rates and inspect allocations rather than assuming big-O wins."],
                ["Collection internals and newer APIs (FrozenDictionary, CollectionsMarshal, PriorityQueue) depend on the target .NET version."],
                [],
                AnalysisCapabilities.Concat(EditCapabilities).ToArray(),
                ["csharp-linq-and-collections", "csharp-gc-internals"]),

            Define(
                "csharp-source-generators",
                "Source Generators & Compiler Integration",
                "Covers Roslyn incremental source generators, syntax/semantic models, equatable pipeline models, generated-code diagnostics, analyzer/code-fix development, packaging, testing and source generation versus runtime reflection.",
                ["csharp", "roslyn", "source-generators", "compiler", "tooling"],
                ["Create an incremental source generator for an attribute", "Fix an incremental generator that regenerates everything", "Design diagnostics and analyzer rules with a source generator", "Choose source generation instead of runtime reflection"],
                ["Keep pipeline models immutable/equatable and free of symbols, compilations or I/O.", "Emit deterministic, nullable-correct code compatible with the consuming project; test generated output and diagnostics.", "Separate generators from analyzers/code fixes and package compiler assemblies correctly."],
                ["Roslyn/IIncrementalGenerator/ForAttributeWithMetadataName APIs require compatible analyzer package and SDK versions."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                ["csharp-reflection-and-metadata"]),

            Define(
                "csharp-native-interop",
                "Native Interoperability & P/Invoke",
                "Covers P/Invoke with DllImport/LibraryImport, marshalling and blittable signatures, calling conventions/ABI, function pointers and UnmanagedCallersOnly callbacks, SafeHandle/NativeMemory ownership and native library lifetime.",
                ["csharp", "interop", "native", "pinvoke", "runtime"],
                ["Review a P/Invoke declaration for marshalling or calling-convention bugs", "Replace delegate callbacks with function pointers/UnmanagedCallersOnly", "Design SafeHandle/native memory ownership", "Load native libraries explicitly with NativeLibrary"],
                ["Match native header types, layout, calling convention and ownership at every boundary.", "Prefer source-generated/blittable interop and safe handle abstractions; never let exceptions cross boundaries.", "Test callbacks, lifetimes and deployment paths on each target platform/architecture."],
                ["Native ABI, marshalling and LibraryImport/function-pointer support depend on OS, architecture, target framework and AOT/trimming settings."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                ["csharp-unsafe-memory-layout", "csharp-il"]),

            Define(
                "csharp-benchmarking",
                "Benchmarking & Performance Analysis",
                "Covers BenchmarkDotNet design and pitfalls, dead-code elimination and constant folding, warmup/tiering, allocation diagnostics, hardware counters, disassembly, profiling with dotnet-trace/counters/heap tools and interpreting performance results.",
                ["csharp", "benchmarking", "performance", "profiling", "diagnostics"],
                ["Design a BenchmarkDotNet benchmark that avoids dead-code elimination", "Interpret BenchmarkDotNet variance, allocations and hardware counters", "Profile a slow production workload with dotnet-trace and counters", "Review whether a benchmark result is meaningful"],
                ["Define the metric/workload, measure baseline with Release builds and warmup, and change one variable at a time.", "Consume results, use non-constant/realistic inputs and inspect allocations/disassembly/profiles.", "Validate microbenchmark gains end-to-end and report runtime/hardware/variance limits."],
                ["Tool/package versions, tiered JIT behavior and hardware-counter availability affect results; record them and re-measure on the deployment target."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).ToArray(),
                ["csharp-performance"]),

            Define(
                "csharp-kestrel-backends",
                "Kestrel Backend Engineering",
                "Builds production ASP.NET Core backends on Kestrel: hosting and minimal APIs, middleware order, request validation and errors, endpoint/HTTPS/HTTP2/HTTP3 configuration, limits/timeouts, proxy trust and security, observability, graceful shutdown and transport-level testing.",
                ["csharp", "aspnetcore", "kestrel", "backend", "http", "web"],
                ["Build a minimal API backend hosted on Kestrel", "Configure Kestrel endpoints, HTTPS and HTTP/2 for production", "Harden a Kestrel backend behind a reverse proxy", "Add health checks, metrics, graceful shutdown and integration tests"],
                ["Choose the hosting and endpoint model and audit middleware order before adding features.", "Configure limits, TLS and proxy trust from the real deployment topology, then validate with transport-level integration tests.", "Expose health, logs, metrics and graceful shutdown and test them under realistic traffic."],
                ["Target framework and ASP.NET Core version determine available hosting, TLS, HTTP/3, rate limiting, metrics and JSON source-generation features."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                ["csharp-dependency-injection", "csharp-async", "csharp-security"]),

            Define(
                "csharp-kestrel-response-writers",
                "Kestrel Response Writers & Pooled Buffers",
                "High-performance Kestrel response I/O with HttpResponse.BodyWriter/PipeWriter, pooled buffers, GetSpan/GetMemory/Advance/FlushAsync, IBufferWriter<byte>, Utf8JsonWriter and source-generated JSON, streaming/SSE, backpressure, stale-memory safety and benchmarking.",
                ["csharp", "aspnetcore", "kestrel", "http", "performance", "memory"],
                ["Write a response using Kestrel's pooled PipeWriter", "Stream JSON or SSE events with BodyWriter and flush control", "Serialize JSON directly into BodyWriter without byte[] copies", "Pool byte buffers safely with ArrayPool or a custom IBufferWriter", "Benchmark and profile response serialization"],
                ["Prefer framework results for ordinary responses; drop to BodyWriter/PipeWriter for streaming or measured custom/UTF-8 response paths.", "Separate Utf8JsonWriter.Flush from PipeWriter.FlushAsync, advance exact bytes and honor cancellation/backpressure.", "Measure allocations/throughput/latency and verify stale-memory safety, payload exactness and streaming behavior through the real pipeline."],
                ["Response.BodyWriter/PipeWriter, Utf8JsonWriter, JSON source generation, CanGetUnflushedBytes/UnflushedBytes and memory-pool behavior depend on the ASP.NET Core/.NET version."],
                [],
                AnalysisCapabilities.Concat(ProjectCapabilities).Concat(EditCapabilities).ToArray(),
                ["csharp-kestrel-backends", "csharp-memory-management", "csharp-benchmarking"])
        ];

        internal static IReadOnlyList<string> SkillIds { get; } = Definitions.Select(definition => definition.Id).ToArray();

        internal static IReadOnlyList<SkillDescriptor> DescribeAll()
        {
            var assembly = typeof(CSharpSkillCatalog).Assembly;
            return Definitions.Select(definition => Describe(definition, assembly)).ToList();
        }

        internal static SkillDescriptor Describe(string id)
        {
            var definition = Definitions.FirstOrDefault(item =>
                string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            if (definition is null)
            {
                throw new KeyNotFoundException($"Unknown C# skill '{id}'.");
            }

            return Describe(definition, typeof(CSharpSkillCatalog).Assembly);
        }

        private static SkillDescriptor Describe(CSharpSkillDefinition definition, Assembly assembly)
        {
            return new SkillDescriptor
            {
                Id = definition.Id,
                Name = definition.Name,
                Description = definition.Description,
                Instructions = LoadInstructions(definition, assembly),
                Version = SkillVersion,
                Prerequisites = definition.Prerequisites,
                RequiredCapabilities = definition.RequiredCapabilities,
                RecommendedCapabilities = definition.RecommendedCapabilities,
                Categories = definition.Categories,
                FileTypes = CSharpFileTypes,
                Examples = definition.Examples,
                WorkflowGuidance = definition.WorkflowGuidance,
                Dependencies = definition.Dependencies
            };
        }

        private static string LoadInstructions(CSharpSkillDefinition definition, Assembly assembly)
        {
            var resourceName = ResourcePrefix + definition.Id + ".md";
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Embedded skill content '{resourceName}' was not found.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd().Trim();
        }

        private static CSharpSkillDefinition Define(
            string id,
            string name,
            string description,
            IReadOnlyList<string> categories,
            IReadOnlyList<string> examples,
            IReadOnlyList<string> workflowGuidance,
            IReadOnlyList<string> prerequisites,
            IReadOnlyList<string> requiredCapabilities,
            IReadOnlyList<string> recommendedCapabilities,
            IReadOnlyList<string> dependencies)
        {
            return new CSharpSkillDefinition(
                id,
                name,
                description,
                categories,
                examples,
                workflowGuidance,
                prerequisites,
                requiredCapabilities,
                recommendedCapabilities,
                dependencies);
        }
    }
}
