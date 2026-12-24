# Garbage Collection Internals

The .NET GC is a generational, tracing, compacting collector with concurrent and background modes. Understanding allocation, generations, write barriers, LOH/POH, finalization, and GC modes lets you diagnose pauses and allocation pressure instead of guessing from `GC.Collect` folklore.

Related skills: `csharp-memory-management` for span/pooling techniques, `csharp-unsafe-memory-layout` for pinning and unmanaged memory, `csharp-benchmarking` for allocation measurements, and `csharp-collections-internals` for allocation behaviour of data structures.

## Allocation and object layout

A reference type allocation typically consists of a GC header (sync block/object header) and a method-table pointer, followed by instance fields (and array length/element storage for arrays). Exact sizes and alignment are runtime/architecture implementation details; objects are aligned and minimum sizes apply. Value types embedded in an object/array are inline storage, but boxed value types become heap objects.

Small allocations happen in a **thread-local allocation context** attached to a heap. The allocator bumps a pointer within an allocation quantum; when the quantum is exhausted it gets another. This makes small object allocation very fast, but:

- Allocation rate still consumes budget and triggers collections.
- Large objects bypass normal small-object allocation paths and go to the Large Object Heap.
- Per-thread allocation caches/contexts are why `GC.GetAllocatedBytesForCurrentThread()` is useful for measuring allocations on the current thread.

```csharp
long before = GC.GetAllocatedBytesForCurrentThread();
var buffer = new byte[1024];
long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
Console.WriteLine($"Allocated approximately {allocated} bytes");
```

The exact byte count includes object headers/rounding and runtime details; use it for comparisons, not as a portable ABI for object size.

## Generations and collection flow

The heap is divided into generations:

- **Gen 0**: short-lived objects; collected most frequently and cheaply (small region, high survival filter).
- **Gen 1**: buffer between short-lived and long-lived objects; survivors of Gen 0 are promoted here.
- **Gen 2**: long-lived objects; full collections include Gen 2 and can be much more expensive.

When Gen 0 fills its allocation budget, a Gen 0 collection marks reachable objects and typically promotes survivors to Gen 1. Later collections promote survivors to Gen 2. The collector uses **card tables** and **write barriers** to track references from older generations to younger ones without scanning the whole heap on every Gen 0 collection:

- Assigning a reference field (`older.Field = younger`) executes a write barrier that marks the card covering that field.
- During a young collection, only dirty cards in older generations are scanned to find roots into Gen 0/1.
- Value-type fields with no references do not need write barriers; reference fields do. This is one reason large arrays of structs without references are GC-cheap compared with object graphs.

GC phases include marking reachable objects, planning relocation/compaction, and updating references. The **Large Object Heap (LOH)** holds objects around 85,000 bytes or larger (threshold is implementation detail/configurable through runtime behavior, but ~85 KB is the long-standing default). LOH objects are collected with Gen 2; the LOH is not compacted by default because copying large objects is expensive. Fragmentation is the trade-off:

- Repeated allocate/free of differently sized large arrays can fragment the LOH.
- `GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce` requests compaction on the next full GC; it is expensive and should be exceptional.
- The **Pinned Object Heap (POH)** holds objects allocated explicitly as pinned (`GC.AllocateArray<T>(length, pinned: true)`); POH objects do not move and are not compacted, trading fragmentation for stable addresses.

Interior managed pointers (`ref` to an array element/field) are updated by the GC if the containing object moves, but unmanaged pointers into managed memory are only safe while the object is pinned/fixed.

## Finalization and resurrection

Objects with finalizers are placed on a finalization queue at allocation. When they become unreachable, they are not immediately reclaimed:

1. The GC moves them to the f-reachable queue.
2. A dedicated finalizer thread runs finalizers asynchronously.
3. Only after finalization can a later GC reclaim the object.

Consequences:

