# Building Backends with Kestrel

Kestrel is the cross-platform, asynchronous HTTP server used by ASP.NET Core. A production backend is more than `app.MapGet`: it combines hosting, configuration, dependency injection, middleware order, endpoint contracts, validation, error handling, protocol/endpoint setup, limits, proxy/trust boundaries, observability, graceful shutdown, and testing. This skill covers the backend architecture and production concerns; for the response I/O pipeline itself see `csharp-kestrel-response-writers`.

Related skills: `csharp-kestrel-response-writers` for `PipeWriter`/pooled responses and streaming, `csharp-dependency-injection` and `csharp-di-internals` for request scopes/configuration, `csharp-async` and `csharp-async-internals` for non-blocking handlers and cancellation, `csharp-security` for defensive boundaries, and `csharp-benchmarking` for measurement.

## Hosting model and project shape

A modern ASP.NET Core app uses `WebApplication.CreateBuilder(args)` and a minimal hosting model:

- `builder.Configuration` supplies JSON, environment variables, command line and secret providers.
- `builder.Services` is the DI container builder; request-scoped services live per request.
- `builder.Logging` configures structured logging providers.
- `builder.WebHost.ConfigureKestrel(...)` configures listeners, TLS, protocols and limits.
- `builder.Build()` creates the app/pipeline; `app.Run()`/`RunAsync()` starts the host, Kestrel, hosted services and handles shutdown.

Kestrel is enabled by default by `WebApplication`/the ASP.NET Core host. You can self-host a `WebApplication` as a standalone backend, run it behind IIS (in-process or out-of-process), or place it behind a reverse proxy/ingress. Older `Startup`/generic-host patterns still work, but new services should prefer minimal hosting and explicit endpoint mapping. Frameworks (Minimal APIs, MVC controllers, Razor Pages, SignalR, gRPC) all share the same Kestrel transport, middleware pipeline and DI scopes.

```csharp
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<OrderOptions>(builder.Configuration.GetSection("Order"));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();
builder.Services.AddSingleton<IOrderService, OrderService>();
builder.Services.AddHealthChecks();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Prefer source-generated JSON metadata for startup, trimming and AOT friendliness.
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1024 * 1024; // 1 MB for this API
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
    options.ListenAnyIP(5000);
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/orders/{id:guid}", async (Guid id, IOrderRepository repo, CancellationToken ct) =>
{
    var order = await repo.FindAsync(id, ct);
    return order is null ? Results.NotFound() : Results.Ok(order);
});

app.MapPost("/orders", async (CreateOrderRequest request, IOrderService service, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.CustomerId))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["customerId"] = ["Required"]
        });
    }

    var created = await service.CreateAsync(request, ct);
    return Results.Created($"/orders/{created.Id}", created);
});

app.Run();
```

Keep endpoint handlers thin: bind/validate the request, call an application service, translate the outcome to an HTTP result. Business rules, persistence and retry policies belong in services, not in minimal-API lambdas.

## Registration, scopes, and request lifetime

- Register request-scoped dependencies (e.g., per-request DbContext/unit-of-work) as `Scoped`; singletons must be thread-safe and must not capture scoped services (`csharp-di-internals`).
- Minimal API parameters are resolved per request from DI; `HttpContext` and `CancellationToken` are request-scoped. The framework binds `CancellationToken` to `HttpContext.RequestAborted` when the parameter is present.
- `HttpContext` is **not thread-safe** and is only valid for the active request. Never store it in a field/static, capture it in background tasks, or access it after the request completes. Copy the data you need and run background work in hosted services with a new DI scope.
- Do not use `IServiceProvider` inside domain logic as a service locator; resolve dependencies in constructors or endpoint parameter injection.
- Configure options with validation at startup (`.Validate(...).ValidateOnStart()`) so bad configuration fails fast instead of on the first request.
- Use `IHttpClientFactory`/typed clients for outbound HTTP; do not construct/dispose a new `HttpClient` per request.

## Middleware pipeline and order

