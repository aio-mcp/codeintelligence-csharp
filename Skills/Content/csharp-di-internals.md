# Microsoft.Extensions.DependencyInjection Internals

`Microsoft.Extensions.DependencyInjection` (MEDI) is the built-in .NET container used by generic host, ASP.NET Core, worker services, and many libraries. This skill covers how descriptors become resolution plans, how scopes and lifetimes are enforced, how disposal works, and where the implementation has boundaries. For constructor injection, options, and basic lifetime guidance start with `csharp-dependency-injection`; for architecture and alternatives see `csharp-di-architecture` and `csharp-di-performance`.

## Descriptors, collections, and providers

Registration produces `ServiceDescriptor` objects in an `IServiceCollection` (typically `ServiceCollection`):

- **Service type**: interface, class, or open generic (`typeof(IRepository<>)`).
- **Implementation**: concrete implementation type, factory delegate `Func<IServiceProvider, T>`, or pre-created instance.
- **Lifetime**: `Singleton`, `Scoped`, or `Transient`.
- **Key** (keyed services, .NET 8+): optional key stored on a keyed descriptor (`ServiceDescriptor.IsKeyedService`, `KeyedImplementation*`).

```csharp
var services = new ServiceCollection();
services.AddSingleton<IClock, SystemClock>();
services.AddScoped<IOrderRepository, SqlOrderRepository>();
services.AddTransient<OrderService>();

await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateScopes = true,
    ValidateOnBuild = true
});

await using AsyncServiceScope scope = provider.CreateAsyncScope();
var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
```

Key resolution rules:

- `GetService<T>()` returns `null` when no service is registered; `GetRequiredService<T>()` throws `InvalidOperationException`.
- `GetServices<T>()` returns an `IEnumerable<T>` containing all matching registrations in registration order; it is an empty sequence (not `null`) when none exist.
- For a single `T`, the **last** matching registration wins. That makes decorator registration (register inner, then register wrapper) and test overrides work, but duplicate accidental registrations silently hide earlier ones; `TryAdd*` avoids adding duplicates.
- Open generic registrations (`AddScoped(typeof(IRepository<>), typeof(Repository<>))`) create a closed service for each requested closed type. Closed registrations for a specific constructed type take precedence over open generic registrations.
- Keyed services (`AddKeyedSingleton`, `AddKeyedScoped`, `AddKeyedTransient`, `GetKeyedService`, `GetRequiredKeyedService`) are separate from unkeyed resolution; injecting them requires `[FromKeyedServices("key")]` or explicit keyed resolution. Keys are compared by equality; use stable keys (strings/enums), not mutable objects.

## Resolution pipeline (implementation model)

Conceptually, `BuildServiceProvider` creates a resolver that:

1. Iterates descriptors to build a **call-site factory** and lookup table (`ServiceIdentifier` → descriptor list). This is where open generics are matched, `IEnumerable<T>` call sites are synthesized, and constructors are selected.
2. Validates registrations when `ValidateOnBuild` is enabled.
3. For each resolution, obtains a cached call site and executes it, caching as appropriate for the lifetime.

A call site describes *how* to create one service: constant/instance, constructor invocation with child call sites, factory invocation, `IEnumerable<T>` aggregation, or built-in provider services. Current .NET implementations compile/cache per-call-site resolution plans (and generated IL/delegates on capable runtimes) so steady-state `GetService` does not re-run reflection on every call. The exact engine, generated code strategy, and caching structures are **internal implementation details** and have changed across versions; do not reflect on or depend on them.

Constructor selection is greedy: the container chooses a constructor whose parameters can all be resolved, preferring the constructor with the most parameters (subject to validity rules). This is why:

- Public constructors should be unambiguous; having several constructors with overlapping resolvability makes selection fragile and can change when registrations change.
- `[ActivatorUtilitiesConstructor]` is for `ActivatorUtilities`, not a general MEDI constructor selector; MEDI's own selection rules apply.
- `ValidateOnBuild` is the practical way to catch unconstructable registrations before the first request, but factories and runtime-only paths are only exercised at resolution time.

## Lifetimes and provider/scope ownership

- **Singleton**: root provider owns the cached instance for the provider's lifetime. It must be thread-safe because requests/threads share it. A singleton cannot legally depend on a scoped service under `ValidateScopes`; if validation is off, it can capture a scoped instance from the root scope, creating a **captive dependency** that lives far longer than intended.
- **Scoped**: one instance per `IServiceScope`. The root provider is also a scope, but resolving scoped services directly from the root is a bug under `ValidateScopes=true` (it throws). In production without validation it may silently behave like a root singleton; do not rely on that.
- **Transient**: a new instance per resolution (or per injected call site execution). If a transient is disposable, the container tracks it in the **owning scope** until that scope is disposed. Resolving many disposable transients from a long-lived scope can therefore create an unbounded disposal list/memory growth.
- **Factories** receive the `IServiceProvider` of the scope performing resolution. A singleton factory receives the root provider; a scoped factory receives the scope provider. Use `ActivatorUtilities`/explicit dependencies carefully; do not resolve scoped services inside a singleton factory.
- **Root vs scoped provider**: `CreateScope()`/`CreateAsyncScope()` creates a child scope with its own scoped cache and disposal list. `IServiceProvider` injected into a scoped service is the scoped provider (resolving another scoped service returns the same scoped instance). `IServiceScopeFactory` is available from the root and is the correct way for background services to create per-work-item scopes.

## Disposal semantics

Disposal is a frequent source of leaks:

