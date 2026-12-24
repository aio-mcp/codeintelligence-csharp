# JIT Compilation & Runtime Optimisation

The .NET JIT compiles IL to native code at runtime, but "the JIT optimizes it" is not an engineering answer. RyuJIT (the modern .NET JIT) applies tiered compilation, inlining heuristics, devirtualization, profile-guided optimizations, bounds-check elimination, and hardware intrinsic recognition. These are implementation details that vary by runtime version, architecture, and workload. Reason from compiled native code and measurements, not from folklore.

Related skills: `csharp-il` for the input to the JIT, `csharp-simd-intrinsics` for vector code, `csharp-gc-internals` for allocation effects, `csharp-benchmarking` for measurement methodology.

## Compilation pipeline

1. Roslyn produces IL and metadata.
2. At first call, the method entry point invites the runtime to compile it (or uses an available ReadyToRun/native body).
3. The JIT imports IL into an internal IR, applies optimizations, allocates registers, and emits machine code for the target architecture/ABI.
4. The method is patched into the call site. Compiled code is cached for the process lifetime.
5. With tiered compilation, a quick Tier 0 body may later be replaced by an optimized Tier 1 body, optionally using dynamic profile data.

Native AOT replaces this pipeline for precompiled code; ReadyToRun provides ahead-of-time IL compilation with runtime fallback. See the comparison below.

## Tiered compilation

Tiered compilation (enabled by default since .NET Core 3.0) trades startup time for steady-state throughput:

- **Tier 0 (quick JIT)**: fast, lightly optimized compilation; methods become callable quickly. Some optimizations such as aggressive inlining are limited.
- **Tier 1 (optimized JIT)**: full optimization, inlining, and codegen, triggered after call-counting shows a method is hot.
- **Dynamic PGO**: on supported modern runtimes, instrumented Tier 0 code records profile data (branch outcomes, call targets, type frequencies) used to optimize Tier 1, including guarded devirtualization and better inlining.
- **On-stack replacement (OSR)**: allows long-running loops in already-executing methods to be upgraded to optimized code without waiting for the method to exit; availability and behavior depend on runtime version and switches.

Consequences for engineering:

- The first calls to a method can be dramatically slower than steady-state calls. Benchmark warmup and production warmup matter.
- Tiering means a method's machine code can change while the process runs. Performance investigations must know which tier they are observing.
- Runtime switches such as `DOTNET_TieredCompilation=0`, `DOTNET_TieredPGO=0`, `DOTNET_ReadyToRun=0`, and `DOTNET_TC_QuickJitForLoops` (names/defaults vary by version) are diagnostic tools. Changing them in production trades startup against throughput and should be validated with measurements on the target runtime.

## Key optimization categories

### Inlining and devirtualization

- The JIT inlines small/simple callees, especially hot ones, based on IL size, instruction count, calls, exception handling, and context. `[MethodImpl(MethodImplOptions.AggressiveInlining)]` is a hint; it can increase code size and hurt instruction cache if applied indiscriminately. `[MethodImpl(MethodImplOptions.NoInlining)]` is useful for isolating benchmarks or preventing code bloat.
- Virtual/interface calls are devirtualized when the JIT can prove the exact target (sealed types, structs, exact generic instantiations) or when dynamic PGO supplies a dominant target. Guarded devirtualization emits a type test plus a direct fast path and a virtual slow path.
- Generic code is shared for reference-type instantiations in many cases, while value-type instantiations are specialized; this affects inlining, size, and optimization opportunities.

### Constant folding, propagation, and dead code elimination

- The JIT folds constants and propagates values through locals and expressions. Branches guarded by JIT-known constants (for example `Vector128.IsHardwareAccelerated`, `typeof(T) == typeof(int)` in certain generic contexts, or `if (false)` after inlining) may disappear.
- C# `const` values are embedded by the compiler; `static readonly` fields are runtime values and may or may not be treated as constants by the JIT depending on initialization and context. This is a classic source of "same C# looks different" results.
- Code that has no observable effect and is not externally reachable can be eliminated. This is dangerous for benchmarks (see `csharp-benchmarking`) and for timing/empty loops.

### Bounds-check elimination and range knowledge

The JIT removes array/span bounds checks when it can prove the index is in range:

```csharp
public static int Sum(int[] values)
{
    int sum = 0;
    for (int i = 0; i < values.Length; i++)
        sum += values[i];
    return sum;
}
```

In the common simple loop, the JIT can hoist/compare `values.Length`, prove `i` is non-negative and less than length, and omit the inner bounds check. Rewrites can break that proof:

- Re-reading `values.Length` through a helper or potentially mutating call, or accessing through a different abstraction, may prevent hoisting.
- `i + 1 < values.Length` with lookahead is usually handleable but small changes to index arithmetic can defeat analysis.
- `Span<T>` slicing can introduce additional checks if the slice bounds are not proven; `Unsafe`/`MemoryMarshal` can remove checks but also removes safety. Never use unsafe index tricks without measuring and validating.
- Bounds checks are architecture-dependent in code shape; check native disassembly rather than assuming.

### Loop optimizations and register allocation

