# Kestrel Response Writers & Pooled Buffers

Kestrel's response path is asynchronous and memory-pooled. `HttpResponse.BodyWriter` exposes the response body as a `System.IO.Pipelines.PipeWriter` (and therefore an `IBufferWriter<byte>`), letting you write UTF-8/JSON/binary data directly into Kestrel's pooled buffers without intermediate `byte[]`, `MemoryStream` or `string` copies. Use it for custom/high-throughput responses and streaming; use framework results (`Results.Json`, `Results.File`, typed results) for ordinary endpoints unless you need direct control.

Related skills: `csharp-kestrel-backends` for hosting/middleware/production Kestrel, `csharp-memory-management` for spans/pooling, `csharp-gc-internals` for allocation/LOH behavior, `csharp-async-internals` for async scheduling and cancellation, and `csharp-benchmarking` for measurement.

## Response abstractions: Stream, PipeWriter, and the body feature

`HttpResponse` exposes:

- `Response.Body`: a `Stream` view (useful for legacy/Stream-only serializers and `SendFile`-style APIs).
- `Response.BodyWriter`: a `PipeWriter` over the response body. `PipeWriter` implements `IBufferWriter<byte>` and provides `GetSpan`/`GetMemory`, `Advance`, `FlushAsync`, `WriteAsync`, `UnflushedBytes`, `Complete` and stream adaptation.
- `IHttpResponseBodyFeature` (`HttpContext.Features.Get<IHttpResponseBodyFeature>()`): the underlying feature with `Stream`, `Writer`, `StartAsync`, `SendFileAsync`, `CompleteAsync` and `DisableBuffering`. ASP.NET Core servers and middleware can wrap/replace this feature (response compression, buffering, testing hosts).

Rules:

- Choose **one** body abstraction per response. Mixing `Response.Body` and `Response.BodyWriter` (or `JsonSerializer.SerializeAsync(Response.Body, ...)` and direct `BodyWriter` writes) works through adapters but is easy to double-buffer/mis-order; don't do it.
- `Response.BodyWriter` is backed by the server's response pipe (pooled), not a fresh `byte[]` per write. Middleware (compression, buffering) may wrap the feature; verify streaming/flush behavior through your real pipeline and proxies.
- `HttpResponse` is not thread-safe. Never write to the same response/writer from multiple tasks concurrently.
- Set status code, content type and headers **before** calling `StartAsync`/first flush. Once headers are sent (`Response.HasStarted`), they cannot be changed.
- Let the server complete the response when the pipeline finishes; do **not** call `Complete`/`CompleteAsync` on `Response.BodyWriter` to finish an HTTP response (that is for owner-level pipe completion, not normal endpoint completion).

## Write protocol: StartAsync, GetSpan, Advance, FlushAsync

The low-level response write sequence is:

1. Prepare status/headers (e.g., `ContentType`). Set `ContentLength` only if you know the **exact** number of bytes you will write; if unknown, omit it and let HTTP/1.1 chunking or HTTP/2 framing handle length.
2. `await response.StartAsync(cancellationToken)` before obtaining pooled memory. This runs `OnStarting` callbacks, freezes headers, and ensures buffer memory comes from Kestrel's internal pooled response pipe (not an external adapter buffer).
3. `writer.GetSpan(sizeHint)` / `writer.GetMemory(sizeHint)` obtains writable memory from the pooled pipe. `sizeHint` is the minimum desired size; the returned block may be larger. Never request an enormous `sizeHint` for a large payload—write bounded chunks.
4. Copy/write bytes, then call `writer.Advance(bytesWritten)` with the **exact** number of bytes written. You must request a new span/memory after `Advance`; previously acquired spans/memory are no longer valid and must not be retained across `Advance`, `FlushAsync`, or `await`.
5. `FlushResult result = await writer.FlushAsync(cancellationToken)`. Flushing makes buffered bytes available to Kestrel's transport and applies backpressure. Check `result.IsCanceled` (honor cancellation) and `result.IsCompleted` (transport/response no longer accepting data; stop producing).