Middleware is an ordered, composable chain around endpoint execution. Order is behavior. A practical baseline order:

1. **Forwarded headers** (only when behind trusted proxies) / host filtering at the outer edge.
2. **Exception handler** (`UseExceptionHandler` + `AddProblemDetails`) so failures downstream become consistent responses; `UseDeveloperExceptionPage` only in Development.
3. **HSTS** and **HTTPS redirection** for edge HTTPS enforcement (behind TLS-terminating proxies, scheme restoration matters).
4. **Response compression** and other header/body-transforming middleware before endpoint execution (but evaluate compression trade-offs/streaming).
5. **Routing** (`UseRouting` where explicit) followed by **rate limiting**, **authentication**, **authorization** in that order so rate limits/identity are available to authorization and endpoints.
6. Application middleware (correlation IDs, auditing, custom request checks) and **endpoint execution** (`MapGet`/controllers).
7. **Status code pages** early enough to wrap components that return bare status codes; return JSON/ProblemDetails for APIs rather than HTML error pages.

Minimal hosting adds routing/endpoint middleware automatically when endpoints are mapped, and some middleware is ordered by the framework; still audit explicit `Use*` ordering. Rules that prevent subtle bugs:

- Call `await next(context)` exactly once; do not write a response body and then call `next` as if the request was unhandled.
- Short-circuit intentionally when rejecting a request (return without calling `next`); do not mutate a response another component already started.
- Use `context.Response.OnStarting(...)` for headers that must be set just before headers are sent. After the response has started (`Response.HasStarted`), status code and headers are effectively immutable. Note that `HttpResponse` does not buffer the whole body: the first write/flush finalizes headers.
- Do not use `async void` middleware/endpoint handlers; asynchronous exceptions must propagate through the returned `Task`.
- Propagate `RequestAborted` to I/O; distinguish client cancellation from server faults. A canceled request should not be logged as an unhandled 500 error.

```csharp
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Task.CompletedTask;
    });

    await next(context);
});
```

## Requests, validation, and errors

- Prefer immutable records/POCOs with explicit nullability for request/response DTOs; configure JSON once.
- Minimal APIs bind JSON bodies for complex parameters, but still treat binding errors, unsupported `Content-Type` and malformed JSON as client errors (400/415) and return consistent `ProblemDetails`.
- Validate at the API boundary and in domain invariants. Return `Results.ValidationProblem`/`TypedResults.ValidationProblem` with field keys; don't leak stack traces, SQL errors or internal exception messages.
- Set request size limits before reading the body (`KestrelServerOptions.Limits.MaxRequestBodySize`, or per-request `IHttpMaxRequestBodySizeFeature` before reading). For multipart/form endpoints, validate file sizes/counts/content types and stream to storage rather than buffering large files.
- `HttpRequest.ContentLength` is `null` when the header is absent (including chunked bodies); `null` does not mean zero. Use `Request.ContentLength > limit` checks carefully and rely on server/form limits as the enforcement point.
- Read request bodies asynchronously (`ReadFormAsync`, `ReadFromJsonAsync`, pipelines `Request.BodyReader`), never synchronous `Stream.Read`/`Result`/`Wait()`. Kestrel disallows synchronous I/O by default (`AllowSynchronousIO=false`).
- Use `Results.Problem`/`Results.ValidationProblem` or `TypedResults` for error contracts; map domain results to 400/401/403/404/409/422/429/500 deliberately. Keep `UseExceptionHandler` as the last-resort boundary for unhandled exceptions, not flow control.
- Configure JSON source generation (`JsonSerializerContext`) and/or cached `JsonSerializerOptions`; avoid per-request reflection-based serializer setup and large intermediate `byte[]`/`string` copies. See `csharp-kestrel-response-writers`.

## Kestrel endpoints, protocols, and TLS

