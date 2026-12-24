# Async/Await Internals & Execution Context

`async`/`await` is a compiler transformation plus a runtime scheduling model. Understanding the generated state machine, awaiter protocol, `ExecutionContext`, `SynchronizationContext`, `ThreadPool`, `Task`/`ValueTask`, and continuation behavior lets you diagnose allocations, deadlocks, starvation, and surprising thread switches. Start with `csharp-async` for API usage rules and `csharp-concurrency` for synchronization.

## State-machine lowering

Roslyn rewrites an async method into a state machine implementing `IAsyncStateMachine` (`MoveNext`, `SetStateMachine`) and an `[AsyncStateMachine]` stub method. The method's locals that are live across an `await` are hoisted to state-machine fields; the builder (`AsyncTaskMethodBuilder`, `AsyncTaskMethodBuilder<T>`, `AsyncValueTaskMethodBuilder`, or async-enumerable builders) owns task completion and exception propagation.

```csharp
public static async Task<int> ReadFirstByteAsync(Stream stream, CancellationToken ct)
{
    byte[] buffer = new byte[128];
    int read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
    return read;
}
```

Conceptually lowers to:

```csharp
[AsyncStateMachine(typeof(<ReadFirstByteAsync>d__0))]
public static Task<int> ReadFirstByteAsync(Stream stream, CancellationToken ct)
{
    var sm = new <ReadFirstByteAsync>d__0();
    sm.stream = stream;
    sm.ct = ct;
    sm.<>t__builder = AsyncTaskMethodBuilder<int>.Create();
    sm.<>1__state = -1;
    sm.<>t__builder.Start(ref sm); // runs synchronously until first incomplete await
    return sm.<>t__builder.Task;
}

// MoveNext shape (names/fields are compiler implementation details):
try
{
    if (state != 0)
    {
        buffer = new byte[128];
        awaiter = stream.ReadAsync(buffer, ct).ConfigureAwait(false).GetAwaiter();
        if (!awaiter.IsCompleted)
        {
            state = 0;
            <>u__1 = awaiter;
            <>t__builder.AwaitUnsafeOnCompleted(ref awaiter, ref this);
            return; // yields to caller; continuation later calls MoveNext again
        }
    }
    else
    {
        awaiter = <>u__1;
        <>u__1 = default;
        state = -1;
    }

    int read = awaiter.GetResult();
    state = -2;
    <>t__builder.SetResult(read);
}
catch (Exception ex)
{
    state = -2;
    <>t__builder.SetException(ex);
}
```

Key consequences:

- If the awaited operation is already complete (`IsCompleted`), execution continues synchronously without yielding; the state machine may never be boxed/heaped. If it is incomplete, the state machine (with hoisted fields) lives on the heap as a boxed object/Task state and survives until completion.
- Fields live across awaits are retained for the whole await. Allocating a large buffer before an await and assigning it to a local used afterward hoists that buffer into the state machine field, extending its lifetime. Allocate after the await or avoid keeping large state alive.
- `StateMachine`/`MoveNext` names, field names, and whether the compiler uses struct vs class are not a stable contract. Debug builds may differ (for example, to support Edit and Continue).
- Exceptions thrown in `MoveNext` are captured by the builder and placed on the returned `Task` (`SetException`); they do not unwind synchronously to the caller once the async method returns its task, except through the task's later await.
- `async void` uses a builder that posts exceptions to the `SynchronizationContext`/throws on the thread pool, which is why unhandled exceptions crash the process and make testing/awaiting impossible.

## The awaiter protocol and custom awaiters

`await` only requires a pattern, not a specific interface:

```csharp
public readonly struct ImmediateAwaitable
{
    public ImmediateAwaiter GetAwaiter() => new();
}

public readonly struct ImmediateAwaiter : ICriticalNotifyCompletion
{
    public bool IsCompleted => true;

    public int GetResult() => 42;

    public void OnCompleted(Action continuation) => continuation();
    public void UnsafeOnCompleted(Action continuation) => continuation();
}

// var value = await new ImmediateAwaitable(); // 42
```

