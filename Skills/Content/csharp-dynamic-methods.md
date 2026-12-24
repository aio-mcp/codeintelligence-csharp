# Dynamic Method Generation & Reflection.Emit

Runtime IL generation is for cases where the shape of code is only known at runtime: serializers, mappers, proxy/interception layers, test doubles, parser specializations, or plugin-generated glue. It is powerful, hard to debug, and hostile to trimming and Native AOT. Prefer source generators, expression trees, or ordinary code whenever those fit.

Related skills: `csharp-il` for the instruction set, `csharp-jit-compilation` for how emitted code is optimized, `csharp-reflection-and-metadata` for reflection alternatives, and `csharp-source-generators` for compile-time generation.

## Choose the right mechanism

| Approach | Best for | Startup/runtime cost | Trimming/AOT | Debuggability |
|---|---|---|---|---|
| Source generator | Known at compile time, AOT-friendly boilerplate | Build-time cost; no runtime generation | Best | Generated files visible with `EmitCompilerGeneratedFiles` |
| Hand-written / manual code | Hot path with finite variants | Zero generation cost | Best | Best |
| Expression trees | Dynamic composition of expressions; moderate complexity | Parse + compile cost, then near-normal delegate speed | Limited; interpreted mode helps some AOT scenarios | Moderate |
| `DynamicMethod` | Bespoke IL for a single method, no need for metadata persistence | Emit + JIT cost; delegate calls are fast | Not supported when dynamic code is unavailable | Hard; use IL inspection |
| `AssemblyBuilder`/`TypeBuilder` | Need new types, inheritance, interface implementation, attributes | Highest emit/type-load cost | Limited; dynamic assemblies need runtime emit support | Hard |
| `PersistedAssemblyBuilder` (.NET 9+) | Emit and save real assemblies to disk | Emit + save cost | Loaded like normal assemblies afterward | Best of the emit options |

Check `RuntimeFeature.IsDynamicCodeSupported` (and `RuntimeFeature.IsDynamicCodeCompiled` where relevant) before entering a runtime-generation path. Native AOT and some constrained environments do not support `Reflection.Emit`; `DynamicMethod` is not a workaround for that.

## `DynamicMethod` fundamentals

A `DynamicMethod` is a standalone managed method that is not saved in an assembly. Typical steps:

1. Define the name, return type, parameter types, optional owner/module, and visibility skipping.
2. Get an `ILGenerator`.
3. Emit instructions, locals, labels, and optionally exception blocks.
4. Create a delegate with `CreateDelegate` (or `CreateDelegate<TDelegate>()` in modern .NET).
5. Cache the delegate. Never emit per call.

```csharp
using System.Reflection.Emit;

public static class DynamicMath
{
    public static Func<int, int, int> CreateAdd()
    {
        var method = new DynamicMethod(
            name: "Add",
            returnType: typeof(int),
            parameterTypes: [typeof(int), typeof(int)],
            owner: typeof(DynamicMath),
            skipVisibility: false);

        ILGenerator il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Ret);

        return method.CreateDelegate<Func<int, int, int>>();
    }
}

// Usage: the delegate is created once and reused.
var add = DynamicMath.CreateAdd();
Console.WriteLine(add(2, 3)); // 5
```

`CreateDelegate<TDelegate>()` produces a strongly typed delegate; invoking it is a normal delegate call whose target is JIT-compiled like any other method. Avoid `DynamicInvoke` in hot paths: it boxes arguments, allocates an argument array, and goes through reflection-style invocation.

## Constructing nontrivial IL: locals, loops, and branches

Branches and locals require labels and explicit stack consistency:

```csharp
public static Func<int, int> CreateSumTo()
{
    var method = new DynamicMethod(
        name: "SumTo",
        returnType: typeof(int),
        parameterTypes: [typeof(int)], // count
        owner: typeof(DynamicMath));

    ILGenerator il = method.GetILGenerator();

    var sum = il.DeclareLocal(typeof(int)); // local 0
    var i = il.DeclareLocal(typeof(int));   // local 1
    var loop = il.DefineLabel();
    var check = il.DefineLabel();

    // sum = 0; i = 0; goto check;
    il.Emit(OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Stloc, sum);
    il.Emit(OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Stloc, i);
    il.Emit(OpCodes.Br, check);

    // loop: sum += i; i++;
    il.MarkLabel(loop);
    il.Emit(OpCodes.Ldloc, sum);
    il.Emit(OpCodes.Ldloc, i);
    il.Emit(OpCodes.Add);
    il.Emit(OpCodes.Stloc, sum);
    il.Emit(OpCodes.Ldloc, i);
    il.Emit(OpCodes.Ldc_I4_1);
    il.Emit(OpCodes.Add);
    il.Emit(OpCodes.Stloc, i);

    // check: if (i < count) goto loop;
    il.MarkLabel(check);
    il.Emit(OpCodes.Ldloc, i);
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Blt, loop);

    il.Emit(OpCodes.Ldloc, sum);
    il.Emit(OpCodes.Ret);

    return method.CreateDelegate<Func<int, int>>();
}
```

