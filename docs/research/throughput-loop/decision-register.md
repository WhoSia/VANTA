# VANTA research decision register — 2026-11-28 KST

Purpose: reduce verified end-to-end wall time, not just encoder time, while making correct choices obvious to first-time users. This is a proposed research operating method, not a new product acceptance policy or version.

## External methods and adaptation

- NASA decision analysis (https://www.nasa.gov/reference/6-0-crosscutting-technical-management/): separate mandatory constraints and preferences, alternatives and assumptions; reduce uncertainty when it could change a decision. Here a device qualification failure is a blocker, not a speed score of zero.
- Microsoft Research trustworthy experimentation (https://www.microsoft.com/en-us/research/articles/patterns-of-trustworthy-experimentation-pre-experiment-stage/ and https://www.microsoft.com/en-us/research/articles/patterns-of-trustworthy-experimentation-post-experiment-stage/): set hypotheses, primary metrics and guardrails before running; inspect data quality and counterexamples before promotion.
- Google HEART (https://research.google/pubs/measuring-the-user-experience-on-a-large-scale-user-centered-metrics-for-web-applications/): map goals to observable signals and metrics. Here correct task completion, wrong execution path, time to start and need for assistance are more meaningful than clicks alone. No telemetry added.
- NIST randomized blocks (https://www.itl.nist.gov/div898/handbook/pri/section3/pri332.htm): pair treatments by input, host, codec, bitrate and repetition; counterbalance order; retain rejected pairs and thermal/resource context.
- Netflix per-title and Dynamic Optimizer (https://netflixtechblog.com/per-title-encode-optimization-7e99442b62a2 and https://netflixtechblog.com/dynamic-optimizer-a-perceptual-video-encoding-optimization-framework-e19f1e3a277f): content-specific rate/distortion operating points. VANTA differs from offline streaming: additional search time is charged to a one-off user encode. No brute-force production search without positive net benefit.

These are public methods, not a claim about private lab priorities.

## Decision policy

1. Fail closed on source integrity, timeline/audio/decode, output collision, cancellation/cleanup and unsupported media. A failed gate cannot be compensated by speed.
2. Separate hypotheses by decision: correctness fix, usable choice, evidence acquisition, or performance optimization. Mandatory regression corrections precede discretionary features.
3. Compare nondominated alternatives in user friction, wall time, output bytes, quality, uncertainty and engineering burden. Do not sum subjective scores.
4. For uncertain high-value decisions, buy the cheapest evidence that can change the next action. On a machine without usable hardware, repeated failed device initializations have low information value. Actual Arc 140T results unlock both device selection and queue overlap tests.
5. Preserve existing production gates and defaults. A candidate that improves time but worsens quality or misses the size gate is not a matched-speed success. Exact build CI and interactive acceptance are distinct. One synthetic run or three repeated pairs is screening, not generalization.
6. After evidence, record promote / retain explicit experiment / reject / blocked and an exact next test.

## Current priority map (ordinal, no weighted sum)

Values 0, .25, .5, .75, 1 only. U = user-friction leverage (none, marginal, moderate, major, directly addresses owner complaint); S = potential speed leverage (none, marginal, stage-local, material system gain, candidate major gain); E = strength of decision evidence (none, hypothesis or failure control, bounded prototype, repeated relevant proxy or exact CI, direct representative owner acceptance); I = information value (none, little, resolves local detail, can alter a decision, unlocks multiple decisions). S and U are engineering hypotheses, not measured probabilities or acceleration percentages. E=.25 for unavailable hardware means the negative control is known, not that hardware is 25% effective.

| Track | U | S | E | I | Constraint / next action |
|---|---:|---:|---:|---:|---|
| Guided tested GPU action | 1 | .75 | .5 | .75 | 29c8d02 implemented; exact desktop CI pending, test with mocked diagnostic evidence, actual device not proven |
| Single-extraction delivery + CPU label regression | 1 | 0 | .75 | .5 | 8d7236f failed WPF because runtime StartButton.Content overwrote resource; dacd9b1 + 859829f repair code + count assertion; portable artifact not yet tested |
| Arc 140T real-device screen | .75 | 1 | .25 | 1 | blocked on physical device; existing in-app synthetic screen, then representative paired source |
| Combined validation | .5 | .75 | .75 | .75 | local 12/12 faster fixed output, 26.6–49.2% group medians; physical GPU full-job measurement required |
| Stage overlap | .5 | .75 | .75 | .75 | Windows 3 exact pairs median 13.7% below 15% gate; keep explicit; real GPU paired screen |
| Content-aware rate/preset frontier | .75 | .75 | .5 | .75 | content-dependent counterexamples; prospectively defined matching, no full-search cost by default |
| AV1 device path | .5 | .75 | .25 | .5 | hardware unavailable; CPU SVT-AV1 fast screen unmatched; avoid product promotion |
| Rust orchestration rewrite | .25 | .25 | .25 | .25 | no measured managed-code bottleneck; defer until profiles show material cost |

Priority tiers: mandatory delivery/UX regression and guided action now; highest information-value device evidence in parallel when available; combined validation and stage overlap conditionally next; content frontier on CPU independently; AV1 after device evidence; rewrite deferred. Ties need a decision-changing experiment rather than arbitrary decimals. If GPU unavailable, advance CPU content/verification screens and UX while blocked, not repeated device-refusal benchmarks.

## Prospective UX task screen

No analytics or real participants measured yet. Compare 1533d91 against guided candidate on the same installed hardware and same video. Tasks: open single video, choose a budget, start CPU; inspect GPU and start a matching tested device; handle no matching device; handle multiple devices; change codec, split or threads after evidence; cancel; locate output; batch choose CPU or explicit GPU. Screen 5–8 consenting first-time users if available, on local synthetic/sample media, counterbalanced order; not a population estimate. Record task completion without assistance, actual backend in EncodeReport vs intended backend, time from loaded source to save dialog, setting mistakes and backtracks, brief explanation of estimate vs guarantee. Proposed screening thresholds: zero wrong-backend launches and zero unsafe publications, at least 4/5 unassisted success (if five users), median setup time lower than baseline; report individual outcomes and uncertainty. These are proposed UX screen rules, not adopted release criteria. Automated control tests only cover reachable states, not usability.

## Current exact implementation and evidence

29c8d02: short-test pass results, deduplicated known hardware names; only exactly one matching eligible backend exposes pinned GPU save. CPU remains explicit. No launch at diagnostic time, no speed claim, no silent fallback. Guided path uses device defaults, not the advanced fast checkbox; actual hardware trial requalifies. Clears evidence on new source or rerun, cancels do not produce passed evidence. Matching/threads/split/pending-target guard checked each time; multiple matching candidates not ranked. CPU preflight timing explicitly labeled. Desktop smoke injects synthetic diagnostic result states, tests unique/multiple/cleared and split gate, min-window layout. This is simulated qualification evidence, not GPU success.
1533d91 exact Windows 46030665849 completed success (WPF small-window + real media + integration + package); artifact 15213833997 308321 bytes SHA256 98d43abbdca4adc75e40ea714fd10c76d294d2bca49d9beb60498d8575ade2c7, still nested.
8d7236f exact Windows 46031595588 failed WPF control test "Batch has distinct primary action", before packaging. Runtime StartButton.Content assigned stale wording even after resource changed. dacd9b1 fixes idle and ready-count dynamic text; 859829f updates ready-count real-media assertion. New exact CI required; no single-extraction download verified yet. No change to encoder defaults, version, release, or publication gates.


## 2026-11-28 verified single-extraction checkpoint

Exact `859829f32f4d00b2f9d58242313e1310b53972f2` Windows CI [46032382823](https://github.com/WhoSia/VANTA/actions/runs/46032382823) completed successfully. Build, Core smoke, WPF control and real-media tests, FFmpeg integration, ten-bit/HDR refusal, local package installation, portable preparation and artifact upload all passed. [Portable download](https://github.com/WhoSia/VANTA/actions/runs/46032382823/artifacts/15214708794), 306599 bytes; Actions-reported SHA-256 `946b138b9b961538d94ef96163ab35ee5bdc0a2f708f5eeaa1417e3064832402`; expiry 2026-12-04T16:23:45Z. Extract once into a new folder. This supersedes previous download guidance; independent download-byte inspection and owner-PC acceptance were not performed. Physical GPU throughput remains unverified. No version/default/release change.


## Next UX experiment: co-locate speed choices and device checks

Move the existing GPU-check control into the speed section, with a persistent localized next-action guide for no source, no passed test, one/multiple matching devices, incompatible codec, split/manual threads and busy state. Retain explicit CPU action, hardware trial requalification, no speed ranking or automatic start/fallback. Test synthetic evidence states and keep minimum-window and real-media checks. No new dependency or default. This is a source candidate; actual WPF execution and user task success still require evidence.


## Stage-overlap reanalysis — 2026-11-28 (existing measurements, not new encodes)

Recomputed from stage-pipeline-a3ba38f.json (exact C# Windows 46028905424, 4 logical processors, two 180-frame synthetic AVC fixtures, same H.264 veryfast 810p/1791kbps and four requested threads, three paired repetitions). Every per-job output SHA matches within pair.

| Rep | Serial s | Overlap s | Wall-time reduction |
|---:|---:|---:|---:|
| 0 | 5.3089699 | 3.7174876 | 29.9772% |
| 1 | 4.2120480 | 4.0045758 | 4.9257% |
| 2 | 4.3167716 | 3.7242559 | 13.7259% |

Median reduction 13.7259%, below prospective 15% median screen. Three repetitions of the same two fixtures do not establish population-level evidence. Median per-job serial encoding share 55.1173%; validation share 39.9818%. Median stage durations serial -> overlapped: encoding 1.2723562 -> 1.39605045 s; validation .90553085 -> 1.08090805 s. This suggests resource contention during overlap, not a proven causal attribution. Batch makespan still improves in all three pairs; stage durations are not additive under overlap.

Conditional planning calculation for a serial job: if fraction f of total time belongs to one stage and that stage alone is made k times faster with all other costs fixed, reduction = f*(1-1/k). Median shares imply 19.9909% total reduction if validation halves, 27.5586% if encoding halves. These are hypothetical sensitivity results for the measured short fixtures, not predicted speedups, not additive to overlap results.

Decision: retain overlap as explicit experiment; no default promotion. Prioritize exact combined-validation paired full-job comparisons and Arc 140T qualification/throughput on representative media. Next discriminating factorial: serial vs overlap crossed with baseline vs combined validation; hold encoder settings, source and per-job output SHA constant, reverse order by block, track wall time, per-stage durations, CPU/RSS/I/O and verification wait. Repeat on long natural media, then separately on available real GPU; do not pool synthetic, derivative or device groups. Predeclare gate and retain all failures; compare relative gain and absolute time. If overlap loses due to CPU contention, test a lower-cost resource policy only with measured bottleneck evidence. No new execution in this reanalysis.


## Owner UX feedback 2026-11-28: default restoration and bounded device check

Owner reports orange codec-change UI, lengthy device experiments, confusion from research benchmark. Remove fixed orange action/focus accents; explicitly label selected vs custom settings and offer balanced default reset (including automatic threads and split off). Move synthetic benchmark into collapsed research/diagnostics section; clarify existing resident action is a full save, not a short test. Ordinary GPU check uses an 8-second overall diagnostic budget (2-second listing and up to 2 seconds per listed candidate, remaining budget bounded); cancellation/process cleanup can extend elapsed. Prioritize active codec, retain per-device results and mark untested/timeouts as unknown. Interactive first video triggers once per matching FFmpeg path pair per window; later videos reuse advisory session evidence, manual check resets it, real jobs requalify. No automatic encode, no CPU fallback, no speed claim, no change to full validation. Automatic check currently occupies existing cancelable task state; nonblocking discovery is a follow-up. No physical GPU test in this change. WPF tests use noninteractive constructor with auto check disabled, so actual auto device path needs separate validation.


## Automatic resident path candidate (owner request)

Preflight only after explicit GPU save: keep exact backend requalification, then inspect input and try up to 12 frames of the actual input through hardware decoder/filter/encoder with a five-second deadline, temporary file and independent codec/height/frame-count/strict-decode check. If unsupported, refused or timed out, choose same GPU encoder with CPU decoding before actual full encode. Explicit user cancellation and source-change errors propagate; never retry a failed full job or fall back to CPU-only. Report actual path and separate qualification time. Short sample is compatibility evidence, not measured speed or whole-file proof. Explicit full-video resident trial moved into research area. CPU sample verifier positive/negative controls included; actual device behavior unverified. Scope: single-video guided and explicit basic GPU buttons only; batch auto path deferred. No version or validation gate change.


## Local 12-frame compatibility probe cost, CPU proxy (2026-11-28)

FFmpeg 7.1.5 Linux; 1440x810 30fps synthetic 4s AVC source generated using testsrc2, libx264 ultrafast 4 threads yuv420p. Source SHA-256 77f1ccfe566a26edfc26b0d5036320bab39fe71fc34378448b6b578fd53358c6. Same ABR 1791kbps, veryfast, 4 threads, yuv420p, fps passthrough, x265 pools=4:log-level=error. Compare 12-frame bounded prefix and 120-frame full fixture, two reversed-order repetitions per codec. Timing sums actual encode, independent ffprobe count/height/codec query and strict output decode; no full VANTA clock/audio/publication/SSIM tests. All eight outputs passed count and height controls and strict decode. CPU only, no hardware performance or time guarantee.

| Codec | Rep | Frames | Encode s | Probe s | Strict decode s | Total s | Bytes |
|---|---:|---:|---:|---:|---:|---:|---:|
| H264 | 0 | 12 | .293958 | .110421 | .092989 | .497368 | 84603 |
| H264 | 0 | 120 | .788503 | .299968 | .183048 | 1.271520 | 888301 |
| H264 | 1 | 120 | .747044 | .273041 | .186805 | 1.206890 | 888301 |
| H264 | 1 | 12 | .152196 | .094456 | .153597 | .400248 | 84603 |
| HEVC | 0 | 12 | .422696 | .103849 | .088198 | .614744 | 49919 |
| HEVC | 0 | 120 | 1.296706 | .411938 | .254930 | 1.963574 | 890361 |
| HEVC | 1 | 120 | 1.622529 | .410180 | .211775 | 2.244483 | 890361 |
| HEVC | 1 | 12 | .294757 | .090935 | .079104 | .464796 | 49919 |

Short-prefix median .448808s AVC, .539770s HEVC versus 1.239205s and 2.104029s full short fixture. Startup and flush dominate the sample; a 10x frame-count reduction is not a 10x time reduction. This supports bounded probe cost exploration only, not proof of GPU latency. Actual resident candidate uses 5s cancellation deadline; cleanup can extend it. Keep diagnostics summary short in ordinary UI, raw output in research area. Prefer explicitly selected backend on manual recheck. Next test actual hardware and long clips; compare cost of qualification vs avoided transfers. No automatic speed ranking from short test.


## Nonblocking discovery / exact predecessor checkpoint

edbc102 exact Windows 46122949379 passed all stages; artifact 15254264525 309458 bytes SHA256 dd7a292167ac3860ccbcc4964abc0caf9c67a42b1e34aada786443133d6b5731. Automatic first-load check now has separate cancellation/task ownership from foreground analysis or encoding. CPU and settings remain enabled, advisory results apply only to current toolchain while idle, no status overwrite. Cancel and join discovery before starting full encode, new source probe, manual diagnostic, benchmark or batch modal; closing requests cancellation and keeps window until cleanup. No overlapping background encoder with full job. Deterministic injected pending diagnostic plus real CPU encode smoke verifies availability and cancel/join; no device result inference. Discovery may still impose cleanup latency when starting a job. Candidate not yet executed. No release change.


## Fixed-output short qualification verifier screen (local, 2026-11-28)

Actual FFmpeg 7.1.5 Linux, 1440x810 generated samples, 4 fixtures × 3 reversed-order pairs, 24 validation-only executions. Baseline separately decodes via ffprobe count_frames and strict ffmpeg; candidate uses metadata-only ffprobe and final strict FFmpeg progress frame count, with fps_mode passthrough. All codec/height/frame counts and fixture SHA checks agree; both reject 7-frame negative against 12-frame requirement. Raw seconds rounded to ns, fixture digests and argument recipe in `sample-verifier-local-20261128.json`.

| Fixture | Baseline median s | Candidate median s | Median paired reduction |
|---|---:|---:|---:|
| avc30 | 0.217780 | 0.147265 | 22.00% |
| hevc60 | 0.178516 | 0.148277 | 15.26% |
| avc-vfr | 0.179740 | 0.174331 | 3.01% |
| avc-short | 0.159417 | 0.142496 | 10.61% |

VFR first candidate is slower (0.211430 vs 0.163398 s). Absolute median differences all below 0.1s; no broad speed claim or automatic promotion. Investigate final progress parsing, malformed/truncated samples and driver-specific output before adopting. More valuable than sub-100ms startup savings: avoiding double full-media decoding, measuring combined validation under natural long clips and qualifying real devices. No full validation gate change. Distinguish this actual local experiment from CI result and device qualification.


## Batch auto-path and 2x2 scheduler/validation factorial candidate

Batch UI explicitly chooses GPU device, then by default uses bounded per-item resident qualification; incompatible/refused prefix chooses same GPU with CPU decode, not CPU-only, while explicit required resident, fast preset and overlap controls are placed in collapsed research area. Existing public API defaults remain unchanged. Preserve job codec/height/rate, all preflight queue family gates, full validation and no-overwrite. New auto+explicit conflict and mismatched queue refusal controls. No actual GPU evidence.

Extend CPU-only synthetic stage pipeline from 3 baseline pairs to balanced four-cell rotation (four blocks; 32 actual encodes if all complete). Same 810p 30fps AVC/AAC inputs, requested four encoder threads, exact SHA equality across all four cells, independent source/output clock, audio payload/decoded identity and source SHA checks. Factors: serial vs overlap and baseline vs combined single-decode + interleaved AAC validation. Report per-cell wall time, per-job report, stage events, paired reductions and additive interaction in seconds T11-T10-T01+T00; negative indicates extra combined savings beyond additive model. Four blocks each order position balanced, not independent source population. 15% median gate screen only; no production default or version change. Candidate requires exact Windows CI and stage-pipeline CI; no results yet. Combined research path intentionally requires AAC fixtures with supported track counts, not a general batch mode.


## Exact a498b0d completion and fixed-rate frontier reanalysis (2026-11-30)

Windows CI 46123747961 success, artifact 15254448602 (314721 bytes, SHA256 8ea373aecc1939b80bcabc6ece03c17997c078a78dd3ce8107a882394d6f0d9a). Synthetic throughput 46123748003 job 140913657502 success; 42 preset and 24 motion-search encodes, 136 parsed log rows retained including all rejected comparisons. No new physical GPU evidence. Pair grouping keeps distinct anchors; two repetitions per group, median equals arithmetic mean. No population confidence claims.

| Lane / fixture / candidate / anchor | Matched | Median total reduction | Range |
|---|---:|---:|---:|
| FRONTIER / motion-1080p60 / libx264 / fast /  / 10000 | 2/2 | 53.86% | 49.45% to 58.28% |
| FRONTIER / motion-1080p60 / libx264 / veryfast /  / 10000 | 2/2 | 61.97% | 55.91% to 68.03% |
| FRONTIER / motion-1080p60 / libx264 / superfast /  / 10000 | 0/2 | 75.29% | 71.42% to 79.17% |
| FRONTIER / motion-1080p60 / libx265 / fast /  / 10000 | 0/2 | 28.84% | 17.54% to 40.15% |
| FRONTIER / motion-1080p60 / libx265 / veryfast /  / 10000 | 0/2 | 39.69% | 30.81% to 48.57% |
| FRONTIER / motion-1080p60 / libx265 / superfast /  / 10000 | 0/2 | 50.10% | 42.66% to 57.54% |
| FRONTIER / mixed-1080p30 / libx264 / fast /  / 10000 | 0/2 | 38.81% | 36.29% to 41.32% |
| FRONTIER / mixed-1080p30 / libx264 / veryfast /  / 10000 | 0/2 | 51.13% | 50.07% to 52.19% |
| FRONTIER / mixed-1080p30 / libx264 / superfast /  / 10000 | 0/2 | 61.80% | 59.73% to 63.87% |
| FRONTIER / mixed-1080p30 / libx265 / fast /  / 10000 | 0/2 | 19.89% | 15.52% to 24.26% |
| FRONTIER / mixed-1080p30 / libx265 / veryfast /  / 10000 | 0/2 | 28.29% | 24.28% to 32.30% |
| FRONTIER / mixed-1080p30 / libx265 / superfast /  / 10000 | 0/2 | 39.67% | 36.28% to 43.07% |
| FRONTIER / high-rate-1080p120 / libx264 / fast /  / 10000 | 0/2 | 41.60% | 40.99% to 42.20% |
| FRONTIER / high-rate-1080p120 / libx264 / veryfast /  / 10000 | 2/2 | 53.96% | 53.46% to 54.45% |
| FRONTIER / high-rate-1080p120 / libx264 / superfast /  / 10000 | 0/2 | 68.17% | 67.92% to 68.43% |
| FRONTIER / high-rate-1080p120 / libx265 / fast /  / 10000 | 0/2 | 11.40% | 10.71% to 12.10% |
| FRONTIER / high-rate-1080p120 / libx265 / veryfast /  / 10000 | 0/2 | 27.14% | 26.37% to 27.90% |
| FRONTIER / high-rate-1080p120 / libx265 / superfast /  / 10000 | 0/2 | 35.66% | 33.18% to 38.14% |
| MOTION_SEARCH / motion /  / diamond / base /  | 2/2 | 4.40% | 3.79% to 5.02% |
| MOTION_SEARCH / motion /  / subme1 / base /  | 2/2 | 28.17% | 27.88% to 28.45% |
| MOTION_SEARCH / motion /  / diamond / superfast /  | 0/2 | -38.74% | -39.53% to -37.95% |
| MOTION_SEARCH / motion /  / subme1 / superfast /  | 2/2 | -4.25% | -5.11% to -3.40% |
| MOTION_SEARCH / mixed /  / diamond / base /  | 2/2 | 3.40% | 2.47% to 4.32% |
| MOTION_SEARCH / mixed /  / subme1 / base /  | 2/2 | 15.60% | 14.30% to 16.91% |
| MOTION_SEARCH / mixed /  / diamond / superfast /  | 2/2 | -21.12% | -21.38% to -20.85% |
| MOTION_SEARCH / mixed /  / subme1 / superfast /  | 0/2 | -5.81% | -6.67% to -4.95% |
| MOTION_SEARCH / texture /  / diamond / base /  | 2/2 | 4.01% | 3.72% to 4.30% |
| MOTION_SEARCH / texture /  / subme1 / base /  | 2/2 | 32.17% | 31.90% to 32.44% |
| MOTION_SEARCH / texture /  / diamond / superfast /  | 0/2 | -51.04% | -52.28% to -49.81% |
| MOTION_SEARCH / texture /  / subme1 / superfast /  | 0/2 | -6.72% | -6.85% to -6.60% |

Only 3 of 18 fixed-rate groups meet both matched repetitions and 15% median reduction (AVC fast and veryfast motion-1080p60, AVC veryfast high-rate-1080p120). Mixed input fails the matching gate across all fixed-rate presets tested; retain default quality policy. Motion-search comparisons must stay anchored separately; faster versus veryfast is not faster versus superfast. Need held-out natural inputs and symmetric/one-sided quality analysis before adoption. Batch auto-resident and balanced 2x2 factorial 56ae269 now main; pending exact CI. No release change.


## Independent local 810p low-rate motion-search counterexample (2026-11-30)

12 actual encodes, two 1440x810 30fps 2s silent synthetic fixtures (mixed gray/motion and seeded noise), two reversed-order repetitions, H264 1791kbps 4 threads, FFmpeg 7.1.5 Linux 4 CPU quota. Timed encode + independent output decoded clock + strict decode; SSIM and SHA outside. Exact decoded clocks and counts 60/60; source bytes unchanged; all outputs decoded. Not full C# or natural corpus, no audio, no GPU. Recomputed symmetric and directional gates (size <= +5%, mean >= -.001, worst >= -.005).

| Fixture | Anchor | Candidate | Matched | Directional | Median reduction | Mean SSIM delta |
|---|---|---|---:|---:|---:|---:|
| mixed | base | subme1 | 2/2 | 2/2 | 17.24% | -0.0001295 |
| mixed | base | superfast | 2/2 | 2/2 | 25.71% | -0.0002167 |
| mixed | superfast | subme1 | 2/2 | 2/2 | -11.25% | 0.0000872 |
| noise | base | subme1 | 0/2 | 0/2 | 21.61% | -0.0011605 |
| noise | base | superfast | 0/2 | 0/2 | 23.20% | -0.0011964 |
| noise | superfast | subme1 | 2/2 | 2/2 | -2.00% | 0.0000359 |

Noise counterexample rejects both subme1 and superfast against veryfast even with directional gate; both reduce time but lose >.001 mean SSIM at same rate. Mixed subme1 passes 15% median screen but slower than plain superfast; no unique speed advantage. Do not promote a global motion-search default. Prioritize content-conditioned policy with held-out natural evidence, and charge sample-selection overhead to total time. Persist raw rows and recipe; no app code or default change.


## Exact 56ae269 completion and GPU preparation reuse (2026-11-30)

Windows CI 46303014005 succeeded, artifact 15327550186 314996 bytes SHA256 420f713d6e9f2687b4811fa7b2c2824cf8c276f4998911fe0a55e0c57856759c. Pipeline 46303013964 job 141471975183 succeeded; all 32 encodes, 4 blocks, identical per-source SHA across cells and cancellation/failure controls. Median reductions vs serial baseline overlap 8.4734%, combined 13.8181%, both 22.5962%; all joint reductions 20.3731%–30.6160%. Additive interaction seconds +.6926965,+.0254824,-.0002186,-.0776823: no consistent extra synergy; first block has substantial overlap penalty. Do not compare against actual default two independent encoders without measuring. Raw 66 parsed log rows preserved in pipeline-56ae269.json. No representative natural cohort or GPU throughput evidence.

Development: automatic resident qualification now shares existing source read lease and exact metadata with full encoding, removes redundant ffprobe and source open per GPU job. No skip of synthetic device initialization or final verification. Validate plan before sample; caller cancellation and stamp failure propagate; same-GPU preflight selection only. Separate internal sample time and external synthetic qualification summed once in report. UI shows actual GPU route and qualification outcome rather than only requested auto path. Added deterministic incompatible/cancellation tests without a physical GPU and localized mock result tests. Windows verification pending; no measured speed claim or release promotion.


## Queue transport candidate: compare against actual two-worker default

Existing 22.60% joint result compared only with serial baseline. Extend separate exact C# queue screen with three synthetic fixtures (1080p60 12s two AAC tracks, 810p30 24s silent, 1080p30 16s AVC source/HEVC output), three rotated repetitions, three policies (actual RunAsync two workers × 2 requested threads; serial × 4; stage overlap+combined × 4). 27 actual encodes if completed. Total requested encoder threads equal; not a CPU utilization cap. All independent output decode/time/payload checks, source SHA, quality SSIM mean/worst, exact output SHA between serial and combined same-thread variants. Compare with actual two-worker policy using both symmetric and directional gates; do not assume thread-dependent bytes equal. Report per-cell and per-job, 15% paired median against actual default, retain failed gates. Combined CPU research chooses interleaved AAC only for supported 1–32-track layouts, single-decode independent per-track path otherwise (including silent); typed bounded buffer fallback enabled. No ordinary production policy changed; natural media and real GPU still open. Candidate pending exact CI.


## Exact 248182c completion (2026-11-30)

Windows CI 46384016893 success, artifact 15358939925, 315446 bytes, SHA256 d29d9e0d6574dea692da1f86a78b938ee5c54d0ca4427f0baf0e5e146eb07816. Synthetic frontier 46384016883 job 141729726954 success; 42 preset + 24 motion-search encodes, 136 log rows retained. Same fixed-rate synthetic cohort, not independent source population. No proof of GPU throughput. Exact heterogeneous queue candidate 3f8d1e4 advanced main after both predecessor runs completed. No version change or automatic production policy promotion.


## Batch GPU guided action candidate

Ordinary single-window passed advisory diagnostics now transfer to batch on matching FFmpeg/FFprobe path pair. If absent, batch starts independent bounded automatic discovery after queue analysis; CPU/settings remain available, cancel/join before new add or encode, closing cancels and keeps window during cleanup. Advisory only, real selected GPU qualification still mandatory for every job. Bottom shortcut only for exactly one tested backend compatible with every ready plan and Auto threads, no automatic ranking, codec change or CPU-only fallback. Manual device path remains independent. Pending/selected GPU progress states count as running. Deterministic injected UI tests cover pending CPU availability, unique match, multiple matches, minimum window layout and running lock; no actual physical GPU claim. Source-specific resident qualification remains per-item. Candidate held until active CI settles.


## Actual queue comparator adjudication and focused verification (2026-11-30)

Exact 3f8d1e4 Windows CI 46387936361 success; artifact 15362580357, 315613 bytes SHA256 504cb429c02ddc26717f6f6bc904d8aa8a478ef10be51d03b8e463c1bb4ef0f5. Stage pipeline 46387936448 job 141742877016 success; 32 factorial and 27 heterogeneous queue encodes, 119 raw log rows retained. Joint factorial median 21.5989% vs serial. Heterogeneous queue combined median 17.9896% vs serial but only 4.9625% vs actual two-worker default (range 2.0359–6.1697%). All 3 pairs passed symmetric and directional size/SSIM gates and same-thread serial/combined SHA; all independent validation controls passed. REJECT replacing ordinary two-worker queue with combined stage pipeline at 15% gate. Preserve both existing policies; focus on changing only verifier in two-worker lane. Four rotated pairs x 3 heterogeneous inputs x 2 policies (24 encodes), same 2 threads per job, strict independent checks and exact SHA against existing policy. Full comparator remains selectable without focus environment variable; automatic workflow runs focused comparison instead of redundant 27-encode comparator. No production default change. Existing frontier run 46387936425 not canceled; no new frontier needed for Batch/UI-only changes. GPU UI candidate included; new Windows CI required. No owner PC acceptance.


## Frontier replay closure and research execution economy

Exact 3f8d1e4 frontier run 46387936425 job 141742877034 completed success, 136 log rows / 66 encodes. Qualifying groups: FRONTIER|motion-1080p60|libx264|fast||10000 median 47.59%; FRONTIER|motion-1080p60|libx264|veryfast||10000 median 59.20%; FRONTIER|high-rate-1080p120|libx264|veryfast||10000 median 46.89%; MOTION_SEARCH|motion||subme1|base| median 23.82%; MOTION_SEARCH|texture||subme1|base| median 30.74%. Same synthetic cohort, not generalization. UI/Batch-only 94f2e97 triggered Windows 46390010972 and pipeline 46390011009, no new frontier. Preserve evidence from completed runs instead of changing Encoder.cs or Program.cs merely to trigger unchanged comparisons. Continue representative sources and targeted verifier tests. Existing frontier trigger paths unchanged, not disabling regression coverage.


## Exact 94f2e97: product pass, focused queue counterexample (2026-11-30)

Windows CI 46390010972 success, artifact 15364585186 318360 bytes SHA256 9e82fac0ea600271d01387b304f5dd57ca3a91a397d32c6b30aecd8e4ba86899. Stage run 46390011009 job 141749818302 failed after completed 32-encode factorial (joint median 20.1836% vs serial) and first 6 focused queue encodes. 78 partial log rows retained. First paired wall times 39.6457512 vs 34.1333381s, ~13.90% reduction, NOT a completed performance screen. Motion and HEVC exact; silent mixed AVC output 15461907 vs 15461729 bytes (-178 bytes), mean SSIM .9994559625 vs .9994559667, worst .9978165 identical. All six independent decode/timeline and applicable audio hash checks passed. SHA mismatch cause unresolved; same requested encoder threads does not establish deterministic output under competing execution. Preserve failed strict SHA gate. New three rotated A/A/B blocks (27 encodes) measure baseline variation, compare candidate against both baseline outputs, log per-job deltas and unresolved stable-A/A mismatch; separate matched screen from strict exact screen. Strict exact gate remains necessary for promotion; no automatic promotion or weaker production validation. No change to runtime encoder. Local A/A proxy attempt could not start streaming container; no local result claimed. Existing 94f2e97 verified package remains recommended.


## Local A/A smoke follow-up

After the initial streaming limitation, ordinary synchronous container execution completed six real FFmpeg encodes. Linux FFmpeg 7.1.5, two concurrent H264 veryfast 6 Mbps jobs, two requested threads each, two silent 2s fixtures (810p30 gray/motion, 1080p60 motion), three repeated identical baseline queues. Both fixtures had identical SHA across all three repetitions and strict decode succeeded. Encoding-only wall times in raw file; not complete C# queue or same Windows fixture duration. No evidence of baseline variability in this limited proxy, so Windows mismatch remains unresolved. Do not relax exact promotion gate. Raw recipe and rounded time rows preserved.


## 2026-11-30 compilation correction and evidence audit

Exact bf984d8 Windows CI 46392580730 and stage pipeline 46392580617 failed compilation of QueuePolicyScreen.cs line 88, CS0136 for matched/directional. Desktop build/core/WPF/real media passed; no A/A/B encodes executed and no new package. Rename focused-block locals while retaining JSON field names and both gates. No runtime change. Previous local-aa-20261130.json is marked unverified-transcription: original execution transcript not available to this audit; do not rely on those numerical results until independently rerun. 94f2e97 remains verified product build. No default promotion.


## Local evidence recovered and decoder-thread screen

Recovered /tmp/vanta-aa/run.py, results.json, six outputs and two source MP4s from actual container. All eight file SHA256 values, output byte sizes and recorded times match prior transcription to rounding; restore the limited local A/A evidence status. Separate actual 32 timed strict decoded-clock processes (16 two-worker queues, four rotated blocks) used those two 2s silent outputs, Linux FFmpeg7.1.5 cgroup 4 CPUs, automatic versus input decoder threads 1/2/4. All clocks/ordinals exact to reference and strict exit/stderr success. Median paired wall reductions -48.4072%, -12.7482%, +6.7804% respectively; 4-thread range -10.1128% to +16.3365%. No full-job or audio evidence. Reject fixed decoder thread cap as current default, preserve automatic. Results in decoder-thread-local-20261130.json. No new heavy CI triggered by this docs-only seal. Windows compile correction CI remains independent.


## Exact 843e05b: baseline nondeterminism and verifier isolation (2026-11-30)

Windows CI 46394079758 success; artifact 15364874464 318344 bytes SHA256 1c30de32b9f3228a01b1477653bd7b6553a45dff3ce6f38cbd026e160de604ec. Stage CI 46394079759 job 141763518738 success: 32 factorial and 27 A/A/B encodes; all independent integrity checks passed. Factorial joint median 21.1128% vs serial. A/A/B candidate median 17.1096% vs average two baselines (12.4520–24.3952%); all symmetric/directional quality size matches, exact gate 0/3 and unresolved 1/3. Silent mixed AVC A/A hash differed in 2/3 blocks (178-byte difference); in block 2 stable A/A differs from B at equal bytes and equal mean/worst SSIM. Existing encoder variation established; cause of every B difference not established. No promotion. Preserve 119 raw rows. Next automatic queue lane creates three ordinary outputs once, holds read-only leases, runs 27 verification-only passes (baseline, single-decode per-track, interleaved with typed fallback; three rotated blocks; two concurrent jobs); exact source/output SHA each lane, existing oracle prior to timing, reports per-job and queue timing. No encoding contention during replay: isolate verifier performance, not full-job speed; no production change. Old A/A/B and full comparator remain manually selectable, existing 32 factorial regression retained. Candidate pending compilation and execution.


## 2026-12-01 immutable verifier result and explicit preview candidate

Exact d7c1e9a Windows 46399110767 success; artifact 15367894920 318356 bytes SHA256 3ba1985c80a4bdf7017ba603d4fac73c5875eff4bfbf358a0a9fab28761333e4. Stage 46399110819 job 141780625283 success; 111 raw rows; 32 factorial encodes (joint 19.5471% vs serial), 3 fixed output encodes and 27 replay verifications. Single-decode median 46.4861% [44.7673,55.3327], interleaved 50.1862% [45.7723,55.8707], exact bytes in every replay and no interleave fallback. Isolated validation only. A/A/B full queue gate still failed, no default promotion. Add explicit CPU-only batch preview using existing autoCombinedValidation, separate ordinary history/ETA, completion label, terminal cleanup including hardware route states, and row tooltip. Tests include two actual preview outputs and immediate cancellation; pending CI. User asked to consider version promotion, not authorize number change. Draft review only.


## 2026-12-02 verified batch preview and single preview candidate

577989d exact Windows 46583897909 pass, package 15456896456. Stage 46583897879 job 142424941237 pass: 111 rows, factorial joint 22.8405% vs serial; immutable verifier replay 27 jobs, single median 45.2174%, interleaved median 47.7073%, all replay exact. Preserve repeated evidence without generalizing to all footage. Add single-video explicit accelerated verification via a public facade over the same internal CPU continuous verifier (no Encoder.cs or Batch.cs algorithm change); advanced save action, split/target/CPU-only guards, no ordinary timing update, actual result label and cancellation. Pending exact Windows CI. No 0.5.0 approval. No physical GPU performance or owner acceptance claim.


## 2026-12-02 next experiment protocol freeze

Single preview 8a69062 CI 46677748567: desktop/core/WPF/real media steps pass, full run in progress. Predeclare exact-public-API whole-job screen on four previously acquired pinned derivatives; historical NASA access failures remain explicit. See public-preview-protocol.md. No default or version change, no claim of new public results.


## Public-preview execution and evidence audit

Exact fd370eb public-preview workflow 46678941881 queued, synthetic cohort 46678941758 in progress, Windows 46678941648 pending. Prior single-preview 46677748567 still in progress at observation; no completed package yet. New four-shard product API experiment predeclared in 437eeb6, comparator 09e2f3e, workflow fd370eb. Add reported-evidence auditor (local Python 3.13.5: py_compile, valid synthetic case, eight invalid cases, missing-shard aggregate all passed); local script SHA256 b7b234af2bb171a8f910cd8d86689e827e4497ad03701e7c4e0a49702fc51d1a. No actual public media result yet. Auditor recomputes paired summary and strict gates from logs, not independent verification of artifact media bytes. No release authorization.


## Single preview verified; first public preview shard adjudicated

Exact 8a69062 Windows 46677748567 success; artifact 15505286607 (320201 bytes, SHA256 da0cdda7c1a6824441a7bab825fd582d33fc545f6cb028a5b7c77f0a374a24f4). Public fd370eb 46678941881 animation-bbb job 142754565601 success, 19 COHORT rows, ten actual encodes. 5/5 exact and symmetric matched, median whole-job reduction 5.2184%, min -3.4555%, max 7.0253%. No speed gate. Source 7s 1280x720 24fps 1 AAC, ordinal-CFR derivative. FFmpeg9.1, 4 requested threads, H264 fast 1261003 bps. Negative result retained. Other three shards not yet complete; no aggregate result. No default/version change.


## Additional completed public preview shards

waterfall-portrait: exact fd370eb run 46678941881 job 142754565863 success; ten encodes, 5/5 exact, 5/5 matched, median 4.4536%, range 3.7189% to 11.4763%, strict speed gate false. Preserve raw 19 rows.
screen-recording: exact fd370eb run 46678941881 job 142754566003 success; ten encodes, 5/5 exact, 5/5 matched, median 6.8009%, range 5.0086% to 38.5443%, strict speed gate false. Preserve raw 19 rows.

Slow-motion drops shard remains in progress at observation. No aggregate gate or version promotion. These are normalized public-content derivatives, not unseen natural footage or native compatibility evidence.


## Completed fd370eb product-preview evidence

Windows 46678941648 success; artifact 15504757872, 320178 bytes SHA256 ca1cf67a29dfc1221eb1ae7239e5c46cc115bab4d70fa5eab51ab0eeabb9d673. Public 46678941881 all four shards succeeded (40 encodes, 20/20 exact and matched, 0/4 strict speed gates). Medians animation 5.2184%, waterfall 4.4536%, screen 6.8009%, drops 4.4132% (drops job 142754566098, 19 rows). These are previously observed short normalized public derivatives, not unseen natural footage. Synthetic 46678941758 job 142754565286 success, 57 rows, 30 uninstrumented plus two traced encodes; 15/15 exact and matched; medians NTSC 720p two audio 20.2838%, mixed HEVC 10.7809%, silent 4K 19.9210%, 2/3 matched speed gates. Keep explicit opt-in; reject universal promotion. Public and synthetic cohorts not pooled. Physical GPU and owner acceptance open. No version change.


## Public whole-job time attribution

Recomputed from all 20 measured pairs at fd370eb, no new encodes. Decompose each paired total reduction exactly into validation, encoding, and residual contributions divided by baseline total. Medians are separate marginal summaries and do not necessarily add. Observed encoding variation is not a causal gain of changing verification; use paired decomposition only to diagnose where wall time differs. Source cohort is short and previously observed. New motion screen predeclared in 0917f4f, implementation 34ae9fc, workflow a2454b9. No promotion.

animation-bbb: baseline validation share 29.25%; validation-stage reduction 19.61%; whole-job median 5.22%; observed validation contribution 5.76 percentage points; encoding -0.50 pp; residual 0.16 pp.
waterfall-portrait: baseline validation share 29.61%; validation-stage reduction 15.44%; whole-job median 4.45%; observed validation contribution 4.53 percentage points; encoding 0.22 pp; residual 0.00 pp.
screen-recording: baseline validation share 19.61%; validation-stage reduction 29.56%; whole-job median 6.80%; observed validation contribution 5.84 percentage points; encoding 1.43 pp; residual 0.03 pp.
slow-motion-drops: baseline validation share 18.14%; validation-stage reduction 27.08%; whole-job median 4.41%; observed validation contribution 4.88 percentage points; encoding -0.38 pp; residual 0.01 pp.


## 2026-12-02 public motion transfer completed

Exact a2454b9 public motion transfer run 46681967576 succeeded all four shards (36 encodes; 36 comparisons; 96 log rows). No universal motion setting, no default change. Veryfast -> subme1 meets 3/3 matched and >=15% median on drops only; superfast is faster there (35.03% vs 27.07%), so subme1 has no matched speed advantage over superfast in this cohort. Waterfall speed gains fail quality/size matching. These are known normalized public derivatives, not held-out footage. Preserve every pair.

- animation-bbb: veryfast->subme1: 10.58%, 3/3 matched; veryfast->superfast: 12.45%, 0/3 matched; superfast->subme1: -3.08%, 0/3 matched
- waterfall-portrait: veryfast->subme1: 15.73%, 0/3 matched; veryfast->superfast: 23.34%, 0/3 matched; superfast->subme1: -8.42%, 3/3 matched
- screen-recording: veryfast->subme1: 9.90%, 3/3 matched; veryfast->superfast: 6.25%, 0/3 matched; superfast->subme1: 0.59%, 0/3 matched
- slow-motion-drops: veryfast->subme1: 27.07%, 3/3 matched; veryfast->superfast: 35.03%, 3/3 matched; superfast->subme1: -9.45%, 3/3 matched


## 2026-12-02 verified architecture milestone

Exact 7d754da Windows CI 46683759888 success; artifact 15507932280, 323189 bytes, SHA256 c7bd48283b5bb4a9b25201100b6937e3cb1dd26a9c5f587785ecb90c8fbc6ce5. Full desktop/core/real media/integration/package tests pass, including policy boundary controls. Synthetic encoder throughput a2454b9 and 7d754da both passed, 66 encodes each and 136 rows each. Same five matched >=15% groups in both; 7d754da AVC fast motion 47.49%, veryfast motion 58.58%, veryfast120 53.28%, subme1 motion 30.18%, texture 32.01%. Not a paired before/after architecture performance experiment; no speed improvement attributed to refactor. Public motion transfer still rejects universal custom mode. Default, version, physical GPU and owner gates unchanged.


## 2026-12-02 owner performance budget

Four old CI runs at 61bb0d8/fc43a83 failed CS0136 in test only. e0f20ff repair, Windows 46868176088 in progress; d8a5600 path-free result export, Windows 46868458175 pending. Derived 20-pair encoding break-even budget, not measured new speed. See owner-performance-budget.md. Separate actual GPU acceptance and source identity confirmation. No default or version change.


## Owner-reported verification bottleneck (2026-12-02)

Owner reports approximately 1–2 min encoding ~1GB, verification equal or longer; exact route, duration, timing and source metadata not yet recorded. Reprioritize validation on large files and GPU paths. Exact 889c946 Windows 46871164540 success (staging abandon/cancel/collision/stale/commit/ownership tests), synthetic throughput 46871164493 success, artifact 15599780215 330014 bytes SHA256 d5f0ff0aaea4eaaa5403f9d80ac3c5994fe205b31b9698ebfb0c8486599c74d9. 63d3c84 execution strategy CI still in progress at observation. 9161bf7 explicit GPU combined verification candidate, its CI cancelled by superseding f52e828 push; exact latest Windows 46873581175 pending, large immutable replay 46873581139 started, media scale 46873581263 queued. No measured GPU speed or verification replay results yet. See large-verifier-priority.md. Default unchanged, no version promotion.


## 2026-12-03 verified large-file milestone

Exact f52e828 Windows 46873581175 success; artifact 15599443356, 332012 bytes SHA256 823045a7d6bde7b5157966801176a81e3cee0898190d6a5592ee68774c256307. Execution strategies 63d3c84 Windows 46871288034 and throughput 46871288027 succeeded. f52e828 throughput 46873581283 succeeded. Large immutable replay 46873581139 job 143433839251: 1,202,603,329-byte AVC source, 243,882,641-byte HEVC output, 240s/7200 frames/1 AAC, 4 logical CPUs FFmpeg9.1. One initial encode 251.457s, validation 67.041s, total318.568s. Nine verification-only passes; every source/output SHA stable. Ordinary median 68.352s, single 38.192s, interleaved 37.751s; paired median gains 43.5603% (43.4163–44.6366%) and 44.5386% (44.0688–45.1475%). No fallback. Metadata and publish excluded equally. Physical scale 46873581263 success: 364MB AVC full-job 126.494→110.070s (12.98%), validation42.781→26.151s; 1.203GB AVC full-job138.832→138.191s (0.46%), validation52.457→42.550s offset by encoding variation86.323→95.591s. Both exact, one pair each; 14 short rates and three sparse offsets also pass. Do not pool HEVC replay and AVC whole-job measurements. No universal default, physical GPU or owner-PC acceptance. Raw rows preserved.


## 2026-12-03 source clock alternative — local measured screen

Linux FFmpeg7.1.5, cgroup 4 CPU, two synthetic 1080p 29.97fps 4s AVC silent inputs (CFR120 frames, VFR56), 3 rotated blocks of independent ffprobe reference / FFmpeg strict video-only decoded timestamp stream auto threads / same with 2 input decoder threads, 18 timed processes. Every observed timestamp exactly equals the independent ffprobe baseline at six decimals; source SHA unchanged after every lane. CFR paired medians auto 32.15%, threads2 26.30%; VFR auto 10.24%, threads2 13.76%; VFR auto one repetition slower by ~29.18%. Absolute runs <0.45s. This only tests source clock extraction in isolation, no concurrent output decode, audio, edit lists, negative/corrupt inputs or long media. Not a demonstrated validation acceleration. Retain ordinary independent ffprobe; no promotion. Future screen must compare full combined validation, under concurrent source/output decode, with HEVC, edit-list, VFR and >=1GB cases; require independent reference outside timer and strict failure equivalence. See source-clock-local-20261203.json.

GPU batch preview 07276ad added explicit existing GPU admission + combined CPU verification, no new device throughput claim; exact CI pending.


## 2026-12-03 GPU batch verification and owner UX priority

Exact 07276ad Windows 47088245986 and stage 47088245908 succeeded. Package 15710517675, 332529 bytes SHA256 1a87ffeedfa9baaed5f2679ec7912697d39e871c98655a11e5dfdab5643155eb, expires 2026-12-10 10:47:28 UTC. Stage 111 rows: factorial combined+overlap median 20.2451% vs serial (range 8.91–41.45%); overlap only 10.8329%, combined only 12.8440%. Immutable replay median 42.4058% single-decode, 46.2264% interleaved, exact. CPU synthetic, not physical GPU or whole-job generalization. Owner screenshot indicates QSV HEVC three-row queue, first in timeline stage, other two queued, 7:26 total elapsed. Exact per-stage timing and selected mode unknown. Owner explicitly requests list-first default and automatic GPU integration. 1b6b3e2 default list startup, b4c7940 labeled automatic primary route, 332ccd6 persistent intake and validation elapsed/row evidence. Latest CI 47096787306 pending, intermediate b4c7940 canceled by queue replacement, 1b6b3e2 running. No claim of successful new UX until exact CI. No version promotion.


## 2026-12-04 verified audit regression

Exact c7ee1a5 Windows 47121542888 passed all steps; artifact 15732115507, 336200 bytes SHA256 9c4cdadb4b17b84e450f52104dba3860ad9177e08bf6877eb01bfc32df26e97f; expires Dec10 14:13:24 UTC. A01 caller-list mutation real media, A02 guidance, A03 first stage classifier pass. bbf3d61 Windows canceled; final verified c7ee1a5 contains its changes. bbf3d61 stage 47121287991 job144305692111 passed, 111 rows: joint overlap+combined 18.6774% vs serial (17.4945–21.3737%), overlap 8.1448%, combined10.6809%; immutable replay single45.4265% and interleaved46.7082% (range28.0195–47.5220%), exact. Synthetic CPU, verification-only replay not whole-job acceleration. bbf3d61 frontier 47121287909 job144305691300 passed, 136 rows/66 encodes; no new default. Raw rows saved. New 91d207c advisory executable identity candidate CI 47135633136 running, not yet verified. No physical GPU or owner visual acceptance; no version change.


## 2026-12-07 resumed development — evidence and verification observability

Exact fd12be9 Windows 47136283247 success, all steps, artifact 15740059681 339327 bytes SHA256 e26dfa4c7eea567936230bf5d96bdbf9181efcf91f5215c02b7ab0396b28101c, expires 2026-12-10 15:26:55 UTC. A05/A06/A08 tests passed. 91d207c Windows 47135633136 success. ec66e4d stage 47136048683 job144358322495 success, 111 rows: factorial combined+overlap 21.7771% vs serial, overlap 12.1735%, combined 13.9114%; immutable replay single 47.3182%, interleaved 48.9833% (46.8766–52.9348%), exact. ec66e4d frontier 47136048698 job144358323478 success, 136 rows, 66 encodes. All synthetic, no physical GPU claim. fc4cbc5 bounded actual compared video-frame count UI, exact Windows 47680509943 pending at observation, no change to validation gates. No version change.


## 2026-12-07 concurrent source-clock counterexample

Local actual FFmpeg7.1.5, 4 CPU quota, two 4-second synthetic 1080p 29.97fps silent AVC sources and fixed HEVC outputs. Compared existing ffprobe source + strict FFmpeg output against two simultaneous strict FFmpeg decoders, three paired alternating runs per input (12 timed pairs of processes, 24 child executions). All compared source and output timestamps equal independent ffprobe clocks at six decimals; strict ordinal, count, relative timestamp, zero exits, clean diagnostics and unchanged SHA pass. CFR median paired time reduction -9.9185% (range -27.5942% to +9.4204%); VFR -0.8422% (range -19.5476% to +4.5980%). Negative values are slower. The isolated source-reader gain did not survive concurrent decoding on these inputs. Reject immediate replacement; no production change. Short silent local fixtures, no negative or edit-list controls, no full combined validation or Windows/GPU evidence. See source-clock-concurrent-local-20261207.json.
