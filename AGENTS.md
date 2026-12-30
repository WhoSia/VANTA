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

## Scope and upkeep (owner, 2026-12-25)

- After each commit run `git log -1 --format='%an <%ae> | %cn <%ce>%n%B'` and check identity and trailers. Fetch before pushing, push fast-forward only, and never rewrite history without the owner's approval.
- `README.md` holds the current state only. Replace the status text instead of stacking dated entries on top; history lives in Git, Drive and Notion.
- Extend an existing experiment or document before adding one. Actively work at most three lines at once; park one with a one-line reason before opening another.
- Handing work to another model: in the lab's Notion page, newest at the bottom, write sender, receiver, time, base commit and numbered requests. Re-read the page and fetch before saying what the other side did or did not do.

## Anti-Drift & Lean Context (H33)
- Pin at start (immutable across compactions): write 3–5 lines once — `GOAL` (exact user outcome), `KEEP/BAN` (hard constraints & exact IDs/terms), `VERIFY` (done criteria) — never paraphrase from summary memory; re-read the pinned block after any compaction/long gap.
- Log short, pointer-first: ≤1 line per step (`fact + ID/path/commit/hash + delta`); no prose recaps, pasted outputs, or stacked history (details live in Git/Drive/receipt).
- Read lean, preserve essence: load JSON/TOC/targeted diffs before full files; never trim hard constraints, exact numbers, or user prohibitions to save tokens.

## Cross-agent harness pointer
- Shared workflow rules live in `WhoSia/dispatch-hub` (`AGENTS.md`, `rules/HARNESS_INDEX.json`; agent-agnostic harness pack, `pickle_only: false`, reference `dispatch-hub@84d60f3`). Read only the rule slice the task needs. They do not override this repository's contract: the exact source revision, tests and docs here stay authoritative for VANTA.