Endpoints are configured through configuration (`Kestrel:Endpoints`), URLs (`ASPNETCORE_URLS`, `--urls`, `UseUrls`) or code (`Listen*`). `Listen` endpoints override URL-based endpoints. Configuration reload can add/remove/modify endpoints; changed/removed endpoints get a drain window (documented as about 5 seconds) while in-flight requests complete.

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    // Plain HTTP endpoint, HTTP/1.1 only (for local/private traffic).
    options.ListenLocalhost(5000, listen => listen.Protocols = HttpProtocols.Http1);

    // TLS endpoint with ALPN-negotiated HTTP/1.1, HTTP/2 and optional HTTP/3.
    options.ListenAnyIP(5001, listen =>
    {
        listen.Protocols = HttpProtocols.Http1AndHttp2AndHttp3;
        listen.UseHttps();
    });

    options.ConfigureHttpsDefaults(https =>
    {
        // Keep OS default TLS protocols unless policy requires an explicit set.
        https.ClientCertificateMode = ClientCertificateMode.NoCertificate;
        https.HandshakeTimeout = TimeSpan.FromSeconds(10);
    });
});
```

Protocol notes:

| `HttpProtocols` | Behavior and constraints |
|---|---|
| `Http1` | HTTP/1.1; works with or without TLS; supports keep-alive, chunked bodies, WebSocket upgrades |
| `Http2` | HTTP/2; ALPN over TLS for browsers, h2c prior-knowledge is possible but discouraged except behind a trusted proxy |
| `Http3` | HTTP/3 over QUIC; requires TLS 1.3 and platform `System.Net.Quic` support (Windows 11/Server 2022+, Linux with `libmsquic`, etc.) |
| `Http1AndHttp2` | Default endpoint protocol set; ALPN selects HTTP/2 over TLS and falls back to HTTP/1.1 |
| `Http1AndHttp2AndHttp3` | All three; Alt-Svc advertises HTTP/3 to capable clients (can be disabled per endpoint) |

- Dynamically binding port `0` works with explicit IPs (`127.0.0.1:0`, `0.0.0.0:0`), not with `localhost`; discover the selected port from `IServerAddressesFeature`.
- Use Unix domain sockets (`ListenUnixSocket`) behind a co-located reverse proxy such as nginx when appropriate; the socket is not automatically deleted at shutdown.
- **HTTPS/TLS**: in production provide certificates explicitly (Kestrel config, code, certificate store, or SNI callbacks). Never hardcode certificate passwords or secret PEM contents in source; use secret stores/environment configuration. Keeping `SslProtocols.None` defers to OS defaults (modern OSes negotiate TLS 1.2/1.3); restrict protocols only for a concrete compatibility/policy reason. Client certificates (`RequireCertificate`) provide mTLS; revocation checking can add latency/availability risk and defaults off. SNI (`ServerCertificateSelector`/options callbacks) supports multiple hostnames; callbacks run per connection and must be fast/thread-safe.
- Prefer explicit endpoints/config over blindly accepting defaults in production; verify which ports/interfaces are bound (`0.0.0.0` exposes externally).

## Limits, timeouts, and resource protection

Kestrel provides configurable limits (`KestrelServerOptions.Limits`) against slowloris, memory exhaustion and oversized requests. Defaults below reflect current ASP.NET Core documentation (verify for your target version; do not treat them as permanent API constants):

| Setting | Typical default | Purpose / tuning consideration |
|---|---|---|
| `MaxRequestBodySize` | 30,000,000 bytes (~28.6 MB) | Per-request body cap; lower for JSON APIs, raise per endpoint only when needed |
| `MaxRequestBufferSize` | 1 MB | Bounds Kestrel's request read buffer |
| `MaxRequestLineSize` | 8 KB | Request line length; larger values increase 414/host risk |
| `MaxRequestHeadersTotalSize` | 32 KB | Total header size limit (431) |
| `MaxRequestHeaderCount` | 100 | Limits many tiny headers/slowloris accumulation |
| `MaxResponseBufferSize` | 64 KB | Backpressure threshold for response writes |
| `KeepAliveTimeout` | 130 s | Idle keep-alive connection lifetime |
| `RequestHeadersTimeout` | 30 s | Time to receive request headers; key slowloris defense |
| `HandshakeTimeout` (HTTPS) | 10 s | TLS handshake completion deadline |
| `MinRequestBodyDataRate` / `MinResponseDataRate` | 240 B/s, 5 s grace | Slow-body/slow-reader defenses; HTTP/2/3 buffering can weaken effectiveness |
| `AllowSynchronousIO` | `false` | Keep false; synchronous I/O blocks threads and risks thread-pool starvation |
| `MaxConcurrentConnections` / `MaxConcurrentUpgradedConnections` | Unlimited | Set carefully for capacity protection; too low can reject legitimate traffic |
| HTTP/2 `MaxStreamsPerConnection` | 100 | Concurrent streams per connection |
| HTTP/2 `MaxFrameSize` | 16 KB | Frame payload cap; raising increases memory/protocol-header risk |
| HTTP/2 flow-control windows | 1 MB connection / 768 KB stream | Throughput vs buffered memory trade-off |
| HTTP/2 `KeepAlivePingDelay` / `KeepAlivePingTimeout` | Disabled (MaxValue) / 20 s | Detect zombie HTTP/2 connections; tune with proxies/load balancers |
| HTTP/3 `MaxRequestHeaderFieldSize` | 32 KB | Per-field header cap; QUIC transport stream limits are separate |

- Limits are **not DDoS protection**: public edge deployments also need upstream network/L4 protection, rate limiting and capacity planning. Limits that reject malformed traffic never reach middleware/endpoints; Kestrel logs many rejections at `Debug` under `Microsoft.AspNetCore.Server.Kestrel.BadRequests` and records rejection reasons in connection metrics.
- Override body size per request **before the body is read** only when an endpoint genuinely needs a larger limit:

```csharp
var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
if (feature is { IsReadOnly: false })
    feature.MaxRequestBodySize = 100 * 1024 * 1024;
