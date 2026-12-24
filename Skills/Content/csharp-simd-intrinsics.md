# SIMD & Hardware Intrinsics

SIMD executes the same operation over multiple data elements at once. In .NET, portable `Vector<T>` and fixed-width `Vector128/256/512<T>` APIs let the JIT emit vector instructions while hardware intrinsic APIs expose specific ISA instructions. SIMD is valuable for data-parallel numeric, byte/text, hashing, and image/audio kernels; it rarely helps allocation-bound, I/O-bound, branchy, or tiny workloads.

Related skills: `csharp-jit-compilation` for how the JIT recognizes vector patterns, `csharp-memory-management` for span/pool usage, `csharp-benchmarking` for measuring throughput, and `csharp-unsafe-memory-layout` for pointer/alignment details.

## API layers and portability

| API | Namespace | Characteristics |
|---|---|---|
| `Vector2/3/4`, matrices | `System.Numerics` | Fixed small geometric types; not general-purpose loop vectorization |
| `Vector<T>` | `System.Numerics` | Variable width chosen by the JIT/runtime (`Vector<T>.Count` elements, e.g. 8 ints for 256-bit). Portable; JIT lowers to available instructions or software fallback |
| `Vector64/128/256/512<T>` | `System.Runtime.Intrinsics` | Fixed widths; cross-platform API with `IsHardwareAccelerated`; recommended starting point for explicit width control |
| ISA intrinsics | `System.Runtime.Intrinsics.X86`, `.Arm` | Direct mapping to SSE/AVX/AVX2/AVX-512/AdvSimd etc.; guard with `IsSupported` and provide scalar fallback |
| `TensorPrimitives` | `System.Numerics.Tensors` package | High-level vectorized numeric operations; check package/version availability for the target framework |

Always check support at runtime where code has an ISA-specific path:

- `Vector.IsHardwareAccelerated`, `Vector128.IsHardwareAccelerated`, `Vector256.IsHardwareAccelerated`, `Vector512.IsHardwareAccelerated`.
- `Sse2.IsSupported`, `Avx2.IsSupported`, `Avx512F.IsSupported`, `AdvSimd.IsSupported`, etc.

The JIT treats these support properties as constants for the target hardware/environment, so guarding branches are typically folded away. Do not cache these values in fields; read them where needed. There is no guarantee that `Vector256` acceleration implies `Vector512`, or that a vector width is optimal for every operation; check the specific width and API.

## Portable `Vector<T>` example

```csharp
using System.Numerics;

public static int Sum(ReadOnlySpan<int> values)
{
    int i = 0;
    int sum = 0;

    if (Vector.IsHardwareAccelerated && values.Length >= Vector<int>.Count)
    {
        Vector<int> acc = Vector<int>.Zero;
        int width = Vector<int>.Count;
        for (; i <= values.Length - width; i += width)
            acc += new Vector<int>(values.Slice(i, width));

        sum += Vector.Sum(acc);
    }

    for (; i < values.Length; i++)
        sum += values[i];

    return sum;
}
```

Key properties:

- `Vector<T>.Count` is a JIT-time constant for the current machine/runtime configuration and can change between architectures/runtimes. Code must not persist assumptions about the width.
- The scalar tail handles lengths not divisible by the vector width. Always test empty, shorter-than-width, exact-width, and non-multiple lengths.
- Integer addition overflow/rounding semantics match the type's unchecked/checked behavior in generated code; for floating point, changing summation order changes rounding and NaN propagation. A vectorized sum is not bit-for-bit identical to left-to-right scalar summation.
- Check `IsHardwareAccelerated` for real speedups; when false, the runtime emulates the types in software, which may be slower than scalar code.

## Explicit widths and hardware intrinsics

Fixed-width cross-platform vectors are supported even without wide hardware; check acceleration and supply a scalar or narrower-vector path. A guarded x64 AVX2 example:

```csharp
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

public static unsafe float SumAvx2(ReadOnlySpan<float> values)
{
    if (!Avx2.IsSupported || values.Length < Vector256<float>.Count)
        return SumScalar(values);

    Vector256<float> acc = Vector256<float>.Zero;
    int i = 0;
    int width = Vector256<float>.Count;

    fixed (float* p = values)
    {
        for (; i <= values.Length - width; i += width)
            acc = Avx2.Add(acc, Vector256.Load(p + i));
    }

    float* lanes = stackalloc float[width];
    Vector256.Store(acc, lanes);
    float sum = 0;
    for (int j = 0; j < width; j++)
        sum += lanes[j];

    for (; i < values.Length; i++)
        sum += values[i];

    return sum;
}

private static float SumScalar(ReadOnlySpan<float> values)
{
    float sum = 0;
    for (int i = 0; i < values.Length; i++) sum += values[i];
    return sum;
}
```

Notes:

- On ARM64, use `System.Runtime.Intrinsics.Arm.AdvSimd` with `Vector128<T>` (for example `AdvSimd.Add` on `Vector128<float>` / `Vector128<int>`) or `Vector128`/`Vector256` portable APIs; `Vector128` is the common width. Do not assume SSE/AVX code runs on ARM64.
- `Vector256.Load` is an unaligned load and safe for arbitrary alignment. `LoadAligned`/`LoadAlignedNonTemporal` require actual alignment; a violation can fault or corrupt on some architectures. If using aligned loads, prove alignment of the base pointer plus index.
- `Avx2.Add` and AVX2 code require hardware and OS support for AVX state; `Avx2.IsSupported` accounts for this on supported runtimes/OSes. On non-x86 platforms, the type still exists but `IsSupported` is `false`; do not call ISA-specific methods unguarded.
- Isolate each ISA-specific path in its own method when needed, and always keep a scalar/portable fallback. Test fallback paths by disabling the ISA with runtime configuration switches (diagnostic knobs such as `DOTNET_EnableAVX2=0` or `DOTNET_EnableHWIntrinsic=0`; names/defaults vary by version, so check target runtime docs).

## Alignment and vector-friendly data layouts

- Arrays/contiguous `Span<T>` are generally the best starting point. Structures of arrays (SoA) vectorize better than arrays of structures (AoS): SoA has contiguous lanes for each field, while AoS requires gather/shuffle/deinterleave operations and may waste bandwidth loading unused fields.
- Padding for alignment matters for aligned instructions and cache-line behavior. `Vector128`/`256`/`512` require 16/32/64-byte alignment for aligned APIs. Data allocated normally is aligned only to its element type; use explicit alignment strategies only when measured and safe.
- Access memory sequentially; SIMD cannot fix cache misses or pointer-chasing workloads. Avoid loading more cache lines than needed and preserve spatial locality.
- For byte/text processing, SIMD is effective for scanning, ASCII classification, equality, parsing, and transcoding; UTF-8/UTF-16 semantics and invalid sequences still require scalar fallback at boundaries.
- `Span<T>`/`ReadOnlySpan<T>` slices, `MemoryMarshal.AsBytes`, and `MemoryMarshal.Cast` can express vector loads/stores over contiguous data. Prefer safe span APIs first; only use `MemoryMarshal.GetReference`/pointers when bounds/alignment are proven and benchmarked.

## Scalar fallbacks, dispatch, and JIT recognition

A robust SIMD method usually has:

1. A fast path guarded by `IsSupported`/`IsHardwareAccelerated` and length checks.
2. A narrow-vector or portable path when beneficial.
3. A scalar tail and full scalar fallback for unsupported hardware or AOT/configuration restrictions.

Keep dispatch overhead out of inner loops. The JIT may auto-vectorize simple loops and pattern-recognize certain BCL calls/spans, but auto-vectorization is not guaranteed and depends on runtime/architecture/loop shape. Explicit `Vector<T>`/intrinsics should be used when the operation is hot, the data-parallel structure is clear, and benchmarks show a win over scalar/auto-vectorized code.

Beware of premature vectorization: forcing SIMD on small arrays or short strings adds guard/branch/tail overhead, increases code size, and can regress latency. Long, data-parallel spans with high arithmetic intensity are the usual sweet spot; memory-bandwidth-bound loops may see limited gains.