- `INotifyCompletion.OnCompleted` participates in `ExecutionContext` flow; `ICriticalNotifyCompletion.UnsafeOnCompleted` is what the compiler uses when available (the async builder handles flow as needed). `TaskAwaiter`/`ValueTaskAwaiter` implement these interfaces.
- If `IsCompleted` is true, the compiler calls `GetResult()` directly. Otherwise it schedules `OnCompleted`/`UnsafeOnCompleted`, stores the awaiter in a state-machine field, and returns.
- Awaiters must invoke their continuation exactly once, preserve ordering/threading guarantees they promise, and propagate exceptions through `GetResult()`. A misbehaving awaiter can cause hangs, double continuations, or lost exceptions.
- `ConfigureAwait(false)` is part of the awaitable/awaiter surface (`ConfiguredTaskAwaitable`); it controls whether the continuation captures the current `SynchronizationContext`/`TaskScheduler`, not which thread the I/O started on.

## `SynchronizationContext`, `ExecutionContext`, and continuation scheduling

- `SynchronizationContext.Current` is captured by `Task`/`ValueTask` awaiters unless `ConfigureAwait(false)` is used. UI frameworks install a context that posts continuations back to the UI thread; classic ASP.NET had one; ASP.NET Core generally has none. Thread affinity is therefore host-dependent.
- `TaskScheduler.Current` (or the default scheduler) is used when no synchronization context captures the continuation. `Task.Run`/`ThreadPool` work uses the thread pool scheduler. `Task.Factory.StartNew` with default options can inherit the current scheduler unexpectedly; prefer `Task.Run` for CPU-bound work.
- `ExecutionContext` flows ambient context (`AsyncLocal<T>`, security/activity/tenant state) across awaits, `Task` continuations, timers, and thread-pool queueing. `ThreadStatic`/thread-local storage does **not** flow.
- `AsyncLocal<T>` has `ValueChanged` callbacks and copy-on-write semantics; it is convenient for diagnostics/correlation/tenant context, but values flow into all child tasks and can retain memory if state is large. Be explicit about restoring/clearing ambient values and avoid relying on ambient state for core business logic.
- `ExecutionContext.SuppressFlow()`/`RestoreFlow()` suppresses flow for performance-sensitive queueing; it is rarely needed and error-prone (ambient context disappears in child work). `ThreadPool.UnsafeQueueUserWorkItem` similarly skips `ExecutionContext` capture; use only when deliberately isolated and documented.
- `TaskCompletionSource<T>` completions run continuations synchronously by default. Use `new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously)` when completing from a lock, event handler, or I/O path where running continuations inline would cause stack dives, lock reentrancy, or starvation. Verify the option is available on your target TFM.

## ThreadPool and continuation queues

Async continuations normally run on the thread pool (unless captured context/scheduler routes them elsewhere). The .NET thread pool has:

- Global queues and per-worker local queues with **work stealing** for imbalance.
- Separate worker threads (CPU/blocking work) and I/O completion threads/ports for asynchronous I/O completions.
- Hill-climbing and thread injection; minimum/maximum thread settings (`ThreadPool.GetMinThreads`/`SetMinThreads`, `GetMaxThreads`) influence starvation behavior. Raising minimum threads masks blocking bugs rather than fixing them.

Blocking thread-pool threads with `.Result`, `.Wait()`, `GetAwaiter().GetResult()`, or synchronous locks held across async work causes **thread-pool starvation**: all workers block waiting for continuations that need a worker to run. `ConfigureAwait(false)` does not make blocking safe; it only changes where continuations run. Use async all the way, avoid holding locks/semaphores across awaits (unless the primitive is async-aware), and never wrap I/O in `Task.Run` merely to call a blocking API.

