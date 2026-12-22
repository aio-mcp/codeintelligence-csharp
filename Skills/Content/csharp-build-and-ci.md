# C# Build, CI & Quality Gates

Automate reliable verification and keep local commands consistent with CI. Inspect existing repo scripts/workflows before adding steps.

## Core .NET commands

- `dotnet restore` resolves NuGet dependencies (respect lock files/central package management if configured).
- `dotnet build -c Release` compiles; ensure nullable/analyzers warnings visible in output.
- `dotnet test -c Release --no-build` runs tests; filter categories/projects as configured.
- `dotnet format --verify-no-changes` verifies formatting/style; `dotnet format analyzers` / analyzers run through build.
- `dotnet pack` for libraries/tools; `dotnet publish` for deployables.
- `dotnet list package --vulnerable --include-transitive` (or repository's audit tool) for dependency checks when network/feed supports it.

Use repository's pinned SDK (`global.json`), `TargetFramework(s)`, configuration names and solution file. Don't assume Debug output; release/CI builds catch trim/AOT/analyzer differences.

## Build configurations and multi-targeting

Understand `Debug` (symbols, less optimization) vs `Release` (optimizations, CI/package). For multi-targeted libraries, build/test all TFMs (`-f` locally to isolate) and respect `#if`/API differences. Avoid introducing APIs unavailable on oldest target. Deterministic builds/CI flags (`ContinuousIntegrationBuild`) help but don't overclaim reproducibility without checking.

## Quality gates ordering

A typical pipeline:
1. Restore dependencies (locked/offline cache as repository requires).
2. Build solution in Release with analyzers.
3. Verify formatting/static analysis (`dotnet format --verify-no-changes` if configured).
4. Run unit tests (fast deterministic).
5. Run integration tests where environment supports.
6. Evaluate coverage only if configured and meaningful (not a vanity gate).
7. Run benchmark/regression jobs separately (not normal PR gate unless stable hardware).
8. Dependency/security audit where supported.

Keep failure output actionable; avoid duplicate tools/rules already enforced by SDK analyzers or repository scripts. Tests that require network/credentials should be separate/conditional, not flaky default CI.

## Workflow hygiene

Pin actions/tool versions where practical; use least-privilege workflow permissions; cache NuGet packages safely; isolate publish to release events with trusted publishing/OIDC and scoped secrets (never echo secrets). For docs/pages workflows build only docs changes; for package publishing derive version from tag and validate semver. Ensure local commands in README match CI commands.

## Diagnosing build failures

Read the first real error/warning with file/line/diagnostic id; distinguish restore/network failures from compile/analyzer/test failures. Use `dotnet build -v:minimal` or binlog when needed; don't suppress failing warnings broadly to make green. Reproduce with same SDK/config.

## Validation

- Clean restore/build/test succeeds using documented commands.
- New analyzers/format rules run locally and in CI without duplicate conflicts.
- Release/pack/test matrix matches project target frameworks and required gates.
- No secrets in logs; publish workflow has least privilege and versioning correct.
