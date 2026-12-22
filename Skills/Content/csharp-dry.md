# DRY in C# — Don't Repeat Yourself

DRY means **every piece of knowledge has one authoritative representation**. It does not mean every repeated token or similar-looking method must be merged.

## What counts as genuine duplication

- The same business rule is encoded in multiple places and must change together (tax rates, validation constraints, retry policy).
- Identical orchestration/error handling repeated with only data differences.
- Repeated sign/format/parse conventions where divergence would be a bug.
- The same endpoint route, schema or configuration key hard-coded in many places.

## What is coincidental similarity

Two methods may both loop over a list or validate a string but represent different domains that should evolve independently. Merging them creates coupling: a change for one consumer can break the other. Prefer small duplication over a shared abstraction with boolean flags such as `Process(order, isLegacy: true, includeTax: false)`.

## Decision process

1. Identify whether copies encode the same **rule** or merely similar **shape**.
2. Ask: "Would these have to change together for the same reason?" If no, leave them separate.
3. Check how many real callers share the knowledge (rule of three is a useful smell, not a law).
4. Extract a cohesive helper/type with a domain name, not a vague `Utils` or `Common` class.
5. Keep the abstraction minimal; add parameters only when a real variation exists.

## C# examples

### Good: shared rule
```csharp
public static class PasswordRules
{
    public const int MinimumLength = 12;
    public static bool IsValid(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length >= MinimumLength;
}
// registration, change-password and admin reset all call PasswordRules.
```

### Risky abstraction hiding variation
```csharp
// Over-generalised helper: unrelated concepts fused behind flags
public static decimal Calculate(decimal amount, bool isTax, bool isDiscount, bool roundUp)
{
    var value = isDiscount ? amount * 0.9m : amount;
    if (isTax) value *= 1.2m;
    return roundUp ? Math.Ceiling(value) : value;
}
// Prefer separate named domain operations: ApplyVat(amount), ApplyMemberDiscount(amount).
```

### Shared validation vs duplicated reading
```csharp
// Duplication of parsing convention belongs in one reader
public static int ReadPort(ReadOnlySpan<char> text)
{
    if (!int.TryParse(text, out var port) || port is < 1 or > 65535)
        throw new FormatException("Port must be between 1 and 65535.");
    return port;
}
```

## Detecting duplication with code intelligence

- Search symbols for similar helper names (`Validate`, `Format`, `Build`, `Parse`) and read implementations for identical rules.
- Rename operations reveal references: if two pieces must change with one rename, they likely share knowledge.
- Inspect repeated literals/constants and configuration keys; centralise where inconsistency causes defects.

## Common mistakes

- Extracting a shared base class for services that share method boilerplate but not responsibility.
- Creating `Helpers`/`Utils` dumping grounds with weak names and many unrelated callers.
- Generic methods with many flags or callbacks to force unrelated cases into one path.
- Sharing mutable static state to avoid passing dependencies explicitly.
- Deduplicating test setup in a giant fixture that hides what each test requires; duplication in tests is often helpful for readability.

## How to refactor safely

1. Start with tests covering both call sites' behaviour.
2. Extract the shared rule into a named type/method with the narrowest API that covers both.
3. Migrate one caller, verify tests, then migrate the second.
4. Remove the old copies only after behaviour is proven identical.
5. Document intentional variation if copies remain.

## Validation

- One change to the shared rule updates all dependent call sites.
- Shared abstractions have cohesive names and few boolean switches.
- Call sites stay readable without jumping through layers.
- No `*Helper`, `*Utils` catch-all types accumulate unrelated policies.
