# CIL, Evaluation Stack & IL Inspection

CIL (Common Intermediate Language, also called MSIL) is the portable, stack-based instruction set defined by ECMA-335. It is the contract between Roslyn and the runtime: Roslyn emits IL plus metadata, and the JIT (or an AOT toolchain) turns IL into native code for the current machine. This skill teaches reasoning from the IL itself rather than guessing from the C# source.

Related skills: `csharp-dynamic-methods` for emitting IL, `csharp-jit-compilation` for what happens after IL, `csharp-async-internals` for compiler-generated state machines, and `csharp-reflection-and-metadata` for metadata tokens and runtime handles.

## Execution model and method bodies

A managed method body contains a header, a maximum evaluation stack depth (`.maxstack`), optional locals (`.locals init`), exception-handling clauses, and a stream of instructions. Unlike a register machine, IL instructions consume operands from an **evaluation stack** and push results back onto it.

The verifier enforces rules such as:

- Every instruction receives operands of the expected types and count.
- Stack height is consistent at every merge point (branch target).
- Locals and arguments are initialized before use (unless `initlocals` is omitted by unsafe/advanced tooling).
- Managed pointers (`&`, `byref`) do not escape in ways that violate lifetime or type safety.

Release C# and Debug C# produce different IL: Debug builds commonly include `nop` instructions, more explicit locals, and sequence-point information. Always inspect Release IL when reasoning about optimization.

## Reading an instruction stack, step by step

```csharp
public static int Add(int a, int b) => a + b;
```

```il
.method public hidebysig static int32 Add(int32 a, int32 b) cil managed
{
    .maxstack 2
    IL_0000: ldarg.0    // load argument 0       stack: [a]
    IL_0001: ldarg.1    // load argument 1       stack: [a, b]
    IL_0002: add        // pop 2, push sum       stack: [a + b]
    IL_0003: ret        // pop return value, return
}
```

`ldarg.0` here is the first parameter because the method is static. In an **instance** method, argument 0 is `this`, so the first explicit parameter is argument 1. This single rule explains many confusing IL listings.

A branch example:

```csharp
public static int Clamp(int value, int min, int max)
{
    if (value < min) return min;
    if (value > max) return max;
    return value;
}
```

The shape of Release IL is:

```il
ldarg.0                 // [value]
ldarg.1                 // [value, min]
blt.s   ReturnMin       // pop 2; if value < min go to ReturnMin
ldarg.0                 // [value]
ldarg.2                 // [value, max]
bgt.s   ReturnMax       // pop 2; if value > max go to ReturnMax
ldarg.0                 // [value]
ret
ReturnMin:
ldarg.1                 // [min]
ret
ReturnMax:
ldarg.2                 // [max]
ret
```

Exact labels, short/long branch encodings, and offsets vary by compiler version and method size. The invariant is the stack: each branch target must be reached with the same stack shape.

## Instruction families

| Family | Examples | Notes |
|---|---|---|
| Argument/local load/store | `ldarg`, `starg`, `ldloc`, `stloc`, `ldloca`, `ldloca.s`, `ldarga` | Short forms (`ldarg.0`–`ldarg.3`) are compact encodings; address forms produce managed pointers (`T&`) |
| Constants | `ldc.i4`, `ldc.i4.0`, `ldc.i4.1`, `ldc.i8`, `ldc.r8`, `ldnull`, `ldstr` | Small constants have dedicated one-byte opcodes |
| Stack manipulation | `dup`, `pop`, `swap` | `dup` is common for storing a value and leaving a copy |
| Arithmetic/logic | `add`, `sub`, `mul`, `div`, `rem`, `and`, `or`, `xor`, `shl`, `shr`, `neg`, `not` | Signed/unsigned and checked variants exist (`div.un`, `add.ovf`, `conv.ovf.i4`) |
| Conversion | `conv.i4`, `conv.i8`, `conv.r8`, `conv.u`, `conv.ovf.*` | `conv.ovf` throws `OverflowException` |
| Object/array operations | `newobj`, `newarr`, `ldfld`, `stfld`, `ldflda`, `call`, `callvirt`, `ldelem`, `stelem`, `ldlen` | Array element opcodes encode element type, e.g. `ldelem.i4` |
| Type tests/control | `castclass`, `isinst`, `box`, `unbox`, `unbox.any`, `ldtoken` | `isinst` can push `null`; `castclass` throws on failure |
| Branches | `br`, `brtrue`, `brfalse`, `beq`, `blt`, `bgt`, `bge`, `ble`, `bne.un`, `switch` | `switch` pops an index and jumps through a relative-offset table |
| Calls/delegates | `call`, `callvirt`, `calli`, `ldftn`, `ldvirtftn`, `newobj` | `calli` performs an indirect call through a function pointer |
| Exception handling | `throw`, `rethrow`, `leave`, `endfinally`, `endfilter` | See exception regions below |