## Benchmarking SIMD

- Benchmark with realistic element types, lengths (including tails), alignments, and distributions. Use `BenchmarkDotNet` `[Params]`/`[Arguments]`; include a scalar baseline.
- Measure both latency and throughput; sum operations that read/write memory can become bandwidth-bound. Include allocations (`[MemoryDiagnoser]`) and avoid sinking results in a way that lets dead-code elimination remove work.
- Inspect disassembly with `[DisassemblyDiagnoser]` or `DOTNET_JitDisasm` to confirm vector instructions/loops, bounds checks, spills, and scalar tails. The JIT may optimize away unused vector operations.
- Test varying CPU feature sets if deployment hardware differs; SIMD gains on AVX-512/AVX2 CPUs may not translate to older or ARM64 machines. For floating point, validate NaNs, infinities, signed zero, and rounding differences; for integers, check overflow behavior.

## Version and implementation notes

- `Vector<T>` width is a runtime/JIT choice. As of .NET 8, `Vector<T>` is capped at 256 bits even on AVX-512 hardware by default (opt-in/configuration may differ in later versions); `Vector512<T>` and AVX-512 intrinsics were introduced in .NET 8. ARM64 AdvSimd support arrived in .NET 5; portable cross-platform intrinsics continued expanding in .NET 7+.
- `Vector512<T>.IsHardwareAccelerated`/`Avx512F.IsSupported` depend on CPU, OS, and runtime heuristics (some CPUs that support AVX-512 report acceleration false for power/frequency reasons). Do not infer CPU features from one property.
- Hardware intrinsic API availability, JIT recognition, and runtime switches change across versions. Write code against the documented `System.Runtime.Intrinsics` surface and test on the target runtime(s)/architectures.
- `Vector<T>` and fixed-width vectors perform software fallbacks when hardware support is absent, but fallback performance is not guaranteed to beat scalar code.

## Common mistakes

- Using SIMD for tiny arrays or non-compute-bound paths and regressing latency.
- Forgetting the scalar tail or failing to handle empty/very short spans.
- Calling ISA-specific methods without `IsSupported`, or assuming x86 APIs exist on ARM64.
- Using aligned loads on unaligned memory.
- Benchmarking without consuming results, allowing the JIT to eliminate the entire kernel.
- Assuming floating-point results are identical to scalar order (associativity/FMA changes rounding).
- Assuming `Vector<T>` has a fixed width or that `IsHardwareAccelerated` implies a particular ISA/instruction.
- Not testing fallback paths (disable intrinsics via configuration or mock logic) and AOT/trimming behavior.
- Ignoring alignment/layout costs when using arrays of structs; vectorizing scatter/gather-heavy AoS layouts may be slower than scalar code.

## Validation checklist

- Verify results against scalar baseline for empty, short, exact-width, tail, NaN, overflow, and boundary inputs.
- Guard every ISA path with `IsSupported`/`IsHardwareAccelerated` and keep a tested fallback.
- Benchmark realistic sizes on target hardware/architectures; inspect disassembly and allocations.
- Test with intrinsics disabled via runtime switches and on ARM64 if deployed.
- Confirm target framework/package references support the vector/intrinsic APIs used.

## References

- Microsoft Learn — SIMD and hardware intrinsics: <https://learn.microsoft.com/dotnet/standard/simd>
- Microsoft Learn — `System.Runtime.Intrinsics`: <https://learn.microsoft.com/dotnet/api/system.runtime.intrinsics>
- Microsoft Learn — `System.Numerics.Vector<T>`: <https://learn.microsoft.com/dotnet/api/system.numerics.vector-1>
- .NET Blog — Hardware Intrinsics in .NET 8 (AVX-512/Vector512): <https://devblogs.microsoft.com/dotnet/dotnet-8-hardware-intrinsics/>
- Microsoft Learn — Runtime configuration for hardware intrinsics: <https://learn.microsoft.com/dotnet/core/runtime-config/compilation>
