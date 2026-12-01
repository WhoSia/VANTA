# VANTA 0.5.0 — proposed milestone, not approved

Proposed subtitle: **Verified Acceleration & Everyday Workflow**. No version files, tags or releases changed. The owner asked to consider promotion on 2026-12-01 KST.

## Decision

Finish 0.4.0 first as a usable preview. The project has shifted from segmented encoding experiments toward ordinary CPU/GPU workflows. A 0.5.0 milestone is justified if that shift results in validated user-facing acceleration, not by commit count or research-only timing.

| Gate | Current evidence | Required before approval |
|---|---|---|
| Exact Windows package | 8a69062 CI 46677748567 pass, single/batch preview verified | Retain exact package and confirm owner-PC smoke |
| Safe explicit acceleration | 54 fixed-output validation jobs across two runs, unchanged hashes; single and batch preview/cancel/direct-call checks pass | Additional public-content and owner acceptance |
| Whole-job gain | A/A/B 17.11% median, exact gate failed | Representative full-job comparison under predeclared gates; no general default if gate fails |
| Real hardware | GPU guidance and refusal tests, no device throughput | Owner Intel QSV run with observed route, encoding/validation time and size |
| Real sources | Synthetic evidence and incomplete public acquisition | Pinned lawful natural clips including differing content and audio, report missing cases |
| Owner usability | Prior resize positive; full compression unreported | Fresh package, single + batch + cancel/retry, 125/150% layout, actual output playback |
| Distribution | Framework-dependent portable zip | Preserve small package, accurate dependency check and rollback reference |

Preview is opt-in; normal CPU/GPU actions unchanged. Do not reinterpret a passing CI as a product speed claim. If representative performance misses threshold, retain explicit experimental mode or remove it from release scope. Ask owner for separate version approval only after evidence is available.

## Minimal owner test

Use expendable local clips, no upload. Record exact package commit, FFmpeg pair version, source codec/resolution/duration/audio tracks, actual CPU/GPU route, encoding/validation/total seconds, size and playback outcome. Compare same input and settings with ordinary CPU and explicit accelerated CPU batch, then GPU if available. Distinguish one run from representative speed evidence. Keep previous extraction intact.


2026-12-02: single preview WPF real-media smoke passed at 8a69062, full CI still in progress at checkpoint. Freeze public-content preview confirmation before running (research/throughput-loop/public-preview-protocol.md). No owner-PC or physical GPU acceptance.

First public product preview shard animation-bbb 5/5 exact and matched, median 5.2184% below 15% whole-job gate; no promotion. Remaining three shards not yet adjudicated. Actual physical GPU remains open.
