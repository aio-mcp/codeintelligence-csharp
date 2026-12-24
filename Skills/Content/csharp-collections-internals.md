# Collections & Data Structure Internals

Choosing a collection is a data-structure decision. `List<T>`, `Dictionary<TKey,TValue>`, `HashSet<T>`, immutable/concurrent collections, and custom structures have different memory layouts, allocation patterns, hashing costs, and cache behaviour. `csharp-linq-and-collections` covers selection at the API level; this skill examines how common .NET collections work and how to reason about their performance and correctness.

Related skills: `csharp-gc-internals` for allocation/GC impact, `csharp-memory-management` for spans/pooling, `csharp-simd-intrinsics` for data-parallel processing, and `csharp-benchmarking` for measurement.

## `List<T>`: contiguous storage and amortized growth

`List<T>` wraps a `T[]` plus a count (`_size`). Important behaviors:

- Default `new List<T>()` uses an empty array; the first `Add` allocates a small default capacity (currently 4, implementation detail). `new List<T>(capacity)`/`EnsureCapacity(n)` pre-size when the count is known, avoiding growth allocations and copies.
- Growth doubles capacity (or grows to the requested minimum for `AddRange`/`InsertRange`), giving amortized O(1) `Add` at the end, while old arrays become garbage. Large `List<T>` growth can create LOH churn.
- Indexer access is O(1) with bounds checks. `RemoveAt` shifts subsequent elements O(n); `Remove` scans for equality O(n); removing from the front in a loop is O(n²). Use `Queue<T>`, `LinkedList<T>`, or a `Deque`/custom ring when front operations dominate.
- `Contains`/`IndexOf`/`Remove` use `EqualityComparer<T>.Default` (or custom comparer); they are linear searches. Membership tests in loops usually call for `HashSet<T>`/`Dictionary<TKey,TValue>`, though for very small N contiguous `List<T>` may beat hashing due to cache locality—measure.
- `List<T>.Enumerator` is a struct and direct `foreach` over `List<T>` avoids boxing. Casting to `IEnumerable<T>` boxes the enumerator. Mutation during enumeration increments a version and throws `InvalidOperationException`.
- `CollectionsMarshal.AsSpan(list)` (modern .NET) exposes the backing storage as a `Span<T>` for in-place manipulation when no mutation invalidates it; it bypasses version checks and can leave unused capacity visible, so respect the list's `Count` and invariants. `CollectionsMarshal` APIs are advanced/version-specific.

## `Dictionary<TKey,TValue>`: buckets, entries, hashing, and resizing

The current BCL implementation (an implementation detail that has changed and may change again) uses:

- A `buckets` array of int indices into an `entries` array; bucket count grows through a prime-size table to spread hashes.
- `Entry` structs containing hash code, next entry index (chaining), key, and value. Removed entries go on a free list for reuse; tombstones/free entries are handled by the implementation.
- Lookup: compute `comparer.GetHashCode(key) & 0x7FFFFFFF` (typical current implementation), pick a bucket, walk the chain comparing hash and key via the comparer. Average O(1); worst case O(n) under collisions.
- Resizing allocates larger bucket/entry arrays and rehashes/re-links entries; this is O(n) and creates garbage. Pre-size via capacity when the approximate count is known.
- Enumeration order is not guaranteed; do not depend on insertion order or hash order (it can change between runs/processes/resizes). `Dictionary` also does not guarantee stable order across removals.

Hash and key correctness rules:

- Override `Equals`/`GetHashCode` consistently, or provide an `IEqualityComparer<TKey>`; mutable keys whose hash/equality changes after insertion corrupt lookup/remove behavior.
- Hash codes for strings are randomized per process in modern .NET (a security mitigation). Never persist hash codes or expect deterministic ordering across processes.
- `HashCode.Combine`/`HashCode` struct helps implement good combined hashes for records/tuples and custom keys; `ValueTuple`/`record` generate structural equality/hash. Distribution quality matters: poor hashes create long chains/O(n²) behavior.
- Use `StringComparer.Ordinal`/`OrdinalIgnoreCase` explicitly for identifiers/keys; culture-sensitive default comparers are both slower and semantically risky for machine keys.

Fast lookup patterns:

```csharp
// Prefer TryGetValue: one lookup instead of two.
if (_cache.TryGetValue(key, out var value))
    return value;

// Collection expressions/initializers with capacity avoid resize churn.
var map = new Dictionary<string, int>(capacity: 1024, StringComparer.Ordinal);
```

`CollectionsMarshal.GetValueRefOrAddDefault`/`GetValueRefOrNullRef` (modern .NET, version-dependent) can avoid double lookup and value copies for hot paths, but refs must not be held across mutations that resize the dictionary and cannot be returned after the dictionary dies. `GetValueOrDefault` avoids exceptions on missing keys.

## `HashSet<T>`, ordered structures, immutable, frozen, and concurrent collections