- Finalizers delay reclamation, add GC work, and are non-deterministic.
- A finalizer can **resurrect** `this` by storing it into a static/field, making the object reachable again; `GC.ReRegisterForFinalize` can re-register it later.
- Finalizers run on a single finalizer thread; a slow or blocking finalizer stalls all finalization and can starve reclamation. Unhandled exceptions on the finalizer thread are fatal in modern .NET.
- Use the deterministic disposal pattern (`IDisposable`/`IAsyncDisposable`) and `GC.SuppressFinalize(this)` when disposal completes. Prefer `SafeHandle` (which derives from `CriticalFinalizerObject`) for native resources; it integrates with reliability and handle-recycling protections (`ReleaseHandle`).
- `GC.WaitForPendingFinalizers()` only belongs in shutdown/test scenarios where you understand the risk of deadlock/blocking.

See `csharp-errors-and-resources` for disposal design and `csharp-native-interop` for `SafeHandle` ownership.

## GC modes and configuration

| Mode | Behaviour | Typical fit |
|---|---|---|
| Workstation GC | Single heap (concurrent workstation on client .NET historically); lower memory footprint, lower throughput scaling | Client apps, small services, memory-constrained workloads |
| Server GC | Per-core heaps and GC threads; higher throughput and parallel collection | Throughput servers on multi-core machines |
| Background GC | Gen 2 collections run concurrently with application threads (default in concurrent modes) | Reducing pause times for long-lived heaps |
| Non-concurrent GC | Stop-the-world collections | Predictable, simpler latency behavior; less common |
| DATAS | Dynamic adaptation to application sizes; adjusts heap count/tuning to workload | Modern server workloads; introduced in .NET 8 and evolved in .NET 9+ (defaults differ by version) |

Configuration is via runtimeconfig/environment/MSBuild, for example `System.GC.Server`, `System.GC.Concurrent`, `System.GC.RetainVM`, `System.GC.ConserveMemory`, and hard-limit/container settings. Names, defaults, and support differ by runtime version and hosting environment. Containers expose CPU and memory limits; modern .NET is container-aware, but server GC heap count and hard limits still deserve validation under the real orchestrator limits.

Latency controls:

- `GCSettings.LatencyMode` (`Interactive`, `LowLatency`, `SustainedLowLatency`, `Batch`, `NoGCRegion`) changes pause/throughput trade-offs. `LowLatency` can cause full collections to be deferred; monitor heap growth.
- `GC.TryStartNoGCRegion`/`EndNoGCRegion` reserves budget for a critical region; it can fail and must not be used casually in production. It is not a substitute for reducing allocation.
- `GC.Collect()` is a request, not a guarantee of immediate reclamation or compaction; calling it in normal request paths destroys generational assumptions and can trigger more GC work.

## Pinning, fragmentation, and pooling

- Pinning prevents the GC from moving an object, so it can prevent compaction and create fragmentation. Pin for the shortest possible duration.
- Prefer `fixed` for short-lived pinning over a `GCHandle.Alloc(..., GCHandleType.Pinned)` that lives for minutes/hours. For long-lived stable native buffers, allocate shared memory with `GC.AllocateArray<T>(length, pinned: true)` (POH) or unmanaged memory (`NativeMemory.Alloc`), and still respect ownership.
- `ArrayPool<T>` amortizes large temporary buffers and can reduce LOH churn, but returned buffers may contain old data (clear sensitive data), must not be used after return, and are not a license to hold references indefinitely. `ObjectPool<T>`/`MemoryPool<T>` have similar ownership rules.
- `Span<T>`/`ReadOnlySpan<T>` over arrays or `stackalloc` do not allocate themselves; `stackalloc` lives on the stack and is not GC-managed. However, `Span<T>` cannot escape to fields/async state machines, and converting data to heap objects (strings, arrays) can still allocate.
- `Memory<T>`/`ReadOnlyMemory<T>` can wrap arrays/handles, may allocate for custom managers, and can be held across async boundaries; keep lifetime and ownership explicit.

## Diagnosing allocation pressure and pauses

Use measurements, not intuition:

