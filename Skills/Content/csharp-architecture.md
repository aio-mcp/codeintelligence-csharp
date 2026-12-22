# C# Software Architecture

Architecture exists to manage change and dependencies, not to impress with patterns. Choose the smallest structure that keeps business rules understandable and protects them from volatile infrastructure.

## Core questions

1. What are the stable business rules and what changes for external reasons (UI, database, filesystem, HTTP, framework)?
2. Which components own which data and decisions?
3. What dependency direction is required to keep policy independent of details?
4. What is the simplest boundary that lets teams work and deploy safely?

## Separation of concerns and layers

Layered organisation is useful when responsibilities differ in rate of change or technology:
- **Presentation/host** adapts external requests and formats responses.
- **Application/use cases** coordinate workflows and transactions.
- **Domain** holds business rules and invariants.
- **Infrastructure** implements persistence, messaging and external integrations.

For a small tool, a few folders inside one project may be enough. For medium applications, separate projects for domain/application/infrastructure/host make dependency direction enforceable. Do not create empty pass-through layers where every method only forwards to the next.

## Clean Architecture vs Hexagonal / Ports and Adapters

- **Clean Architecture** organises dependencies around entities/use cases with interfaces owned by inner layers. Useful for complex domain logic and long-lived systems with multiple delivery mechanisms.
- **Hexagonal (Ports and Adapters)** centres the application on ports (interfaces) and adapters (database, HTTP, CLI, queue). Useful when external integrations vary or tests need to drive the core through explicit boundaries.
- **Pragmatic modular monolith** (feature folders + a few project boundaries) often fits business applications better than heavy layering.

Trade-off: every boundary adds mapping and indirection. Adopt one only when it reduces coupling or enables a concrete testing/deployment need. Avoid mixing Clean and Hexagonal terminology without a clear consistent model.

## Dependency direction and boundaries

Dependencies should point toward stable policy, not volatile details:

```text
Host -> Application -> Domain
            ^
Infrastructure implements interfaces defined by Application/Domain
```

- Domain should not reference EF Core, ASP.NET, file paths or HTTP clients.
- Application can coordinate domain and define ports (`IOrderRepository`, `IEmailSender`, `IClock`).
- Infrastructure adapts concrete technology to those ports.
- Composition root in the host wires implementations.

Avoid circular project references; if two projects need each other, move shared contracts/domain concept to a lower project or split responsibilities. Use `dotnet list reference` / project metadata and `codeintelligence.csharp.project.inspect` to map references.

## Domain modelling

Model invariants where they can be enforced:
- Value objects (records or readonly structs) for identifiers/amounts with validation.
- Entities with identity and behaviour, not public setters for every field.
- Aggregates only when consistency boundaries matter; don't turn every table into an aggregate with repository/factory ceremony.

Do not prescribe DDD for CRUD-heavy systems. Use explicit domain methods for meaningful operations (`order.AddLine(...)`), avoid anemic models only if the complexity justifies them.

## Service and module boundaries

- Group by business capability/feature before technical layers where possible.
- Keep internal implementation types `internal`; expose only contracts needed across boundaries.
- Make package/assembly boundaries align with ownership and versioning. Splitting too finely increases dependency management overhead.

## Avoiding circular dependencies

Signals: projects/modules reference each other, shared "common" project holds domain logic, interfaces placed in infrastructure instead of consumer side, namespaces with cross-layer using directives.

Fixes: move interface to the consumer/policy side (dependency inversion), extract shared concepts to a lower-level domain/abstractions project, merge components that change together, or use events for one-way notifications when appropriate.

## Designing for extension without overengineering

Add extension points at proven variation axes: an interface with multiple implementations, a strategy delegate, or a plugin boundary. Avoid plugin frameworks, generic repositories or event buses until a concrete second use case exists.

## Detection and validation

Use code intelligence `codeintelligence.symbol.search` and `read` plus C# project inspection to inspect project references, public symbols and call structure. Look for cyclic references, domain projects referencing infrastructure packages, bloated shared projects and orchestration mixed with SQL/HTTP.

Validation:
- Dependency graph is acyclic and points inward.
- Core logic tests run without infrastructure.
- Each project has a clear name and owner.
- Boundaries reduce change cost; there are no pass-through layers with no purpose.