- `HashSet<T>` uses a similar bucket/entry layout, supports set operations (`UnionWith`, `IntersectWith`, `ExceptWith`), has no value lookup; `TryGetValue` retrieves an existing equal instance in modern .NET. Pre-size if known.
- `SortedDictionary<TKey,TValue>` is a red-black tree: O(log n) lookup/insertion/deletion, sorted enumeration, node-per-entry allocations (cache-unfriendly). `SortedList<TKey,TValue>` uses sorted arrays: memory-efficient, binary-search lookup, but O(n) insertion/deletion shifts. `SortedSet<T>` is tree-based; `SortedList` is generally better for read-heavy static data.
- `ImmutableArray<T>` is a struct wrapping an array: very compact, O(1) index, immutable; beware `default(ImmutableArray<T>)` (`IsDefault` true) throws on use—always initialize (for example `ImmutableArray<T>.Empty` or `Create`). `ImmutableList<T>` is an AVL tree with O(log n) updates and many allocations per operation; `ImmutableDictionary`/`ImmutableHashSet` use hash tries; `ImmutableArray<T>.Builder`/other builders amortize batch construction.
- `FrozenDictionary<TKey,TValue>`/`FrozenSet<T>` (.NET 8+) are optimized read-only collections built once from a source collection, often with specialized lookup structures and better lookup throughput/memory than immutable dictionaries. They are not for frequent updates; build during startup/caching and treat as immutable. Benchmark build cost + lookup workload.
- `ConcurrentDictionary<TKey,TValue>` uses fine-grained locking/volatile reads and retry loops optimized for concurrent read/write. `GetOrAdd`/`AddOrUpdate` factory delegates may run multiple times under contention; they must be pure/idempotent or you need a lock/`Lazy<T>`/other coordination. Enumeration is a moment-in-time snapshot and not a lock; it can observe concurrent updates. Throughput under heavy contention is workload-dependent; `ConcurrentDictionary` is not automatically faster than a single-writer dictionary for read-mostly data.
- `ConcurrentQueue<T>` is a lock-free-ish segmented queue (segments linked as it grows); `ConcurrentStack<T>`/`ConcurrentBag<T>` have their own progress guarantees and allocation profiles; `ConcurrentBag<T>` prefers thread-local queues and steals work. `BlockingCollection<T>` adds blocking/bounded semantics over an `IProducerConsumerCollection<T>`; modern async pipelines often prefer `System.Threading.Channels`.
- Newer BCL additions such as `PriorityQueue<TElement,TPriority>` (.NET 6+), `OrderedDictionary<TKey,TValue>` (.NET 9+), and `Frozen*` (.NET 8+) cover additional patterns; verify target framework and inspect their memory/complexity trade-offs.

## Cache-friendly data structures and custom collections

Cache locality often dominates big-O differences for small/medium N:

- Arrays and `List<T>` of structs store data contiguously (no per-element object headers/pointers). Arrays of large mutable structs copy on assignment; `List<T>` indexer returns by value unless using `CollectionsMarshal`/ref APIs, so mutating `list[i].Field = x` on a struct is often a compile error or requires read-modify-write; consider class/ref access patterns.
- Structure of Arrays (SoA) separates fields into parallel arrays for vectorization and reduced bandwidth; Array of Structures (AoS) is natural for per-item access. `Span<T>`/`Memory<T>` expose contiguous slices without copying.
- Avoid `LinkedList<T>` in hot paths: each node is a separate heap object with pointers, poor locality, and allocation/GC cost; it is rarely the best choice when iteration or cache efficiency matters.
- `ArrayPool<T>` can eliminate repeated temporary array allocations but adds rent/return/clearing discipline; do not pool tiny arrays or hold pooled arrays past return. See `csharp-memory-management`.
- For small fixed N, a linear scan over a contiguous array can beat hashing due to cache/branch prediction; benchmark lookup distributions rather than assuming O(1) always wins.

A simple custom ring buffer shows the core invariants (circular index, count, clear slots on dequeue, grow by copying in logical order):

```csharp
public sealed class RingBuffer<T>
{
    private T[] _items = new T[4];
    private int _head;
    private int _count;

    public int Count => _count;

    public void Enqueue(T item)
    {
        if (_count == _items.Length) Grow();
        _items[(_head + _count) % _items.Length] = item;
        _count++;
    }

    public T Dequeue()
    {
        if (_count == 0) throw new InvalidOperationException("Buffer is empty.");
        int index = _head;
        T item = _items[index];
        _items[index] = default!; // do not retain references after dequeue
        _head = (_head + 1) % _items.Length;
        _count--;
        return item;
    }

    private void Grow()
    {
        var next = new T[_items.Length * 2];
        for (int i = 0; i < _count; i++)
            next[i] = _items[(_head + i) % _items.Length];
        _items = next;
        _head = 0;
    }
}
```

