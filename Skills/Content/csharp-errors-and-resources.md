# C# Errors, Exceptions & Resource Management

Design error handling around boundaries and recovery. Resource ownership must be explicit and deterministic.

## Exception guidelines

- Throw exceptions for **exceptional/invariant-breaking** conditions, not ordinary expected outcomes (use `bool Try...`/result types for expected misses).
- Use meaningful .NET exception types (`ArgumentNullException`, `ArgumentOutOfRangeException`, `InvalidOperationException`, `IOException`, custom domain exceptions) with clear messages.
- Catch only exceptions you can handle meaningfully. Do not swallow exceptions to make tests/builds quiet.
- Preserve stack traces with `throw;`, not `throw ex;`. Wrap with `new Exception("context", ex)` only when adding useful context and documenting translation.
- Avoid exceptions for control flow in hot paths; validate upfront where checks are cheap.
- Never expose internal stack traces/secrets to untrusted callers; log details server-side and return safe error contracts.

```csharp
public async Task<Order> LoadAsync(Guid id, CancellationToken ct)
{
    try
    {
        return await _repository.GetAsync(id, ct)
            ?? throw new KeyNotFoundException($"Order '{id}' was not found.");
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
        throw; // preserve cancellation
    }
    catch (IOException ex)
    {
        throw new InvalidOperationException($"Failed to load order '{id}'.", ex);
    }
}
```

## `finally` vs `using`

- `using`/`await using` statements and declarations guarantee cleanup on all paths, including exceptions.
- Use `using var` for local ownership; dispose at end of scope.
- Do not manually dispose objects you do not own (e.g. injected services, returned stream from caller).
- Return disposables only with documented ownership; prefer returning concrete content or a type implementing `IAsyncDisposable`.

```csharp
await using var connection = new SqliteConnection(connectionString);
await connection.OpenAsync(ct);
await using var command = connection.CreateCommand();
// disposed in reverse order on scope exit
```

## Implementing IDisposable / IAsyncDisposable

Implement dispose pattern when your type owns unmanaged resources or managed disposables. For sealed classes with only managed disposables, simple `Dispose()` is enough. `IAsyncDisposable.DisposeAsync()` should be safe to call and release async resources. Follow standard pattern with `protected virtual void Dispose(bool disposing)` only when inheritance is designed.

Avoid holding disposable fields longer than necessary; avoid `HttpClient` per-request creation unless using factory (`IHttpClientFactory`) or static shared instance with proper handler lifetime.

## Error paths and cleanup

- Validate arguments before acquiring resources.
- If partially constructed object fails, ensure already acquired resources are disposed.
- In async code, use `try/finally`/`await using` rather than disposing after first `await` in a way that misses exceptions.
- Ensure retries do not leak connections/handles.

## Testing error paths

Assert exception type/message property where meaningful, verify cancellation behavior and verify resources are disposed (e.g., stream `CanRead == false` or fake flag). Test finally/using behavior with injected failure.

## Validation

- Every `catch` handles, adds meaningful context, or rethrows.
- Disposable resources are owned exactly once.
- Cancellation exceptions are not swallowed or wrapped incorrectly.
- Error contracts do not leak sensitive details.
