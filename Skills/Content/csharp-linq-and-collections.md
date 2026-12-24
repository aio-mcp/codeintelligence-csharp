# LINQ & Collection Selection

Choose collections for the operation you perform most, and use LINQ when it makes intent clearer. Understand deferred execution and allocation costs before optimising.

## Collection internals

For implementation-level details—`List<T>` growth/locality, `Dictionary`/`HashSet` hashing and chaining/resizing, immutable/frozen/concurrent collection trade-offs, cache-friendly struct layouts, custom collection invariants and benchmarking methodology—see `csharp-collections-internals`. Use this skill to choose the right abstraction first, then consult internals when measurements show collection cost is material.

## Choosing a collection

| Need | Prefer | Notes |
|---|---|---|
| Ordered, indexable, grows | `List<T>` | Default general-purpose; pre-size when capacity known. |
| Fast membership by exact value | `HashSet<T>` | O(1) average lookup; provide comparer when needed. |
| Key lookup | `Dictionary<TKey,TValue>` | O(1) average; consider `TryGetValue`, `StringComparer.Ordinal`/`OrdinalIgnoreCase`. |
| Fixed size | `T[]` | Compact; expose as `IReadOnlyList<T>`/`ReadOnlySpan<T>` in APIs. |
| Queue/stack semantics | `Queue<T>` / `Stack<T>` | Avoid using `List<T>` with `RemoveAt(0)` (O(n)). |
| Immutable sharing | `ImmutableArray<T>`/`ImmutableList`/`FrozenDictionary` | Good for cached/read-mostly data and safe publication. |
| Concurrent access | `ConcurrentDictionary`, `ConcurrentQueue`, `Immutable*` | See `csharp-concurrency`; not a free upgrade for arbitrary code. |

Avoid `ArrayList`/non-generic collections; avoid `List<T>.Contains` in hot loops when a set is needed.

## LINQ: clarity and execution model

LINQ queries are deferred: they execute when enumerated. Calling `Count()`, `Any()`, `First()` or `foreach` re-enumerates if the source is lazy/deferred. Materialise once when reused:

```csharp
var active = users.Where(u => u.IsActive).ToList(); // execute once
if (active.Count > 0) { /* ... */ }
```

Use `Any()` instead of `Count() > 0` for existence checks. Prefer `FirstOrDefault`/`SingleOrDefault` with clear intent; `Single` encodes “exactly one” invariant.

## Performance implications

- LINQ allocates iterators/delegates/closures; often fine, but noticeable in hot loops or high-throughput paths. Measure before replacing clear LINQ.
- `.Select(...).ToList()` allocates both enumerator and list; pre-size list if count known or fill directly.
- Repeated `.Where().OrderBy().First()` can sort entire sequences unnecessarily; use `MinBy`/`MaxBy` or a single pass when appropriate.
- `OrderBy` allocates and sorts; `SortedDictionary`/sorted insertion may fit ordered streaming.
- `GroupBy`/`ToLookup` allocate grouping structures; for simple existence/aggregation use loops or hash maps.
- Avoid multiple enumeration of expensive `IEnumerable<T>` (database queries, file streams) by materialising once or composing before execution.
- Use `AsSpan`/`CollectionsMarshal` only when measured and appropriate; never mutate collections while enumerating.

## Common pitfalls

- Returning deferred `IEnumerable<T>` backed by disposed resources (`using var reader; return items.Where(...)`) — materialise or keep lifetime clear.
- Capturing mutable loop variables incorrectly in closures; C# foreach captures per-iteration, but `for` index capture still requires local copy.
- Using `string.Join`/`Concat` in loops causing allocations; use `StringBuilder` for large dynamic text.
- Sorting with a comparator inconsistent with equality; ensure deterministic ordering when tests/output depend on it.
- Comparing strings with culture-sensitive default when identifiers/keys need ordinal semantics; be explicit (`StringComparison.Ordinal`, comparer).

## Workflow for optimising

1. Confirm path is hot via profiling/benchmark (`csharp-performance`).
2. Measure allocations/throughput with representative data.
3. Try one alternative (pre-sized `List`, `HashSet`, loop, `Span`) and benchmark.
4. Keep LINQ when it is readable and cost is acceptable.

## Validation

- Collection choice matches dominant operations and memory constraints.
- Deferred enumerables are not accidentally enumerated multiple times or outliving resources.
- Any LINQ rewrite has measured benefit or clear allocation/response requirement.
- Tests cover ordering/determinism and empty/single/large inputs.
