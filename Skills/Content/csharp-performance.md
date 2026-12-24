# C# Performance & Hot Paths

Optimise based on measurement. Readable, correct code is the default; performance work is justified by a real latency/throughput/allocation requirement or profiling data.

## Identify hot paths

A hot path is code executed frequently or on latency/throughput-sensitive operations, not merely any loop. Find them via:
- Profiling real workloads (CPU sampling, allocation profiler, tracing) rather than intuition.
- Knowing request/transaction/loop frequency: request handlers, per-item loops over large collections, parsers/serializers, logging hot paths, polling/timer work.
- Distinguishing CPU-bound vs I/O-bound vs allocation/GC pressure. A fast CPU loop waiting on network is not CPU-optimisation target.

## Measurement tools and practice

- **BenchmarkDotNet** for microbenchmarks: `[MemoryDiagnoser]`, `[Benchmark]`, realistic data sizes, baseline vs candidate; run Release, warm up, inspect allocated bytes and GC counts. Avoid benchmarking Debug builds or trivial one-shot timing via `Stopwatch` for decisions.
- **dotnet-trace / dotnet-counters / PerfView / Visual Studio profiler / JetBrains profiler**: CPU sampling, allocation/GC analysis, thread contention.
- Measure latency (p50/p95/p99) and throughput separately; track allocations/GC and thread pool queueing.
- Establish a baseline, change one variable, measure again under same workload. Add regression benchmark or perf test where appropriate.
- Beware benchmark pitfalls: dead-code elimination (consume results), too-small workloads, tiered JIT warmup, noisy environments, unrealistic data.

## Optimisation techniques (after measurement)

- Avoid repeated work inside loops: cache invariant values, hoist allocations/lookups, pre-size lists/dictionaries, avoid repeated regex creation (use generated regex on .NET 7+ if supported/measured).
- Reduce allocations in hot paths: reuse buffers, prefer `ArrayPool`/`MemoryPool` when justified (see `csharp-memory-management`), avoid boxing (`object`, `params` arrays, LINQ iterators), avoid unnecessary string concatenation/interpolation in hot logging paths.
- Choose collections for access pattern (`Dictionary`/`HashSet` vs `List.Contains`), avoid O(n²) scans over large inputs; consider sorting + binary search or grouping maps.
- Avoid LINQ overhead in measured hot loops; replace with loops/spans only when benchmark shows win and readability remains acceptable.
- Use `StringBuilder` for large dynamic strings; `string.Create`/`TryFormat` for formatting hot paths if appropriate.
- Async overhead: avoid unnecessary async state machines for synchronously completing hot methods when API permits; use `ValueTask` only with rules; don't block threads.
- Reduce contention/synchronisation in hot paths (see concurrency); measure lock contention and thread pool usage.
- Vectorisation (`Vector<T>`, `System.Numerics`, `System.Runtime.Intrinsics`/`TensorPrimitives`) only for numeric hot paths where benchmarks prove substantial benefit and code remains maintainable.
- Memory locality: arrays/contiguous data may beat linked structures/object graphs; measure cache misses/profiling.

## Advanced runtime and systems performance

When profiling points below the C# surface, follow the evidence into the runtime skills rather than guessing:

- **JIT/native codegen**: `csharp-jit-compilation` explains tiered compilation, PGO, inlining/devirtualization and investigating disassembly; `csharp-il` shows the IL input and `csharp-dynamic-methods` covers runtime emission alternatives.
- **Memory and GC**: `csharp-gc-internals` covers allocation contexts, generations, LOH/POH, write barriers, finalization and GC diagnostics; `csharp-unsafe-memory-layout` covers pointers, ref lifetimes, stackalloc and struct layout when copying/checks dominate measured cost.
- **Vectorisation**: `csharp-simd-intrinsics` covers `Vector<T>`, fixed-width vectors and hardware intrinsics, scalar tails and SIMD benchmarking.
- **Runtime composition**: `csharp-di-performance` covers DI startup/resolution costs and compile-time/manual composition alternatives.
- **HTTP backends**: `csharp-kestrel-backends` covers Kestrel hosting, middleware, limits, proxy trust, observability and graceful shutdown; `csharp-kestrel-response-writers` covers `BodyWriter`/`PipeWriter`, pooled response I/O, streaming/backpressure and avoiding response allocations.
- **Methods and measurement**: `csharp-benchmarking` covers BenchmarkDotNet methodology, dead-code/constant-folding pitfalls, profiling with `dotnet-trace`/`dotnet-counters`/heap tools and interpreting results.

Only escalate to these low-level tools when measurements show the bottleneck is there; changing runtime configuration or writing unsafe/emitted code adds significant maintenance and portability risk.

## Don't compromise maintainability speculatively

Micro-optimisations like manual inlining, unsafe code, custom allocators, pooling or replacing LINQ make code harder to reason about. Apply only on measured hot paths with clear gain and tests. Prefer algorithmic/big-O improvements over micro-tuning when both available.

## Reporting performance changes

State workload, environment, baseline vs new measurements, variance and trade-offs. If improvement is not reproducible/statistically meaningful, don't claim it. Ensure correctness tests still pass; benchmark changes should include edge/empty cases.

## Validation checklist

- Hot path proven by profiling/requirements, not guesswork.
- Baseline and post-change measurements recorded under comparable conditions.
- No behaviour regression; allocations/CPU improvement shown in `MemoryDiagnoser`/profiler.
- Complexity introduced is local and documented with measurements.