## Calls, virtual dispatch, and null checks

- `call` invokes a specific method directly. It is used for static calls, non-virtual instance calls, constructors, and explicit base calls. It does not itself provide the C# null check that `callvirt` performs.
- `callvirt` resolves virtual/interface dispatch and checks the receiver for null before dispatch. C# uses `callvirt` for ordinary instance calls even on non-virtual methods so a null receiver throws `NullReferenceException`.
- `newobj` allocates an object (or boxed value where appropriate), runs the constructor, and pushes the reference. Value types without a constructor use `initobj` to zero-initialize storage.
- `ldftn` pushes a method pointer for a delegate; `ldvirtftn` resolves a virtual method pointer at runtime. `ldftn`/`newobj` is how a delegate is constructed.
- The JIT may devirtualize `callvirt` to a direct call or inline the target. That is a runtime optimization, not a change to the visible IL contract. See `csharp-jit-compilation`.

## Locals, arguments, and managed pointers

```csharp
public static int Sum(int[] values)
{
    int total = 0;
    for (int i = 0; i < values.Length; i++)
        total += values[i];
    return total;
}
```

The important IL concepts are:

- Parameters are indexed arguments (`ldarg.0`, `ldarg.1`, ...).
- Local variables have slots (`ldloc.0`, `stloc.0`, ...) declared in the local signature. `initlocals` causes the runtime to zero them on entry.
- `ldarga`/`ldloca` load the **address** of an argument/local, producing a managed pointer (`&`). Passing a large struct by `in`/`ref` uses managed pointers instead of copying.
- `ldflda` loads a field address. Storing a managed pointer in a local or returning it is subject to lifetime and verifier rules.
- `readonly.` prefix appears when calling a non-readonly member through a readonly reference; without it the runtime may make a defensive copy of a struct.

## Metadata tokens and method signatures

IL instructions refer to types and members by 32-bit **metadata tokens**. A token's high byte identifies the metadata table and the lower 24 bits identify the row. Common tables:

| Token table | Typical target |
|---|---|
| `0x01` TypeRef | Type defined in another assembly |
| `0x02` TypeDef | Type defined in this module |
| `0x04` Field | Field definition |
| `0x06` MethodDef | Method definition |
| `0x0A` MemberRef | Member referenced from another type/assembly or generic instantiation |
| `0x11` StandAloneSig | Standalone signature, often a call site |
| `0x2B` MethodSpec | Generic method instantiation |

Method signatures encode calling convention (static/instance, `this`, explicit `this`), generic arity, return type, and parameter types. Generic parameters use `!0` for type parameters and `!!0` for method parameters. At runtime, `MethodInfo.MetadataToken` exposes the token, and `Module.ResolveMethod`/`ResolveField`/`ResolveType` resolve tokens in the context of a module. Reflection APIs and dynamic emission rely on these same tables; see `csharp-reflection-and-metadata`.

`ldtoken` pushes a runtime handle (`RuntimeTypeHandle`, `RuntimeMethodHandle`, `RuntimeFieldHandle`) rather than a managed object. This is the IL bridge between metadata and runtime handles.

## Boxing, unboxing, and constrained calls

