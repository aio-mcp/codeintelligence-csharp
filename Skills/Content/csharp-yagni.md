# YAGNI in C# — You Aren't Gonna Need It

YAGNI means implement what the current requirements need, backed by real evidence. Speculative flexibility is often the most expensive form of complexity because it constrains future changes with unused abstractions.

## Why speculation hurts

- Generic extension points become public contracts you must maintain.
- Unused options/flags make behaviour harder to reason about and test.
- Abstracting before understanding real variants leads to wrong seams.
- Speculative layers add navigation cost and obscure stack traces.

## When extra design is justified

Introduce extensibility when you have concrete evidence:
- **Two real implementations** exist or a second is committed in the same release.
- An **external contract boundary** must be stable (plugin SDK, public package API, protocol).
- A **requirement forces substitution** (clock, filesystem, network, tenant policy) or makes testing impossible otherwise.
- Non-functional constraints (latency, deployment isolation, compliance) require an explicit boundary.

## Recognise YAGNI violations in C#

- Interfaces with one implementation and no boundary/mocking need; generic factories returning `T` where only one type exists.
- Options classes with settings never read; strategy pattern with one strategy.
- Event buses or pipeline middleware for a linear three-step process.
- `BaseAbstractFactoryProvider` hierarchies added "for future extensibility".
- Unused `CancellationToken`? (Common pitfall: if it's threaded through an async API, implement it—it is a current requirement for callers; do not remove a real contract.)
- Comments like "may be needed later" on unused code.

## C# examples

```csharp
// Speculative abstraction
public interface IEmailProviderFactory
{
    IEmailProvider Create(EmailProviderKind kind);
}
public enum EmailProviderKind { Smtp } // only one exists, no plan

// Simpler: current requirement is sending mail through configured SMTP
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct) => /* ... */;
}
```
Keep `IEmailSender` if it is a real boundary used by application services or tests; remove the factory/enum until there is a second sender.

## Refounding after deletion

Deleting speculative code requires checking:
- No public API consumers (`InternalsVisibleTo`, package consumers, DI registrations).
- No reflection/configuration references to type names.
- Tests that existed for the extensibility mechanism can be removed with it, while behaviour tests remain.

Use code intelligence to search symbols/references and project inspect to check package references and public surfaces. Remove in a focused commit with tests green.

## Balance with OCP and architecture

YAGNI does not forbid all design. A stable small interface at an external boundary can be prudent; an entire plugin framework for one internal calculation is speculative. Ask: "What concrete change would this make cheaper, and is that change actually likely in the current roadmap?" If you cannot answer with specifics, defer.

## Validation checklist

- Every abstraction has at least one real implementation and a documented reason.
- No unused options, factories, enums, events or flags remain.
- The code is easier to read with speculative layers removed.
- Existing behaviour and external contracts are preserved.
