# C# Static Analysis, Warnings & Formatting

Treat compiler/analyzer diagnostics as engineering feedback. Fix causes; suppress only narrow, justified cases.

## Understanding compiler warnings and diagnostics

Every diagnostic has an ID, severity, location, message and origin (compiler `CS*`, .NET/Roslyn analyzer `CA*`, IDE style `IDE*`, third-party analyzers). Read the full message and nearby code before fixing. Common categories:
- **Correctness/nullability:** CS8600–CS8629 nullable warnings, unreachable code CS0162, unused variables CS0219/CS0168, possible null dereference, async warnings CS1998 (async without await), CS4014 (unawaited task), obsolete CS0618.
- **Type/conversion:** implicit narrowing, cast issues, pattern/never-match warnings.
- **Design/maintainability/performance analyzers:** CA rules (e.g., CA1822, CA1848 logging source gen, CA2007 ConfigureAwait depending config).
- **Style:** IDE rules and `.editorconfig` formatting/naming.

Severity comes from compiler defaults, project `<WarningsAsErrors>`, `<NoWarn>`, `.editorconfig` (`dotnet_diagnostic.CAxxxx.severity = warning/error/none`), and analyzers. Check effective configuration rather than assuming.

## .NET analyzers configuration

Enable built-in analyzers in project (`<EnableNETAnalyzers>true</EnableNETAnalyzers>`, `AnalysisLevel`/`AnalysisMode` appropriate for project) and add packages only with justification (`Microsoft.CodeAnalysis.NetAnalyzers` when needed for older SDK; framework-specific analyzers like ASP.NET Core analyzers). Prefer existing analyzer set; avoid adding overlapping third-party rule packs without a clear gap.

In `.editorconfig` configure severity by category/rule:
```ini
root = true

[*.cs]
dotnet_diagnostic.CA1822.severity = suggestion
dotnet_diagnostic.CA2007.severity = none # only if library policy intentionally doesn't require ConfigureAwait
csharp_style_namespace_declarations = file_scoped:warning
dotnet_sort_system_directives_first = true
```

## Code style and formatting

Maintain `.editorconfig` for indentation, newline, naming conventions, `using` ordering, file-scoped/block namespaces (match repo convention), expression bodies, var usage, nullable directives. Use `dotnet format` (and `dotnet format --verify-no-changes` in CI/lint) plus `dotnet format analyzers`/`style` as appropriate. Format only touched files or per repo policy; avoid unrelated whole-file formatting churn in focused changes.

## Warning management

1. **Compile errors:** must fix.
2. **Correctness/security/nullable warnings:** fix or explicitly suppress with justification and narrow scope.
3. **Design/maintainability/performance warnings:** evaluate context; fix meaningful ones, configure severity for intentional patterns.
4. **Style:** follow repo `.editorconfig`; automate formatting.
5. **Info/suggestions:** guidance, not mandatory churn.

Suppression options from narrowest to broadest: fix code > `#pragma warning disable CAxxxx // justification` around minimal lines > `[SuppressMessage]` with justification > `.editorconfig` rule severity change for documented project policy > `<NoWarn>` project-wide (avoid unless unavoidable). Never blanket-disable nullable warnings or add `!` just to silence analyzer output without understanding null flow.

## Linting and CI

Use existing build/test tooling as primary gate: `dotnet build` with warnings visible, `dotnet format --verify-no-changes`, analyzer package or `dotnet format analyzers`. Keep linting fast, deterministic and runnable locally. Don't introduce duplicate tools if project already uses analyzers/format config. Capture diagnostics structured (see `codeintelligence.csharp.diagnostics`) for issue triage: group by id/severity/file, fix high-severity/correctness first.

## Validation

- Build output has no new warnings from your change; existing baseline not worsened.
- Any suppression has reason and narrow scope.
- Formatting/analyzer checks pass using repository commands.
- Nullable annotations reflect real contracts, not suppressions.
