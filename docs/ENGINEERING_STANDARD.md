# Engineering standard — C# / WPF

Status: normative for new and materially changed code; existing deviations are tracked debt, not permission for unsafe code. No mass formatting or framework migration.

## Architecture and ownership

| Layer | Owns | Must not own |
| --- | --- | --- |
| App/WPF | input, localized presentation, selection, explicit consent, dispatcher | FFmpeg argv, output integrity logic, direct publish |
| Core policy | immutable plan/request and compatibility decisions | WPF, subprocess or filesystem side effects unless named as a probe |
| Core execution | bounded child processes and staging candidate | final publication, UI |
| OutputVerifier | complete metadata/timeline/audio/decode validation | final file move or weaker retry on corruption |
| Encoder transaction | source lease, scratch and admission, verify then publish | UI state or research evidence synthesis |
| Batch coordinator | snapshot jobs, bounded scheduling, terminal results | changing a job's codec or device silently |
| Research | reproducible paired protocols, independent checks, raw evidence | implicit changes to default algorithm |

Use composition, sealed implementations by default, records for genuinely value-like immutable data; read-only collection contracts alone do not freeze mutable backing data. Snapshot at asynchronous ownership boundaries. Avoid inheritance merely to reuse code. Interfaces should express actual substitutability and narrow capability, not one interface per class. Pure policy tests do not establish execution equivalence.

## C# conventions

Four spaces, no tabs; braces and one statement per line for new substantive code. PascalCase types, methods, properties, enum members; camelCase locals, parameters and private fields (existing convention). Async suffix for asynchronous methods except framework event handlers. File-scoped namespaces, nullable references enabled, explicit visibility, readonly for retained state when possible. Prefer var when type obvious, named argument for non-obvious booleans, enum/validated factory over mutually exclusive bool combinations. Do not hide real nullability with !; justify existing invariants when used. Use invariant culture for external numeric tokens and JSON; localize display separately. Prefer existing utilities over duplicate implementations.

## Operational invariants

Validate before opening or starting work; preserve read lease and expected source stamp until publication. Non-overwriting final move only after all mandatory checks; failure/cancel before commit leaves no final output, never delete completed output. Dispose acquired resources in reverse order. Await child termination and drains; cancel siblings and join on failure. Distinguish progress observers from data parsers: a parser failure fails validation, observer failure must not change already committed outcomes. Use bounded data and process admission; no speculative retries on corruption. Do not claim a UI progress percent, speed or ETA without matching evidence. Keep ordinary and combined timing lanes separate.

## Reflective architecture review and product finish

For material changes to execution, concurrency, performance, UX state, or failure routes, inspect a compact source-grounded Mermaid diagram in the existing architecture map, reuse unchanged views, and update affected edges after a verified change. Distinguish actual callers from proposals; turn findings into concrete tests or changes. Prefer complete user journeys, recoverable failure states and measured cost over adding research modes. Retire only after caller, test, compatibility and recovery checks; keep isolated research out of the default product path. No extra diagram or document for mechanical edits.

## Review checklist

1. Name responsibility and caller; locate duplicate policy before adding a new one.
2. Check all paths: success, invalid request, stale source, output collision, cancellation, process error, observer failure, terminal reconciliation.
3. Audit input snapshots, concurrency and ownership; avoid mutable references crossing asynchronous work.
4. Check public compatibility, locale, paths, CPU/GPU route and visible labels.
5. Add independent boundary/negative controls and real-media integration when behavior changes. Keep formatting-only commits separate.
6. Link exact CI and raw evidence; disclose unmeasured or unsupported claims. Never use line count as a SOLID score.

## Enforcement

.editorconfig declares formatting/naming preferences. Existing sources deliberately remain compact; use IDE formatting on touched blocks only. CI builds and runs the existing test suite. Rules are not yet a mandatory whole-repo dotnet-format gate: first measure existing diagnostics and fix debt in isolated commits. No new third-party analyzer dependency is needed for this increment.


Advisory notification boundary: use AdvisoryProgress<T> for synchronous IProgress.Report calls from encode/batch transactions. Required parsers remain outside this wrapper and must fail closed. Report cancellation via the explicit CancellationToken; a throwing observer is not a cancellation request. Async-posted UI callback exceptions remain the UI owner's responsibility.
