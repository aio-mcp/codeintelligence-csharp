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
                [])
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