```csharp
using System.IO.Pipelines;
using System.Text;

static async Task WriteTextAsync(HttpResponse response, string text, CancellationToken ct)
{
    byte[] bytes = Encoding.UTF8.GetBytes(text); // fine for a small one-off; see pooled/streaming below
    response.ContentType = "text/plain; charset=utf-8";
    response.ContentLength = bytes.Length;       // exact length known here
    await response.StartAsync(ct);

    PipeWriter writer = response.BodyWriter;
    Span<byte> destination = writer.GetSpan(bytes.Length);
    bytes.CopyTo(destination);
    writer.Advance(bytes.Length);

    FlushResult result = await writer.FlushAsync(ct);
    if (result.IsCanceled)
        ct.ThrowIfCancellationRequested();
}
```

For an ordinary small text response, `Results.Text(...)`/`Response.WriteAsync(...)` is simpler and already uses the response pipe. The low-level sequence becomes valuable when you have bytes/UTF-8/JSON/protocol framing to write without intermediate allocations or when streaming.

### Flush policy and backpressure

- `PipeWriter.GetSpan`/`Advance` only fill Kestrel's buffered response pipe. Data is not necessarily on the network until `FlushAsync` (or the server flushes at completion/buffer thresholds).
- **Flush less for throughput**: calling `FlushAsync` after every tiny write adds overhead. Serialize a JSON document into the writer and flush once at the end; for large downloads flush per bounded chunk (e.g., tens of KB, tuned by workload).
- **Flush per event for latency-sensitive streams** (SSE, NDJSON, AI token streams): each logical event should be flushed so the client receives it promptly, even though throughput per flush is lower.
- `await FlushAsync` applies **backpressure**. If the client/transport is slow, the task does not complete until buffered data drains; ignoring the returned `ValueTask`/not awaiting it lets producers outrun consumers and exhaust memory. Do not spawn concurrent writes/flushes against the same writer.
- Cancellation: pass `RequestAborted`/endpoint `CancellationToken` to `StartAsync`, `FlushAsync` and async body writes. If `FlushAsync` is canceled/returns `IsCanceled`, stop and let cancellation propagate; if `IsCompleted`, the client disconnected or response ended—stop producing.
- Never use synchronous flush/write on Kestrel response streams; Kestrel defaults to `AllowSynchronousIO=false` and sync I/O blocks thread-pool threads. `PipeWriter` APIs are async.

### `UnflushedBytes`

`PipeWriter` exposes `CanGetUnflushedBytes` and `UnflushedBytes` for observing bytes buffered but not yet sent to the transport. `UnflushedBytes` throws when unsupported (`CanGetUnflushedBytes` is false); custom writers, test hosts or adapting middleware may not implement it. Use it for diagnostics/batching decisions, always guarding with `CanGetUnflushedBytes`; don't rely on it being implemented by every `PipeWriter`.

## Pooled memory semantics and stale-data safety

Kestrel allocates response buffers from its memory pool (`IMemoryPool`/`MemoryPool<byte>`) and reuses segments. This avoids per-write heap allocations, but **pooled buffers are not zeroed between uses**. A `GetSpan`/`GetMemory` block can contain bytes from a previous response. Security and correctness rules:

