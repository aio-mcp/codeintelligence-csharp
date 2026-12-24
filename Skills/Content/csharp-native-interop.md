# Native Interoperability & P/Invoke

C#/.NET calls native code through P/Invoke (`DllImport`/`LibraryImport`), function pointers, and reverse P/Invoke (`[UnmanagedCallersOnly]`). Most interop bugs are not API syntax errors; they are ABI mismatches, marshalling assumptions, lifetime/ownership errors, and GC pinning mistakes.

Related skills: `csharp-unsafe-memory-layout` for pointer/struct layout, `csharp-il` for function pointer IL, `csharp-gc-internals` for pinning/finalization, and `csharp-reflection-and-metadata` for trimming/AOT.

## P/Invoke declarations: `LibraryImport` vs `DllImport`

Modern .NET (.NET 7+) provides the source-generated `[LibraryImport]` attribute, which emits marshalling code at compile time. Prefer it for new code (especially trimming/AOT targets) where supported; `DllImport` remains common and is still the runtime fallback.

```csharp
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static partial class NativeMath
{
    // Source-generated marshalling; requires AllowUnsafeBlocks in many cases.
    [LibraryImport("nativemath", EntryPoint = "add_int")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int Add(int a, int b);

    // Traditional P/Invoke for comparison.
    [DllImport("nativemath", EntryPoint = "add_int", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int AddDllImport(int a, int b);
}
```

- `LibraryImport` methods must be `static partial`; the generator emits the implementation. It reduces runtime marshalling overhead and works better with trimming/Native AOT, but does not support every marshal type in every version—check the generator diagnostics and fall back to `DllImport`/manual unsafe marshalling if needed.
- Library name resolution is platform-dependent. .NET probes with platform naming conventions (`foo.dll`, `libfoo.so`, `foo.dylib`) in search paths, but deployment can differ. Use explicit names/search paths or `NativeLibrary.SetDllImportResolver` when control is required.
- `CallingConvention`/`CallConvs` must match the native export. On x64/ARM64 many conventions collapse to the platform ABI; on x86 `cdecl`/`stdcall`/`thiscall` differences are critical. Never copy a convention from another platform without confirming the native header/ABI.
- `SetLastError = true` makes the runtime capture the native last error for `Marshal.GetLastPInvokeError()` (modern .NET; older code uses `Marshal.GetLastWin32Error`). Do not read it unless the native function documents error signaling; success calls may leave stale values. `Marshal.SetLastPInvokeError(0)` can clear before a call when needed.

## Marshalling rules that cause real bugs

| Native type | Common C# declaration | Watch out for |
|---|---|---|
| `bool` (C++ 1 byte) | `[MarshalAs(UnmanagedType.U1)] bool` or `byte` | C# `bool` in `DllImport` defaults to 4-byte Windows `BOOL`; explicit `[MarshalAs(UnmanagedType.U1)]` or `byte` avoids mismatch |
| `char` / string | `string` with explicit encoding, `ReadOnlySpan<byte>`/pointer | `CharSet.Ansi` is platform-dependent (UTF-8 on Unix-like modern .NET; Windows code page/ANSI semantics); specify UTF-8/UTF-16 explicitly |
| `int`, `long`, `size_t` | `int` (32-bit), `long` is platform-dependent in C | Use `int`/`uint` for 32-bit, `long`/`ulong` only when native is 64-bit; `nuint`/`nint` for `size_t`/`intptr_t`/pointers |
| Arrays | `Span<T>`/pointer with explicit length, or `[In]/[Out]` marshalling | Avoid hidden copies; managed arrays may be copied by marshalling; pass length explicitly; watch `SizeParamIndex`/`SizeConst` |
| Structs | blittable `struct` with matching layout | Match alignment/packing/field order; validate `sizeof`/offsets against the native header |
| Function pointers/delegates | `delegate* unmanaged[Cdecl]<...>` or delegate with `[UnmanagedFunctionPointer]` | Keep delegates alive while native stores the pointer; catch exceptions at managed boundaries |
| Handles | `SafeHandle` | Never pass raw handles that can be recycled; ensure ownership/freeing semantics |

Other critical rules:

