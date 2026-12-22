# C# Project Structure & Organisation

Structure should make it obvious where code belongs and keep dependency direction clear. Prefer conventions consistently applied over elaborate folder taxonomies.

## Solution and project organisation by size

### Small solution (single deployable, few developers)
- One production project, one test project.
- Folder by feature or clear layers inside one project:
```text
src/MyApp/
  Features/Orders/ (OrderService.cs, OrderValidator.cs, OrderEndpoints.cs)
  Features/Invoices/
  Shared/ (small cross-cutting helpers)
tests/MyApp.Tests/
  Features/Orders/
```
Avoid premature multi-project splits; a single namespace/assembly keeps navigation fast.

### Medium solution
- Separate host/API, application/core and infrastructure/tests when boundaries are real.
```text
src/MyApp.Api/
src/MyApp.Application/ (use cases + ports)
src/MyApp.Domain/ (entities/value objects/policies)
src/MyApp.Infrastructure/ (EF Core, external clients, adapters)
tests/MyApp.Domain.Tests/
tests/MyApp.Application.Tests/
tests/MyApp.IntegrationTests/
```
- One test project per production project when tests are substantial; otherwise a focused test project can be split later.

### Larger / multi-team solution
- Organise around bounded contexts/modules and vertical slices; each module owns its projects/tests.
- Add shared building blocks only for proven cross-cutting infrastructure; avoid a giant `Common` domain dump.
- Enforce boundaries via project references, `internal`, analyzer rules or architecture tests.

## Namespaces and folders

- Folders should generally mirror namespaces (`MyApp.Orders.Validation`).
- Prefer feature/domain names (`Orders`, `Payments`, `Inventory`) over vague `Helpers`, `Managers`, `Services`, `Misc`.
- Do not mirror every technical type name in folders (`Interfaces/`, `Models/`, `DTOs/`) unless small and conventional; feature cohesion matters more.
- Avoid namespace depth without navigation value. Keep root namespace consistent with package/assembly identity.

## Class and file organisation

- One top-level public type per file matching the file name (small related private types may live alongside).
- Order members consistently: constructors, public members, internal/private helpers; keep related methods together.
- Use partial classes only for generated code or genuinely large generated/manual splits, not merely to avoid splitting responsibilities.
- Keep methods short enough to read, but don't split cohesive logic into dozens of trivial one-liners.

## Internal component boundaries and public API

Default to `internal` for implementation types; expose `public` only for assembly consumers. Use `InternalsVisibleTo` for tests only when necessary and document it. Namespace visibility should not be the only encapsulation mechanism in libraries; Package/assembly boundaries are stronger. Put contracts needed by consumers in dedicated namespaces/types and avoid leaking infrastructure types in public signatures.

## Shared libraries and reusable functionality

Create shared library only when:
- Multiple projects genuinely need the same stable abstraction, or
- It represents a domain/platform capability with clear ownership.
Avoid `Common`, `Shared` or `Utils` projects that absorb unrelated code and create coupling. Prefer small focused packages with clear versioning.

## Tests organisation

- Mirror production structure (`Orders/OrderServiceTests.cs`), or feature-folder tests alongside contracts.
- Name test projects `*.Tests` / `*.IntegrationTests`.
- Keep test helpers/fakes near the tests that use them; avoid giant shared test utility projects until duplication becomes painful.
- Don't place test projects in production solution folders shipped as libraries.

## Dependencies between projects

- Keep dependency graph acyclic; libraries should not reference hosts/tests.
- Package references belong in the project using them; avoid centralising all references in a shared props unless version management requires it.
- Use `Directory.Build.props`/`Directory.Packages.props` for consistent build settings and central package versions in larger solutions, not as a hidden dumping ground.

## Detection with code intelligence

Use `codeintelligence.csharp.project.inspect` to list projects, target frameworks, package/project references and test projects. Use `codeintelligence.symbol.search` with path filters to see where types live and whether namespaces/folders drift. Look for types with no dependents, cycles, or `Utils` folders with many unrelated using directives.

## Validation checklist

- A new contributor can guess where a feature's code lives.
- Project dependency graph is acyclic and follows intended boundaries.
- Public types are deliberate; internal implementation is not exposed.
- Test layout mirrors production structure.
- No empty/pass-through projects or catch-all common libraries.