- Call `Advance` with the exact number of bytes you wrote. Never do `Advance(span.Length)` after writing fewer bytes—that transmits stale bytes from prior responses/requests (potential information disclosure).
- If you intentionally pad/align a buffer, explicitly write zeros for the padding before advancing over it.
- Do not read from a span/memory you acquired beyond what you wrote; don't copy the whole returned buffer to the response.
- Once `Advance` is called (or the buffer is flushed), consider the span/memory dead. Don't keep `Span<byte>`, `Memory<byte>` or `PipeWriter` state beyond its owner' request; `Span<T>` can't cross `await` anyway, and `Memory<byte>` from a pooled buffer must not be held after flush/completion.
- Do not return Kestrel's response buffer memory to `ArrayPool` yourself; you don't own it. Only return arrays you rented from an `ArrayPool<T>`/`MemoryPool<T>` you own.
- Requesting very large `sizeHint` values can force large pooled segments (near/above the ~85 KB LOH threshold or pool maximum), causing GC pressure and fragmentation. Use bounded chunk sizes and stream large bodies; check custom pool `MaxBufferSize`.
- Memory pools in Kestrel/IIS/HTTP.sys are version-sensitive; modern .NET (notably .NET 10+) documents automatic eviction and `Microsoft.AspNetCore.MemoryPool` metrics, plus `IMemoryPoolFactory` for custom pools. Reuse/eviction behavior should be measured and monitored, not assumed constant across versions.

## Writing JSON directly with `Utf8JsonWriter`

`System.Text.Json` writes UTF-8 directly into an `IBufferWriter<byte>` via `Utf8JsonWriter`. Since `PipeWriter` implements `IBufferWriter<byte>`, a response can be serialized straight into Kestrel's pooled response pipe with no intermediate `byte[]`/`string`/`MemoryStream`:

```csharp
using System.IO.Pipelines;
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonSerializable(typeof(Order))]
[JsonSerializable(typeof(CreateOrderRequest))]
internal partial class AppJsonContext : JsonSerializerContext;

static async Task WriteOrderJsonAsync(HttpResponse response, Order order, CancellationToken ct)
{
    response.ContentType = "application/json; charset=utf-8";
    await response.StartAsync(ct); // freezes headers, uses Kestrel's pooled response pipe

    PipeWriter body = response.BodyWriter;
    using (var json = new Utf8JsonWriter(body))
    {
        JsonSerializer.Serialize(json, order, AppJsonContext.Default.Order);
        json.Flush(); // pushes JSON UTF-8 bytes into PipeWriter's buffer
    }

    // Utf8JsonWriter.Flush does NOT flush the underlying PipeWriter to the transport.
    FlushResult result = await body.FlushAsync(ct);
    if (result.IsCanceled)
        ct.ThrowIfCancellationRequested();
    if (result.IsCompleted)
        return;
}
```

Key points:

- **Two flushes are distinct**: `Utf8JsonWriter.Flush()` writes its buffered JSON bytes into the `IBufferWriter<byte>` (via `GetSpan`/`Advance`); `PipeWriter.FlushAsync(ct)` sends the response pipe's buffered bytes to Kestrel's transport. Forgetting `FlushAsync` leaves data buffered until completion/other flushes (or breaks streaming latency).
- `Utf8JsonWriter` is forward-only and not thread-safe. Do not share one instance across requests or parallel writers. Modern .NET supports `FlushAsync` and writer reset/reuse patterns (`Reset(...)`), but reuse must still be single-threaded and after a complete flush/reset; keep lifetime clear.
- `JsonSerializer.Serialize(Utf8JsonWriter, value, jsonTypeInfo/options)` uses cached metadata/options. Register `JsonSerializerContext` types and use source generation for trimming/Native AOT friendliness and lower startup cost; cache `JsonSerializerOptions` as a static singleton when options are used.
- `SkipValidation = true` on `JsonWriterOptions` skips internal state validation and is only for trusted, correctly formatted output; default validation prevents malformed JSON and structural errors. `Indented = true` is for debugging, not production hot paths. Default `Encoder` escapes HTML-sensitive characters; don't use `UnsafeRelaxedJsonEscaping` for untrusted content embedded in HTML or you risk script injection.
- For minimal APIs, prefer `Results.Json`/`TypedResults.Json` or returning objects with configured `ConfigureHttpJsonOptions`; they use framework JSON writing and source-gen metadata. Drop to `BodyWriter` + `Utf8JsonWriter` when you need streaming/partial JSON, custom framing (NDJSON/SSE), or direct control without intermediate allocations.