- **Blittable types** (primitives, pointers, blittable structs) can be passed without conversion; non-blittable types (`bool`, `char`, strings, arrays of non-blittable types, delegates) use marshalling rules/copies. Prefer blittable signatures where practical, especially in hot paths.
- **Struct passing/return ABI** differs by platform and type. Small structs may be passed/returned in registers, larger structs by hidden pointer; ARM64 has architecture-specific rules (including homogeneous floating-point aggregates). If you declare a P/Invoke with a struct by value, verify against the native ABI; when uncertain, pass a pointer (`ref`/pointer) to a properly laid-out struct rather than guessing register ABI.
- **Strings**: P/Invoke may allocate/copy temporary UTF-16/UTF-8 buffers. Keep the encoding and ownership contract explicit; do not free strings owned by native or return pointers to temporary marshalled buffers. Modern `LibraryImport` supports `StringMarshalling` settings; use explicit UTF-8 when native expects UTF-8 (`LPStr`/`const char*`).
- **Arrays**: `[In]`/`[Out]` and `MarshalAs` can copy arrays; avoid per-call copies by using pinned spans/pointers when the native function is synchronous and the lifetime is clear. Never pass a pointer to managed memory to native code that stores it after return unless you own/pin it for that full lifetime.
- **`SafeHandle`** should wrap native handles/resources; it provides reference counting, finalization, and handle-recycling protection. Derive from `SafeHandleZeroOrMinusOneIsInvalid`/`SafeHandleMinusOneIsInvalid` for classic invalid handle values, implement `ReleaseHandle()` to free exactly once, and never call `DangerousAddRef`/`DangerousRelease` without careful exception safety. Prefer `SafeHandle` over finalizers on ordinary wrappers.

Example `SafeHandle` over `NativeMemory`:

```csharp
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal sealed unsafe class NativeBuffer : SafeHandleZeroOrMinusOneIsInvalid
{
    public NativeBuffer(int size) : base(ownsHandle: true)
        => SetHandle((nint)NativeMemory.Alloc((nuint)size));

    protected override bool ReleaseHandle()
    {
        NativeMemory.Free(handle.ToPointer());
        return true;
    }
}
```

## Function pointers and reverse P/Invoke

C# function pointers avoid delegate allocation/marshalling overhead and match native callback ABIs directly:

```csharp
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static partial class NativeCallbacks
{
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int OnProgress(int percent)
    {
        try
        {
            // Do managed work here; never let an exception unwind into native code.
            return percent;
        }
        catch
        {
            return -1;
        }
    }

    // Native signature: int run_work(void (*callback)(int))
    [DllImport("nativework", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe int run_work(delegate* unmanaged[Cdecl]<int, int> callback);

    public static unsafe int Run()
    {
        delegate* unmanaged[Cdecl]<int, int> callback = &OnProgress;
        return run_work(callback);
    }
}
```

Rules for callbacks/function pointers:

- `[UnmanagedCallersOnly]` methods are static, must use only blittable parameter/return types, and cannot be called directly from managed code; pass their address as a function pointer. Managed exceptions must not cross the boundary—catch and translate/log inside the callback. GC allocations are allowed inside, but avoid blocking/throwing across the native call.
- If using a delegate instead, keep the delegate instance alive for as long as native code can invoke it (store in a field or a local covering the call plus `GC.KeepAlive(delegate)`). Otherwise the GC collects it, leaving a dangling function pointer. `Marshal.GetFunctionPointerForDelegate`/`GetDelegateForFunctionPointer` are legacy interop paths; prefer function pointers/`UnmanagedCallersOnly` when possible.
- Native code may invoke callbacks on arbitrary native threads; the callback runs on that thread under the runtime's transition rules. Do not assume a `SynchronizationContext`, UI thread affinity, or async continuation there; marshal work to the thread pool/your scheduler if needed.
- Function pointers do not keep libraries loaded or code alive by themselves; ensure the native library/module and the managed method/assembly remain loaded for the callback pointer's lifetime.

## Native library loading and lifetime

```csharp
using System.Reflection;
using System.Runtime.InteropServices;

if (!NativeLibrary.TryLoad("nativework", typeof(NativeCallbacks).Assembly,
        DllImportSearchPath.AssemblyDirectory, out nint library))
{
    throw new DllNotFoundException("nativework library was not found.");
}

try
{
    nint init = NativeLibrary.GetExport(library, "work_init");
    // Call via delegate/function pointer or pass handle to another binding.
}
finally
{
    NativeLibrary.Free(library);
}
```

- `NativeLibrary.Load/TryLoad/GetExport/TryGetExport/Free` (modern .NET) give explicit control; `NativeLibrary.SetDllImportResolver(assembly, resolver)` resolves `DllImport` names per assembly. Resolvers are static per assembly and must be set before first P/Invoke to that library; keep resolver code deterministic and thread-safe.
- Never call `NativeLibrary.Free` while function pointers/delegates from that library may still be invoked or while native callbacks can arrive. Library unload while managed code holds exported pointers is a use-after-free/crash. Keep loaded libraries alive for the process or prove all references are gone and no callbacks can run.
- In single-file/AOT/self-contained packaging, native assets may be extracted or resolved differently. Test the real deployment layout; do not assume the development output directory layout.

## Ownership and lifetime boundaries

