# KISS in C# — Keep It Simple

KISS means choosing the simplest design that satisfies the actual requirements and remains easy to change safely. Simplicity is about comprehension and confidence, not line count.

## Signals of unnecessary complexity

- Deeply nested `if`/`try` blocks that require tracing multiple paths to understand one outcome.
- Multiple generic wrappers, factories or builder layers around a straightforward operation.
- Events/delegates with no independent consumers.
- Clever LINQ chains or recursive expressions that require a mental model of deferred execution to read.
- Configuration knobs that have only ever had one value.
- Async wrappers around synchronous in-memory logic.

## Refactoring techniques

### 1. Guard clauses and explicit control flow
```csharp
// Harder to scan
public static string? Normalize(string? input)
{
    if (input != null)
    {
        var trimmed = input.Trim();
        if (trimmed.Length > 0)
        {
            return trimmed.ToLowerInvariant();
        }
        else
        {
            return null;
        }
    }
    else
    {
        return null;
    }
}

// Clear guard clauses
public static string? Normalize(string? input)
{
    if (string.IsNullOrWhiteSpace(input)) return null;
    return input.Trim().ToLowerInvariant();
}
```

### 2. Named intermediates
```csharp
var isEligible = user.IsActive && !user.IsLocked && order.Total >= minimumOrder;
if (!isEligible) return Results.BadRequest();
```

### 3. Remove unneeded abstraction
If `IOrderService` has one implementation, no alternate lifetime or test seam need, and consumers only call it internally, a concrete `OrderService` may be simpler. Add an interface when a boundary, alternate implementation or test requirement justifies it.

### 4. Prefer language features that reduce ceremony only when target version supports them
Use pattern matching or collection expressions if the project's language version allows and the result is clearer, not just shorter.

## When not to apply KISS excessively

KISS can be misinterpreted as "avoid all structure". Boundaries that encode real requirements (validation before persistence, cancellation propagation, disposal, explicit transaction retries) must remain even if the code is shorter without them. Simplicity does not justify unsafe concurrency or silent error swallowing.

## Common mistakes

- Creating "simplification" that hides essential error handling or log context.
- Collapsing meaningful domain methods into one multipurpose `Process` method.
- Replacing clear `for`/`foreach` loops with dense LINQ just to reduce lines.
- Removing tests/fixtures that make failure modes explicit.
- Ignoring framework conventions in an attempt to be minimal.

## Workflow

1. Read the entire method and write down its contract in one sentence.
2. Identify the main happy path and make it read top to bottom using guards.
3. Extract meaningful intermediate values for complicated expressions.
4. Delete dead branches and unused abstractions with tests guarding behaviour.
5. Use code intelligence to check callers/references before changing signatures.

## Validation checklist

- A new team member can explain the method after one read.
- Nesting is shallow and branches are explicit.
- Abstractions each hide a real detail or isolate a real boundary.
- Behaviour is unchanged and covered by tests.
