# Async/Await in C#

Async is for non-blocking waiting (I/O, timers, remote calls). Concurrency/thread safety is a separate discipline; see `csharp-concurrency`.

## Runtime internals

For the mechanics behind async execution—compiler-generated state machines, awaiter protocols, `SynchronizationContext`/`ExecutionContext` flow, thread-pool scheduling/work stealing, continuations, `TaskCompletionSource` options, `ValueTask`/`IValueTaskSource` pooling and diagnostics—see `csharp-async-internals`. Use `csharp-async` for API/usage rules and `csharp-concurrency` for thread-safety primitives; async concurrency control and data-race safety are separate concerns.

## Core rules

- **Async all the way:** avoid sync-over-async (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) which risks deadlocks and thread starvation. Expose async APIs and make callers async.
- **Avoid `async void`** except event handlers; it cannot be awaited and exceptions escape/crash.
- **Accept and propagate `CancellationToken`** on async I/O/concurrent operations; pass it to APIs (`ReadAsync`, `Task.Delay`, EF queries) and rethrow `OperationCanceledException` when cancellation requested.
- **Name methods `*Async`** and return `Task`/`Task<T>` by default.
- **Don't add async when there is no async work.** Returning `Task.FromResult` around purely synchronous computation adds state-machine overhead; keep sync method (or return completed task at interface boundary only if needed).
- **`ConfigureAwait(false)`** is useful in library code where you don't need the captured synchronization context; in application UI/ASP.NET Core usually less critical. Be consistent within libraries.

## ValueTask

Use `ValueTask`/`ValueTask<T>` only when a hot path frequently completes synchronously and measurements show Task allocation matters, or for interfaces with such semantics. Rules: await a ValueTask at most once; do not use `.Result` before completion; convert to Task if you need to await multiple times or store it. Default `Task` is simpler and safer.

## Cancellation and timeouts

```csharp
public async Task<string> FetchAsync(Uri uri, CancellationToken ct)
{
    using var response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadAsStringAsync(ct);
}
```

For timeouts, link tokens:
```csharp
using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
timeout.CancelAfter(TimeSpan.FromSeconds(5));
await operationAsync(timeout.Token);
```
Don't catch `OperationCanceledException` globally in a way that turns caller cancellation into generic failure; distinguish caller cancellation vs timeout.

## Async streams and disposal

Use `IAsyncEnumerable<T>`/`await foreach` for streaming sequences; pass cancellation token. Use `await using` for `IAsyncDisposable` resources. Ensure streams/readers are disposed even when consumer stops early.

## Common mistakes

- Unobserved fire-and-forget tasks (`_ = DoAsync()` without error handling/lifetime); prefer explicit background service/queue or track tasks.
- Async lambdas passed to `Task.Run` for I/O; `Task.Run` is for CPU-bound work, not wrapping blocking I/O.
- Blocking inside lock using async; locks cannot be held across `await` (use `SemaphoreSlim` for async coordination).
- Capturing scoped DI services in long-running background tasks; use `IServiceScopeFactory` to create scope.
- Wrapping cancellation in retry loops without respecting token.
- Excessive `Task.WhenAll` without limiting concurrency or handling partial failures deliberately.

## Testing async code

Tests should await tasks, use cancellation tokens/timeouts to avoid hangs, and assert cancellation/exception behavior. Avoid `Task.Delay` as synchronization in tests; use explicit completion sources or checked timeouts. See `csharp-unit-testing`.

## Validation

- No blocking calls in async paths.
- All awaits propagate cancellation where meaningful.
- Exceptions in async methods propagate as faulted tasks (no `async void`).
- Disposal uses `await using` for async resources.
- No unbounded fire-and-forget or uncontrolled parallelism.