```

- Do not enable `AllowSynchronousIO` globally to accommodate legacy libraries; prefer async APIs or a narrow per-request override (`IHttpBodyControlFeature`) if unavoidable. Keep request/response processing cancellable and bounded.
- Kestrel drains unread request bodies on keep-alive connections (subject to data-rate/timeout enforcement); reject or consume oversized/unwanted bodies early rather than leaving clients to trickle data.

## Proxy trust, security, and production topology

Choose the deployment topology first; security settings depend on it.

| Topology | TLS termination | Client IP/scheme | Key configuration |
|---|---|---|---|
| Kestrel directly at the edge | Kestrel | Direct | HTTPS/HSTS/redirection, host filtering, rate limiting, cert management, connection/body limits; **do not** enable forwarded headers (clients could spoof them) |
| Kestrel behind reverse proxy/ingress (TLS terminated at proxy) | Proxy | Forwarded headers from trusted proxy | `UseForwardedHeaders` with `KnownProxies`/`KnownIPNetworks` and `ForwardLimit=1`; scheme restoration before auth/redirects; host filtering defense-in-depth |
| TLS pass-through / L4 load balancer | Kestrel | Proxy address (unless PROXY protocol/special setup) | Kestrel handles TLS; forwarded headers should not be enabled because no trusted HTTP proxy forwards them; host filtering remains relevant |

Critical proxy/security rules:

- Forwarded headers middleware must run **early**, before anything that uses `Scheme`, `Host` or `RemoteIpAddress` (authentication, HTTPS redirection, link generation). Trust only explicit proxy addresses/networks; keep `ForwardLimit` small. Enabling `ASPNETCORE_FORWARDEDHEADERS_ENABLED`/`DOTNET_FORWARDEDHEADERS_ENABLED` or the `ForwardedHeaders_Enabled` key can silently trust all proxies by clearing known-proxy restrictions—audit deployment configs and never enable it at the edge.
- Host filtering (`AllowedHosts` / `UseHostFiltering`) prevents Host-header poisoning of generated links and cookies; keep it enabled at the edge and as defense-in-depth behind proxies.
- Add authentication (`UseAuthentication`) before authorization (`UseAuthorization`), enforce HTTPS (`UseHttpsRedirection`/HSTS) at the edge, configure CORS explicitly per trusted origin/method/header (never `AllowAnyOrigin` with credentials), and add rate limiting (`AddRateLimiter`/`UseRateLimiter`) partitioned by IP/user/API key with limits matching upstream proxy behavior.
- Disable server identity headers where appropriate (`AddServerHeader = false`), keep `AllowHostHeaderOverride = false` unless a trusted proxy requires absolute-form rewriting, and avoid custom encoding/header parsing unless necessary; Kestrel already validates HTTP framing and response header tokens.
- Don't leak exception details, stack traces or secrets in responses/logs; use `ProblemDetails` with stable error codes and log with correlation IDs. Protect cookie-authenticated state-changing endpoints against CSRF; validate/encode user content; enforce authorization on every endpoint (secure by default via fallback policy if appropriate).
- Configure proxy and Kestrel timeouts/body limits consistently (IIS/nginx/YARP/ingress may impose their own caps). A proxy may buffer responses/streams; for streaming endpoints configure proxy buffering rules too.

## Observability, health, and graceful shutdown

- Use structured logging (`ILogger<T>` with message templates and scopes) plus OpenTelemetry/Activity tracing across outbound calls. Do not log request/response bodies or credentials by default; sample high-volume logs. Include correlation/request IDs and status/latency.
- Built-in metrics help distinguish request and connection health: ASP.NET Core HTTP metrics (`http.server.request.duration`, active requests) and Kestrel metrics under `Microsoft.AspNetCore.Server.Kestrel` (`kestrel.active_connections`, `kestrel.queued_connections`, `kestrel.rejected_connections`, `kestrel.upgraded_connections`, `kestrel.connection.duration`, TLS handshake metrics). Kestrel/memory-pool metrics and automatic pool eviction behavior evolve by version (memory pool metrics/eviction documented for .NET 10+). Use `dotnet-counters`, `dotnet-trace`/OpenTelemetry exporters and dashboards to alert on p95/p99 latency, 5xx rate, rejection spikes, connection/queue exhaustion, GC pause/allocation rate and thread-pool queue length.
- Expose separate liveness and readiness health checks where orchestrated: liveness proves the process is responsive; readiness gates on dependencies required to serve traffic and should turn unhealthy before/during shutdown. Do not make liveness depend on flaky downstreams, or the orchestrator will restart healthy processes repeatedly.
- Graceful shutdown: on SIGTERM/Ctrl+C the host stops accepting new work and lets in-flight requests finish up to `HostOptions.ShutdownTimeout` (configure it explicitly and coordinate with container `terminationGracePeriodSeconds`/orchestrator grace periods). Use `IHostApplicationLifetime.ApplicationStopping` or cancellation tokens to stop background loops, flush telemetry/queues and shorten long-lived work. Long-lived streaming/WebSocket connections need explicit termination/notification; do not hold shutdown indefinitely. Test draining with real traffic; a hard kill loses in-flight work.

## Testing and validation

- Unit-test endpoint logic by calling application services directly with explicit fakes; integration-test through the full pipeline (routing, JSON, DI, auth, error handling) with `WebApplicationFactory<Program>`/`Microsoft.AspNetCore.Mvc.Testing`. Top-level `Program` may need `public partial class Program { }` (or `InternalsVisibleTo`) so the test project can reference it.
- `WebApplicationFactory` defaults to a `TestServer` transport: it does not exercise real Kestrel sockets, TLS, HTTP/2/3 ALPN, connection limits or network backpressure. For Kestrel-specific behavior (streaming flush/backpressure, HTTPS, HTTP/2/3, request limits, graceful shutdown), run a real Kestrel host on an ephemeral port (or dedicated integration environment) and test with a real `HttpClient`.
- Test: malformed/oversized/unsupported JSON, validation error shape, status codes, auth failures, cancellation (`RequestAborted`), concurrency limits/rate limits, streaming first-byte latency, response exact bytes/Content-Length, proxy forwarded headers/host filtering and shutdown draining. Load-test with realistic payloads and concurrency in Release; inspect counters/traces before tuning limits.

## Version and implementation notes

- Kestrel options/default limits, HTTP/2/3 features, TLS defaults, built-in metrics and memory-pool eviction evolve across .NET/ASP.NET Core releases. The table above reflects current documented behavior; verify the exact target framework/version before copying numbers into production configuration.
- `WebApplication.CreateBuilder`/minimal APIs are ASP.NET Core 6+; HTTP/3 requires supported runtime/OS/QUIC libraries; rate limiting middleware is ASP.NET Core 7+; MSBuild/feature support for ProblemDetails, JSON source generation, metrics and `IMemoryPoolFactory` varies by version. Use project target framework checks when multi-targeting.
- `TestServer` is not Kestrel; framework-level tests and transport-level tests answer different questions. Deployment topologies (IIS/IIS in-process vs out-of-process, YARP, nginx, cloud ingress, HTTP/3) can change TLS, timeouts, buffering and forwarded-header behavior; validate in the real topology.

## Common mistakes

- Blocking on async calls (`.Result`/`.Wait()`) or performing synchronous I/O in handlers/middleware; starving the thread pool.
- Using `async void` or fire-and-forget tasks that capture `HttpContext`/scoped services or outlive the request.
- Writing a response body and still calling `next`, or mutating status/headers after `Response.HasStarted`.
- Trusting `X-Forwarded-*` at the edge, enabling forwarded headers globally, or failing to configure `KnownProxies`/`KnownNetworks` behind a proxy.
- Copying development defaults to production: HTTPS/HSTS/host filtering/rate limiting missing, `0.0.0.0` exposed unintentionally, secrets/certificates in source, overly large body limits, unlimited connections.
- Treating Kestrel limits as DDoS protection, or setting them so low they reject legitimate traffic; enabling `AllowSynchronousIO` globally.
- Returning raw exception details/stack traces or inconsistent error shapes; catching and logging everything multiple times.
- Assuming `Request.ContentLength` is always present/non-null; reading huge request/response bodies fully into memory.
- Relying on `TestServer` for transport-level behavior; no integration tests for shutdown/limits/streaming/security boundaries.
- No readiness/liveness separation, shutdown grace period mismatch with container orchestration, or blocking shutdown on long-lived streams.

## Validation checklist

- Hosting/config builds; all options validate at startup; secrets/certificates come from secure configuration.
- Endpoints are async, cancellable, validate input, enforce limits and return consistent ProblemDetails/status codes without leaking internals.
- Middleware order, proxy trust, host filtering, HTTPS/HSTS, authn/authz, CORS and rate limiting match the deployment topology and are tested.
- Kestrel endpoints/protocols/TLS/body/header/timeout/concurrency limits are deliberate and validated with real transport tests/load.
- Logs, traces, metrics and health checks cover request latency/errors, connections, rejections, GC/thread-pool signals; graceful shutdown is tested under in-flight and streaming traffic.
- Response streaming/large payloads use `csharp-kestrel-response-writers` guidance (pooled `BodyWriter`, backpressure, no unnecessary buffering/copies).

## References

- Microsoft Learn — Kestrel web server in ASP.NET Core: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel>
- Microsoft Learn — Configure endpoints for Kestrel: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints>
- Microsoft Learn — Configure options for Kestrel: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/options>
- Microsoft Learn — Security considerations for Kestrel: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/security-considerations>
- Microsoft Learn — ASP.NET Core best practices: <https://learn.microsoft.com/aspnet/core/fundamentals/best-practices>
- Microsoft Learn — Kestrel memory management: <https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/memory-management>
- Microsoft Learn — ASP.NET Core metrics: <https://learn.microsoft.com/aspnet/core/metrics/overview>
