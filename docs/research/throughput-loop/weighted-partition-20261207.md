# Weighted partition and queue usability checkpoint — 2026-12-07 KST

Owner requests stronger segmentation algorithms, competing alternatives, feature expansion, human-centered UX and repeated 0–1 evaluation. Approved scope remains unchanged; no release or version increment. C#/WPF and FFmpeg remain. Read engineering rules. Previous e319487 Windows 47684507612 success.

## Weighted planning
ab31d51 implements bounded pure minimax over frame boundary points and strictly increasing positive cumulative costs, with nullable unreachable states, minimum frame interval, 2–16 segments, bounded keyframe candidates. O(N K²) time and O(N K) space. Independent 256 mixed-cost exhaustive small-oracle cases, infeasible, invalid and extreme-cost controls added to existing integration screen. Not wired into production or existing encoder caller; no claimed runtime gain. Current plan minimizes maximum per-segment estimated cost, not worker makespan; for N > W, cost-aware scheduling and actual resource interaction must be evaluated independently. Keyframes are candidates, not proof of closed GOP/random access. No automatic activation.

Upstream references: Av1an scene detection https://rust-av.github.io/Av1an/Cli/scene_detection.html and encoding https://rust-av.github.io/Av1an/Cli/encoding.html ; FFmpeg segment muxer https://ffmpeg.org/ffmpeg-formats.html . Scene cuts and longest-first order are useful precedents; direct seeking, closed GOP, codec/rate-control continuity and error equivalence remain distinct requirements.

## Executed local screen
Linux FFmpeg 7.1.5, CPU cgroup 4 equivalents, silent 640x360 24fps 8s AVC, generated gray 2s + testsrc2 4s + blue 2s. Source 511890 bytes SHA256 46557639d966524feb3888e0af15dfc08616c548c9eeb69e6e37a8676c699e43. 192 frames, candidate points every 24. Generated concat filter with three lavfi inputs, libx264 veryfast CRF18, g/keyint_min 24, sc_threshold 0, threads 4, yuv420p. Read frame best_effort_timestamp_time,key_frame,pkt_size via ffprobe JSON. Fixed weight before trials: for frame i, w_i = totalSourcePacketBytes + frameCount * pkt_size_i, equivalent to half normalized frame count and half normalized compressed bytes. Exhaustive Python oracle over 3 internal cuts, minimum 24 frames, not executed C# planner. Equal cuts [0,48,96,144,192]; weighted [0,72,96,120,192].

All outputs x264 medium CRF23 yuv420p fps_mode passthrough timescale90000. Continuous threads4; split N4 W2 threads2 per encode, equal chronological vs weighted descending estimated cost, safe ordered concat. Part command mirrors current experimental early seek max(0,a/24-1), copyts, trim start max(0,(a-.5)/24), setpts PTS-STARTPTS, frames b-a, no audio. Verify each part frame count then concatenate with per-part duration (b-a)/24. Timer includes encode, part frame counts, concat, output timestamp read and strict full output decode; excludes initial source probe, planner, hashes, SSIM, application metadata/publication and audio (silent input). Every output 192 frames, exact source PTS at six decimals, clean strict decode, source SHA unchanged; separate SSIM all frames. Two reverse-order repetitions, outputs identical by SHA within modes, no damaged-input or unique-frame-content negative controls. This is a command-level proxy, not full VANTA application or Windows/GPU evidence. Partition and order both changed: no isolated causal estimate. No universal performance claim.

| Rep | Mode | Encode + part checks s | Verified proxy s | Bytes | Mean SSIM | Worst frame SSIM | Part times s (chronological) |
|---|---|---:|---:|---:|---:|---:|---|
| 0 | continuous | .375885 | .634107 | 334041 | .997694453125 | .993964 | — |
| 0 | equal | .710110 | .931195 | 334104 | .9976908125 | .993751 | .238220,.408707,.381619,.225327 |
| 0 | weighted | .753976 | 1.024434 | 342705 | .9976863229166667 | .993654 | .329369,.309146,.346038,.353466 |
| 1 | weighted | .779428 | 1.042056 | 342705 | .9976863229166667 | .993654 | .411805,.296059,.316122,.392037 |
| 1 | equal | .808643 | 1.040910 | 334104 | .9976908125 | .993751 | .271704,.423577,.439964,.315436 |
| 1 | continuous | .366578 | .606572 | 334041 | .997694453125 | .993964 | — |

Output SHA continuous 679f3e461c38418270c1e96111282b5c214eb884653d8b935ee07e1d1807b6fb; equal 7e869a7ddc4b6283f007644b8c00d66d0da35bbbb94edadf8ee0de831e2c740b; weighted e035ddf7e3cfbd8ecac0f123f9fde93139f137c5f241f568a581f9f0feabea82. Weighted reduced observed segment max/min duration ratio in both repetitions, but both split modes slower than continuous and weighted not faster than equal. Weighted ~2.59% larger than continuous. Reject promotion. Plan costs and initial analysis add overhead; longer heterogeneous clips, two-by-two partition/order factorial, GOP/preroll, resource contention, held-out clips and explicit matched size/quality tests next. Use existing integrity gates and predeclared speed threshold.

## Feature
d629f6d adds idle-only remove completed queue rows, bilingual label/tooltip, preserves output files and remaining rows, selects next ready item when necessary. Existing real WPF workflow tests cover empty guard, retention of canceled rows and published output files. Queue totals represent retained rows, not lifetime stats. New build CI not yet confirmed. No deletion or encoding changes.

## Provisional LIRA-style assessment
Exact historic LIRA formula unavailable; independent subjective scores 0–1, high favorable, no ungrounded weighted total. L latency, U UX, E evidence, S integrity, F feasibility. Hard gates precede scoring; research priority distinct from production promotion.
| Candidate | L | U | E | S | F | Decision |
|---|---:|---:|---:|---:|---:|---|
| Weighted partition planner | .60 | .20 | .55 | .95 | .95 | implemented research-only; short screen rejects promotion |
| Matched factorial long heterogeneous split | .80 | .30 | .62 | .85 | .75 | next experiment; compare continuous, partition and ordering independently |
| Input preroll reduction with random access proof | .75 | .25 | .40 | .60 | .65 | research, negative controls mandatory |
| Per-segment bitrate budget + quality | .60 | .65 | .40 | .72 | .65 | investigate separately from time |
| Resume verified closed chunks | .45 | .92 | .50 | .55 | .60 | separate manifest/provenance design, no partial continuous resume |
| Remove completed queue entries | .08 | .85 | .95 | .96 | .96 | implemented, pending CI |
| Source/output detail inspector | .10 | .95 | .85 | .94 | .85 | next product UX candidate |
| GPU strict decode verification | .95 | .70 | .25 | .45 | .35 | physical hardware and parity required |
| Continuous encode + overlapping validation | .85 | .75 | .80 | .88 | .80 | retain and measure broader cohort |

No language rewrite, no new default. Follow CI and owner gate before claiming implementation verified.