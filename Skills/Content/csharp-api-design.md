# C# Public API Design

Public API is a contract you must support. Keep it minimal, explicit and hard to misuse.

## Principles

- **Minimal surface:** expose only what consumers need; default to `internal`. Every public type/member becomes compatibility burden.
- **Explicit contracts:** use nullable annotations, clear return types and documented exceptions.
- **Easy to use correctly:** validate arguments, make invalid states hard to construct, prefer immutable result/record types for data contracts.
- **Predictable naming:** nouns for types, verbs for methods, `Try*` for non-throwing attempts, `*Async` for asynchronous operations returning `Task`/`ValueTask`, `I*` for interfaces.
- **Avoid boolean parameter explosion:** use options objects or named methods when call sites become unreadable.

## Nullability and contracts

Enable nullable reference types and annotate public APIs precisely. `string?` means null is a supported input/output. Do not accept null then throw unexpectedly unless documented; use `ArgumentNullException.ThrowIfNull` for required reference args and validate ranges with `ArgumentOutOfRangeException`.

Return `bool TryGet(..., out T value)` for expected lookup misses; throw for exceptional/invalid state. Prefer `IReadOnlyList<T>`/`IReadOnlyDictionary<K,V>` in inputs if mutation is not required; return concrete or read-only abstraction deliberately.

## Options and overloads

Avoid many optional positional parameters. Prefer:
1. Simple overloads for the common 1-2 cases.
2. An options record/class with validated defaults for richer configuration.
3. Named arguments as a last resort at call sites.

```csharp
public sealed record RetryOptions
{
    public int MaxAttempts { get; init; } = 3;
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromMilliseconds(200);
}

public Task SendAsync(Message message, RetryOptions? options = null, CancellationToken ct = default);
```

## Async, cancellation and disposal

Async public APIs should accept `CancellationToken` (unless trivial/completion-only), return `Task`/`Task<T>` (use `ValueTask` only when justified), and never block with `.Result`/`.Wait()`. Methods returning disposable resources should document ownership; consider `IAsyncDisposable` for async cleanup. Name async methods `*Async`.

## Records, classes and equality

Use records for immutable data contracts/value objects when value equality is desired. Do not use records for entities with identity/mutable lifecycle unless semantics match. Avoid exposing mutable arrays/collections directly in records (`IReadOnlyList<T>`/`ImmutableArray<T>` better). Be cautious with primary constructor parameters becoming public init properties accidentally.

## Generics and constraints

Constrain generics to express requirements (`where T : class, new()`), avoid overly broad generics that erase domain names. Prefer generic methods for genuine type relationships, not to avoid writing two small overloads.

## Versioning and compatibility

Additive changes are safest. Changing signatures, removing members, changing nullability from nullable to non-nullable (or vice versa), changing exception behavior or default values can break consumers. Use `[Obsolete]` with migration guidance, add new overloads rather than mutate old ones, and keep package semantic versioning honest. Binary compatibility matters for libraries; source compatibility matters for projects.

## Extension methods

Use extension methods to add cohesive helpers to types you don't own, placed in a clear namespace; avoid discoverability surprises and `this` on interfaces with ambiguous semantics. Keep extension methods pure/non-mutating unless clearly named.

## Documentation and tests

Write XML docs for public types/members explaining purpose, semantics, exceptions and thread-safety where relevant. Test invalid arguments, nullability boundaries, cancellation and disposal behavior. Test public API usage from a consumer perspective, not private reflection.

## Validation checklist

- Public surface is minimal and each member has a clear owner.
- Nullability and exception contracts are documented and tested.
- Async APIs propagate cancellation and avoid sync-over-async.
- Options objects validate and keep call sites readable.
- Breaking changes have migration/version strategy.
