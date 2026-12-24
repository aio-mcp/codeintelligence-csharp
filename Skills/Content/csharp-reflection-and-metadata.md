# Reflection, Metadata & Runtime Handles

Reflection turns compiled metadata into queryable runtime objects (`Type`, `MethodInfo`, `FieldInfo`, attributes). It is essential for frameworks, serializers, DI containers, and tooling, but it is also a common source of startup cost, trimming failures, and hidden allocations. Understand the metadata model and choose reflection dynamically only when compile-time generation cannot solve the problem.

Related skills: `csharp-il` for metadata tokens, `csharp-dynamic-methods` for runtime code generation, `csharp-source-generators` for compile-time alternatives, `csharp-native-interop` for handles and function pointers, and `csharp-di-performance` for DI resolution costs.

## The metadata model

An assembly contains modules, type definitions, member references, method signatures, custom attributes, and IL. At runtime the CLR projects this metadata into objects:

- `Assembly` → `Module` → `Type` (`RuntimeType` for runtime types) → members (`MethodInfo`, `ConstructorInfo`, `FieldInfo`, `PropertyInfo`, `EventInfo`).
- A generic **type definition** (`typeof(List<>)`) has no runtime storage layout until constructed with type arguments (`typeof(List<int>)`). `MakeGenericType` creates a constructed type; closed types can be inspected and used.
- Members can be generic too: `MethodInfo.MakeGenericMethod` constructs a generic method from type arguments. Constraints and visibility are validated at construction/invocation.
- Attributes are metadata blobs until materialized. `GetCustomAttributes` instantiates attribute objects; `CustomAttributeData` lets you inspect constructor arguments/named arguments without instantiating them (useful for discovery code and avoiding side effects).
- `System.Reflection.Metadata` (`MetadataReader`) and `MetadataLoadContext` inspect assemblies without executing them or loading them into the runtime. Use them for analyzers/build tools when possible; `MetadataLoadContext` lives in the `System.Reflection.MetadataLoadContext` package.

## Discovery and binding APIs

```csharp
Type type = typeof(OrderService);
MethodInfo? method = type.GetMethod(
    "Handle",
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
    binder: null,
    types: [typeof(Order)],
    modifiers: null);

if (method is not null)
{
    var parameterNames = method.GetParameters().Select(p => p.Name);
    Console.WriteLine(string.Join(", ", parameterNames));
}
```

Practical notes:

- Pass explicit `BindingFlags`; default overloads only see public members and can be ambiguous with overloads.
- `GetMethod("Name")` throws `AmbiguousMatchException` if overloads match; pass parameter types or inspect `GetMethods()`.
- Member order from `GetMembers`/`GetMethods` is not a language contract; do not depend on it for deterministic behavior. Sort explicitly if order matters.
- `GetGenericArguments`, `IsGenericTypeDefinition`, `ContainsGenericParameters`, `IsConstructedGenericType`, and `GetGenericParameterConstraints` distinguish open from closed generic shapes.
- `GetCustomAttribute<T>(inherit: ...)` respects `AttributeUsage.Inherited`/`AllowMultiple`; `GetCustomAttributes` can instantiate attributes and run their constructors. Cache results or use `CustomAttributeData` in hot discovery paths.

## Invocation costs and faster alternatives

`MethodInfo.Invoke` is flexible but slow:

- Arguments are passed as `object?[]`, causing array allocation and boxing/unboxing of value types.
- The reflection binder validates/converts arguments and handles by-ref/out parameters via array write-back.
- Access checks and exception wrapping (`TargetInvocationException`) add overhead.
- `Activator.CreateInstance` and `PropertyInfo.GetValue/SetValue` have similar costs.

Do not optimize by micro-caching only `GetMethod` while still calling `Invoke` in a hot loop. Usually the best progression is:

1. **Direct call or source-generated code** — fastest, trim/AOT-friendly, compile-time checked.
2. **Cached delegate** — `MethodInfo.CreateDelegate<TDelegate>()` (or `Delegate.CreateDelegate`) binds once and invokes like a normal delegate:

```csharp
MethodInfo absMethod = typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!;
Func<int, int> abs = absMethod.CreateDelegate<Func<int, int>>();
int value = abs(-42);
```