```csharp
object Boxed(int value) => value;
int Unbox(object value) => (int)value;
```

```il
// Boxed(int32)
ldarg.0
box     [System.Runtime]System.Int32
ret

// Unbox(object)
ldarg.0
unbox.any [System.Runtime]System.Int32
ret
```

- `box` allocates a boxed object for a value type (unless the JIT proves it can elide/stack-allocate it in a specific case).
- `unbox.any` expects a boxed `T` (or compatible reference type) and produces a `T` value; `unbox` produces a managed pointer to the payload inside the boxed object and is used for field/address access.
- Generic code can avoid boxing with `constrained.`:

```csharp
static bool Equal<T>(T left, T right) where T : IEquatable<T>
    => left.Equals(right);
```

The call is emitted as `constrained. !!T` followed by `callvirt` to `IEquatable<T>.Equals`. If `T` is a value type that implements the method, the constrained call dispatches directly without boxing; if `T` is a reference type, it behaves like a normal virtual call.

## Exception handling regions

IL exception handling is described by clauses attached to the method body. Each region has an offset and length, and a handler kind:

- `try` + `catch` (optionally typed by a metadata token)
- `try` + `finally`
- `try` + `fault` (runs only on exceptional exit)
- `try` + filter + handler

```il
.try
{
    ldarg.0
    ldarg.1
    div
    stloc.0
    leave.s Done
}
catch [System.Runtime]System.DivideByZeroException
{
    stloc.1              // exception object is pushed on handler entry
    ldc.i4.0
    stloc.0
    leave.s Done
}
finally
{
    // cleanup
    endfinally
}
Done:
ldloc.0
ret
```

`leave` exits a protected region and must be used instead of a raw branch out of a `try`/`catch`/`finally`. `endfinally` marks the end of a finally/fault handler. `rethrow` preserves the original stack trace; `throw` replaces it. Nested regions and filters are allowed but increase JIT complexity. When reasoning about generated code, remember that `using`, `lock`, and `foreach` lower to try/finally regions.

## Compiler-generated IL

C# features lower to recognizable IL patterns:

| C# construct | Typical IL shape |
|---|---|
| Lambda capturing state | Compiler-generated display class; closure instance passed as `this` or argument |
| Iterator (`yield return`) | State machine with `MoveNext`, `<>1__state`, and a current field |
| `async`/`await` | State machine `MoveNext` calling an `AsyncTaskMethodBuilder`; awaits use `GetAwaiter`, `IsCompleted`, `OnCompleted`/`AwaitUnsafeOnCompleted`, `GetResult` |
| `lock` | `Monitor.Enter` with try/finally and `Monitor.Exit` |
| `using` | try/finally calling `Dispose` (or `await using` for async disposal) |
| String interpolation | Default handler calls (`string.Concat`/`string.Format` or interpolated string handler lowering) |
| Pattern matching/type tests | `isinst`, `castclass`, and type token checks |

State machine field and method names are compiler implementation details. Do not depend on them; inspect the shape and semantics. See `csharp-async-internals` for the async lowering in detail.

## Prefixes and subtle semantic flags

- `constrained. <type>` adjusts virtual calls on type parameters to avoid boxing.
- `readonly.` marks a constrained/address call as not mutating the receiver; useful for readonly structs and `in` parameters.
- `volatile.` applies volatile memory semantics to a field load/store.
- `tail.` requests a tail call; the JIT may or may not honor it and correctness must not depend on stack growth behavior.
- `unaligned.` specifies alignment for a pointer load/store; generated by some unsafe/interop patterns.
- `no.` suppresses certain type checks and is an advanced/verification-sensitive prefix.

Prefixes are part of the instruction stream. Dropping or reordering them changes semantics even when the following opcode looks familiar.

## Tools for inspecting IL

