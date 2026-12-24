# Unsafe Code, Pointers & Memory Layout

`unsafe` code and explicit memory layout are appropriate for interop boundaries, low-level binary formats, high-performance buffers, and measured hot paths. They remove compiler/runtime safety nets, so every pointer lifetime, alignment, layout, and ownership rule must be justified and tested.

Related skills: `csharp-memory-management` for span/pooling strategy, `csharp-gc-internals` for pinning and heap movement, `csharp-simd-intrinsics` for vectorized loops, and `csharp-native-interop` for P/Invoke and ABI boundaries.

## Enabling unsafe code and understanding the model

`unsafe` requires `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` in the project (or `/unsafe` at compile time). `unsafe` introduces:

- Pointer types (`T*`, `void*`, function pointers `delegate*`).
- Pointer member access (`->`), pointer arithmetic, `sizeof(T)` for unmanaged types.
- The `fixed` statement for pinning managed memory.
- `stackalloc` (also usable in safe code with `Span<T>` in modern C#).

Unsafe does not make GC memory stable by itself. An object can move unless it is pinned or allocated in the POH; a managed pointer (`ref`) is tracked by the GC, while a raw pointer is not. Mixing them incorrectly is the main source of memory corruption.

## `fixed`, pinning, and pointers

```csharp
unsafe static int Sum(int[] values)
{
    fixed (int* p = values)          // pins the array for this scope
    {
        int sum = 0;
        for (int i = 0; i < values.Length; i++)
            sum += p[i];
        return sum;
    }
}
```

- `fixed` pins the array/string only for the block's lifetime. Do not store `p` in a field, return it, or use it after the block; the GC may move the object once unpinned.
- `fixed` works with arrays, strings (char*), and types exposing a pinnable reference (`Span<T>` in modern C#). It is typically short-lived and cheap, but too many simultaneous pins/fragmentation hurt GC compaction.
- `GCHandle.Alloc(obj, GCHandleType.Pinned)` provides longer pinning; always `Free()` in `finally`/disposal. Prefer `GC.AllocateArray<T>(length, pinned: true)` for buffers that are pinned for their whole lifetime (allocated in the POH).
- Never pin for long periods when a copy to native memory or `stackalloc`/pooled buffer would be safer. Conversely, don't copy large data on every call if a short `fixed` block avoids the copy.

Pinning does not affect `stackalloc` memory: stack memory already has a stable address for the current frame and must never escape the method (including being returned or stored in a field/closure). Large/unbounded `stackalloc` sizes can overflow the stack; keep sizes bounded and small enough for the thread's stack, and beware recursion/loops.

## `stackalloc` and spans

```csharp
Span<byte> buffer = stackalloc byte[128];
buffer.Fill(0);
```

- `stackalloc` memory is not GC-managed and not zeroed unless the compiler/runtime zero-initializes it (C# initializes stackalloc memory to zero by default for `Span`/array locals unless `[SkipLocalsInit]` is used).
- The `Span<T>` view is a `ref struct`: it cannot be a field, boxed, captured by a lambda that escapes, or used across `await`; it is tied to the stack frame.
- `[SkipLocalsInit]` avoids zero-initialization for measured performance on large local buffers, but then every byte must be written before it is read and sensitive stack data must not leak into uninitialized buffers.
- Use `ArrayPool<T>`/`NativeMemory` for sizes too large for the stack; see `csharp-memory-management` and `csharp-gc-internals`.

## `ref`, `in`, `out`, ref returns, and lifetimes

- `in` passes a readonly reference, avoiding copies of large structs while expressing no-mutation intent. The compiler may still make a defensive copy if a non-readonly member is called on an `in` parameter or on a `readonly` field.
- `out` requires assignment before use/return; `ref` allows mutation of caller storage.
- `ref` locals and `ref` returns let code alias locations (fields, array elements, structs). A `ref` return must point to storage that outlives the call; returning a `ref` to a local/stack value is invalid.
- `ref` to an element of a dynamically resized collection (e.g., `List<T>`) is invalidated when the backing array is replaced; do not keep such refs across mutations.
- `scoped` (C# 11+) constrains ref lifetimes to the current method/scope, preventing escapes into fields/returns. Use it to make stack/span lifetimes explicit.
- `MemoryMarshal.CreateSpan`/`CreateReadOnlySpan` construct spans over existing memory, but you own the lifetime contract; creating a span over freed/unpinned/native memory causes corruption.

Example: ref return to an existing array element:

```csharp
static ref int At(int[] values, int index) => ref values[index];

int[] data = [10, 20, 30];
ref int slot = ref At(data, 1);
slot = 99; // data[1] == 99
```

`ref` returns/array `ref` locals are GC-safe because the GC updates managed pointers when objects move. Raw pointers are not updated.

## `Unsafe` and `MemoryMarshal`

The `System.Runtime.CompilerServices.Unsafe` and `System.Runtime.InteropServices.MemoryMarshal` APIs provide low-level building blocks used by BCL and performance libraries:

- `Unsafe.SizeOf<T>()` — managed size of `T` (works with generics; `sizeof` requires an unmanaged type in unsafe context).
- `Unsafe.OffsetOf<T>(fieldName)` / `Unsafe.ByteOffset(ref origin, ref target)` — computed offsets between managed references.
- `Unsafe.Add`, `Unsafe.As`, `Unsafe.ReadUnaligned`/`WriteUnaligned`, `Unsafe.CopyBlock` — pointer-like operations on managed references.
- `MemoryMarshal.AsBytes`, `MemoryMarshal.Cast<TFrom, TTo>`, `MemoryMarshal.GetReference`, `GetArrayDataReference` — reinterpret contiguous unmanaged data without copying.
- `Unsafe.As<TFrom, TTo>` reinterprets storage without checks. For safe numeric bit reinterpretation, prefer `BitConverter.SingleToInt32Bits`/`Int32BitsToSingle`, `BinaryPrimitives`, or `MemoryMarshal.Cast` with explicit validation.

Never use `Unsafe.As` to forge references to arbitrary memory, to treat managed references as raw pointers, or to violate object/reference-type invariants; the GC must be able to trace all references. `Unsafe.AsPointer`/`fixed` pointers require the target to be pinned for the pointer's lifetime. Managed type-punning also requires respecting alignment and the runtime's type safety rules; do not assume arbitrary casts are safe.

## Struct layout, alignment, padding, and packing

For unmanaged structs, default layout is sequential:

```csharp
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
public struct Header
{
    public byte Kind;   // offset 0
    public int Length;  // offset 4 (3 bytes padding on typical 4-byte int alignment)
    public byte Flags;  // offset 8
}                        // total size 12 (padded to int alignment)
```

- Field alignment follows the field type's natural alignment (for example, 1/2/4/8 bytes for primitives on mainstream architectures); padding is inserted to satisfy alignment, including at struct end so arrays of the struct stay aligned.
- `Pack = 1` (or smaller pack) removes padding; it can reduce size but creates unaligned fields, hurting performance and potentially faulting on strict-alignment architectures or in vectorized/native code. Only pack when matching an external binary layout.
- `LayoutKind.Explicit` with `[FieldOffset]` creates unions/overlaps and explicit offsets:

```csharp
[StructLayout(LayoutKind.Explicit, Size = 4)]
public struct IntOrFloat
{
    [FieldOffset(0)] public int AsInt;
    [FieldOffset(0)] public float AsFloat;
}
```

- Do not put managed reference fields in explicit-layout structs; overlapping references breaks GC tracing and is rejected.
- `Marshal.OffsetOf<T>(nameof(Header.Length))` and `Marshal.SizeOf<T>()` report marshalled/unmanaged layout; `Unsafe.SizeOf<T>()`/`sizeof(T)` report managed unmanaged-type size. They can differ for types with marshalling rules (for example `bool`/`char` in P/Invoke contexts), so use the right measure for the boundary you are crossing.
- `nint`/`nuint` match pointer size (4 bytes on 32-bit, 8 on 64-bit); `IntPtr`-based sizes differ across architectures. Never assume a 64-bit process.

Fixed-size buffers in unsafe structs:

```csharp
unsafe struct Packet
{
    public fixed byte Payload[16];
}
```

`fixed` buffer fields generate a `FixedBufferAttribute` and index as pointers within `unsafe` code. `[InlineArray(N)]` (C# 12 / .NET 8+) provides a type-safe fixed-size buffer struct usable with normal indexing and spans:

```csharp
[System.Runtime.CompilerServices.InlineArray(4)]
public struct FourInts
{
    private int _element0;
}

var values = new FourInts();
values[0] = 42;
```

`InlineArray` types still need careful ownership when passed to native code; they are value types and storage is inline.

## Interop and layout boundaries

- Blittable types (primitives, pointers, blittable structs with no reference fields and matching layout) can cross P/Invoke boundaries without field-by-field marshalling. Non-blittable types (`bool`, `char`, strings, arrays, delegates) require marshalling rules and often copies.
- On Windows `BOOL` is 4 bytes, C++ `bool` is typically 1 byte; C# `bool` defaults to 4-byte marshalling in `DllImport` unless `[MarshalAs(UnmanagedType.U1)]` or `byte` is used.
- `char`/strings: `CharSet.Unicode` maps to UTF-16, `Ansi` is platform-dependent (UTF-8 on Unix-like .NET, Windows ANSI code page in many cases). Prefer explicit UTF-8 marshalling/source-generated interop APIs in modern .NET.
- Always validate `sizeof`/offsets against the native header using compile-time/runtime assertions or tests; ABI details differ across x64, ARM64, Windows, Linux, and macOS. See `csharp-native-interop` for calling conventions and lifetime rules.

## Performance and safety trade-offs

Unsafe/pointer code can remove bounds checks and copies, avoid boxing, enable vectorization, and match native layouts. Those benefits are real only when measured. Unsafe code also:

- Disables compiler verifier protections; an off-by-one can corrupt memory instead of throwing.
- Might inhibit GC optimizations (pinning, address-exposed locals preventing register promotion).
- Makes optimization harder and can hurt on future runtimes/architectures (alignment, range checks, tiered JIT).

Keep unsafe sections small, wrap them behind safe APIs with clear invariants, and test edge cases (empty spans, misaligned buffers, boundary lengths, concurrent use, disposal).

## Version and implementation notes

- `AllowUnsafeBlocks`, `Span<T>`, `Unsafe`, `MemoryMarshal`, `stackalloc` into `Span<T>`, `SkipLocalsInit`, `InlineArray`, and `scoped` have version/language requirements. Confirm target framework and `LangVersion` before using newer forms.
- `sizeof`/layout/size behavior is architecture-dependent; managed object layout and padding are not a public binary contract between runtimes. The unmanaged struct layout rules are stable enough for interop when explicitly controlled and tested.
- `Marshal.SizeOf` and `Unsafe.SizeOf` are different APIs with different semantics; do not substitute one for the other without understanding marshalling.
- Some JIT optimizations (bounds-check elimination, stack allocation/escape analysis, vectorization) change between versions; do not rely on unsafe pointer tricks to force a machine-code outcome without benchmarking.

## Common mistakes

- Storing a pointer beyond a `fixed` block or returning a pointer to stackalloc/locals.
- Pinning large objects for a long time, causing heap fragmentation and GC pauses.
- Assuming `ref` values survive collection resizing or that raw pointers are updated by the GC.
- Packing structs (`Pack = 1`) without needing external layout matching, then hitting unaligned access/performance problems.
- Wrong `Marshal.SizeOf`/`Unsafe.SizeOf`/`sizeof` assumptions, especially with `bool`, `char`, `nint`, enums, or marshalled fields.
- Using `Unsafe.As` or `MemoryMarshal.Cast` without alignment/type/length validation.
- Forgetting `[SkipLocalsInit]` consequences (uninitialized memory leaks) or zero-initialization costs.
- Using `stackalloc` with unbounded sizes (stack overflow) or inside iterative loops accumulating frames.
- Treating `Span<T>`/`ref struct` as storable across `await` or in fields.

## Validation checklist

- Keep unsafe blocks minimal and expose safe APIs; test empty, boundary, misaligned, and concurrent cases.
- Assert native struct sizes/offsets against the native ABI at startup/test time (`Marshal.OffsetOf`, `sizeof`, C-side static assertions).
- Verify pinning lifetimes and dispose/free all `GCHandle`/native allocations on every path.
- Run benchmarks and inspect disassembly before claiming a performance win; test on all target architectures.
- Validate trim/AOT compatibility if `UnsafeAccessor`/interop APIs are used.

## References

- Microsoft Learn — Unsafe code and pointers: <https://learn.microsoft.com/dotnet/csharp/language-reference/unsafe-code>
- Microsoft Learn — `Unsafe` class: <https://learn.microsoft.com/dotnet/api/system.runtime.compilerservices.unsafe>
- Microsoft Learn — `MemoryMarshal`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.memorymarshal>
- Microsoft Learn — Struct layout and `StructLayoutAttribute`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.structlayoutattribute>
- Microsoft Learn — `Marshal.OffsetOf`/`Marshal.SizeOf`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.marshal>
- Microsoft Learn — Inline arrays (C# 12): <https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/inline-arrays>
