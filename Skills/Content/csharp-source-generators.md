# Source Generators & Compiler Integration

Roslyn exposes the C# compiler as a platform: syntax trees, semantic models, symbols, diagnostics, analyzers, code fixes, and **source generators** that emit C# during compilation. Source generators move reflection-like work to build time, improving startup, trimming, and Native AOT compatibility. This skill covers incremental generator design, analyzer integration, generated-code quality, and when runtime reflection is still appropriate.

Related skills: `csharp-reflection-and-metadata` for runtime reflection alternatives, `csharp-di-performance` for compile-time composition, `csharp-native-interop` for `LibraryImport` generation, and `csharp-il`/`csharp-jit-compilation` for generated code performance.

## Roslyn pipeline basics

Roslyn parses C# into immutable `SyntaxTree`/`SyntaxNode` trees; `Compilation` combines trees, references, and options; `SemanticModel` binds syntax to symbols/types and answers language-level questions. Compiler phases:

1. Parse syntax trees.
2. Run analyzers (diagnostics) and source generators (additional syntax trees).
3. Bind/compile the augmented compilation (generated code is compiled normally; generated sources can themselves be analyzed).
4. Emit IL/metadata and diagnostics.

Analyzers report diagnostics on user code; source generators add source (and can report diagnostics); code fixes (`CodeFixProvider`) run in the IDE to rewrite user code. Keep those responsibilities separate: a generator should not silently mutate user files, and an analyzer should not generate replacements outside a code fix.

## Minimal incremental generator

Generators are Roslyn components referenced by the consuming compilation. A typical analyzer/generator project targets `netstandard2.0` for broad compiler compatibility, references `Microsoft.CodeAnalysis.CSharp` with `PrivateAssets="all"`, and sets `EnforceExtendedAnalyzerRules`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <EnforceExtendedAnalyzerRules>true</EnforceExtendedAnalyzerRules>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="4.11.0" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

Choose a Roslyn package version compatible with the SDK/compiler you target (and the minimum compiler version you support). In the consuming project:

```xml
<ItemGroup>
  <ProjectReference Include="..\MyGenerator\MyGenerator.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>
```

A minimal incremental generator using `ForAttributeWithMetadataName` (the consuming type must be declared `partial`; production generators should also report a diagnostic for unsupported shapes):

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Demo.Generators;

[Generator]
public sealed class AutoToStringGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Model> models = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                "Demo.AutoToStringAttribute",
                predicate: static (node, _) => node is TypeDeclarationSyntax,
                transform: static (ctx, cancellationToken) => CreateModel(ctx, cancellationToken))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!);

        context.RegisterSourceOutput(models, static (spc, model) => Emit(spc, model));
    }

    private static Model? CreateModel(GeneratorAttributeSyntaxContext context,
        System.Threading.CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Keep the sample focused on top-level, non-generic, plain partial classes.
        if (context.TargetSymbol is not INamedTypeSymbol type ||
            type.ContainingType is not null ||
            type.TypeParameters.Length > 0 ||
            type.TypeKind != TypeKind.Class ||
            type.IsRecord || type.IsStatic || type.IsAbstract || type.IsSealed)
        {
            return null;
        }

        string? modifier = type.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            _ => null
        };
        if (modifier is null)
            return null;

        string? ns = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();

        string[] properties = type.GetMembers()
            .OfType<IPropertySymbol>()
            .Where(p => p.DeclaredAccessibility == Accessibility.Public
                     && !p.IsStatic && p.GetMethod is not null)
            .Select(p => p.Name)
            .ToArray();

        return new Model(type.Name, ns, modifier, new EquatableArray<string>(properties));
    }

    private static void Emit(SourceProductionContext spc, Model model)
    {
        string nsLine = model.Namespace is null ? "" : $"namespace {model.Namespace};\n";
        string assignments = string.Join(", ", Enumerable.Range(0, model.Properties.Length)
            .Select(i => $"{model.Properties[i]} = {{{model.Properties[i]}}}"));

        string source = $$"""
            // <auto-generated/>
            #nullable enable
            {{nsLine}}{{model.Modifier}} partial class {{model.Name}}
            {
                public override string ToString() => "{{model.Name}} { {{assignments}} }";
            }
            """;

        spc.AddSource($"{model.Namespace ?? "Global"}.{model.Name}.AutoToString.g.cs",
            SourceText.From(source, Encoding.UTF8));
    }

    private sealed record Model(string Name, string? Namespace, string Modifier,
        EquatableArray<string> Properties);
}
```

`EquatableArray<T>` is a tiny value-equatable wrapper used so incremental caching works (arrays/lists use reference equality by default):

```csharp
public readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>
    where T : IEquatable<T>
{
    private readonly T[]? _items;

    public EquatableArray(IEnumerable<T> items) => _items = items.ToArray();

    public int Length => _items?.Length ?? 0;

    public T this[int index] => _items![index];

    public bool Equals(EquatableArray<T> other)
    {
        T[] left = _items ?? Array.Empty<T>();
        T[] right = other._items ?? Array.Empty<T>();
        if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
            if (!left[i].Equals(right[i])) return false;
        return true;
    }

    public override bool Equals(object? obj)
        => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        int hash = 17;
        foreach (T item in _items ?? Array.Empty<T>())
            hash = (hash * 31) + item.GetHashCode();
        return hash;
    }
}
```

(For a real project use a tested implementation that also handles null/sentinels and sequence comparers; the key point is value equality in pipeline models. If targeting `netstandard2.0` with C# records, include the standard `IsExternalInit` polyfill or use a manually equatable class because records rely on that type.)

## Incremental correctness and performance

Incremental generators must be **fast, deterministic, and cacheable**:

- Prefer `ForAttributeWithMetadataName` when generating for attributed symbols; it avoids scanning every syntax node. For other inputs use `CreateSyntaxProvider` with a cheap syntactic predicate, then transform to immutable data.
- Never store `Compilation`, `ISymbol`, `SyntaxNode`, or `SemanticModel` in pipeline models. They root huge object graphs and typically do not have useful value equality, defeating caching. Extract primitives (names, namespaces, fully qualified type names, strings, immutable arrays with value equality) during `transform`.
- Keep transformations pure and cheap; avoid `Where`/`Select` closures capturing mutable state. Never perform I/O, network calls, environment reads, time/random access, or mutable static caching in a generator—builds must be deterministic and reproducible.
- `Collect()`/`Combine()` makes downstream nodes depend on all inputs; use only when the generated output truly aggregates everything, because a single change invalidates the whole output. Prefer per-item `RegisterSourceOutput`.
- Use `context.RegisterPostInitializationOutput` only for static, input-independent sources (attributes/helpers that consuming code references). It runs once and is efficient.
- Check `CancellationToken` in loops and transformations. Let compiler cancellation work.
- Choose deterministic, unique hint names (for example fully qualified type name + stable hash/suffix); duplicate hint names fail compilation. Sanitize names for invalid characters/global namespaces.
- Emit `#nullable enable`/consistent nullable annotations, and match the consuming compilation's language version/features. Generated code can use only APIs available to the target framework/references; do not assume a newer BCL than the project targets.
- Mark generated files with `// <auto-generated/>` and optionally `[GeneratedCode]`/`[EditorBrowsable(EditorBrowsableState.Never)]` where appropriate. Do not rely on generated code being hidden from analyzers unless the annotation is present.

