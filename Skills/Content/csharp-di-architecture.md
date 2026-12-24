# Advanced DI Architecture & Runtime Composition

Dependency injection is an architectural technique first and a container second. This skill focuses on composition roots, decorators, strategies, multiple implementations, assembly scanning, plugin loading, circular dependencies, and testable runtime composition with `Microsoft.Extensions.DependencyInjection` and manual composition. Start with `csharp-dependency-injection` for fundamentals and `csharp-di-internals` for container mechanics.

## Composition roots and module boundaries

A composition root is the single place (usually `Program.cs` or a host builder extension) where the object graph is assembled. Keep it close to the application entry point and split it into cohesive registration modules:

```csharp
// Ordering module extension method in the Ordering project/package.
public static IServiceCollection AddOrdering(this IServiceCollection services, IConfiguration configuration)
{
    services.AddOptions<OrderOptions>()
        .Bind(configuration.GetSection("Ordering"))
        .Validate(o => o.MaxItems > 0, "Ordering:MaxItems must be positive")
        .ValidateOnStart();

    services.AddScoped<IOrderRepository, SqlOrderRepository>();
    services.AddScoped<IOrderService, OrderService>();
    services.AddScoped<IOrderValidator, OrderValidator>();
    return services;
}
```

Rules that keep modules healthy:

- Each module registers its own services and validates needed options; version-specific types remain internal to the owning module.
- Modules should not call `BuildServiceProvider()` or resolve services during registration. Defer decisions to factories/options or runtime providers.
- Avoid circular project/package references; dependency direction should match module boundaries. See `csharp-architecture` and `csharp-project-structure`.
- Keep one dominant registration order convention. Because last registration wins for single-service resolution, decorator/test overrides depend on order; document it and centralize overrides.

## Multiple implementations: enumerable vs keyed services

For strategies or plugins, inject `IEnumerable<T>` and build lookup state once per owner instance:

```csharp
public interface IPaymentStrategy
{
    string Method { get; }
    Task<Receipt> PayAsync(Order order, CancellationToken cancellationToken);
}

services.AddScoped<IPaymentStrategy, CardPaymentStrategy>();
services.AddScoped<IPaymentStrategy, BankTransferStrategy>();
services.AddScoped<IPaymentStrategy, WalletPaymentStrategy>();
services.AddScoped<PaymentProcessor>();

public sealed class PaymentProcessor
{
    private readonly Dictionary<string, IPaymentStrategy> _strategies;

    public PaymentProcessor(IEnumerable<IPaymentStrategy> strategies)
    {
        _strategies = strategies.ToDictionary(
            s => s.Method,
            StringComparer.OrdinalIgnoreCase);
    }

    public Task<Receipt> PayAsync(Order order, CancellationToken ct)
    {
        if (!_strategies.TryGetValue(order.PaymentMethod, out var strategy))
            throw new NotSupportedException($"Unknown payment method '{order.PaymentMethod}'.");
        return strategy.PayAsync(order, ct);
    }
}
```

Keyed services (.NET 8+) are a good fit when callers select by key directly at composition points:

```csharp
services.AddKeyedScoped<IPaymentStrategy, CardPaymentStrategy>("card");
services.AddKeyedScoped<IPaymentStrategy, BankTransferStrategy>("bank");
services.AddKeyedScoped<IPaymentStrategy, WalletPaymentStrategy>("wallet");

public sealed class CardCheckout([FromKeyedServices("card")] IPaymentStrategy card) { /* ... */ }
```

Use `IEnumerable<T>` for all implementations/strategy discovery; use keyed services for named single implementations. Avoid `GetServices<T>()` inside hot methods when the set is static for the object's lifetime: resolve/inject once. Be careful with lifetime: a singleton processor injecting scoped strategies becomes a captive dependency; keep scopes aligned.

## Decorators

MEDI has no built-in decorator registration syntax. Register the inner implementation, then register the wrapper with a factory that receives the inner service from the same scope:

```csharp
services.AddScoped<SqlOrderRepository>();
services.AddScoped<IOrderRepository>(sp =>
    new CachingOrderRepository(
        sp.GetRequiredService<SqlOrderRepository>(),
        sp.GetRequiredService<IMemoryCache>()));
```

Ownership/lifetime pitfalls:

