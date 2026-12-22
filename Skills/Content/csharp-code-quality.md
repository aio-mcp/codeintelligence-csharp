# C# Code Quality & Maintainability

Code smells are prompts to investigate, not automatic commands to refactor. Optimise for comprehension, safe change and clear responsibility.

## Structural indicators

- **Large classes / god objects:** many unrelated public methods, fields spanning multiple domains, name includes `Manager`/`Service` with unrelated verbs. Investigate responsibilities and change reasons before splitting.
- **Long methods:** high nesting, multiple phases, mixed abstraction levels (validation + SQL + formatting). A coherent long method can be fine; extract phases with meaningful names when it improves comprehension.
- **Deep nesting / high cyclomatic or cognitive complexity:** many conditionals/loops in one method make paths hard to test. Use guard clauses, early returns, local functions or named policy methods; measure complexity only as a discussion aid.
- **Long parameter lists:** positional booleans, groups of related values. Introduce cohesive parameter object/options record when parameters travel together; avoid wrappers for 2–3 clear values.
- **Feature envy:** method heavily uses another type's data/behaviour; move behaviour closer to data owner.
- **Primitive obsession:** raw `string`/`int`/`Guid` for domain concepts (email, money, order id) allowing invalid mixes. Introduce small validated value types when they prevent real bugs.
- **Inappropriate inheritance:** deep hierarchies, `protected` state for subclasses, overrides throwing `NotSupportedException`; prefer composition.
- **Tight coupling / low cohesion:** class depends on many concretes/static APIs or methods touch different subsets of fields; split along real responsibility.
- **Duplication:** repeated rules/policies (see `csharp-dry`), not merely similar syntax.
- **Dead code / unnecessary abstractions:** unused options, interfaces with one implementation and no seam, unused members; verify references before deleting public/API surfaces.

## C#-specific smells

- Async methods calling `.Result`/`.Wait()`; `async void` outside events.
- Catching `Exception` and ignoring/logging only message; broad `#pragma` or nullable `!` spam.
- Service locator (`IServiceProvider.GetService`) inside business code.
- Static mutable state; hidden global configuration.
- Large service constructors with many dependencies and unrelated workflows.
- Over-engineered generic/repository layers around straightforward data access.
- Returning mutable collections/arrays from supposedly read-only models.
- Boolean flags controlling multiple modes (`Process(data, true, false, true)`).

## Investigation workflow using code intelligence

1. Search/read suspect symbols (`codeintelligence.symbol.search`/`read`) and inspect references/containers with `codeintelligence.symbol.context`.
2. Use `codeintelligence.csharp.diagnostics` to see compiler/analyzer signals, and `codeintelligence.csharp.project.inspect` for project/test layout.
3. Identify concrete pain: defect risk, hard-to-test logic, repeated change collisions, performance evidence—not just a metric threshold.
4. Choose the smallest refactor that addresses the pain (extract method/type, move behaviour, replace flag with explicit methods, add test seam).
5. Protect with tests, refactor incrementally, re-run tests/diagnostics.

## Refactoring patterns

- **Extract method/type** for a cohesive phase with meaningful name, not one-liners.
- **Replace boolean parameter** with two named methods or options object only if call sites gain clarity.
- **Move method** to data owner to reduce feature envy.
- **Introduce value object** when validation/equality rules repeat or invalid strings/ints cause bugs.
- **Replace inheritance with composition** for shared behaviour without substitutable contract.
- **Collapse needless wrapper** when abstraction adds no seam/variation.

## Validation

- Names and structure make intent obvious; a reader can find responsibilities quickly.
- Complexity is reduced where it mattered; no churn purely for metric thresholds.
- Tests cover extracted behaviour and error paths.
- Public API remains deliberate; dead code removal checked for consumers.