Read emitted IL as stack transitions: `ldloc i; ldarg.0; blt loop` pushes `i` then `count`, and signed `blt` pops both and branches when `i < count`. A correct loop has exactly one entry path, one condition check before the body or at the bottom, and every path ends with `Ret`.

Emitted IL should be written as clearly as source code: name locals via `DeclareLocal`, keep stack height obvious, and emit `Ret` on every path. Short-form opcodes (`Brtrue_S`, `Beq_S`) can fail if the target is too far away; the long forms (`Brtrue`, `Beq`, ...) are safer while prototyping, and `ILGenerator` handles label fixups.

## Exception handling in emitted IL

`ILGenerator.BeginExceptionBlock`, `BeginCatchBlock`, `BeginFinallyBlock`, and `EndExceptionBlock` generate the method's EH table. Key rules mirror `csharp-il`:

- Exception handler entries begin with the exception object on the stack for a `catch`.
- Exit protected regions with `Leave`/`Leave_S`, not by branching directly.
- Finally blocks end with `Endfinally`.
- Nested blocks must be properly nested; marking labels across region boundaries is invalid.

Example catch skeleton:

```csharp
var ex = il.DeclareLocal(typeof(Exception));
il.BeginExceptionBlock();
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Ldc_I4_0);
il.Emit(OpCodes.Div);
il.Emit(OpCodes.Stloc, zero);
il.BeginCatchBlock(typeof(DivideByZeroException));
il.Emit(OpCodes.Stloc, ex); // exception pushed by runtime
il.Emit(OpCodes.Ldc_I4_M1);
il.Emit(OpCodes.Stloc, zero);
il.EndExceptionBlock();
il.Emit(OpCodes.Ldloc, zero);
il.Emit(OpCodes.Ret);
```

Emit the simple paths first and add EH only when necessary; runtime validation and JIT errors around malformed regions are hard to diagnose.

## Captured state and closure-like patterns

`DynamicMethod` cannot capture local variables lexically. Model state explicitly:

- Pass captured values as extra method parameters and bind them with a closure tuple or delegate wrapper.
- Store mutable state in a compiler-generated closure object passed as an argument (its fields are loaded with `Ldfld`/`Stfld`).
- Create a closed delegate by passing the target object as the first bound argument to `CreateDelegate(Type, object target)` when the emitted method is an instance-style signature on that target.

For example, a predicate-evaluator factory can take a `state` object as argument 0 and emit field loads against it. Keep the emitted method static and pass state explicitly: this avoids `skipVisibility` and is easier to reason about.

## `AssemblyBuilder`, `TypeBuilder`, and collectible assemblies

When you need a real type (inheritance, interface implementation, custom attributes, properties, events), use `AssemblyBuilder`:

```csharp
using System.Reflection;
using System.Reflection.Emit;

var assembly = AssemblyBuilder.DefineDynamicAssembly(
    new AssemblyName("GeneratedProxies"),
    AssemblyBuilderAccess.Run);

var module = assembly.DefineDynamicModule("GeneratedProxies");
var type = module.DefineType(
    "GeneratedProxies.Proxy",
    TypeAttributes.Public | TypeAttributes.Class);

var method = type.DefineMethod(
    "Add",
    MethodAttributes.Public | MethodAttributes.Static,
    typeof(int),
    [typeof(int), typeof(int)]);

var il = method.GetILGenerator();
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Ldarg_1);
il.Emit(OpCodes.Add);
il.Emit(OpCodes.Ret);

Type proxy = type.CreateType()!;
```

Important lifecycle points:

- A type is not usable until `CreateType()` completes. Members added afterward generally fail.
- The in-memory runnable `AssemblyBuilder` cannot be saved to disk. In .NET Core/.NET 5+ through .NET 8 this is a deliberate limitation: `AssemblyBuilder.Save` is not available.
- **.NET 9+** adds `PersistedAssemblyBuilder` and `Save`/`GenerateMetadata`, so you can persist an emitted assembly as a DLL/EXE. This uses a separate fully managed metadata/PE pipeline; some runtime reflection APIs on generated types are not implemented until saved/reloaded, and metadata tokens may not be populated before `Save`.
- **Collectible assemblies**: `AssemblyBuilder.DefineDynamicAssembly(..., AssemblyBuilderAccess.RunAndCollect)` allows an assembly to be collected after all references to its types, delegates, objects, and load context disappear. Collection is cooperative and cannot happen while code or instances remain reachable. On modern .NET, collectible `AssemblyLoadContext`s are the other standard isolation mechanism; unload is asynchronous and requires dropping all references, including static caches and thread-static values. Do not treat unload as deterministic; never hold delegates from an unloaded assembly in long-lived caches.
- The dynamic assembly is tied to its loading context and module. Do not assume an emitted delegate can be cached beyond the lifetime of a collectible context.