`TaskCreationOptions.LongRunning` requests a dedicated thread (not a thread-pool thread) for long blocking loops/legacy workers; prefer `BackgroundService`/async loops or a dedicated thread when you genuinely block. For timers and delays, use `Task.Delay(..., ct)`/`PeriodicTimer` rather than `Thread.Sleep` on workers.

## Synchronisation primitives and contention

Async code still needs explicit synchronisation, and blocking primitives interact badly with thread-pool threads:

- `lock`/`Monitor`, `Mutex`, `ReaderWriterLockSlim`, `SpinLock` are thread-affine/blocking and cannot be held across `await`. Keep `lock` critical sections short and never call unknown/async code inside them.
- Use `SemaphoreSlim.WaitAsync`/`Release` for async mutual exclusion and throttling; `SemaphoreSlim` is disposable. Async locks are still not reentrant—design critical sections without awaiting inside while holding unless intentional.
- `Interlocked` (`Increment`, `CompareExchange`, `Exchange`), `Volatile`, `ImmutableInterlocked`, and `Concurrent*` collections handle lock-free/short atomic operations; they do not make multi-step invariants atomic.
- Use `Channel<T>`/`TaskCompletionSource<T>`/`AsyncAutoResetEvent`-style patterns for async coordination instead of blocking waits. When completing a `TaskCompletionSource<T>` while holding a lock, use `RunContinuationsAsynchronously` to avoid running continuations inline under the lock.
- Contention/starvation diagnostics: `dotnet-counters` (thread-pool queue/threads, contention counters), `dotnet-trace` lock contention events, and stack dumps showing blocked workers. See `csharp-concurrency` for primitive selection and `csharp-benchmarking` for measuring throughput/latency under contention.

## `Task`, `ValueTask`, `IValueTaskSource`, and allocation strategies

- `Task`/`Task<T>` are reference types returned by async methods. Completed tasks can be cached/shared (`Task.CompletedTask`, `Task.FromResult` caching for some values), but a pending or continuation-backed task allocates state and continuation objects.
- `ValueTask`/`ValueTask<T>` are structs that wrap either a `Task` or an `IValueTaskSource`/result. They reduce allocations when an operation frequently completes synchronously and is awaited once. Rules: await at most once, do not call `.Result` before completion (unless you already know it completed synchronously), do not use as a fire-and-forget or cache/multi-await value without `AsTask()`/`Preserve()`, and beware `ValueTask` over `IValueTaskSource` reuse hazards.
- A custom `IValueTaskSource<T>` can be pooled and completed later without allocating a `Task`. `ManualResetValueTaskSourceCore<T>` implements the protocol; each operation needs a fresh token/version so stale continuations cannot consume a recycled source:

```csharp
using System.Threading.Tasks.Sources;

public sealed class PooledOperation<T> : IValueTaskSource<T>
{
    private ManualResetValueTaskSourceCore<T> _core = new()
    {
        RunContinuationsAsynchronously = true
    };

    public ValueTask<T> AsValueTask() => new(this, _core.Version);

    public void SetResult(T result)
    {
        _core.SetResult(result);
    }

    public T GetResult(short token) => _core.GetResult(token);

    public ValueTaskSourceStatus GetStatus(short token) => _core.GetStatus(token);

    public void OnCompleted(Action<object?> continuation, object? state,
        short token, ValueTaskSourceOnCompletedFlags flags)
        => _core.OnCompleted(continuation, state, token, flags);
}
```

This pattern is advanced: reset the core (`_core.Reset()`) only after the consumer has retrieved the result/status, ensure no double-await, and only return the object to a pool when you can prove all consumers are done. Most applications should use `Task` unless profiling shows synchronous-completion allocations dominate.

- `IAsyncEnumerable<T>`/`await foreach` compiles to an async iterator state machine with `MoveNextAsync`/`DisposeAsync`; cancellation tokens should be passed to `WithCancellation(ct)`. `await using` lowers to `DisposeAsync` with exception/cancellation rules.

## Diagnosing async internals