Debug generated output by setting `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` (and optionally `<CompilerGeneratedFilesOutputPath>$(BaseIntermediateOutputPath)generated</CompilerGeneratedFilesOutputPath>`) or use IDE/`dotnet build` diagnostic output.

## Diagnostics and analyzer integration

Generators report diagnostics via `SourceProductionContext.ReportDiagnostic`; analyzers use `DiagnosticAnalyzer`:

```csharp
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncVoidAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        id: "DEMO001",
        title: "Avoid async void",
        messageFormat: "Method '{0}' should not be async void",
        category: "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(ctx =>
        {
            var method = (IMethodSymbol)ctx.Symbol;
            if (method.IsAsync && method.ReturnsVoid)
                ctx.ReportDiagnostic(Diagnostic.Create(Rule, method.Locations[0], method.Name));
        }, SymbolKind.Method);
    }
}
```

Analyzer guidance:

- Use the narrowest registration (`RegisterSyntaxNodeAction`, `RegisterSymbolAction`, `RegisterOperationAction`) that catches your cases; avoid walking the entire compilation in every callback. Use `RegisterCompilationStartAction` for compilation-wide state/context.
- Callbacks run concurrently; keep state thread-safe/immutable. Avoid allocations in hot callbacks; pre-create descriptors; use `ImmutableArray`.
- Respect generated code via `ConfigureGeneratedCodeAnalysis`; keep analyzers deterministic and cancellation-aware.
- Analyzer diagnostics have stable IDs, categories, help links, and actionable messages. Offer a separate `CodeFixProvider` for safe fixes; test both with `Microsoft.CodeAnalysis.CSharp.Analyzer.Testing`/`GeneratorDriver` tests.
- `Microsoft.CodeAnalysis.Analyzers` and `EnforceExtendedAnalyzerRules` catch common analyzer/generator API misuse. Warnings (RSxxxx) are important for release correctness.
- Package analyzers/generators under `analyzers/dotnet/cs` in NuGet packages with proper `PackageReference` metadata; do not ship compiler assemblies as runtime dependencies (`PrivateAssets="all"`). Consumers can control severity with `.editorconfig` (`dotnet_diagnostic.DEMO001.severity`).

## Source generation vs runtime reflection

Use source generation when:

- The set of types/members is known at compile time (serializers, mappers, DI registrations, logging methods, P/Invoke signatures, regexes, configuration binders).
- Startup, trimming, or Native AOT constraints matter.
- Compile-time diagnostics are valuable (warn on unsupported shapes/missing members before running).

Keep reflection/dynamic loading when:

- Types/assemblies are discovered at runtime (plugins, scripting, user-supplied modules) and cannot be known at build time.
- The library has no compile-time knowledge of consumer assemblies; shipping an analyzer/generator package requires consumers to opt in.
- Prototype flexibility outweighs startup/AOT constraints, and the path is not hot.

Hybrid approach: generate statically-typed helpers for known cases and keep a reflection fallback with trimming annotations (`DynamicallyAccessedMembers`/`RequiresUnreferencedCode`) for dynamic cases. Avoid building entire frameworks on reflection when a generator can emit the same accessors/registration safely.

Built-in ecosystem examples: `[GeneratedRegex]`, `LoggerMessage` source generation, `System.Text.Json` source generation (`JsonSerializerContext`), `LibraryImport` P/Invoke marshalling, and configuration-binding generation in modern .NET. Their version availability varies; don't assume a feature exists on older TFMs/SDKs.

## Generated code performance and maintainability

Generated code is compiled, analyzed, and JIT-compiled like hand-written code—it is not slower merely because it is generated. Performance benefits come from replacing runtime reflection/string parsing with static calls, direct property/constructor access, and compile-time known shapes. Keep it that way:

- Emit direct member access and strongly typed calls, not reflection or parsing loops, unless the generated code genuinely needs runtime dynamic behavior.
- Avoid generating huge duplicated methods or one file per trivial member when a small generic/helper implementation would be smaller and friendlier to the JIT/instruction cache and build time.
- Make generated code deterministic, minimal, nullable-clean, and readable enough to debug; mark it auto-generated and inspect it with `EmitCompilerGeneratedFiles`.
- Measure end-to-end startup/throughput vs reflection implementations and watch binary size/build-time growth; generated code can increase compile time and assembly size.
- Prefer partial methods/hooks and `[GeneratedCode]`/`EditorBrowsable(Never)` patterns where consumers should not depend on generated APIs.

## Version and implementation notes

- `IIncrementalGenerator` is available in Roslyn 4.0+/.NET 6 SDK-era compilers and is recommended over `ISourceGenerator` (legacy API still works but lacks incremental caching benefits). `ForAttributeWithMetadataName` requires Roslyn 4.3+ (roughly .NET 7 SDK era); check the minimum compiler your generator supports.
- Generator projects commonly target `netstandard2.0` to load in the widest range of compilers/IDEs; compiler APIs and language features used inside the generator must be compatible with that target (and the Roslyn API version referenced).
- `GeneratedRegex` (.NET 7+), `LibraryImport` (.NET 7+), JSON source generation (.NET 6+ evolving), and configuration binding generation (.NET 8+) have specific TFM/SDK requirements. The C# language version of generated code must be checked against `Compilation.LanguageVersion`/project settings.
- Interceptor-based generation and newer Roslyn APIs evolve quickly; confirm compiler/SDK compatibility and avoid depending on undocumented generator ordering. Generated code participates in the same compilation as user code; symbol conflicts and overload resolution errors are normal compiler errors.

## Common mistakes

- Using `ISourceGenerator` or `CreateSyntaxProvider` for attributed symbols when `ForAttributeWithMetadataName`/incremental APIs fit.
- Putting `Compilation`/symbols in pipeline models or doing heavy work in `Select`; causing every keystroke/build to regenerate everything.
- Non-deterministic output (random/time/GUID/IO), causing cache misses and unstable builds.
- Duplicate hint names, invalid identifiers/namespaces, missing `#nullable`, or emitting code incompatible with the project's TFM/LangVersion.
- Generators throwing exceptions (reported as generator failures/warnings and missing output); handle malformed/unsupported code gracefully and report diagnostics.
- Forgetting `OutputItemType="Analyzer"`/`ReferenceOutputAssembly="false"` or shipping `Microsoft.CodeAnalysis` as a runtime dependency.
- Writing analyzers that scan the whole compilation per syntax node, mutate shared state, ignore cancellation, or analyze generated code unintentionally.
- Assuming runtime reflection can be replaced unconditionally; dynamic plugin scenarios still need a supported reflection/AOT strategy.

## Validation checklist

- Unit-test generators with `CSharpGeneratorDriver.Create`/`RunGeneratorsAndUpdateCompilation`: verify generated text, diagnostics, and compiled output.
- Test incremental caching (same inputs produce cached steps; single edit only invalidates affected outputs).
- Build consuming projects with `EmitCompilerGeneratedFiles` and inspect generated files; verify nullable/language-version/TFM compatibility.
- Test analyzers/code fixes with edge cases, generated code, cancellation, and severity configuration.
- Verify trim/AOT behavior of generated code and avoid packaging compiler assemblies.

## References

- Microsoft Learn — Source generators overview: <https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/source-generators-overview>
- Microsoft Learn — Source generator cookbook: <https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/source-generators-cookbook>
- Roslyn — Incremental generators design/guidance: <https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.md>
- Microsoft Learn — Analyzer and code fix development: <https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/compiler-api-model>
- .NET Blog — Built-in source generators evolution: <https://devblogs.microsoft.com/dotnet/>
