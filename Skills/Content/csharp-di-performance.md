# DI Performance & Composition Alternatives

A DI container is not free: it builds descriptors, emits/caches resolution plans, allocates scoped/singleton objects, tracks disposables, and adds indirection. Usually resolution is negligible compared with I/O or business work, but startup, high-throughput microservices, and AOT/trimming scenarios can make composition strategy a real engineering choice.

Related skills: `csharp-di-internals` for container mechanics, `csharp-di-architecture` for composition patterns, `csharp-benchmarking` for measurement, `csharp-reflection-and-metadata` for trimming/AOT, and `csharp-source-generators` for compile-time generation.

## Cost model

Break costs into distinct phases and measure each:

| Phase | Sources of cost | When it matters |
|---|---|---|
| Build/startup | Descriptor scanning/creation, call-site construction, constructor metadata inspection, compiled delegate/IL generation, options validation | Short-lived processes, serverless/CLI, high replica churn, Native AOT/trimming |
| Resolution | Dictionary lookups, scope cache checks, constructor/factory invocation, `IEnumerable<T>` array allocation, transient object allocation, validation checks | Very hot paths, many services per request, tight loops |
| Disposal | Scope creation/disposal, `IDisposable`/`IAsyncDisposable` tracking and callbacks | Per-request scopes with disposable transients; background services |
| Memory | Scope disposal lists, transient disposables held until scope disposal, singleton caches, plugin/provider retention | Long-lived scopes, repeated `GetService` in loops, leak reports |

Useful facts:

- Constructor injection resolves dependencies when the consumer is created; after the container builds its resolution plan, steady-state resolution does not re-run reflection for every constructor parameter. The exact plan/engine is internal and version-dependent.
- Singletons are cached per root provider; scoped per scope; transient creates a new instance per resolution (and disposable transients are tracked by the owning scope).
- `IEnumerable<T>` resolution allocates/enumerates the collection call site; `GetService` in a tight loop adds lookup/indirection overhead versus resolving once.
- Registration/scanning is startup work; it should never happen per request. `ValidateOnBuild`/`ValidateScopes` add diagnostic work; enable them where appropriate and measure if startup is critical.
- The built-in MEDI container does not document a source generator that compiles arbitrary `IServiceCollection` registrations into static construction code as of .NET 8–10. It uses runtime reflection at call-site construction (with trimming annotations to support trimmed/AOT apps). For zero-reflection, compile-time-safe composition, manual composition roots or third-party compile-time DI containers (which generate a provider from attributes/source) are alternatives—evaluate maintenance, features, and AOT support separately.

## Benchmarking DI properly

Set up a benchmark project (`BenchmarkDotNet`, Release build) and separate build, resolution, disposal, and end-to-end measurements. Example resolution benchmark:

```csharp
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.DependencyInjection;

public interface IClock { DateTimeOffset UtcNow { get; } }
public sealed class Clock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
public sealed class SingletonService(IClock clock) { public IClock Clock { get; } = clock; }
public sealed class TransientService(IClock clock) { public IClock Clock { get; } = clock; }
public sealed class ScopedService : IDisposable
{
    public void Dispose() { }
}

[MemoryDiagnoser]
public class DiResolutionBenchmarks
{
    private ServiceProvider _provider = null!;
    private IServiceProvider _root = null!;
    private IServiceScopeFactory _scopeFactory = null!;

    [GlobalSetup]
    public void Setup()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClock, Clock>();
        services.AddSingleton<SingletonService>();
        services.AddTransient<TransientService>();
        services.AddScoped<ScopedService>();
        _provider = services.BuildServiceProvider();
        _root = _provider;
        _scopeFactory = _provider.GetRequiredService<IServiceScopeFactory>();
    }

    [GlobalCleanup]
    public void Cleanup() => _provider.Dispose();

    [Benchmark(Baseline = true)]
    public SingletonService ManualNew() => new SingletonService(new Clock());

    [Benchmark]
    public SingletonService ResolveSingleton() => _root.GetRequiredService<SingletonService>();

    [Benchmark]
    public TransientService ResolveTransient() => _root.GetRequiredService<TransientService>();

    [Benchmark]
    public void CreateScopeAndResolveScoped()
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<ScopedService>();
    }
}

public static class Program
{
    public static void Main(string[] args)
        => BenchmarkRunner.Run<DiResolutionBenchmarks>(args);
}
```

