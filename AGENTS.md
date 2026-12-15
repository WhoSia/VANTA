# VANTA engineering contract

Read this file and docs/ENGINEERING_STANDARD.md before changing source. Read docs/DEVELOPMENT_LOOP.md for evidence, commit and approval rules. The exact source revision and tests outrank old descriptions.

- Approved development version: 0.6.0. Owner requested advancement on 2026-12-15 KST; tagged/stable release remains separately approved. Do not promote unverified algorithms. See docs/ACCEPTANCE_0.6.0.md. Directory.Build.props is the version source.
- Product: one list-first workspace, one or many videos; ordinary legacy single is a compatibility path. Main action names actual selected route. No guessing among GPUs or silent CPU retry after GPU failure.
- Preserve source, frame/timestamp, audio, strict full-decode, no-overwrite, staging cleanup and cancellation gates. Only Encoder's validated transaction may publish a production output.
- SOLID with minimal abstraction: pure policies/value objects, explicit state transitions, narrow strategy contracts where substitution is useful; no framework or runtime dependency for cosmetic architecture. Core must not reference WPF.
- Use typed immutable requests for mutually exclusive choices; validate at boundaries before side effects; do not widen legacy research flags without a documented contract and independent tests.
- Separate format-only changes from behavior. Follow .editorconfig in new/changed blocks; do not reformat the entire repository just to enforce style. Use named arguments for non-obvious booleans in existing APIs.
- Keep errors visible, progress advisory, terminal results authoritative; no unbounded processes or retained diagnostics. No paths or private video names in performance exports, no automatic transfer.
- Tests: positive, negative, cancellation/cleanup, boundary and actual caller path as applicable. Record measured data, exact SHA, scope and limitations. Never claim physical GPU or owner UI acceptance from CI.
- Small coherent commits, WhoSia author/committer, read-only Actions, no bot commits, no forced main updates. Check HEAD before writing. Keep latest verified download distinct from source HEAD.