- Loop inversion/cloning, strength reduction, induction-variable widening/narrowing, loop unrolling (limited and version-dependent), and redundant-check elimination can change code substantially.
- Struct promotion and register allocation (LSRA) determine whether small structs live in registers or memory. Taking the address of a local (`fixed`, `ref`, `ldloca`) or passing by `in`/`ref` can prevent register promotion; conversely, copying large structs can cost more than passing by reference.
- Stack allocation of objects is limited and evolving (for example, escape analysis improvements in recent runtimes); do not assume heap allocations disappear unless verified in native code. See `csharp-gc-internals` for GC and allocation behavior.

### Exception handling and intrinsics

Exception regions inhibit some inlining and optimizations; hot paths that throw/catch frequently are usually design problems. The JIT recognizes patterns and APIs for hardware instructions: `Math`/`BitOperations`/`Span` helpers, `Vector128/256/512` and ISA intrinsics, `MemoryMarshal`, and `Unsafe` patterns. Recognition varies by architecture and runtime version; explicit intrinsics are for when portable APIs cannot express the operation.

## ReadyToRun, Native AOT, and JIT compared

| Model | Startup | Steady-state | Dynamic code | Main trade-offs |
|---|---|---|---|---|
| JIT (default) | First calls need compilation | Excellent with Tier 1/PGO | Yes | Warmup cost; JIT memory; tiering variability |
| ReadyToRun (R2R) | Fast (precompiled native code in assembly) | Good; runtime can re-JIT/optimize hot methods | Yes (unless restricted) | Larger binaries; OS/architecture-specific images; version compatibility; partial degradation of optimizations |
| Native AOT | Fast startup, no JIT | Predictable, no runtime codegen | No (no `Reflection.Emit`, limited dynamic features) | Must root metadata; trimming/reflection restrictions; platform-specific binaries; longer build |

Operating-system/architecture-specific deployment images and trimming/AOT configuration belong to publishing, not source-level optimization. A library should not assume R2R or AOT is present; keep fallbacks and avoid hard dependencies on dynamic codegen or runtime-only metadata.

## Investigating generated native code

- `DOTNET_JitDisasm="Namespace.Type:Method"` (or wildcard patterns) prints JIT disassembly for matching methods. `DOTNET_JitDisasmSummary=1` shows which methods were compiled and inlined.
- `DOTNET_JitDump="Namespace.Type:Method"` prints a large internal JIT dump (IR, phases, decisions). Use on a single method in a minimal program.
- BenchmarkDotNet `[DisassemblyDiagnoser]` exports disassembly alongside results; see `csharp-benchmarking`.
- `[MethodImpl(MethodImplOptions.NoInlining)]` isolates a method for analysis. `DOTNET_TieredCompilation=0` can make one-off disassembly easier to reason about, but it changes the system being measured.
- Look for: direct calls vs virtual stubs, inlined instructions, bounds-check branches, boxing/allocations, SIMD instructions, stack spills, loop structure, and constant-folded branches.

When comparing two implementations, keep the same runtime, architecture, build configuration, and input distribution. A small source change that improves codegen on one .NET version can regress on another because heuristics change; benchmarks and disassembly are evidence, not the C# source.

## Version and implementation notes

- Tiered compilation defaults, dynamic PGO/OSR details, inlining budgets, and optimization phases are runtime implementation details. Do not encode assumptions about thresholds or exact instruction selection into application logic.
- Native AOT is not "JIT but faster": it removes runtime JIT and imposes trimming/reflection constraints. Conversely, ReadyToRun images still participate in runtime optimization and can fall back to JIT.
- JIT behavior differs by architecture (x64, ARM64, x86, wasm) and by OS/ABI. A performance result on one machine is not a portable guarantee.
- Runtime configuration switch names and defaults change between .NET versions (`COMPlus_*` legacy prefix vs `DOTNET_*`). Confirm documented defaults for the target runtime before tuning.

## Common mistakes

- Assuming Debug-build behavior or cold Tier 0 timings represent production performance.
- Adding `AggressiveInlining` everywhere and increasing code size/binary size without measuring.
- Believing the JIT definitely removes a bounds check, allocation, or virtual dispatch because the source looks simple; inspect the generated code.
- Writing unsafe index arithmetic or `Unsafe` tricks solely to "help the JIT" without a benchmark showing a real win.
- Changing runtime configuration switches without measuring startup, throughput, and memory trade-offs.
- Comparing native disassembly across different runtime versions or architectures and treating differences as regressions.
- Forgetting that exception handling, delegates, LINQ, and generic sharing affect inlining decisions.

## Validation checklist

- Measure hot and cold behavior separately; know the tier and configuration under test.
- Inspect native disassembly for the methods you claim were optimized.
- Confirm correctness across architectures/runtimes if using intrinsics or unsafe code.
- Re-run benchmarks after runtime/framework upgrades; JIT heuristics change.
- Record runtime version, architecture, configuration switches, and tiering settings with every performance claim.

## References

- Microsoft Learn — Runtime configuration options for compilation: <https://learn.microsoft.com/dotnet/core/runtime-config/compilation>
- Microsoft Learn — ReadyToRun compilation: <https://learn.microsoft.com/dotnet/core/deploying/ready-to-run>
- Microsoft Learn — Native AOT deployment: <https://learn.microsoft.com/dotnet/core/deploying/native-aot/>
- .NET runtime — JIT and dynamic PGO design docs: <https://github.com/dotnet/runtime/tree/main/docs/design/coreclr/jit>
- Microsoft Learn — `MethodImplOptions` / `MethodImplAttribute`: <https://learn.microsoft.com/dotnet/api/system.runtime.compilerservices.methodimploptions>
