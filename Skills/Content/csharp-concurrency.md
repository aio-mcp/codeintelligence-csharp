# C# Concurrency & Thread Safety

Async/await is about not blocking while waiting; concurrency is about multiple operations/tasks potentially accessing shared state simultaneously. Decide whether you actually need concurrency before adding synchronisation.

## First ask: is concurrency needed?

- Pure CPU work: parallelising may help only with multiple cores and enough work; measure.
- I/O work: async concurrency can overlap waits, but unbounded fan-out can overwhelm downstream services—use limits (`SemaphoreSlim`, channels, `Parallel.ForEachAsync` with options).
- Shared mutable state: prefer immutability, actor/message passing, or partitioning over locking.

## Shared mutable state and race conditions

A race exists when two threads/tasks read-modify-write shared state without synchronisation. Even `counter++` is not atomic. Symptoms: flaky tests, non-deterministic results under load, lost updates, collection corruption. Use `Interlocked` for simple atomic counters/flags, or encapsulate state behind a lock/actor.

## Synchronisation primitives

| Primitive | Use for |
|---|---|
| `lock` / `Monitor` | Short, synchronous critical sections protecting in-memory state. Never hold across `await`. |
| `SemaphoreSlim` | Async-compatible mutual exclusion or limiting concurrency (`WaitAsync`/`Release`). |
| `Interlocked` | Atomic increments/exchange/compare-exchange. |
| `ReaderWriterLockSlim` | Read-heavy shared state where measurement shows benefit; complexity often makes `lock` preferable. |
| `ConcurrentDictionary`, `ConcurrentQueue`, `Channel<T>` | Concurrent collections/queues with documented semantics. Note compound operations (`GetOrAdd` factory may run multiple times, `AddOrUpdate`). |
| `ImmutableArray`/immutable records | Safe publication and lock-free reads by making new snapshots. |

Don't hold locks while calling unknown code, raising events, doing I/O or awaiting. Minimise critical section duration and lock object visibility (`private readonly object _gate = new();`).

## Async deadlocks and synchronisation contexts

In library code, `await` preserves context by default. In UI/legacy contexts, sync-over-async (`.Result`/`.Wait()`) can deadlock; avoid blocking async calls, use `ConfigureAwait(false)` in libraries where appropriate. Never use `Thread.Sleep` in async code; use `await Task.Delay(ct)`. Do not lock on `this`, `typeof(T)`, strings or public objects (external code can lock them too).

## Safe publication

Objects accessed across threads must be fully initialized before publication. Prefer immutable objects/readonly fields; avoid publishing `this` from constructors or starting tasks/threads that touch partially constructed state. For lazy initialization use `Lazy<T>` with appropriate `LazyThreadSafetyMode` or static initialization. Be careful with `volatile` (only visibility/fences, not atomicity).

## Async coordination vs parallel CPU work

- `Task.WhenAll` starts all tasks; bound concurrency when needed.
- `Parallel.ForEachAsync` for CPU/I/O hybrid with `MaxDegreeOfParallelism`.
- CPU-bound workloads: `Parallel.For`/`PLINQ` only after benchmarking; not for async I/O tasks.
- Avoid `Task.Run` around I/O and avoid thread-pool starvation by never blocking pool threads.
- `async void` event handlers are okay only with top-level exception handling.

## Shared cancellation and state lifecycle

CancellationTokenSource is not thread-safe for concurrent Dispose/Cancel without care; cancel/dispose from owning scope. Scoped DI services should not be shared across background tasks after request scope ends; create scopes explicitly. BackgroundService/IHostedService is the right lifetime for long-running loops.

## Testing concurrency

Flaky sleeps hide races. Use `TaskCompletionSource`, `Barrier`/`CountdownEvent`, repeated stress tests in CI cautiously, and deterministic single-threaded tests for state machines. Test cancellation and contention paths. Do not make all tests heavily parallel if they share static state; isolate.

## Validation

- Shared mutable state is minimal and documented.
- No lock held across `await`, I/O or callbacks.
- Async work limits concurrency where downstream resources matter.
- Objects are safely published; lifecycle/scopes are clear.
- Tests cover cancellation, contention and error paths deterministically.
