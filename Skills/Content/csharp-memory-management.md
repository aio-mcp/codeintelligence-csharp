# C# Memory, Span & Low-Allocation Techniques

Allocation awareness matters on high-throughput or latency-sensitive paths, but GC is efficient for typical applications. Optimise after profiling shows allocation/GC pressure.

## Runtime and layout depth

For the mechanisms behind these techniques, see `csharp-gc-internals` (generational GC, allocation contexts, LOH/POH, write barriers, finalization, GC modes/diagnostics), `csharp-unsafe-memory-layout` (pointers, `fixed`, `ref` lifetimes, `stackalloc`, `Unsafe`/`MemoryMarshal`, struct layout/alignment), `csharp-simd-intrinsics` (vectorised buffer processing), and `csharp-collections-internals` (contiguous vs linked structures and allocation behaviour). For server response buffers specifically, `csharp-kestrel-response-writers` covers Kestrel's pooled `PipeWriter`/`BodyWriter`, `ArrayPool`/`IBufferWriter<byte>` ownership and JSON streaming without intermediate arrays. Use them to explain why a technique reduces allocations or improves locality, and verify the effect with `csharp-benchmarking`.

## Value types vs reference types

- **Reference types (classes/arrays/strings):** heap allocated, GC-managed, reference semantics. Default for behaviour-rich objects and shared state.
- **Value types (structs):** inline storage in fields/arrays/locals; copied by value; no per-instance heap allocation unless boxed or stored in reference type. Use for small immutable values (IDs, coordinates, small tuples, enumerators) or tightly packed arrays.
- Avoid large structs (>16–24 bytes) copied frequently by value, mutable structs, and `struct` used to "avoid GC" while causing boxing/copies. `readonly struct` + `in` parameters can help when measured.
- Boxing: converting struct to `object`/interface/`dynamic` allocates. Generic constraints (`where T : struct`/`unmanaged`/interface) avoid boxing.

## Span<T> and Memory<T>

- `Span<T>`/`ReadOnlySpan<T>`: stack-only view over contiguous memory; slicing is O(1) without allocation. Use for parsers, formatting/parsing APIs (`int.TryParse(span)`, `Utf8Formatter`, `Encoding.GetBytes` overloads), stackalloc buffers.
- **Restrictions:** cannot be stored in fields/async methods, boxed, used across `await`, or returned from async methods; never return stackalloc memory. Use `Memory<T>`/`ReadOnlyMemory<T>` when async/lifetime requires heap/array-backed view.
- `stackalloc` small buffers (e.g., <=256–512 bytes; guideline not rule—profile) in synchronous methods; don't stackalloc large/unbounded sizes (stack overflow).
- `ReadOnlySpan<char>` string slicing avoids substring allocations; `string.Create` builds strings with span formatting.
- Be careful with span lifetime: source array/string must outlive span; don't capture spans in closures/lambdas that escape.

## Pooling and reuse

- `ArrayPool<T>.Shared.Rent`/`Return(clearArray: true)` for temporary buffers hot paths; always return in `finally`, don't hold after return, clear sensitive data. `MemoryPool<T>` for `IMemoryOwner<T>` patterns.
- Reuse `StringBuilder`, `List<T>` capacity, `HashSet`/`Dictionary` within loops or scoped objects when lifetime is clear; avoid mutable shared buffers without synchronisation.
- `ObjectPool<T>`/`Microsoft.Extensions.ObjectPool` for expensive reusable objects; reset state on return and ensure pool doesn't retain per-request data unexpectedly.
- Avoid `GC.Collect` in production; rely on measurement/GC tuning only with strong evidence and deployment understanding (server GC etc.).

## Strings and logging allocations

- Avoid repeated `string.Substring`/concatenation in loops; use spans/`StringBuilder`/string.Create or pooled formatting.
- High-volume structured logging can box/allocate; use LoggerMessage source generation or `[LoggerMessage]` templates where appropriate and supported, and guard expensive log formatting with `IsEnabled`.
- `params object[]` calls allocate arrays; watch hot path uses.

## Measurement

Use BenchmarkDotNet `[MemoryDiagnoser]`, `GC.GetAllocatedBytesForCurrentThread`, allocation profiler (`dotnet-trace`, Visual Studio) and GC counters. Compare both allocated bytes and throughput. Don't assume Span/struct/pooling is faster without benchmarks; copying/pooling overhead or reduced clarity may outweigh savings.

## Safety and validation

- No span across `await`, no returning stackalloc, no pooled buffer use after return.
- No premature unsafe/pointer code; use `unsafe` only with bounds validation and measured need.
- Tests verify correctness and edge cases; benchmarks verify allocation/performance claims.