Interpretation and pitfalls:

- `ManualNew` is a baseline for object creation only; it does not include container build/startup or scope/disposal semantics. Compare strategies that provide equivalent features.
- `ResolveSingleton` measures lookup + cache + indirection; `ResolveTransient` includes allocation/construction; `CreateScopeAndResolveScoped` includes scope and disposable tracking/disposal.
- Benchmark startup separately in a fresh process with realistic registrations/options/validation; `BuildServiceProvider` cost is not visible in a resolution benchmark. Emit timing around build in a diagnostic harness and use `dotnet-trace`/profiling for startup breakdowns.
- Beware tiered JIT/warmup effects, dead-code elimination, too-small operations, and measuring Debug builds; see `csharp-benchmarking`.
- Watch `[MemoryDiagnoser]` allocated bytes/op and Gen0 counts. A container path that allocates per resolution (transient, enumerable, scope) will show up clearly; eliminating one allocation per request may be meaningless next to database/network latency.

## Practical optimisation levers

1. **Don't resolve in loops.** Resolve dependencies once per scope/work item and pass them or use them repeatedly. Resolving `GetRequiredService<T>()` per item in a loop adds lookups/allocations and often signals a missing factory/strategy abstraction.
2. **Choose the longest safe lifetime.** Stateless thread-safe services should normally be singletons; per-request state should be scoped. Transients create allocation/construction work every resolution and can surprise with disposable tracking. Never trade correctness for lifetime (captive scoped dependencies are bugs).
3. **Inject dependencies directly, not `IServiceProvider`.** Constructor injection resolves once per consumer creation and makes dependencies explicit. `IServiceProvider` injection into hot business code is both a design smell and a performance cost (lookup every call).
4. **Avoid disposable transients in long-lived scopes.** Resolve them in short-lived scopes or implement deterministic reuse/pooling with clear ownership. `IDisposable` tracking exists for correctness; it is not free.
5. **Pre-bind strategy collections.** For a fixed set of `IEnumerable<T>` strategies, resolve once in constructor/startup and build a lookup dictionary. Avoid repeated enumeration and LINQ allocations in hot requests. Keep lifetime alignment (singleton strategies vs scoped strategies).
6. **Prefer factories/keyed services over repeated `GetService`.** Register a factory once for unusual construction (`Func<T>`/`Lazy<T>` via factory registration) or use keyed services for named services (.NET 8+); don't implement service location in application code.
7. **Create scopes per unit of work in background services.** Use `IServiceScopeFactory`/`IServiceScope` for each message/request/timer tick and dispose promptly. Don't create a scope per service resolution in a loop or hold scopes indefinitely.
8. **Trim startup work.** Register modules explicitly instead of expensive assembly scanning where practical; avoid reflection discovery on every startup; validate configurations at startup only once; consider source-generated registration if scanning is required. `ValidateOnBuild` is valuable in tests/Development; measure its startup cost if enabling in production.
9. **Manual composition for small/leaf graphs.** Compile-time `new` calls, no reflection/container startup, predictable disposal, and easy AOT/trimming. Use it for CLIs, libraries, tests, and small services; keep the built-in container for host/framework integration and scoped/options infrastructure.

## Source-generated and compile-time DI alternatives

There is no built-in general-purpose source generator for MEDI service graphs in the versions referenced here; do not assume one exists. Alternatives:

- **Manual composition root**: explicit constructors/`new` graph, optionally with a small factory class. Best zero-dependency, AOT-friendly option; maintenance cost grows with graph size (mitigate by module extension methods/partial factories).
- **Third-party compile-time DI containers** (for example Jab, StrongInject, Pure.DI, and similar source-generator-based frameworks): generate a provider at compile time, giving compile-time graph validation, no runtime reflection, and fast startup/AOT alignment. They may support a subset of MEDI features (keyed services, decorators, open generics, disposal); verify licensing, maintenance, feature coverage, and generated-code debuggability before adopting. They also add a build-time dependency and may not integrate automatically with host/framework `IServiceCollection` registration.
- **MEDI for host integration**: host frameworks expect `IServiceCollection`/`IServiceProvider`; a hybrid keeps host registration/options/scopes in MEDI while using manual factories/explicit construction for hot/leaf components or compile-time containers in AOT-constrained subsystems.

A generated/manual composition looks like ordinary code:

```csharp
public static class Composition
{
    public static OrderService CreateOrderService(string connectionString)
    {
        var clock = new SystemClock();
        var repository = new SqlOrderRepository(connectionString, clock);
        var validator = new OrderValidator(clock);
        return new OrderService(repository, validator, clock);
    }
}
```

Compare it fairly with the container: manual code lacks automatic scoped lifetimes, disposal tracking, options binding, and host integration; the container lacks compile-time graph validation and zero-reflection startup unless supplemented. Choose based on measured startup/throughput constraints, AOT/trimming requirements, graph size, and team workflow.

## Version and implementation notes

- Runtime container engine and generated-plan strategy are internal and version-dependent; benchmark on the exact runtime/SDK version you deploy.
- Keyed services require .NET 8+. `ValidateOnBuild`/`ValidateScopes` semantics and framework defaults (Development vs Production) should be verified rather than assumed.
- Trimming/AOT support for MEDI depends on registration APIs being annotated and on avoiding unsupported reflection/dynamic code; test `PublishTrimmed`/`PublishAot` output and warnings. MEDI is not a compile-time DI generator.
- Third-party compile-time containers have their own compatibility matrix with target frameworks, MEDI abstractions, and Native AOT; do not treat them as drop-in replacements without validation.

## Common mistakes

- Optimizing DI resolution before checking whether DI is actually a measurable part of request latency.
- Replacing singletons with transients (or vice versa) to chase benchmarks and violating lifetime/thread-safety requirements.
- Benchmarking Debug builds, cold tiered code, or a single tiny operation without warmup/statistical rigor.
- Using `GetService` in loops or injecting `IServiceProvider` into business logic.
- Believing a source generator exists in MEDI or that MEDI is automatically trim/AOT-safe without annotations/tests.
- Ignoring startup/registration costs and scope/disposal allocations while optimizing only `GetService`.
- Adopting a third-party compile-time container without checking feature parity (keyed services, scopes, disposal, open generics, host integration).

## Validation checklist

- Benchmark build, resolution, scope/disposal, and end-to-end workload separately on target runtime.
- Confirm lifetime correctness with `ValidateOnBuild`/`ValidateScopes` and disposal tests.
- Measure allocations/latency with realistic graph size and request concurrency.
- Test trim/AOT publish profiles and warnings for any reflection-based registration.
- Document composition strategy and trade-offs (startup vs flexibility, manual vs container) in the project.

## References

- Microsoft Learn — Dependency injection guidelines: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection-guidelines>
- Microsoft Learn — Native AOT and trimming guidance: <https://learn.microsoft.com/dotnet/core/deploying/native-aot/>
- BenchmarkDotNet documentation: <https://benchmarkdotnet.org/>
- .NET runtime — dependency injection source and design notes: <https://github.com/dotnet/runtime/tree/main/src/libraries/Microsoft.Extensions.DependencyInjection>
- .NET Blog — performance and AOT evolution in modern .NET: <https://devblogs.microsoft.com/dotnet/>