For static methods the delegate signature matches the method parameters/return. For instance methods, either use an open delegate whose first parameter is the target type, or bind a specific target instance. `CreateDelegate` still uses reflection to locate the method once, but steady-state calls no longer allocate an argument array or box values. Keep the delegate and target alive as long as needed; a bound delegate roots its target object.

3. **Expression tree compiled to a delegate** — useful when invocation shape is composed dynamically (getters/setters, property chains, simple factories). Compilation has startup cost; consider `Compile(preferInterpretation: true)` only when startup/AOT constraints favor interpretation over throughput.
4. **`DynamicMethod`/`Reflection.Emit`** — when you need bespoke IL, such as proxies or specialized accessors beyond expression trees. See `csharp-dynamic-methods`.
5. **`UnsafeAccessor` (.NET 8+)** — for tightly controlled access to private fields/methods without reflection or `DynamicMethod`, especially in AOT/trimming scenarios:

```csharp
using System.Runtime.CompilerServices;

sealed class Widget { private int _secret = 42; }

static class WidgetAccess
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_secret")]
    internal static extern ref int GetSecret(Widget widget);
}
```

`UnsafeAccessor` methods are static `extern` methods with signatures the runtime binds to the named member. Treat them as unsafe ABI contracts: renaming the private member breaks them at runtime, and they bypass normal accessibility intentionally.

Benchmark the actual call pattern. Invocation overhead only matters when it is a significant share of total work; a reflection call outside a hot loop may be perfectly acceptable and simpler than code generation.

## Method handles and runtime handles

Every runtime type/method/field has a handle:

- `Type.TypeHandle` (`RuntimeTypeHandle`), `MethodBase.MethodHandle` (`RuntimeMethodHandle`), `FieldInfo.FieldHandle` (`RuntimeFieldHandle`).
- `ldtoken` in IL loads these handles onto the evaluation stack.
- `RuntimeMethodHandle.GetFunctionPointer()` returns a native code entry pointer suitable for interop/function-pointer scenarios after the method is compiled. This is low-level and ABI-sensitive; validate that the calling convention and signature match the target. `GetFunctionPointer` is not available or restricted under some AOT configurations, and the pointer's lifetime follows the containing code/assembly.
- `Module.ResolveMethod(token)` / `ResolveField` / `ResolveType` map metadata tokens back to runtime objects. Tokens are only meaningful in the module that defines/references them.
- Do not confuse runtime handles with `GCHandle` (GC pinning/normal handles). `GCHandle` controls GC lifetime/pinning; runtime handles identify metadata/code.

For Native AOT and trimming, APIs that enumerate or resolve arbitrary metadata may require preserved metadata. Prefer compile-time-generated accessors and delegates where possible.

## Attributes and source generation

Attributes are passive metadata unless code inspects them. Discovery patterns such as "scan all types for `[MyPlugin]`" are reflection-heavy and trimming-hostile:

- `Assembly.GetTypes()` can fail or omit types under trimming/AOT unless the assembly/types are rooted.
- `GetCustomAttributes` instantiates attribute objects; a throwing or expensive attribute constructor can break discovery.
- Attribute order is not a stable API; use explicit priority/order values if needed.
- Generic attribute support, attribute target restrictions, and `AttributeUsage` semantics are language/compiler features; verify compatibility with the target TFMs.

A source generator can read attributes at compile time via Roslyn's semantic model and emit registration code, avoiding runtime scanning. Use reflection only for scenarios that are genuinely dynamic (plugins loaded after build, user-defined types in scripts, etc.), and annotate those code paths for trimming/AOT. See `csharp-source-generators`.

## Reflection versus source generation

| Criterion | Reflection | Expression trees / emit | Source generation |
|---|---|---|---|
| Compile-time safety | Low | Low–medium | High |
| Startup cost | Lookup/bind cost; often cached | Parse + compile/emit | Build-time only |
| Invocation throughput | Slowest unless converted to delegate | Near-normal after compile | Native generated code |
| Trimming/Native AOT | Requires annotations/preservation | Limited (emit unavailable under AOT) | Best |
| Flexibility for runtime-only types | High | High | Low |
| Debuggability | Hard | Hard | Generally good (generated files visible) |

Choose a hybrid when appropriate: source-generate common cases, keep a reflection fallback for unanticipated types/plugins, and make the fallback explicit in diagnostics and trimming annotations.

