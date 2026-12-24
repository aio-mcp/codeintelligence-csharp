# Benchmarking & Performance Analysis

Performance engineering is an evidence discipline: define the metric, measure the baseline under realistic conditions, profile to find bottlenecks, benchmark one change in isolation, and validate end-to-end. BenchmarkDotNet, `dotnet-counters`, `dotnet-trace`, `dotnet-gcdump`, PerfView, and disassembly diagnostics answer different questions; use the right tool and avoid misleading microbenchmarks.

Related skills: `csharp-performance` for optimisation strategy, `csharp-jit-compilation` for tiering/inlining/disassembly, `csharp-gc-internals` for allocation/GC analysis, `csharp-simd-intrinsics` for vector kernels, and `csharp-di-performance` for composition startup/resolution.

## BenchmarkDotNet setup

Benchmarks must run in **Release** configuration (BenchmarkDotNet generally refuses Debug or warns; still verify), with no debugger attached, consistent environment, and realistic workloads.

```csharp
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

[MemoryDiagnoser]
[DisassemblyDiagnoser(maxDepth: 1)]
public class LookupBenchmarks
{
    private int[] _values = null!;
    private HashSet<int> _set = null!;
    private Dictionary<int, int> _map = null!;

    [Params(16, 1_000, 100_000)]
    public int Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _values = new int[Size];
        _set = new HashSet<int>(Size);
        _map = new Dictionary<int, int>(Size);
        for (int i = 0; i < Size; i++)
        {
            int value = i * 31;
            _values[i] = value;
            _set.Add(value);
            _map[value] = i;
        }
    }

    [Benchmark(Baseline = true)]
    public bool ArrayLinearSearch() => System.Array.IndexOf(_values, _values[Size - 1]) >= 0;

    [Benchmark]
    public bool HashSetContains() => _set.Contains(_values[Size - 1]);

    [Benchmark]
    public bool DictionaryTryGetValue() => _map.TryGetValue(_values[Size - 1], out _);
}

public static class Program
{
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
```

Run with `dotnet run -c Release --project Benchmarks` (consider `--filter`, `--job`, and `--exporters json` for stored results). Start with `dotnet new console -c Release`, add `BenchmarkDotNet` package, and adjust the benchmark process settings for your environment. For quick iteration use a short job (`[ShortRunJob]`/Job config), but do not make final decisions from under-sampled runs.

- `[GlobalSetup]`/`[GlobalCleanup]` run once per benchmark case (not measured); `[IterationSetup]`/`[IterationCleanup]` affect per-iteration state—check BenchmarkDotNet docs for exactly what is measured in your version, and avoid loading expensive setup into measured iterations accidentally.
- `[Params]` makes size/configuration visible in results; `[Arguments]` supplies values; `[Benchmark]` methods should return a result or consume it into a field/`Blackhole`-style sink so the JIT cannot eliminate work.
- Use `[MemoryDiagnoser]` for allocated bytes/op and GC counts; `[DisassemblyDiagnoser]` for native asm; `[HardwareCounters]` for branch/cache/instruction counters where available.
- `Job` configuration controls runtime, JIT, platform, frequency, and environment settings. Explicitly decide whether tiered compilation/PGO should match production or be fixed for stable microbenchmarking; verify the generated job settings for your BenchmarkDotNet version rather than assuming defaults.

## Benchmarking pitfalls that produce false results