### NDJSON / multiple JSON documents

For NDJSON (`application/x-ndjson`), each record is a complete JSON value followed by a newline. Create a writer per document (or reset a single writer between flushed documents), serialize the item, write the newline into the loop, and flush per line or small batch. Use a bounded producer/backpressure (bounded `Channel<T>`/async enumerable) so slow clients cannot cause unbounded queued records. Do not build one giant `List<T>`/`byte[]` or use `JsonSerializer.SerializeToUtf8Bytes` per item when streaming—that allocates/GCs per record and copies into the response.

## `IBufferWriter<byte>`, `ArrayPool`, and custom pooled writers

When an API accepts an `IBufferWriter<byte>` (or you build a payload before sending), options differ:

- **`ArrayBufferWriter<byte>`**: simple heap-array-backed `IBufferWriter<byte>` with `GetSpan`/`Advance`, `WrittenSpan`, `Clear`/`ResetWrittenCount` (newer .NET). It grows by allocating/resizing arrays (`new T[]`/`Array.Resize`) and is **not** a pooled buffer implementation. Good for small, short-lived content or connecting a serializer API to a memory buffer; avoid it for large high-throughput response bodies—use `Response.BodyWriter` directly.
- **`Response.BodyWriter`**: the Kestrel pooled `PipeWriter`; do not wrap/serialize into an `ArrayBufferWriter`/`MemoryStream` and then copy into the response (double buffering + copies + LOH risk).
- **`ArrayPool<byte>.Shared`**: rent temporary arrays for app-owned operations, slice `AsSpan(0, length)`, and return in `finally` to the **same** pool. Rented arrays may be larger than requested and contain old data. Never use after return, never double-return, and don't hold a rented array beyond its ownership scope. For sensitive secrets, clear before returning (`Return(array, clearArray: true)`); otherwise decide explicitly whether clearing is required. Avoid pooling tiny arrays where pool bookkeeping costs more than allocation; pool large/transient buffers (but watch pool retention and LOH).
- **`MemoryPool<byte>.Shared` / `IMemoryOwner<byte>`**: rent a memory owner and dispose it in `finally`; ownership/lifetime is explicit and composable with `Memory<byte>`. `ArrayPool<byte>`/`IMemoryPoolFactory` are building blocks for custom pools; don't create a new memory pool per request.

A minimal pooled `IBufferWriter<byte>` for app-owned buffers (not a replacement for `Response.BodyWriter`):

```csharp
using System.Buffers;

public sealed class PooledBufferWriter : IBufferWriter<byte>, IDisposable
{
    private byte[] _buffer;
    private int _written;

    public PooledBufferWriter(int initialCapacity = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialCapacity);
        _buffer = ArrayPool<byte>.Shared.Rent(initialCapacity);
    }

    public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _written);

    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count > _buffer.Length - _written)
            throw new InvalidOperationException("Advance exceeds the available buffer.");
        _written += count;
    }

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        EnsureCapacity(sizeHint);
        return _buffer.AsMemory(_written);
    }

    public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

    private void EnsureCapacity(int sizeHint)
    {
        if (sizeHint < 1) sizeHint = 1;
        if (_buffer.Length - _written >= sizeHint) return;

        int newSize = Math.Max(_buffer.Length * 2, _written + sizeHint);
        byte[] next = ArrayPool<byte>.Shared.Rent(newSize);
        _buffer.AsSpan(0, _written).CopyTo(next);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = next;
    }

    public void Dispose()
    {
        byte[] buffer = _buffer;
        _buffer = Array.Empty<byte>();
        _written = 0;
        if (buffer.Length > 0)
            ArrayPool<byte>.Shared.Return(buffer);
    }
}
```