## Trimming and Native AOT compatibility

Trimming removes unused metadata/code. Reflection can break because a member used only via string name looks unused to the trimmer. Standard annotations:

- `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicMethods)]` on parameters/fields that flow into reflection.
- `[RequiresUnreferencedCode("...")]` and `[RequiresDynamicCode("...")]` on APIs that inherently need reflection/emit metadata; callers receive warnings (IL2026/IL3050-style diagnostics) and can decide how to handle them.
- `[UnconditionalSuppressMessage]` only with a clear justification and tests.
- Source-generated serializers/accessors (for example `System.Text.Json` source generation, `LibraryImport`, `LoggerMessage`, `GeneratedRegex`) for common hot paths.

Avoid `Type.GetType("Name")` with ambiguous assembly names; it searches only the calling assembly and core library unless the name is assembly-qualified. Prefer `typeof(T)` or `Type.GetType("Namespace.Type, AssemblyName")`, and ensure the assembly is referenced/preserved.

Native AOT has no JIT at runtime: `Reflection.Emit` and `DynamicMethod` are unavailable, `MakeGenericType`/`MakeGenericMethod` are restricted to statically analyzable shapes, and arbitrary metadata access is limited. Test both trimmed and AOT publish profiles if supported. A reflection-based library that works on JIT can fail at AOT publish time or first use.

## Version and implementation notes

- Modern .NET unifies the runtime type system across platforms, but reflection behavior around collectible assemblies, generic sharing, and metadata ordering remains implementation detail.
- `MethodInfo.CreateDelegate<T>()` and `UnsafeAccessorAttribute` require modern .NET (.NET 5+/ .NET 8+ respectively); `AssemblyBuilder.Save` semantics differ between .NET Framework and .NET Core/.NET 5–8, and `PersistedAssemblyBuilder` arrives in .NET 9.
- Trimming/AOT attributes and warnings evolve with SDK/runtime versions. Treat analyzer and trimmer warnings as version-specific compatibility evidence and test with the target publish settings.
- `MethodInfo.Invoke` exception wrapping and argument conversion details can change; don't depend on internal binder behavior.

## Common mistakes

- Calling `GetMethod`/`GetProperty` by string on every request instead of caching metadata or delegates.
- Using `MethodInfo.Invoke` in a measured hot path after opting into reflection.
- Assuming `GetCustomAttributes` is cheap or side-effect-free; prefer `CustomAttributeData` for discovery.
- Using `Assembly.GetTypes`/`GetTypes` scanning under trimming/AOT without rooting metadata.
- Relying on reflection member order or non-deterministic discovery order.
- Forgetting `GetMethod` overload ambiguity and swallowing `AmbiguousMatchException`.
- Using `CreateDelegate` with a signature that does not exactly match (variance does not apply to all parameter positions; value-type/ref parameters must match).
- Treating reflection handles as GC handles or returning native function pointers without respecting code lifetime/ABI.
- Suppressing trim warnings globally without testing the affected paths.

## Validation checklist

- Confirm behavior under trim/AOT publish profiles when reflection is used; inspect warnings.
- Benchmark invocation costs using cached delegates versus direct calls and `Invoke`.
- Test attribute discovery with inherited/allow-multiple cases and deterministic ordering.
- Validate generic type/method construction for open, closed, constraint-violating, and value-type arguments.
- Verify `UnsafeAccessor`/function-pointer paths on every target architecture and runtime version.

## References

- Microsoft Learn — Reflection overview: <https://learn.microsoft.com/dotnet/fundamentals/reflection/reflection>
- Microsoft Learn — Trimming and reflection warnings: <https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options>
- Microsoft Learn — Native AOT reflection/dynamic code limitations: <https://learn.microsoft.com/dotnet/core/deploying/native-aot/>
- Microsoft Learn — `UnsafeAccessorAttribute`: <https://learn.microsoft.com/dotnet/api/system.runtime.compilerservices.unsafeaccessorattribute>
- Microsoft Learn — `System.Reflection.Metadata`: <https://learn.microsoft.com/dotnet/api/system.reflection.metadata>
- `MetadataLoadContext`: <https://learn.microsoft.com/dotnet/api/system.reflection.metadataloadcontext>