1. **Dead-code elimination**: if results are unused, the JIT may remove the loop/call. Return/consume results or accumulate into a `volatile`/public sink field; keep sink reads/writes outside or clearly accounted for. Check that operations per invoke make sense (`[Benchmark(OperationsPerInvoke = N)]`).
2. **Constant folding**: don't benchmark with `const`/literal inputs that the JIT can fold. Use `[Params]`, setup-generated arrays, or fields read from memory.
3. **Too-small or too-large operations**: nanosecond-scale calls are dominated by timing/loop overhead; multi-second calls make iteration counts tiny. Choose realistic input sizes and enough work per invocation; inspect iteration counts/timings.
4. **JIT warmup and tiered compilation**: first calls run quick Tier 0 code, later Tier 1/PGO code can be faster or differently shaped. BenchmarkDotNet warms up, and its default runtime settings may disable or fix tiering depending on version—if tiering is part of your question, benchmark both configuration choices explicitly and be consistent.
5. **Allocation noise/setup**: measure allocations separately from setup; avoid LINQ/logging/string formatting inside the measured method unless that is the scenario. `[MemoryDiagnoser]` reports allocations per operation, including hidden iterator/delegate/boxing allocations.
6. **Unrealistic data**: uniform random keys vs sorted data, cache-hot vs cold memory, ASCII vs Unicode, small vs large payloads can invert conclusions. Include representative distributions and boundary sizes.
7. **Environment noise**: CPU frequency scaling, thermal throttling, containers/CPU quotas, background processes, shared CI runners, and debugger/AVX-512 frequency effects add variance. Re-run, inspect outliers/standard deviation, and benchmark on controlled hardware.
8. **Concurrency benchmarks**: BenchmarkDotNet runs one invocation at a time by default; throughput/latency under contention needs a dedicated multi-threaded harness, realistic parallelism, warmup, and separate throughput vs p50/p99 latency metrics. Beware summing per-thread times or ignoring lock/GC contention.

## Interpreting BenchmarkDotNet output

Look at the full statistical report, not just the mean:

- **Mean/Error/StdDev/Median**: high error/stddev or outliers indicates noise, bimodal behavior (tiering/GC/CPU frequency), or too-short runs. Investigate before comparing small percentage differences.
- **Ratio/Baseline**: compare candidates against a baseline under the same job; a ratio of 1.02 within noise is not a win. Report absolute time/throughput with units and variance.
- **Allocated/Gen counts**: `[MemoryDiagnoser]` shows bytes/op and Gen0/Gen1/Gen2 counts; an allocation-free candidate can still be slower and vice versa.
- **Disassembly**: confirm inlining, range checks, vector instructions, and absence of unexpected calls/boxing. Different runtime configurations can produce different asm; compare source-to-asm claims carefully.
- **Hardware counters**: branch mispredictions, cache misses, instructions retired help explain *why* something is slower, but require permissions/tooling (perf/ETW), are unavailable in many VMs/containers, and are hardware-specific. Use as diagnostic evidence, not universal scores.

## Profiling and end-to-end analysis

Microbenchmarks isolate a function; production bottlenecks often live in interactions, allocation, locking, I/O, or GC. Use runtime diagnostics:

- `dotnet-counters monitor -p <pid> System.Runtime`: overview of CPU, GC heap/allocations/Gen counts, ThreadPool queue/threads, exceptions, contention. Counter names/providers vary by runtime version; inspect available counters.
- `dotnet-trace collect --profile cpu-sampling -- <app>` (or attach to a process): CPU sampling and runtime events; analyze `.nettrace` with PerfView/Visual Studio/speedscope as appropriate. Use `gc-verbose`/GC events to inspect pauses and allocations.
- `dotnet-gcdump`/`dotnet-dump`: heap snapshot/dump for retention and dominator analysis; use for suspected leaks/retention, not CPU hotspots.
- `dotnet-stack`/profiler stack views: see where threads are blocked/contended (locks, sync-over-async, thread-pool starvation).
- Linux `perf`, macOS/Windows native profilers, EventPipe/ETW: CPU hotspots, off-CPU/blocking time, system calls. Sampling shows where time is spent; it does not by itself prove causality.
- Startup analysis: measure fresh-process startup separately (cold process, JIT/R2R, DI container build/validation, config binding); warm microbenchmarks miss startup costs.

Workflow:

1. Define target metric (p99 latency, throughput, allocations/request, startup time) and representative workload.
2. Establish baseline with counters/traces/benchmarks; identify dominant cost (CPU, GC, lock contention, I/O, allocation, startup).
3. Hypothesise and change one thing; microbenchmark the isolated kernel if useful.
4. Re-measure end-to-end; check regressions elsewhere (e.g., fewer allocations but more CPU/code size).
5. Add regression coverage (benchmark suite, allocation/perf tests in controlled CI where appropriate) and record environment/version.

## Contention and concurrency profiling

For parallel or lock-sensitive code, CPU sampling alone is insufficient; also measure waiting/contention:

- Use `dotnet-counters`/`dotnet-trace` to inspect thread-pool queue length, thread count, lock contention events, and GC activity under realistic concurrency; `dotnet-stack`/dumps reveal threads blocked on monitors/waits.
- Build a custom concurrency harness that runs realistic concurrent operations and reports throughput plus latency percentiles (p50/p95/p99), plus separate measurements for lock-held time vs queueing. BenchmarkDotNet's default single-invocation model is not a concurrency benchmark.
- Watch for misleading aggregate CPU/timing (spinning, context switches, priority inversion, cache-line ping-pong); use PerfView/ETW or Linux `perf`/off-CPU analysis when locks/cache contention are suspected.
- Confirm that a proposed lock-free/atomic/optimistic change improves contention under realistic core counts and NUMA/hardware conditions, and re-check correctness with race/stress testing.

## Memory and allocation diagnostics

- `BenchmarkDotNet` `[MemoryDiagnoser]` for per-op allocations/GC counts; `GC.GetAllocatedBytesForCurrentThread()` for targeted test assertions (comparisons, not portable absolute guarantees).
- `dotnet-counters` GC/working-set/alloc-rate counters and `dotnet-trace` GC events for rates and pause durations; `dotnet-gcdump` to find what retains objects.
- High allocation rate with tiny live heap: temporary allocations/LINQ/delegates/strings/boxing; high Gen2 growth: long-lived caches, large arrays (LOH), static collections, leaked event handlers; high fragmentation: pinning/LOH patterns. See `csharp-gc-internals`.
- Avoid `GC.Collect()` in benchmarks unless specifically testing collection behavior; it changes timing and hides the allocation pattern.

## Version and implementation notes

- BenchmarkDotNet behavior (default jobs, tiered compilation handling, diagnosers, exporters, hardware counter support) evolves across versions; pin/document the version and inspect generated job settings. `[ShortRunJob]`/quick jobs are for iteration only.
- .NET runtime JIT tiering/PGO, diagnostics tools, counter names, and EventPipe providers change between .NET versions; report runtime/SDK and tool versions with results.
- Hardware counters depend on OS permissions and hardware; container/VM environments may expose none or misleading virtualized data. `IsHardwareAccelerated`/CPU frequency effects are machine-specific.
- Results are not portable across CPU architectures (x64 vs ARM64), OSes, JIT versions, or runtime configurations. Re-measure on the deployment target.

## Common mistakes

- Running benchmarks in Debug, with debugger attached, or with noisy background workloads.
- Ignoring dead-code elimination, constant folding, tiny workloads, or unrealistic input data.
- Drawing conclusions from a single run without looking at error/variance/outliers; treating sub-noise differences as wins.
- Mixing setup/cleanup into timed methods accidentally, or benchmarking allocation-heavy setup repeatedly.
- Benchmarking single-thread micro-operations to decide multi-thread throughput/contention behavior.
- Profiling with sampling only and assuming the hottest function is the cause of a latency problem (off-CPU/I/O/GC/contention may dominate wall time).
- Not measuring end-to-end impact after micro-optimizing; introducing complexity for unmeasurable gains.
- Treating hardware counters/absolute timings as portable across machines/cloud instances.

## Validation checklist

- Baseline and candidate measured under identical Release/runtime/hardware/config settings; variance reported.
- Operation consumes results and inputs are non-constant/realistic; sizes include edges and typical workload.
- Allocations/GC and disassembly reviewed for the claim; end-to-end metric validated.
- Runtime/tool/package versions and configuration recorded; conclusions limited to tested environment.
- Any optimisation has correctness tests and a measurable, repeatable benefit; CI perf gates use controlled runners/thresholds appropriate for noise.

## References

- BenchmarkDotNet documentation: <https://benchmarkdotnet.org/>
- Microsoft Learn — .NET diagnostics overview: <https://learn.microsoft.com/dotnet/core/diagnostics/>
- Microsoft Learn — `dotnet-counters`: <https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters>
- Microsoft Learn — `dotnet-trace`: <https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-trace>
- Microsoft Learn — `dotnet-gcdump`/`dotnet-dump`: <https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-gcdump>
- Microsoft Learn — Performance best practices and JIT configuration: <https://learn.microsoft.com/dotnet/core/performance/>