Use it with `using var buffer = new PooledBufferWriter(); JsonSerializer.Serialize(new Utf8JsonWriter(buffer), ...)` or any `IBufferWriter<byte>` API, then copy `WrittenSpan` or send it. Remember: `WrittenSpan` is valid only while the writer owns the buffer; after `Dispose` it is invalid, and `Dispose` must be called exactly once. Clear/return with `clearArray: true` if contents are sensitive. For response writes, skip this class and write directly to `Response.BodyWriter`.

## Streaming responses: SSE, chunks, and files

For long-lived streaming, disable buffering where supported, set headers before starting, write into `BodyWriter`, and flush at meaningful boundaries:

```csharp
app.MapGet("/events", async (HttpContext context, IEventSource events, CancellationToken ct) =>
{
    HttpResponse response = context.Response;
    response.ContentType = "text/event-stream; charset=utf-8";
    response.Headers.CacheControl = "no-cache";
    response.Headers["X-Accel-Buffering"] = "no"; // nginx hint; configure proxies appropriately
    context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
    await response.StartAsync(ct);

    PipeWriter writer = response.BodyWriter;
    await foreach (string item in events.ReadAllAsync(ct))
    {
        if (!await WriteSseDataAsync(writer, item, ct))
            break;
    }
});

static async ValueTask<bool> WriteSseDataAsync(PipeWriter writer, string data, CancellationToken ct)
{
    int maxBytes = Encoding.UTF8.GetMaxByteCount(data.Length);
    Span<byte> destination = writer.GetSpan(maxBytes + 16);
    int prefixLength = Encoding.UTF8.GetBytes("data: ", destination);
    int dataLength = Encoding.UTF8.GetBytes(data, destination[prefixLength..]);
    int total = prefixLength + dataLength;
    destination[total++] = (byte)'\n';
    destination[total++] = (byte)'\n';
    writer.Advance(total);

    FlushResult result = await writer.FlushAsync(ct);
    if (result.IsCanceled)
        ct.ThrowIfCancellationRequested();
    return !result.IsCompleted;
}
```

Streaming notes:

- `WriteSseDataAsync` writes `"data: ...\n\n"` into Kestrel's pooled buffer and flushes per event. For huge strings, avoid `GetMaxByteCount` sizing a huge buffer; write text as chunks or use a bounded UTF-8 encoder loop. This is illustrative for normal SSE payloads.
- Do not set `Connection: keep-alive` manually for HTTP/2/HTTP/3 (connection-specific headers are invalid/ignored); Kestrel manages framing. `Cache-Control: no-cache` and proxy buffering hints are separate concerns. Compression and buffering middleware/proxies can delay flushes; test the full chain and don't compress SSE if it harms latency.
- Check `HttpContext.RequestAborted` during long loops; bound concurrent streams; each streaming connection consumes transport/server resources.
- For large binary/file responses, prefer `Results.File`/`Results.Stream`/`IHttpResponseBodyFeature.SendFileAsync` (with range processing where applicable) over manually reading files into memory. If streaming manually, copy from async streams/pipeline reader in bounded chunks into `GetMemory`/`Advance`, flushing per chunk, and stop on `FlushResult.IsCompleted` or cancellation.

## Large-response copy loop and chunking

When copying an unknown/large `IAsyncEnumerable<ReadOnlyMemory<byte>>` through `PipeWriter`, respect both the incoming chunk size and the pooled buffer capacity; never assume `GetMemory(sizeHint)` returns exactly `sizeHint` or remains valid across writes:

```csharp
static async Task CopyChunksAsync(
    PipeWriter writer,
    IAsyncEnumerable<ReadOnlyMemory<byte>> chunks,
    CancellationToken ct)
{
    await foreach (ReadOnlyMemory<byte> chunk in chunks.WithCancellation(ct))
    {
        ReadOnlyMemory<byte> remaining = chunk;
        while (!remaining.IsEmpty)
        {
            Memory<byte> buffer = writer.GetMemory(Math.Min(remaining.Length, 16 * 1024));
            int bytesToCopy = Math.Min(remaining.Length, buffer.Length);
            remaining.Span[..bytesToCopy].CopyTo(buffer.Span);
            writer.Advance(bytesToCopy);
            remaining = remaining[bytesToCopy..];
        }

        FlushResult flush = await writer.FlushAsync(ct);
        if (flush.IsCanceled)
            ct.ThrowIfCancellationRequested();
        if (flush.IsCompleted)
            return;
    }
}
```