- The factory-created wrapper is owned by the scope/provider as a factory result. If `CachingOrderRepository` is disposable, it should dispose resources it owns, but not dispose the inner `SqlOrderRepository` if the container separately owns it (container disposes the scoped inner). Choose one owner for every disposable.
- Registering the inner as its concrete type (not the interface) lets the decorator resolve it unambiguously; resolving `IOrderRepository` returns the last registration (the decorator), avoiding recursion. Never resolve `IOrderRepository` from its own decorator factory—that recurses or picks the wrong registration.
- Generic decorators need an open-generic factory/dynamic construction or a helper extension; keep reflection-based generic decorators out of AOT-sensitive paths unless tested.
- Decorators must forward all interface members correctly and should keep behavior transparent (logging, caching, retry, validation). Validate with contract tests against the inner implementation.

## Factories, strategy selection, and conditional registration

Factories belong in the composition root or a dedicated module; domain code should receive explicit abstractions:

```csharp
services.AddOptions<StorageOptions>().Bind(configuration.GetSection("Storage"));
services.AddSingleton<IBlobStore>(sp =>
{
    var options = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
    return options.Provider switch
    {
        "Disk" => new DiskBlobStore(options.RootPath!),
        "S3" => new S3BlobStore(options.Bucket!),
        _ => throw new InvalidOperationException($"Unsupported storage provider '{options.Provider}'.")
    };
});
```

Prefer factory selection based on validated options over scattering `if (config["..."] == ...)` checks. `TryAddSingleton`/`TryAddEnumerable` from `Microsoft.Extensions.DependencyInjection.Extensions` prevent duplicate registrations from modules. `TryAddEnumerable` is useful for multiple strategy registrations by implementation type; plain `TryAdd` only checks service type and would skip additional implementations.

For optional capabilities, `IServiceProviderIsService.IsService(typeof(IFeature))` can inform framework wiring, but don't turn it into business-logic service location. If a service is truly optional, prefer constructor injection of an optional abstraction/collection or explicit feature registration.

## Assembly scanning

Convention-based registration scans assemblies for types implementing interfaces or carrying attributes:

```csharp
foreach (Type type in assembly.GetTypes()
    .Where(t => t is { IsAbstract: false, IsInterface: false }
                && typeof(IPlugin).IsAssignableFrom(t))
    .OrderBy(t => t.FullName, StringComparer.Ordinal))
{
    services.AddTransient(typeof(IPlugin), type);
}
```

Scanning is convenient but has real costs:

- `Assembly.GetTypes()` can throw `ReflectionTypeLoadException`; handle partial types and deterministic ordering.
- Trimming/Native AOT can remove types or constructors; annotate with `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]` where required and test publish output. Reflection scanning is risky under AOT; a source generator can emit explicit registrations at compile time.
- Startup cost grows with the number of scanned assemblies/types. Scan only the application/plugin assemblies you own, not the entire dependency closure.
- Attributes used as markers do not provide compile-time guarantees that a type is constructible; run `ValidateOnBuild=true` in tests and resolve each plugin in a scope.
- Avoid arbitrary external assembly loading/scanning driven by untrusted input (security and startup cost).

Source generators or explicit module extension methods are preferable for stable application assemblies; keep scanning for genuinely open plugin ecosystems with clear trimmer/AOT guidance.

## Plugin-based runtime composition

Plugins introduce a separate lifetime from DI: load contexts/assemblies can be unloaded, while DI scopes/providers may keep references alive.

```csharp
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

public sealed class PluginLoadContext(string pluginAssemblyPath)
    : AssemblyLoadContext(name: "OrderPlugin", isCollectible: true)
{
    private readonly AssemblyDependencyResolver _resolver = new(pluginAssemblyPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        string? path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }
}
```

Composition approach:

1. Load the plugin assembly in a collectible `AssemblyLoadContext` (shared contract assemblies may be resolved from the default context to preserve type identity).
2. Discover types implementing a shared plugin contract (reflection or a generated entry point).
3. Register plugin services into a scope/child service collection (for a root-level plugin, a dedicated service provider may be simpler than mixing plugin lifetimes with the host provider).
4. Dispose the provider/scope and drop all references before calling `Unload()`; verify unload with a weak reference/`Unload` completion test.

Key constraints:

- The contract assembly must be shared (default load context); otherwise `typeof(IPlugin)` from two contexts are different types and casts fail.
- Static caches, event subscriptions, thread-static state, compiled delegates, and DI registrations referencing plugin types keep the context alive. Do not store plugin service providers statically.
- Collectible unload is cooperative/asynchronous and not guaranteed immediately; treat failure to unload as a leak to diagnose.
- AOT/trimming restricts dynamic assembly loading; this pattern is for JIT-capable deployments with explicit plugin metadata.
- Root service provider is not a child container/parent hierarchy; MEDI scopes share the root singleton graph. Build separate providers or keyed registrations for isolation.

