# VANTA 0.5.0 — historical review and development advancement

Subtitle: **Verified Acceleration & Everyday Workflow**. Historical proposal below was written on 2026-12-01 KST. On 2026-12-07 the owner requested version advancement and a lower version gate. Development version advancement is authorized by that direction; no stable tag or general speedup approval. Current gate: ACCEPTANCE_0.5.0.md. Prior table remains historical and does not block the new development version.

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


## Completed fd370eb product-preview evidence

Windows 46678941648 success; artifact 15504757872, 320178 bytes SHA256 ca1cf67a29dfc1221eb1ae7239e5c46cc115bab4d70fa5eab51ab0eeabb9d673. Public 46678941881 all four shards succeeded (40 encodes, 20/20 exact and matched, 0/4 strict speed gates). Medians animation 5.2184%, waterfall 4.4536%, screen 6.8009%, drops 4.4132% (drops job 142754566098, 19 rows). These are previously observed short normalized public derivatives, not unseen natural footage. Synthetic 46678941758 job 142754565286 success, 57 rows, 30 uninstrumented plus two traced encodes; 15/15 exact and matched; medians NTSC 720p two audio 20.2838%, mixed HEVC 10.7809%, silent 4K 19.9210%, 2/3 matched speed gates. Keep explicit opt-in; reject universal promotion. Public and synthetic cohorts not pooled. Physical GPU and owner acceptance open. No version change.


## Owner performance evidence candidate (2026-12-02)

After a successful single encode, explicitly copy path-free JSON from the result controls. It includes actual reported route, applied settings, source metadata, discovered FFmpeg version, assembly informational build version, logical processor count, timing components and bytes. No source/output path/name or arbitrary diagnostic messages; no telemetry or automatic upload. Build string may omit commit depending on build metadata. The report cannot establish identical source or playback; compare same local clip/settings manually, record the package commit and confirm playback separately. Failed/canceled/new input clears the report. Existing result copy remains unchanged. Candidate pending CI; physical GPU and owner acceptance remain open.


Owner performance procedure and derived break-even budget documented at research/throughput-loop/owner-performance-budget.md. Report export candidate d8a5600 pending CI; no owner test has been performed.


## Verified repair and evidence export

Exact e0f20ff Windows 46868176088 and d8a5600 Windows 46868458175 completed successfully, including integration and package checks. Repaired local-name collision only; 512 legacy combinations, typed request controls, seven exact command argv cases and real-media regression pass. d8a5600 artifact 15596359881, 329657 bytes, SHA256 6ce59bc9a8a38afed84109ce99a5d9867f313c42f96bae486bab72d158f2b7a7, expires 2026-12-09 11:22:33 UTC. Path-free single-job export passes core and WPF tests. No independent package extraction here, physical GPU or owner-PC measurement yet. Earlier failed throughput runs remain failed; integration success is not a fresh throughput result. Version/default unchanged.


## 2026-12-03 verified large-file milestone

Exact f52e828 Windows 46873581175 success; artifact 15599443356, 332012 bytes SHA256 823045a7d6bde7b5157966801176a81e3cee0898190d6a5592ee68774c256307. Execution strategies 63d3c84 Windows 46871288034 and throughput 46871288027 succeeded. f52e828 throughput 46873581283 succeeded. Large immutable replay 46873581139 job 143433839251: 1,202,603,329-byte AVC source, 243,882,641-byte HEVC output, 240s/7200 frames/1 AAC, 4 logical CPUs FFmpeg9.1. One initial encode 251.457s, validation 67.041s, total318.568s. Nine verification-only passes; every source/output SHA stable. Ordinary median 68.352s, single 38.192s, interleaved 37.751s; paired median gains 43.5603% (43.4163–44.6366%) and 44.5386% (44.0688–45.1475%). No fallback. Metadata and publish excluded equally. Physical scale 46873581263 success: 364MB AVC full-job 126.494→110.070s (12.98%), validation42.781→26.151s; 1.203GB AVC full-job138.832→138.191s (0.46%), validation52.457→42.550s offset by encoding variation86.323→95.591s. Both exact, one pair each; 14 short rates and three sparse offsets also pass. Do not pool HEVC replay and AVC whole-job measurements. No universal default, physical GPU or owner-PC acceptance. Raw rows preserved.