- Inspect lowered C# and IL with SharpLab or `ilspycmd`; compare Release builds and note compiler-generated state machine names (`<Method>d__N`).
- Debugger async stacks and dumps show state machines and hoisted fields; use `dotnet-dump`/SOS or the debugger's Tasks window to see pending awaits.
- `dotnet-counters` (ThreadPool queue length/thread count, exceptions, GC) and `dotnet-trace` help identify starvation, thread-pool growth, and excessive async state allocation.
- Benchmark allocations with `BenchmarkDotNet` `[MemoryDiagnoser]` and `GC.GetAllocatedBytesForCurrentThread`; test both synchronous-completion and truly-asynchronous paths.

## Version and implementation notes

- Compiler-generated state-machine names/fields and exact lowering are Roslyn implementation details. Newer C# versions can change codegen; never depend on names or reflection over generated fields.
- `ValueTask`, `IValueTaskSource`, and `ManualResetValueTaskSourceCore<T>` are available on modern .NET/.NET Standard 2.1-era APIs; check target TFM for older frameworks. `RunContinuationsAsynchronously` and `ConfigureAwaitOptions`/`Task.WaitAsync`/`TaskCompletionSource` options have version requirements (.NET 6/8+ features should be guarded when multi-targeting).
- ASP.NET Core/UI/classic ASP.NET synchronization context behavior differs by host framework/version; do not assume a thread-affine context exists or does not exist without checking the host.
- Async iterator/await-using lowering, compiler-generated attributes, and runtime task internals evolve; treat performance claims as version/target-specific.

## Common mistakes

- `async void` outside event handlers; fire-and-forget tasks with unobserved exceptions.
- Sync-over-async on thread-pool/UI threads (`.Result`/`.Wait()`/`GetAwaiter().GetResult()`).
- Holding `lock`/`Monitor` across `await`; use `SemaphoreSlim`/async-aware synchronization where needed.
- Calling `ConfigureAwait(false)` while still blocking; it does not prevent deadlock/starvation caused by blocking.
- Assuming an await resumes on the same thread or flows `ThreadStatic` data; use `AsyncLocal`/explicit parameters.
- Hoisting large buffers/objects into state-machine fields across awaits, extending memory lifetime.
- Double-awaiting `ValueTask`, caching `ValueTask`, or using `IValueTaskSource` without token/version handling.
- `TaskCompletionSource` continuations running inline under locks/events, causing stack dives or deadlocks.
- `Task.Run` around already-asynchronous I/O, or one `Task.Run` per item causing unbounded queueing; use bounded concurrency/`Parallel.ForEachAsync`/channels as appropriate.
- Overwriting/ignoring `CancellationToken` and catching `OperationCanceledException` as generic failure.

## Validation checklist

- Verify async methods propagate cancellation and exceptions as faulted/canceled tasks.
- Check no sync-over-async/blocking in async paths; measure thread-pool queue length under load.
- Confirm awaiters/`ValueTask` sources obey single-consumption and continuation rules.
- Inspect lowered state machine when allocation/lifetime issues are suspected; measure with realistic completion/async patterns.
- Test context capture behavior in UI/host scenarios and library targets; avoid relying on host defaults.

## References

- Microsoft Learn — Asynchronous programming in C#: <https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/>
- .NET Blog — "How Async/Await Really Works in C#": <https://devblogs.microsoft.com/dotnet/how-async-await-really-works/>
- Microsoft Learn — `ValueTask`: <https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask-1>
- Microsoft Learn — `ExecutionContext` and `AsyncLocal<T>`: <https://learn.microsoft.com/dotnet/api/system.threading.executioncontext>
- Microsoft Learn — Managed thread pool: <https://learn.microsoft.com/dotnet/standard/threading/the-managed-thread-pool>
- Microsoft Learn — `TaskCompletionSource`: <https://learn.microsoft.com/dotnet/api/system.threading.tasks.taskcompletionsource-1>