Custom collection checklist: define semantics (empty/remove behavior, duplicate handling, ordering, thread-safety), implement `IEnumerable<T>` with a `readonly struct` enumerator or at least avoid iterator allocation in hot paths, throw `InvalidOperationException` on version mismatch, clear removed slots, and test resizing/wrap-around/boundary cases. Do not implement `ICollection<T>`/`IList<T>` unless generic mutation semantics really fit; read-only interfaces (`IReadOnlyList<T>`, `IReadOnlyDictionary<TKey,TValue>`) expose intent.

## Performance investigation and comparison

Measure with real key/value types, sizes, load factors, hit ratios, and mutation patterns:

- `BenchmarkDotNet` with `[Params]` for collection size, `[MemoryDiagnoser]` for allocated bytes/GC, and multiple lookups per invocation where timer resolution requires it.
- Compare: `List<T>.Contains` vs `HashSet<T>.Contains` across N; `Dictionary` with `StringComparer.Ordinal` vs culture comparer; `Dictionary` vs `FrozenDictionary` for read-only hot lookups; array vs `List<T>` vs `ImmutableArray<T>` for iteration; `ConcurrentDictionary` vs lock-protected `Dictionary` under contention; `PriorityQueue` vs sorting once for batch workloads.
- Inspect allocations/GC counts; `IEnumerable<T>`/LINQ pipelines may allocate iterators/closures; `List<T>` `foreach` direct is allocation-free, while `foreach` over `IEnumerable<T>` can box an enumerator. `yield return` creates an iterator state machine.
- `Dictionary` resize/allocation churn is visible with `MemoryDiagnoser`; pre-sizing and reuse matter at scale. `ToArray`/`ToList` copy; materialize only when needed.

## Version and implementation notes

- Internal bucket/entry layout, growth factors, prime sizing, and hash mixing are implementation details of `System.Private.CoreLib`; inspect the source for the exact runtime version if investigating measured anomalies. Never encode layout/size assumptions in application code.
- `FrozenDictionary`/`FrozenSet` require .NET 8+; `PriorityQueue` .NET 6+; `OrderedDictionary<TKey,TValue>` .NET 9+; `CollectionsMarshal` APIs vary by version (.NET 5+); `TryGetNonEnumeratedCount` (.NET 6+) can help LINQ avoid buffering. Verify TFMs when multi-targeting.
- String hash randomization is a modern .NET security behavior; deterministic cross-process ordering/hashing is not guaranteed. `Dictionary` enumeration order is unspecified across versions/runs.
- `ConcurrentDictionary` factory execution counts and contention behavior are not a strict API guarantee; design for idempotence/purity.

## Common mistakes

- Using `List<T>.Contains`/`Remove` inside large loops instead of a set/dictionary.
- Double dictionary lookups (`ContainsKey` then indexer) instead of `TryGetValue`; mutating keys used in dictionaries/hash sets.
- Relying on dictionary/set enumeration order or string hash stability across processes.
- Pre-sizing nothing for large known collections (growth copies/LOH churn) or pre-sizing huge collections that are rarely filled.
- Using `default(ImmutableArray<T>)` without initialization; treating immutable collections as cheap for frequent single-item updates.
- Holding `CollectionsMarshal` refs/spans across mutations or using them to violate count/version invariants.
- Assuming `ConcurrentDictionary.GetOrAdd` calls the factory exactly once; assuming concurrent collections make multi-step operations atomic.
- Using `LinkedList<T>`/`SortedDictionary` for cache-sensitive hot loops without measurement.
- Forgetting to clear removed references in custom collections (memory retention) or allocating via `yield return` in hot paths.

## Validation checklist

- Match collection choice to dominant operations (index, lookup, ordered iteration, mutation, concurrency) and memory constraints.
- Benchmark realistic sizes/hit rates with `MemoryDiagnoser`; inspect allocations and scaling slope.
- Test equality/hash contracts for custom keys, including ever-growing/colliding hash distributions.
- Verify mutation, resize, wrap-around, and version-check behavior in custom collections; run concurrency tests if shared.
- Re-check performance after runtime upgrades; collection internals are tuned over time.

## References

- Microsoft Learn — Collections and data structures: <https://learn.microsoft.com/dotnet/standard/collections/>
- .NET runtime source — `Dictionary<TKey,TValue>`, `List<T>`, `HashSet<T>`: <https://github.com/dotnet/runtime/tree/main/src/libraries/System.Private.CoreLib/src/System/Collections/Generic>
- Microsoft Learn — `FrozenDictionary<TKey,TValue>`: <https://learn.microsoft.com/dotnet/api/system.collections.frozen.frozendictionary-2>
- Microsoft Learn — `CollectionsMarshal`: <https://learn.microsoft.com/dotnet/api/system.runtime.interopservices.collectionsmarshal>
- Microsoft Learn — `ConcurrentDictionary<TKey,TValue>`: <https://learn.microsoft.com/dotnet/api/system.collections.concurrent.concurrentdictionary-2>
- Microsoft Learn — `PriorityQueue<TElement,TPriority>`: <https://learn.microsoft.com/dotnet/api/system.collections.generic.priorityqueue-2>
