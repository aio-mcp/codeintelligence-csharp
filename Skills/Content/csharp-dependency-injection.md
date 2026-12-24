# C# Dependency Injection, Configuration & Logging

Dependency injection is a technique for supplying collaborators explicitly; a DI container is optional tooling. Use it to make dependencies visible, control lifetimes and compose at startup.

## Inversion of control and dependency graphs

Inversion of control means application code does not construct its collaborators; the composition root builds a dependency graph (objects depending on abstractions/other objects) and supplies them. The graph should be acyclic and its dependency direction should follow architectural boundaries; lifetimes flow from long-lived consumers to equal-or-shorter-lived dependencies (a singleton must not capture a scoped service).

Prefer interface or delegate abstractions where a real seam exists (alternative implementation, test double, boundary), not for every class. Required dependencies should be visible in the constructor so the dependency graph is readable and testable; optional/ambient concerns belong in explicit options or parameters where practical.

Injection styles:

- **Constructor injection**: default for required dependencies; compile-time clarity and works with manual composition and every container.
- **Property injection**: sets dependencies after construction; supported by some third-party containers/frameworks and useful for framework-managed objects, but hidden optional dependencies are easy to forget and harder to test. Built-in `Microsoft.Extensions.DependencyInjection` does not automatically populate arbitrary properties; use constructor injection or explicit initialization.
- **Method injection**: passing dependencies to a method/action at the point of use (for example parameter binding attributes or explicit method arguments); useful for per-call/services callbacks, not a substitute for constructor injection of core collaborators.

## Constructor injection and composition

Inject required dependencies via constructors (or primary constructors where they improve readability and match project language version). Keep constructors honest: many dependencies usually signal a class with too many responsibilities—consider splitting it rather than hiding dependencies behind `IServiceProvider`.

Avoid service locator (`provider.GetService<T>()`) inside application/domain code; it hides dependencies and makes tests brittle. Resolve concrete implementations only in the composition root (`Program.cs`, startup module). For optional dependencies, prefer explicit nullable/optional method parameters or split interfaces, not silent container lookups.

## Service lifetimes

| Lifetime | Meaning | Watch out for |
|---|---|---|
| Singleton | One instance for app lifetime | Must be thread-safe; never capture scoped services. |
| Scoped | One per request/scope | Don't use from singleton/background task without creating scope. |
| Transient | New per resolution | Disposable transients tracked by container; avoid resolving many in loops. |

**Captive dependency** happens when a singleton depends on scoped/transient disposable services. Detect by reviewing constructors and registrations; validate on startup (`ValidateScopes`, `ValidateOnBuild` in Development/tests) and test resolving root services.

## Options pattern and configuration

Bind configuration sections to typed options and validate at startup:
```csharp
builder.Services.AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection("Smtp"))
    .Validate(o => Uri.TryCreate(o.Host, UriKind.Absolute, out _), "Smtp:Host must be a valid absolute URI")
    .ValidateOnStart();

public sealed class SmtpOptions
{
    public required string Host { get; init; }
    public int Port { get; init; } = 587;
}
```
Use `IOptions<T>` for singleton config, `IOptionsMonitor<T>` for reloadable, `IOptionsSnapshot<T>` for scoped snapshots where supported. Avoid reading `IConfiguration["key"]` scattered throughout code; centralise typed config. Keep secrets out of source/appsettings committed values; use environment/secret store and document required keys.

## Logging and diagnostics

Use `ILogger<T>` with structured message templates—not string concatenation:
```csharp
_logger.LogInformation("Order {OrderId} processed in {ElapsedMs} ms", order.Id, elapsedMs);
```
Use appropriate levels (`Trace`/`Debug` for diagnostics, `Information` for meaningful events, `Warning` for degraded but handled, `Error` for failures). Avoid logging sensitive data, full request bodies or secrets. Include correlation/request ids where available. Don't log-and-throw the same exception repeatedly; handle at boundary and log once with context.

## Testing with DI

Prefer constructing the system under test directly with explicit fakes; containers in tests add setup complexity and obscure dependencies. Use `WebApplicationFactory` or host builders for integration tests. Validate DI registration graph in a test (`ValidateOnBuild`/`ValidateScopes`) to catch missing/captive dependencies without running the whole app.

## Small apps

Manual composition (`new OrderService(new SqlOrderRepository(connectionString))`) is simpler than a container for a small CLI/library. Introduce container when host framework already provides it or lifetime/scope management genuinely pays off.

## Advanced DI specialisation

The built-in container is more than a dictionary of types. Its resolution pipeline, call-site caching, scopes, keyed services, disposal tracking and validation rules are covered in `csharp-di-internals`. Use that skill when diagnosing captive dependencies, disposal lifetimes, open generics or `ValidateOnBuild`/`ValidateScopes` behaviour.

Keyed services (.NET 8+) complement multiple-implementation resolution when callers need a named implementation:

```csharp
services.AddKeyedSingleton<IClock, SystemClock>("system");
services.AddKeyedSingleton<IClock, FakeClock>("test");

public sealed class Scheduler([FromKeyedServices("system")] IClock clock) { /* ... */ }
```

Use `IEnumerable<T>` for "all implementations" strategies and keyed services for named ones. For decorators, strategy selection, module registration, assembly scanning, plugin loading and circular dependencies, see `csharp-di-architecture`. For startup/resolution costs, benchmarking, source-generated/compile-time alternatives and manual composition trade-offs, see `csharp-di-performance`.

Disposal ownership matters: dispose scopes and providers deterministically (`await using` when `IAsyncDisposable` services are tracked); services passed as existing instances are caller-owned, and disposable transients are tracked by their owning scope until disposal. Validate the real graph in tests with `ValidateScopes` and `ValidateOnBuild`.

## Validation

- No service-locator calls in business logic; no `BuildServiceProvider()` in app code.
- Lifetimes are consistent; `ValidateScopes`/`ValidateOnBuild` pass.
- Configuration is typed, validated and documented; secrets are external.
- Logs are structured, level-appropriate and free of sensitive data.
- Unit tests construct dependencies explicitly; integration tests exercise real wiring.
- Scopes/providers are disposed on every path, including async disposal; no captive or leaked disposable transients remain.
