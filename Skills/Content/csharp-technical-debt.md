# C# Technical Debt & Refactoring Strategy

Technical debt is a trade-off between short-term delivery and long-term change cost. Manage it explicitly: record, prioritise by impact, reduce incrementally and never rewrite working code without a concrete reason.

## Identify and classify

Distinguish:
- **Intentional/strategic debt:** documented shortcut (sync call under deadline, temporary feature flag, simplified adapter) with owner/trigger to revisit.
- **Accidental debt:** duplicated rules, unclear responsibilities, missing tests, leaky abstractions, outdated package workarounds, dead code, inconsistent patterns.
- **Bit rot:** obsolete APIs, deprecated frameworks, warnings left unaddressed, dead branches.

Use code intelligence (`symbol.search/read/context`, `csharp.project.inspect`, `csharp.diagnostics`) plus build warnings and tests to locate hotspots: files with frequent churn and defects, large classes with many responsibilities, circular/messy references, missing tests around risky logic, broad suppressions.

## Prioritise by impact, not aesthetics

Score candidates by:
- Defect/security/data-loss risk.
- Change frequency / friction (files touched together, merge conflicts).
- Blast radius and test coverage (high risk + no tests = prepare first).
- Performance/user impact with evidence.
- Effort and reversibility.

Do not attempt to make an entire codebase conform to an idealised style in one change. Pick a bounded improvement that unlocks work or reduces risk; leave unrelated code alone.

## Incremental refactoring workflow

1. **Characterise current behaviour:** run existing tests; add regression/characterization tests around the specific behaviour if coverage is missing.
2. **Define smallest safe step:** extract method/type, introduce seam/interface only where needed, rename with tooling/code intelligence, replace flag with explicit method, move code to owner.
3. **Commit in small steps** so tests/build stay green; avoid mixing behaviour change with large refactor in one diff. If behaviour must change, separate commits or clearly flag.
4. **Verify** with build, tests, diagnostics and references search; review diff for accidental unrelated formatting.
5. **Clean up:** remove now-unused code/packages/tests only after confirming no consumers.

## Avoiding rewrites

A rewrite loses embedded domain knowledge and introduces new bugs. Prefer strangler/incremental patterns: introduce new path behind explicit boundary, migrate callers with tests, delete old path. Only consider rewrite when current system is demonstrably unmaintainable and incremental options are exhausted; quantify risk/benefit.

## Deprecated APIs and compatibility

Mark old APIs `[Obsolete("Use X; removal planned ...")]`, add replacement overloads/types rather than breaking signatures in place; keep published API compatibility per semver. For internal APIs, migrate all references using code intelligence and remove dead code. Document unavoidable behaviour changes in changelog/release notes.

## Managing documented exceptions

Some complexity is justified (performance hot path, interop boundary, legacy compatibility). Record rationale next to code (`// Justification: ...` or ADR/comment) and add tests/benchmarks protecting it. Avoid turning temporary suppressions into permanent mystery: tie to an issue/owner/date when applicable.

## Validation

- Each debt change has clear justification and regression tests.
- Diff is focused; no unrelated churn.
- Warnings/suppressions reduced or justified, not increased.
- Build, tests and dependent call sites verifiably still work.