- `dotnet-counters monitor -p <pid> System.Runtime` (or `--counters System.Runtime`) shows GC heap size, Gen 0/1/2 counts, allocation rate, pause time, and related runtime metrics. Provider/counter names vary slightly by runtime/tool version; inspect available counters.
- `dotnet-trace collect --profile gc-verbose`/GC events and analyze the trace (PerfView, Visual Studio, or trace tools). GC events distinguish Gen 0/1/2, background GC, and compaction.
- `dotnet-gcdump` captures heap snapshots for object retention/domination analysis; `dotnet-dump` gives full dumps for SOS analysis.
- BenchmarkDotNet `[MemoryDiagnoser]` reports allocated bytes/op and GC counts for microbenchmarks; `GC.GetTotalAllocatedBytes`/`GC.GetAllocatedBytesForCurrentThread` and `GC.CollectionCount(gen)` help in tests.
- `GC.GetGCMemoryInfo()` exposes heap size, fragmentation, memory load, pause durations, and recent GC information. Property availability and values are runtime/version dependent; use for telemetry, not hard guarantees.

Typical interpretations:

- High Gen 0 count with small live heap: high short-lived allocation rate; reduce temporary objects/LINQ/enumerable allocations.
- Large Gen 2 heap and growing pause times: long-lived retention or large arrays/LOH/static caches; use heap snapshot/dominator analysis.
- Fragmentation high with stable live size: LOH/POH or long-lived pinning; inspect large allocations and pin durations.
- Pause spikes under CPU load with server GC: check heap count, container CPU limits, background GC settings, and whether concurrent allocations are overwhelming budget.

## Version and implementation notes

- GC algorithms, card-table implementation, allocation budgets, and LOH threshold are runtime implementation details. The permanent contract is managed memory safety and the observable APIs/configuration options of the target version.
- Background/concurrent GC defaults and historical workstation modes differ between .NET Framework and .NET Core/modern .NET; do not port tuning advice blindly.
- DATAS and container-aware heap sizing are active areas of change in .NET 8–10+. Validate heap count and memory limits under the exact runtime and host configuration.
- `GC.TryStartNoGCRegion`, `GCMemoryInfo` members, and configuration switch names can be version-specific. Confirm on the target framework.

## Common mistakes

- Calling `GC.Collect()`/`WaitForPendingFinalizers()` in request paths and destroying generational assumptions.
- Allocating large arrays (`>= ~85 KB`) repeatedly on a hot path, causing LOH churn/fragmentation.
- Implementing finalizers on ordinary classes instead of deterministic disposal/SafeHandle, or throwing/blocking in a finalizer.
- Pinning long-lived objects or holding a `fixed` pointer across an `await`/long operation.
- Returning pooled arrays and continuing to use them, or forgetting to clear sensitive data.
- Retaining objects in static caches/events/closures and calling it a "GC leak".
- Assuming `stackalloc`/`Span` prevents all allocations or that `ValueTask`/pooling always helps without measurements.
- Treating `Server GC` as universally faster; it trades memory/startup/CPU for throughput and behaves differently in containers.

## Validation checklist

- Measure allocation rate, live size, Gen counts, and pause percentiles on realistic workloads.
- Verify disposal/finalization paths; ensure no finalizer runs for normally disposed objects (`GC.SuppressFinalize`).
- Confirm pinning/POOL lifetimes with tests and memory diagnostics.
- Test GC configuration under the real container/CPU/memory limits and runtime version.
- Re-measure after runtime upgrades; GC tuning/behavior is not frozen across versions.

## References

- Microsoft Learn — Garbage collection fundamentals: <https://learn.microsoft.com/dotnet/standard/garbage-collection/fundamentals>
- Microsoft Learn — Workstation and server GC: <https://learn.microsoft.com/dotnet/standard/garbage-collection/workstation-server-gc>
- Microsoft Learn — Large object heap and pinned object heap: <https://learn.microsoft.com/dotnet/standard/garbage-collection/large-object-heap>
- Microsoft Learn — Runtime configuration options for garbage collection: <https://learn.microsoft.com/dotnet/core/runtime-config/garbage-collector>
- Microsoft Learn — `GCSettings`, `GC`, and `GCMemoryInfo`: <https://learn.microsoft.com/dotnet/api/system.gc>
- .NET diagnostics tools (`dotnet-counters`, `dotnet-trace`, `dotnet-gcdump`): <https://learn.microsoft.com/dotnet/core/diagnostics/>
