# Modern C# Language & Type Design

Use language features deliberately based on the project's `TargetFramework` and `LangVersion`. Newer syntax is valuable when it improves clarity, safety or performance—not as decoration.

## First check the project

Before recommending records with primary constructors, collection expressions, raw strings, `required`, `file` types or `field` keyword, inspect the project with `codeintelligence.csharp.project.inspect` (or csproj) for `TargetFramework(s)` and `LangVersion`. Use only syntax supported by the oldest target in a multi-targeted library.

## Nullable reference types

Enable `<Nullable>enable</Nullable>` and treat warnings as real design feedback. Annotate public contracts precisely:
- `string` = non-null contract; validate required inputs at boundaries.
- `string?` = null is valid and handled.
- Avoid `!` null-forgiving operator except at a proven external boundary; prefer explicit checks/`ArgumentNullException.ThrowIfNull`.
- Use `required` for mandatory init properties when supported, and `ArgumentNullException.ThrowIfNull` for constructor args.

Test both nullable and non-nullable paths at boundaries.

## Choosing record, struct or class

| Type | Use when | Avoid when |
|---|---|---|
| `record` / `record struct` | Immutable value-like data, value equality, concise contracts, DTOs/value objects without identity. | Identity-bearing mutable entities; large data graphs where equality copies/compares are costly. |
| `readonly struct` | Small (typically <= 16-24 bytes), short-lived value, no inheritance, value semantics; e.g. strongly typed ID, small coordinate/money-like type. | Large structs copied frequently; mutable structs; types with reference identity/behaviour. |
| `class` | Identity, encapsulation of mutable state, inheritance/polymorphism or lifecycle resources. | Pure immutable data where record equality is desired. |

`record struct` combines value type allocation avoidance with value equality; use `readonly record struct` unless mutability is required. Remember structs copy by value: avoid exposing mutable fields/properties, and implement equality/`GetHashCode` consistently when overridden.

## Generics and constraints

Use generics for genuine type-parametric APIs, not to avoid naming a concrete type. Constrain to communicate requirements (`where T : class`, `new()`, `IComparable<T>`), keep constraints minimal and prefer interfaces for behaviour. Avoid generic base classes that make stack traces/navigation difficult. For numeric generic math (if .NET 7+), use appropriate static abstract interface constraints only when supported.

## Interfaces and composition

Prefer composition over inheritance. Interfaces should describe cohesive roles; avoid creating an interface for every class. Use default interface methods sparingly (compatibility only) and keep contracts implementable by simple fakes. If two implementations share code, a helper/abstract base may be justified; if they only share method signatures, composition is safer.

## Extension methods

Add methods to types you don't own in a focused static class/namespace; keep them pure and discoverable. Avoid extension methods that hide expensive I/O or mutate surprising state. Ensure names don't conflict with future instance methods; use them to express domain operations (`ToDomain()`, `IsExpired()`).

## Pattern matching

Use pattern matching to make branching explicit and reduce casts:
```csharp
var label = shape switch
{
    Circle { Radius: > 0 } c => $"circle {c.Radius}",
    Rectangle { Width: var w, Height: var h } when w == h => "square",
    null => "none",
    _ => "other"
};
```
Avoid deeply nested recursive patterns that obscure evaluation order; prefer clear guards and named properties. Property patterns are for readable discrimination, not performative cleverness.

## Immutability and collection choices

Prefer immutability for sharing across threads and avoiding accidental mutation. Use `IReadOnlyList<T>`, `IReadOnlyDictionary<K,V>`, `ImmutableArray<T>`/`ImmutableDictionary` where appropriate. Do not expose mutable arrays as read-only; `ReadOnlySpan<T>` cannot be stored in async/fields.

## LINQ, exceptions, resource management

See `csharp-linq-and-collections`, `csharp-errors-and-resources`, `csharp-async` for dedicated guidance. In general, make nullability, error semantics and ownership explicit in every type you design.

## Common mistakes

- Using `record` for mutable entities with identity; using mutable `struct`.
- Adding `!` everywhere to silence nullable warnings.
- Creating marker interfaces for classes with one implementation.
- Using `init`/`required` on types consumed by older target framework/compiler.
- Returning `List<T>`/`T[]` from public APIs that should be read-only.
- Using newer syntax inside a multi-targeted library without `#if`/LangVersion guard.

## Validation

- `dotnet build` has no nullable warnings introduced by your change.
- Tests cover null/invalid inputs, equality semantics and collection ownership.
- Public API annotations communicate contracts accurately.
- Chosen syntax compiles for all target frameworks in the project.