- Dispose scopes (`using`/`await using`) and providers deterministically. Disposing a scope disposes scoped and transient disposables tracked by that scope; disposing the root provider disposes singletons and root-tracked disposables.
- Container-created services implementing `IDisposable` are disposed when their owning scope/provider is disposed. If any tracked service is only `IAsyncDisposable`, dispose the scope/provider asynchronously (`CreateAsyncScope()`/`DisposeAsync()`), not synchronously; synchronous `Dispose()` cannot await async-only cleanup.
- Services registered as **pre-existing instances** (for example `AddSingleton(new Connection())`) are not created by the container and should be treated as caller-owned. Design ownership explicitly; do not assume the container will dispose them.
- Dispose order generally follows reverse creation/tracking order per scope/provider, which helps dependent resources shut down after their dependencies; do not rely on a particular cross-service order beyond that. Disposal exceptions during scope/provider disposal can affect remaining disposals; keep `Dispose` implementations robust.
- `ValidateScopes`/`ValidateOnBuild` are diagnostics, not lifetime enforcement in production unless enabled. Prefer tests that build the provider with both enabled and resolve root services/validated scopes.

## Keyed services, `IServiceProviderIsService`, and scope services

- `IServiceProviderIsService.IsService(Type)` checks whether a type has a registration without resolving/constructing it. `IServiceProviderIsKeyedService` adds key support (.NET 8+). It is useful for framework/optional-dependency decisions; it is not a business-logic service locator.
- `IServiceScopeFactory` is registered by the container and creates scopes; keep it in singletons/background services instead of injecting scoped services.
- `IServiceProvider` itself is resolvable; injecting it into domain services hides dependencies (service locator anti-pattern). Use it at composition roots, factories, and framework integration points.
- `ActivatorUtilities.CreateInstance<T>(provider, ...)` constructs a new object by resolving constructor parameters from the provider (with explicit overrides) but does not register it; the caller owns disposal. Registering a factory that calls it makes the container own the returned instance as a factory result.

## Validation and diagnostics

`ServiceProviderOptions`:

- `ValidateScopes = true`: throws when a scoped service is resolved from a non-scope-aware provider/root. Frameworks often enable this in Development, but explicit configuration in tests avoids depending on environment defaults.
- `ValidateOnBuild = true`: eagerly walks registrations/call sites to detect missing dependencies, open-generic problems, and some lifetime violations. It does not execute factories and cannot validate dynamic runtime-only resolution. Building with both flags in a test is a high-value composition-root check.
- Registration bugs surface as `InvalidOperationException` (missing service, circular dependency, scoped-from-root) or `AggregateException` during validation. Circular dependencies are detected by the call-site builder; constructor cycles cannot be resolved by waiting threads.

## Version and implementation notes

- Keyed services arrive in .NET 8 (`AddKeyed*`, `GetKeyed*`, `IKeyedServiceProvider`, `IServiceProviderIsKeyedService`, `FromKeyedServicesAttribute`). Earlier targets do not have this API.
- Engine implementation details (call-site resolution, expression/IL compilation, caching) are not public contracts and vary by runtime version. Treat documented service lifetimes, resolution rules, disposal semantics, and validation behavior as the contract; use tests/benchmarks for performance assumptions.
- `ServiceDescriptor` exposes both legacy and keyed properties; prefer public extension methods (`AddSingleton`, `TryAddSingleton`, `AddKeyedSingleton`, etc.) and `ServiceDescriptor` factory methods over hand-constructing descriptors.
- Trimming/Native AOT compatibility depends on annotations on registration methods and implementation types. MEDI itself avoids unsupported dynamic patterns where possible, but reflection-based registration/construction paths still require trimming annotations and testing; see `csharp-reflection-and-metadata` and `csharp-di-performance`.

## Common mistakes

- Resolving scoped services from the root provider or singleton constructor (captive dependency).
- Injecting `IServiceProvider` into domain classes and calling `GetService` inside business methods.
- Creating a provider with `services.BuildServiceProvider()` in request/app code because no root provider was threaded through.
- Forgetting to dispose scopes/providers, or disposing them synchronously when async-only disposables are registered.
- Resolving disposable transients repeatedly in a long-lived scope, growing the scope's disposal list.
- Expecting registration order to determine single-service resolution in a way that conflicts with last-one-wins; registering duplicates without `TryAdd*`.
- Assuming `ValidateOnBuild` invokes factories or catches every runtime path; assuming `ValidateScopes` is enabled in every environment.
- Mutating `IServiceCollection` after building the provider; the provider sees a snapshot, not later changes.
- Using keyed services with mutable/non-stable keys or forgetting key matching on both registration and resolution.

## Validation checklist

- Build the provider in tests with `ValidateScopes=true` and `ValidateOnBuild=true`.
- Resolve all root singletons and representative scopes; dispose sync/async paths and assert cleanup.
- Confirm no singleton captures scoped/transient disposables; review factory closures.
- Exercise keyed lookups, duplicate registrations, open generics, and missing services.
- Check lifetime/disposal behavior in the target runtime version; do not depend on internal resolver structures.

## References

- Microsoft Learn — Dependency injection in .NET: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection>
- Microsoft Learn — Dependency injection guidelines and lifetimes: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection-guidelines>
- Microsoft Learn — Keyed services: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection#keyed-services>
- Microsoft Learn — `ServiceProviderOptions`/`ServiceDescriptor`: <https://learn.microsoft.com/dotnet/api/microsoft.extensions.dependencyinjection.serviceprovideroptions>
- Microsoft Learn — `IServiceProviderIsService`: <https://learn.microsoft.com/dotnet/api/microsoft.extensions.dependencyinjection.iserviceproviderisservice>