- Establish for every allocation who frees it and with which allocator (`NativeMemory.Free` vs `Marshal.FreeHGlobal` vs `CoTaskMemFree` vs library-specific free). Mismatched allocators corrupt the heap.
- Prefer `NativeMemory.Alloc/AllocZeroed/Realloc/Free` (modern .NET) or `Marshal.AllocHGlobal/FreeHGlobal`/`CoTaskMemAlloc/CoTaskMemFree`; use exactly the matching free API. `NativeMemory` allocations require an explicit owner (`SafeHandle`, struct with `Dispose`, or scope).
- Do not pin managed objects across arbitrary durations or store their raw pointers in native state; use native copies with clear ownership or POH (`GC.AllocateArray<T>(pinned: true)`) for long-lived pinned buffers.
- Managed pointers (`ref`/`Span<T>`) may only be passed to synchronous native calls that do not retain them; the GC cannot see native-held pointers. Pinning is required for the call's duration (the JIT/runtime pins blittable references across a P/Invoke call in supported marshalling scenarios, but explicit rules still apply for pointers).
- Exceptions cannot safely unwind through native frames. Catch managed exceptions before returning to native code (`[UnmanagedCallersOnly]` callbacks, exported delegates), and do not rely on C++ exceptions/longjmp/SEH interacting with managed exceptions.

## Performance characteristics

- P/Invoke transition overhead is small compared with marshalling copies, allocations, and native work, but not zero. Measure before optimizing; for very frequent tiny calls, marshal copies can dominate.
- Prefer blittable signatures, `LibraryImport` generated marshalling, spans/pointers for synchronous buffers, and batched calls over per-element native calls.
- `[SuppressGCTransition]` (modern .NET) can remove GC transition overhead for very short native calls that do not block, call back into managed code, or allocate. It is dangerous if misapplied (GC cannot run/cooperate correctly during the native call); use only with measured benefit and strict native contract guarantees.
- `[UnmanagedCallersOnly]`/function pointers avoid delegate/thunk allocation per call and are AOT-friendly; delegate marshalling can allocate/copy and requires lifetime management.

## Version and implementation notes

- `LibraryImport` source generation is .NET 7+ (SDK/compiler features required); generated marshalling support expands over versions. `UnmanagedCallersOnly`, function pointers (`delegate*`), and `SuppressGCTransition` require .NET 5+/C# 9-era toolchains; `NativeLibrary` is .NET Core 3.0+; `NativeMemory` and `Marshal.GetLastPInvokeError` are .NET 6+.
- Platform/architecture ABI rules are stable within an OS/architecture, but Windows x64, System V AMD64, and ARM64 (Linux/macOS/Windows) differ in struct passing, alignment, and symbol naming. Platform name transformations (`lib` prefix/suffix) and `CharSet`/`Ansi` behavior differ on Windows vs Unix-like systems.
- Default P/Invoke marshalling behavior and analyzer/generator support can change across .NET versions; source-generated interop may reject signatures that `DllImport` accepted. Treat generated-code diagnostics as part of the porting surface.
- Native AOT does not support all runtime marshalling/dynamic patterns; use `LibraryImport`, blittable signatures, and AOT-safe callbacks, and test native library deployment.

## Common mistakes

- Calling convention/ABI mismatch (x86 stdcall vs cdecl, struct-by-value mismatch), producing stack corruption or crashes.
- `bool`/`char`/`long`/`size_t` width or encoding mismatch between C# and native headers.
- Returning a pointer to a temporary marshalled string/array or to GC-moved memory.
- Not keeping a callback delegate alive while native code holds its function pointer.
- Freeing native memory with the wrong allocator or freeing while native callbacks/pointers remain active.
- Allowing managed exceptions to escape through `[UnmanagedCallersOnly]`/native callbacks.
- Calling `NativeLibrary.Free` while exported function pointers are still in use; multiple library handles/resolvers leaking.
- Using `SuppressGCTransition` on blocking/callback/allocating native calls.
- Assuming `DllImport` string marshalling is always UTF-8/UTF-16 or stable across platforms; not testing deployment paths.

## Validation checklist

- Verify every struct/primitive/string/array declaration against the native header on each target platform/architecture.
- Run under a native debugger/ASAN where possible; check crashes/leaks and error codes (`GetLastPInvokeError`).
- Keep callbacks alive and catch exceptions at managed boundaries; test callbacks invoked on native threads.
- Ensure library load/free lifetime is correct and deployment packaging includes native assets.
- Benchmark marshalling vs blittable/function-pointer paths before optimizing; test Native AOT/trimming if supported.

## References

- Microsoft Learn — P/Invoke overview: <https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke>
- Microsoft Learn — Best practices for native interop: <https://learn.microsoft.com/dotnet/standard/native-interop/best-practices>
- Microsoft Learn — Source-generated interop (`LibraryImport`): <https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke-source-generation>
- Microsoft Learn — `UnmanagedCallersOnlyAttribute`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.unmanagedcallersonlyattribute>
- Microsoft Learn — `NativeLibrary`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.nativelibrary>
- Microsoft Learn — `SafeHandle`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.safehandle>