If you need both runtime execution and persistence on .NET 9+, emit with `PersistedAssemblyBuilder`, save, then load the saved assembly through a normal `AssemblyLoadContext`; keep the emit path and load path separate.

## Performance characteristics

- **Emission cost**: reflection emit plus JIT compilation is expensive; do it once per shape and cache results in a thread-safe dictionary keyed by the exact signature/configuration. Beware unbounded caches keyed by user input (memory leak/DoS risk).
- **Invocation cost**: a delegate produced by `CreateDelegate` is close to a normal method call after JIT compilation. `MethodInfo.Invoke` is much slower; `Delegate.DynamicInvoke` is also slow.
- **JIT optimization**: dynamically emitted methods go through the JIT and tiered compilation like ordinary methods, but they are invisible to source-level analyzers and may not benefit from ahead-of-time compilation or profiles unless generated before profiling starts. Benchmark after warmup.
- **Memory**: every emitted method and assembly consumes runtime memory until collected; collectible assemblies add unload tracking overhead. Avoid emitting in loops or per request.
- **Comparisons**: expression trees are easier to build and debug, but `Expression.Compile()` also emits IL and has its own startup cost; interpretation (`Compile(preferInterpretation: true)`) can reduce startup at the cost of throughput. Source generators move all cost to build time and are preferred for stable patterns.

## Platform, trimming, and version considerations

- `DynamicMethod`/`AssemblyBuilder` require dynamic code generation support. On Native AOT, `RuntimeFeature.IsDynamicCodeSupported` is false and emit APIs throw `PlatformNotSupportedException` or are not usable. Trimmed self-contained apps still support emit if dynamic code is supported, but trimming can remove types/members you reflect or emit references to; annotate with trimming attributes or avoid reflection paths.
- `DynamicMethod` visibility skipping can access non-public members. It is a security-sensitive capability; never let untrusted input choose member names/types to emit or access. `skipVisibility`/`restrictedSkipVisibility` behavior and constructor overloads have changed across versions; prefer emitting against public members or use `UnsafeAccessor`/source generation when AOT-compatible access is needed.
- `AssemblyBuilderAccess.RunAndCollect` exists on .NET Core/modern .NET; older .NET Framework also had `Save`, but its semantics do not carry over. `PersistedAssemblyBuilder` is .NET 9+ (verify target framework).
- IL and JIT behavior vary by architecture; test emitted code on every runtime/architecture you deploy to. Some emitted code may pass on x64 and fail verification or alignment on ARM64.

## Common mistakes

- Creating a new `DynamicMethod` per call instead of caching the delegate.
- Mismatched stack types (e.g., leaving an `int` where a `long` or reference is expected) causing `InvalidProgramException`.
- Forgetting `Ret` or leaving a value on the stack at method exit.
- Using `Ldarg_0` as the first explicit parameter in an instance-style method when argument 0 is `this`.
- Using short branch opcodes on long methods or branching out of a protected region without `Leave`.
- Calling `CreateDelegate` with a delegate signature that does not exactly match the emitted method's parameter/return types.
- Holding emitted types/delegates in static caches when using collectible assemblies, preventing unload.
- Using `MethodInfo.Invoke`/`DynamicInvoke` in a measured hot path after going to the trouble of emitting code.
- Assuming emit works under Native AOT or trimming without annotations and tests.

## Validation checklist

- Confirm `RuntimeFeature.IsDynamicCodeSupported` on the target runtime and fail clearly otherwise.
- Invoke generated code on all paths, including boundary inputs, exceptions, and nulls.
- Verify IL stack consistency and run ILVerify on persisted assemblies where available.
- Benchmark cold generation and steady-state invocation separately (`csharp-benchmarking`).
- Test with trim/AOT publish profiles if the application supports them; provide a source-generated or manual fallback.
- Check unload/collection behavior for collectible assemblies with a weak-reference test and no hidden static caches.

## References

- Microsoft Learn — `DynamicMethod`: <https://learn.microsoft.com/dotnet/api/system.reflection.emit.dynamicmethod>
- Microsoft Learn — `ILGenerator`: <https://learn.microsoft.com/dotnet/api/system.reflection.emit.ilgenerator>
- Microsoft Learn — `AssemblyBuilder` and `PersistedAssemblyBuilder`: <https://learn.microsoft.com/dotnet/api/system.reflection.emit.persistedassemblybuilder>
- Microsoft Learn — Dynamic code generation and `RuntimeFeature`: <https://learn.microsoft.com/dotnet/api/system.runtime.compilerservices.runtimefeature>
- ECMA-335 (IL and metadata): <https://ecma-international.org/publications-and-standards/standards/ecma-335/>
