# C# Testing Strategy

Tests protect behaviour and make change safe. Focus on observable outcomes and contracts, not private implementation details. Match the framework already in the repository (for example xUnit) and existing conventions before adding packages.

## Test types and when to use them

- **Unit tests:** fast, isolated, deterministic; cover domain logic, calculations, validators, state transitions and edge cases. Use real small objects where possible.
- **Integration tests:** verify adapters/frameworks together (database, HTTP, DI wiring, file system). Use realistic local infrastructure (in-memory SQLite, TestServer/WebApplicationFactory, temp directories) with explicit cleanup.
- **End-to-end tests:** verify critical user flows across processes/compiled artifacts when risk justifies cost. Keep few and stable.

Don't mock everything. Integration tests catch wiring bugs unit tests miss; unit tests give fast precise feedback.

## Behaviour-focused naming and structure

Use names that state scenario and outcome:
```csharp
[Fact]
public void Calculate_WhenCartIsEmpty_ReturnsZero()
[Theory]
[InlineData(0, 0)]
[InlineData(2, 10)]
public void Discount_AppliesTierRate(int quantity, decimal expectedRate)
```
Arrange-Act-Assert (or Given-When-Then) clear sections. Assert meaningful results and side effects; avoid asserting private fields.

## Isolation and determinism

Each test owns its inputs/temp resources and cleans up. No dependence on execution order, culture, timezone, random seed or wall-clock time. Inject `TimeProvider`/`IClock`, pass explicit `Random` seeds or use deterministic data, and set culture explicitly when formatting matters. Avoid `Thread.Sleep`; use controllable promises/`TaskCompletionSource`, fake clocks or bounded waits. Disable test parallelisation only for genuinely shared external resources, not to paper over shared static state.

## Fixtures and helpers

Use xUnit `IClassFixture<T>`/`ICollectionFixture<T>` for expensive shared setup with immutable/shared-safe state; create fresh disposable fixtures per test when tests mutate resources. Avoid hidden global setup that makes tests hard to run individually. Build values with clear object mothers/factory methods; don't over-generalise fixtures to the point tests hide their data.

## Parameterised tests

Use `[Theory]` with `[InlineData]`, `[MemberData]` or custom data attributes for table-driven edge cases (null, empty, boundaries, invalid values). Include representative invalid and boundary inputs, not just happy path. Keep display names readable when data is complex.

## Mocking and test doubles

- Prefer **real implementations** when cheap and deterministic (collections, value objects, pure calculators, in-memory fakes you control).
- Use **fakes/stubs** for dependencies with simple answers (`FakeClock`, `InMemoryRepository`).
- Use mocking libraries when verifying interactions at an external boundary (e.g., "email was sent once with these args") or simulating complex interfaces; mocks of your own internal interfaces often make tests brittle to refactoring.
- Assert state/outcome over interaction verification where possible. Don't assert every call; over-specified mocks break on harmless internal changes.
- Avoid mocking `HttpClient` directly; use a fake `HttpMessageHandler` or inject an abstraction; avoid mocking static APIs.

## Dependency injection in tests

Construct the subject directly with fakes. Use DI container/host only for integration tests; validate registrations (`ValidateOnBuild`/`ValidateScopes`) in a dedicated test to catch captive/missing dependencies.

## Async, errors and resources

Await all tasks; assert `await Assert.ThrowsAsync<...>` (or exception constraints), cancellation via `OperationCanceledException` with a canceled token/timeout, and disposal. Test exceptions at boundaries and confirm no partial state corruption. Avoid `async void` tests. Use `CancellationTokenSource` with timeout to prevent hanging tests and confirm cancellation propagation.

## Regression and boundaries

For every bug fix, add a test that fails before and passes after. Test:
- Empty/single/many, null/empty/whitespace where allowed, min/max/overflow, negative/zero, duplicates, ordering/culture/invariance.
- Boundary transitions and invalid state rejection near invariants.
- Concurrency/contention where applicable using deterministic coordination primitives.

## Coverage and test quality

Coverage highlights untested code but is not a goal by itself; high coverage with weak assertions is misleading. Review uncovered branches and mutation-style thinking ("would this test fail if logic flips?"). Avoid brittle snapshot/private reflection tests. Delete obsolete tests when behaviour intentionally removed, and keep suites fast enough to run on every change.

## Validation checklist

- Tests describe behaviour and fail for the right reason.
- No sleeps/order dependence/shared mutable state.
- Fakes are simple; mocks used at real boundaries only.
- Edge cases, errors, cancellation and resources are covered.
- New regression test accompanies each bug fix.
