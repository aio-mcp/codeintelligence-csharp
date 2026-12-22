# C# Security & Defensive Programming

Security is about trust boundaries, least privilege and safe defaults. Use established .NET/platform security mechanisms rather than inventing cryptography, sanitizers or authentication protocols.

## Trust boundaries and input validation

Identify where untrusted input enters (HTTP, messages, files, CLI args, env/process input). Validate type, length, range, format and allowed values at the boundary; reject early with safe errors. Don't rely solely on regex denylists for security decisions. Prefer allowlists and typed parsing (`IPAddress.TryParse`, `Enum.TryParse`, `Guid.TryParse`, bounded numeric ranges). Avoid mass assignment from raw DTOs into sensitive entities—map explicit properties.

## Injection and path traversal

- **SQL:** use parameterized commands/EF LINQ; never concatenate input into SQL. Dynamic identifiers require allowlist mapping to known safe names.
- **Command/process:** avoid shell interpolation (`ProcessStartInfo` `ArgumentList` instead of concatenated shell string); validate executable/path; least privilege. Prefer managed APIs over spawning processes.
- **Path traversal:** combine `Path.GetFullPath` and validate result stays under allowed root:
```csharp
var root = Path.GetFullPath(allowedRoot);
var candidate = Path.GetFullPath(Path.Combine(root, userRelativePath));
if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
    !string.Equals(candidate, root, StringComparison.Ordinal))
    throw new UnauthorizedAccessException("Path escapes the allowed directory.");
```
Check symlinks/canonical paths when attacker controls filesystem. For web URLs avoid SSRF: validate schemes/hosts against allowlist, restrict redirects and private IP ranges where needed.

## Deserialization

Use `System.Text.Json` with typed models and strict options; avoid `BinaryFormatter`/NetDataContractSerializer (insecure), disable polymorphic type handling unless explicit safe allowlist; don't deserialize untrusted input into types with dangerous setters/constructors. Set max depth/size limits; validate deserialized objects before use.

## Secrets, configuration and crypto

Never hardcode secrets/API keys/passwords or commit them to appsettings; use environment variables, secret stores (`Microsoft.Extensions.Configuration` providers, Azure Key Vault etc.) and document required keys. Don't log secrets/tokens/personal data; redact headers/uris. Use .NET cryptographic APIs (`RandomNumberGenerator`, `AesGcm`, `RSA`, `ECDsa`, `SHA256`, password hasher from ASP.NET Core Identity or `Rfc2898DeriveBytes`/`Pbkdf2` with strong iterations/Argon2 library if needed) and TLS defaults; never invent encryption or use ECB/static IV/obsolete algorithms (MD5/SHA1 for security, DES). Compare secrets in constant time (`CryptographicOperations.FixedTimeEquals`) where applicable.

## Auth and authorization boundaries

Authenticate at trusted edge; authorize every protected operation server-side (not just UI hiding). Validate tokens with proper issuer/audience/lifetime/signature settings; avoid custom JWT parsing/validation. Apply least privilege to DB accounts, file access, service principles; fail closed on errors. Validate redirect URLs to prevent open redirects; use anti-forgery/CSRF protection in cookie-auth web apps and proper CORS origins.

## Resource handling and exception leakage

Use `using`/`await using` for sensitive/unmanaged resources; clear pooled buffers containing secrets when returning; limit request/body sizes and decompression/output to avoid DoS. Return generic error messages externally; log detailed context server-side without secrets. Don't expose stack traces, connection strings or internal paths in API responses.

## Dependency security

Keep SDK/runtime/packages patched; use `dotnet list package --vulnerable --include-transitive` or NuGet audit in CI where available; review transitive additions, pin/centralize versions intentionally, and remove unused packages. Treat warnings from NU190x seriously. Verify package sources/lockfiles for supply-chain risk.

## Review workflow and validation

Trace data from trust boundary to sensitive sink; inspect authz checks, file paths, process launches, SQL construction, deserialization and crypto usage. Add tests for malicious/edge inputs (traversal strings, invalid types, oversized values, unauthorized calls). Ensure logs/config don't contain secrets. When uncertain, prefer platform libraries/framework middleware and document assumptions.