Chunk size choice (e.g., 4–64 KB) is workload-dependent: small enough to layer backpressure and avoid large allocations, large enough to amortize flushes/syscalls. Benchmark on your workload; request bounded `sizeHint` rather than the full remaining response size.

## Performance and measurement

- Default to high-level framework results for simple JSON/files; hand-rolled `BodyWriter` code is justified by measured needs (custom framing, streaming, large payloads, avoiding intermediate allocations). Even then, only optimize after profiling.
- Measure allocations (`[MemoryDiagnoser]`/`dotnet-counters`), GC Gen0/1/2 and LOH churn, throughput (requests/s, MB/s), latency percentiles (p50/p95/p99), and time-to-first-byte for streaming. Compare: framework `Results.Json`/`SerializeAsync` vs `Utf8JsonWriter` into `BodyWriter` vs buffered `byte[]`/`MemoryStream`; small vs large payloads; single vs chunked writes; compression on/off; HTTP/1.1 vs HTTP/2; TLS on/off.
- Use `dotnet-trace`/PerfView/CPU sampling plus Kestrel metrics (`kestrel.active_connections`, connection duration, memory pool metrics) to separate server/transport/GC cost. In-process microbenchmarks of serialization don't capture network backpressure; load-test the real app with realistic client behavior (keep-alive, concurrency, slow readers).
- Avoid double buffering (`SerializeToUtf8Bytes`/`MemoryStream.ToArray()` then `Body.WriteAsync`), per-request `JsonSerializerOptions`/`Utf8JsonWriter` setup traps, string concatenation/`Encoding.GetBytes(string)` allocating new arrays on hot paths, flushing every tiny write, or giant `GetMemory` requests. Use source-generated JSON, cached options, `GetSpan`/`Advance` directly, and flush at sensible batch/event boundaries.
- Check `Content-Length` correctness when set; accurate length lets HTTP/1.1 avoid chunked overhead, but a wrong length truncates/desynchronizes responses. If streaming/unknown length, omit it. Don't write a body for `HEAD`/204/304 statuses (framework results handle this; custom writers must respect it).

## Version and implementation notes

- `HttpResponse.BodyWriter`, `PipeWriter`/`IBufferWriter<byte>`, `IHttpResponseBodyFeature.DisableBuffering`, `Utf8JsonWriter(IBufferWriter<byte>)`, and JSON source generation exist on modern ASP.NET Core/.NET; exact APIs (e.g., `PipeWriter.FlushAsync`, `Utf8JsonWriter.FlushAsync`, `CanGetUnflushedBytes`/`UnflushedBytes`, `IBufferWriter` extensions) depend on target framework and package versions. Verify with the project TFM and tests.
- `PipeWriter.UnflushedBytes` is not supported by every writer implementation (`CanGetUnflushedBytes` can be false); test hosts/custom middleware may throw if called unconditionally.
- JSON source generation and `JsonSerializerOptions.TypeInfoResolverChain` are modern .NET features; Native AOT/trimming requires source-generated metadata and avoiding reflection-only serialization. ASP.NET Core framework support for JSON source generation in minimal APIs evolves by version—verify and test published output.
- `ArrayBufferWriter<T>` is array-backed, not pooled; `ArrayPool<T>`/`MemoryPool<T>` semantics (rented contents not zeroed, larger-than-requested arrays, pool retention) are stable but retention behavior/performance varies. Kestrel memory-pool automatic eviction and `Microsoft.AspNetCore.MemoryPool` metrics are recent (notably .NET 10+); `IMemoryPoolFactory`/custom pools have version-specific behavior.
- Kestrel-specific pooling/buffering may differ behind IIS/HTTP.sys/custom servers or when response compression/buffering middleware wraps the body feature. Test in the actual deployment topology.

