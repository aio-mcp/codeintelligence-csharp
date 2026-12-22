# SOLID in C#

SOLID is a set of diagnostic questions about change pressure, coupling and substitutability. Apply each principle only when it improves the design of real code.

## Single Responsibility Principle (SRP)

**Meaning:** A type or method should have one reason to change: one cohesive responsibility or actor.

**Why it matters:** Mixed responsibilities make tests brittle, force unrelated callers to depend on each other and spread one policy change across many files.

**Apply when:** one class mixes policy with I/O, formatting, persistence, validation and orchestration; or changes for different actors keep colliding in the same file.

**Do not apply when:** a class is small, cohesive and simply delegates without independent change reasons. Splitting a 40-line class into six interfaces can make the flow harder to follow.

**Anti-patterns:** `OrderService` that validates orders, writes SQL, sends email and formats invoices; "manager" classes with method names from unrelated domains; adding an interface per class without a role.

**Recognise:** class names containing `And`, many unrelated using directives, methods sharing only `this`, tests needing extensive setup for one small method.

```csharp
// Mixed responsibilities: policy + persistence + presentation
public sealed class InvoiceService
{
    public string CreateInvoice(Order order)
    {
        if (order.Lines.Count == 0) throw new InvalidOperationException();
        var total = order.Lines.Sum(l => l.Price * l.Quantity);
        File.WriteAllText($"invoices/{order.Id}.txt", $"Total: {total}");
        return $"Invoice {order.Id}: {total}";
    }
}

// Separated responsibilities; service orchestrates the use case
public sealed class InvoiceService(
    IInvoiceRepository repository,
    IInvoiceFormatter formatter)
{
    public Invoice Create(Order order)
    {
        var invoice = Invoice.From(order); // domain rules live with Invoice
        repository.Save(invoice);
        return invoice;
    }
}
```

**Refactor safely:** extract a policy method/type first, move collaborators behind focused contracts only where a real boundary exists, keep orchestration visible in one use-case class. Add tests around each extracted responsibility before changing callers.

**Validate:** each type name accurately describes its responsibility; tests focus on one concern; changing persistence or formatting does not require editing invoice calculations.

## Open/Closed Principle (OCP)

**Meaning:** Add new behaviour by adding code, not repeatedly editing a stable core with switch chains.

**Why it matters:** frequent edits to central switches cause merge conflicts and regressions.

**Apply when:** a stable abstraction exists and variants genuinely change independently (payment providers, export formats, rules). Add a new variant with tests.

**Do not apply when:** there are one or two fixed cases rooted in one business rule; a simple `switch` expression is clearer than a plugin interface.

**Anti-patterns:** reflection-driven plugin systems for three internal cases; abstractions guessed before variants exist; huge strategy hierarchies where a function delegate suffices.

```csharp
public interface IShippingCostRule
{
    bool AppliesTo(Order order);
    Money Calculate(Order order);
}

public sealed class ShippingCalculator(IEnumerable<IShippingCostRule> rules)
{
    public Money Calculate(Order order) =>
        rules.First(rule => rule.AppliesTo(order)).Calculate(order);
}
```

**Validate:** adding a new variant touches only its implementation and composition registration, not the dispatcher. If adding a variant touches five files, reassess whether the abstraction boundary is wrong.

## Liskov Substitution Principle (LSP)

**Meaning:** A subtype must honour the base contract: same invariants, preconditions (do not strengthen), postconditions (do not weaken) and no surprising exceptions.

**Apply when:** designing inheritance; prefer composition unless `is-a` is genuinely true and substitutable.

**Do not apply when:** types only share implementation convenience. Extract a shared helper or use composition instead of a base class.

**Anti-patterns:** `Square : Rectangle` mutating both dimensions; overrides throwing `NotSupportedException`; empty overrides; derived types returning null where base promises non-null.

```csharp
// Violation-prone inheritance
public class Bird { public virtual void Fly() { } }
public sealed class Penguin : Bird
{
    public override void Fly() => throw new NotSupportedException(); // contract broken
}

// Composition: capability is explicit
public interface IFlyingBird { void Fly(); }
public sealed class Eagle : IFlyingBird { public void Fly() { } }
```

**Recognise:** base contracts with comments like "overrides should ignore this"; type checks (`if (x is SpecialCase)`) inside base logic; runtime `NotSupportedException` in overrides.

**Validate:** write contract-style tests against the base interface and run them against every implementation. A correct subtype should not require callers to know its concrete type.

## Interface Segregation Principle (ISP)

**Meaning:** Clients should not depend on members they do not use. Prefer cohesive, role-based interfaces.

**Apply when:** consumers implement many throwaway members; test doubles are forced to implement large interfaces; one interface mixes read/write/admin concerns.

**Do not apply when:** the interface is small and all consumers use it; splitting it into single-method interfaces creates navigation noise without decoupling anything.

```csharp
public interface IOrderReader { Order? Get(Guid id); }
public interface IOrderWriter { void Save(Order order); }
```

**Validate:** test doubles implement only the members they need; a change to one role doesn't force recompilation or mocks in unrelated consumers.

## Dependency Inversion Principle (DIP)

**Meaning:** High-level policy should depend on abstractions that it owns or that represent a genuine boundary, not on low-level details. Concrete infrastructure wires at the composition root.

**Apply when:** domain/use-case code would otherwise depend on frameworks, databases, clock, filesystem or HTTP; tests need deterministic control of a boundary.

**Do not apply when:** the dependency is a stable in-process value/pure helper (e.g. `TimeProvider` is useful, an `IStringFormatter` wrapper around `string.Join` usually is not). Keep composition explicit; avoid a service locator.

```csharp
public interface IClock { DateTimeOffset UtcNow { get; } }

public sealed class OrderExpiry(IClock clock, IOrderRepository repository)
{
    public bool IsExpired(Order order) => order.ExpiresAt < clock.UtcNow;
}
// Composition root: builder.Services.AddSingleton<IClock, SystemClock>();
```

**Refactor across SOLID:** gather structure via code intelligence (find implementors/references/containers), make one behavioural seam at a time, run tests after each extraction, and inspect whether the resulting types have clearer names and fewer reasons to change.