## Circular dependencies

Constructor cycles (`A → B → A`) cause a circular dependency error at resolution/validation rather than a hang. Do not solve them with `IServiceProvider` inside constructors or property injection hacks. Architectural resolutions:

- Extract shared behavior into a third service both depend on.
- Replace bidirectional orchestration with one-directional events/mediator or a higher-level coordinating service.
- Split an interface into narrower roles so each component depends on only what it needs.
- Use a lazy factory/deferred resolution (for example inject `Func<T>` or `Lazy<T>` via a factory registration) only when breaking a genuine temporal cycle; document why and verify thread safety.

Example of deferred factory:

```csharp
services.AddScoped<IA>();
services.AddScoped<IB>();
services.AddScoped<Func<IB>>(sp => () => sp.GetRequiredService<IB>());
```

Only inject a factory when the dependency is truly created later; it hides the cycle less than service location but still needs review and disposal/lifetime checks.

## Runtime composition and testable composition roots

- Prefer explicit modules that can be composed differently in tests (replace a module with a fake/offline implementation) over mocking the container.
- Validate the graph in tests with `ValidateScopes=true` and `ValidateOnBuild=true`; resolve every top-level service and dispose scopes.
- Split registration into pure methods (`AddOrdering(services, config)`) and keep startup policy (environment, feature flags) in the host entry point. Avoid static singletons/global provider stores.
- For multi-tenant or per-workflow graphs, create scopes or separate providers explicitly per tenant/workflow and dispose them; do not mutate registrations after build.
- Keep manual composition as a first-class alternative for libraries, CLIs, and small services:

```csharp
public static class AppComposition
{
    public static OrderApp Create(string connectionString)
    {
        var clock = new SystemClock();
        var repository = new SqlOrderRepository(connectionString, clock);
        var validator = new OrderValidator(clock);
        return new OrderApp(new OrderService(repository, validator, clock));
    }
}
```

Manual composition is compile-time checked, trim/AOT-friendly, has no container startup cost, and makes unusual lifetimes obvious. Containers earn their place when hosting/framework integration, scopes, options, and many modules justify them.

## Version and implementation notes

- Keyed services (`AddKeyed*`, `[FromKeyedServices]`) require .NET 8+. On older TFMs use explicit dictionaries/factories or `IEnumerable<T>` strategies.
- `TryAddEnumerable` ignores duplicates by service type + implementation type; use it deliberately. Registration ordering semantics (last wins) are documented behavior, but module composition/order can change with package upgrades.
- `AssemblyDependencyResolver` and collectible `AssemblyLoadContext` are modern .NET features; plugin loading/unload behavior differs under single-file, trimming, and Native AOT. Validate deployment mode.
- Built-in MEDI does not provide property injection, child containers, or runtime interception; do not assume third-party container features are present.

## Common mistakes

- Resolving services inside domain classes via injected `IServiceProvider` (service locator).
- Registering the concrete inner service and the decorator under the same interface without controlling which registration wins and who disposes what.
- Capturing scoped services in singletons/factories that run in the root scope.
- Scanning all loaded assemblies at startup (cost, trimmer breakage, nondeterministic plugin order).
- Loading plugin contracts into collectible contexts or keeping static references that prevent unload.
- Solving constructor cycles with service location or mutable property injection instead of redesigning boundaries.
- Mutating `IServiceCollection` after `BuildServiceProvider` or calling `BuildServiceProvider` in request paths.
- Forgetting to dispose plugin providers/scopes before unloading an assembly load context.

## Validation checklist

- Build providers in tests with `ValidateOnBuild=true` and `ValidateScopes=true`; resolve all entry points.
- Test decorator/strategy behavior through the interface contract and verify disposal ownership.
- Verify scanning/plugin discovery ordering and trim/AOT publish behavior.
- Write an unload test for collectible plugin contexts (weak reference collected after provider disposal/unload).
- Keep module registration methods pure and independent; confirm no build/resolve occurs during registration.

## References

- Microsoft Learn — Dependency injection guidelines: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection-guidelines>
- Microsoft Learn — Keyed services: <https://learn.microsoft.com/dotnet/core/extensions/dependency-injection#keyed-services>
- Microsoft Learn — `IServiceCollection`/`ServiceDescriptor`/`ActivatorUtilities`: <https://learn.microsoft.com/dotnet/api/microsoft.extensions.dependencyinjection>
- Microsoft Learn — Assembly loading and `AssemblyLoadContext`: <https://learn.microsoft.com/dotnet/standard/assembly/unloadability>
- Microsoft Learn — Trimming guidance: <https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained>