## Common mistakes

- Forgetting `FlushAsync` on `Response.BodyWriter`/`PipeWriter`, or flushing the `Utf8JsonWriter` but not the underlying `PipeWriter`.
- Calling `FlushAsync` after every tiny write (throughput overhead) or never flushing a streaming response (clients see nothing until completion).
- Calling `Advance(span.Length)` or advancing more than written, leaking stale pooled bytes; writing padding without zeroing it.
- Using a `Span<byte>`/`Memory<byte>` after `Advance`/`FlushAsync`/`await`, or storing pooled memory in a field/long-lived cache.
- Writing via both `Response.Body` and `Response.BodyWriter` in the same response, or writing concurrently to the same `PipeWriter` (not thread-safe).
- Serializing to `byte[]`/`MemoryStream`/`ArrayBufferWriter` first and then copying into the response (double buffering/copies/LOH pressure).
- Ignoring `FlushResult.IsCanceled`/`IsCompleted` and the request cancellation token; not awaiting `FlushAsync` and letting unbounded producers grow memory.
- Calling `Complete`/`CompleteAsync` on the response `BodyWriter`, or mutating headers after `StartAsync`/first flush.
- Using `GetMemory` with enormous size hints, allocating huge pooled segments per response; or giving up pooled memory without clearing sensitive app-owned buffers.
- Calling `UnflushedBytes` without checking `CanGetUnflushedBytes`; assuming `ArrayPool` contents are zeroed or that returned arrays have exactly the requested length.
- Setting `ContentLength` to an estimate or wrong byte count; writing bodies for `HEAD`/204/304; forgetting `ContentType`/UTF-8 charset for JSON/text.
- Using `UnsafeRelaxedJsonEscaping` for untrusted HTML-embedded JSON or treating pooled buffers as initialized/secure.

## Validation checklist

- Exact response bytes/length verified, including empty/tail/large/multi-chunk payloads and streaming flush behavior.
- Every acquire→write→`Advance(exactCount)`→`FlushAsync` sequence is single-writer, checks cancellation/completion, and never reuses memory after advance/flush.
- No intermediate `byte[]`/`MemoryStream`/`ArrayBufferWriter` copy on measured hot response paths; JSON source generation/options caching verified.
- Sensitive data cleared/returned appropriately in app-owned pools; stale pooled bytes cannot leak via over-advancing.
- Streaming endpoints work through the real server/proxy chain with `DisableBuffering`/headers/compression considered, and stop promptly on client disconnect/cancellation.
- Benchmarks/load tests record allocations, GC/LOH, throughput and p95/p99 latency; no claims without repeatable measurements.

## References

- Microsoft Learn — Request and response operations in ASP.NET Core: <https://learn.microsoft.com/aspnet/core/fundamentals/middleware/request-response>
- Microsoft Learn — Use HttpContext in ASP.NET Core: <https://learn.microsoft.com/aspnet/core/fundamentals/use-http-context>
- Microsoft Learn — ASP.NET Core best practices: <https://learn.microsoft.com/aspnet/core/fundamentals/best-practices>
- Microsoft Learn — Kestrel memory management: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/memory-management>
- Microsoft Learn — `System.IO.Pipelines.PipeWriter`: <https://learn.microsoft.com/dotnet/api/system.io.pipelines.pipewriter>
- Microsoft Learn — `Utf8JsonWriter`: <https://learn.microsoft.com/dotnet/api/system.text.json.utf8jsonwriter>
- .NET runtime — `PipeWriter` source: <https://github.com/dotnet/runtime/blob/main/src/libraries/System.IO.Pipelines/src/System/IO/Pipelines/PipeWriter.cs>
