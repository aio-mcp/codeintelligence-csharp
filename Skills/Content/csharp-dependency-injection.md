# C# Dependency Injection, Configuration & Logging

Dependency injection is a technique for supplying collaborators explicitly; a DI container is optional tooling. Use it to make dependencies visible, control lifetimes and compose at startup.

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

## Validation

- No service-locator calls in business logic; no `BuildServiceProvider()` in app code.
- Lifetimes are consistent; `ValidateScopes`/`ValidateOnBuild` pass.
- Configuration is typed, validated and documented; secrets are external.
- Logs are structured, level-appropriate and free of sensitive data.
- Unit tests construct dependencies explicitly; integration tests exercise real wiring.