- **ILSpy (`ilspycmd`)**: `dotnet tool install -g ilspycmd`, then `ilspycmd -il MyApp.dll` or `ilspycmd -t Namespace.Type MyApp.dll`. Also useful for decompiling generated C#.
- **SharpLab**: quick source-to-IL experiments; choose Release mode for optimized compiler output.
- **`ildasm`**: available with some Windows SDK/Visual Studio installations; older docs often refer to it.
- **Runtime disassembly**: `DOTNET_JitDisasm="Namespace.Type:Method"` shows native code and inlining decisions, not IL; see `csharp-jit-compilation`.
- **`MethodBase.GetMethodBody()`** and `Module.Resolve*`: read IL bytes and metadata tokens at runtime, useful for diagnostics or instrumentation.
- **ILVerify**: a verification tool for IL assemblies; use it when emitting IL programmatically or when investigating `InvalidProgramException`. Tool/package availability varies by SDK version, so check the installed runtime/tooling version.

When comparing output, always record: target framework, Debug/Release configuration, compiler version, and architecture (x64 vs ARM64), because IL and metadata can change with all of them.

## Verification and `InvalidProgramException`

The JIT does not blindly trust arbitrary IL. Verification checks type safety and stack consistency; the runtime may also validate managed pointers, generic constraints, and exception regions. Violations surface as `InvalidProgramException`, `TypeLoadException`, `BadImageFormatException`, or verifier diagnostics, sometimes only when a method is first compiled.

For emitted IL, test every generated method on the target runtime, keep stack height and branch targets exact, declare locals with matching types, and prefer APIs that let the runtime validate the result (`DynamicMethod`/`AssemblyBuilder` plus a smoke invocation). ILVerify can catch issues before execution when the assembly is persisted.

## Version and implementation notes

- The opcode set and metadata model are standardized by ECMA-335 and are stable across .NET implementations. Compiler lowering patterns, metadata names, and JIT behavior are implementation details and change between compiler/runtime versions.
- New C# language features can introduce new compiler-generated types, attributes, and IL shapes (for example collection expressions, primary constructors, interceptors, and inline arrays). Inspect the compiler version you actually use.
- IL produced for Debug builds is not representative of optimized production code. Always inspect Release when reasoning about performance.
- `ldftn`/`calli` and function-pointer patterns interact with platform calling conventions and Native AOT restrictions; cover those in `csharp-native-interop`.

## Common mistakes

- Treating IL as machine code: `add` does not mean a single x86/ARM instruction, and `callvirt` may be inlined or devirtualized.
- Forgetting that `this` is argument 0 in instance methods.
- Reading Debug IL and concluding that C# emits redundant locals/nops in Release.
- Assuming a `box` in IL always allocates at runtime; the JIT can eliminate some boxing, and generic `constrained.` calls avoid it by design.
- Confusing managed pointers (`T&`) with unmanaged pointers (`T*`); GC tracking and lifetime rules differ.
- Using `call` on a possibly null receiver and losing the null check that `callvirt` provides.
- Emitting branches that leave the evaluation stack inconsistent or jump out of a protected region without `leave`.
- Depending on compiler-generated member names or state-machine field layout.

## Validation checklist

- Inspect Release IL and annotate stack shape at each branch target.
- Check argument indices (static vs instance), local signatures, and exception region boundaries.
- For generated IL, invoke every path (success, branch, exception) and verify no `InvalidProgramException` occurs.
- Compare IL across target frameworks/architectures when behavior or performance is claimed.
- Cross-check native results with `csharp-jit-compilation` and `csharp-benchmarking` before drawing performance conclusions.

## References

- ECMA-335 — Common Language Infrastructure (CLI), Partition III: CIL instruction set and metadata: <https://ecma-international.org/publications-and-standards/standards/ecma-335/>
- Microsoft Learn — Managed execution process and CIL: <https://learn.microsoft.com/dotnet/standard/managed-execution-process>
- Microsoft Learn — `System.Reflection.Emit` and `ILGenerator`: <https://learn.microsoft.com/dotnet/api/system.reflection.emit.ilgenerator>
- ILSpy / `ilspycmd`: <https://github.com/icsharpcode/ILSpy>
- .NET runtime IL verification tools: <https://github.com/dotnet/runtime/tree/main/src/tools/ILVerification>
