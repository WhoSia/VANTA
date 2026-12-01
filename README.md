# VANTA

**Video Adaptive Native Transcoding Architecture**

A lightweight, FFmpeg-powered video compressor with adaptive compression planning, granular encoding controls, and audio-video synchronization integrity.

## Status and download

0.4.0 — Adaptive Segmented Encoding & Measured Acceleration (owner-approved 2026-11-25 KST; in development). No tagged release. Latest verified preview d7c1e9a passes Windows CI 46399110767; immutable-output verifier replay 46399110819 passed 27 verification-only jobs, median 46.49% single-decode / 50.19% interleaved reduction in verification-only queue time (not full compression). Prior 843e05b passed Windows CI 46394079758; corrected A/A/B 46394079759 completed all 27 queue encodes, median 17.11% against averaged baseline but exact gate failed. Prior 94f2e97 passed 46390010972 (batch automatic GPU guidance); separate research comparator 46390011009 failed same-thread output SHA equality, not production integration. Previous 3f8d1e4 passed 46387936361. Previous 248182c passed 46384016893. Previous 56ae269 passed 46303014005. Exact synthetic pipeline 46303013964 passed 32 encodes with 22.60% median combined reduction against serial baseline; synthetic only. Previous a498b0d passed 46123747961. Previous edbc102 passed 46122949379. Previous ecd7ad0 passed 46118410177. Previous 859829f passed 46032382823. Previous preview 1533d91 passed 46030665849. Stage pipeline a3ba38f passed 46028905424 (three exact-output CPU pairs). QSV async-depth screen f94ec0a passed unavailable-device controls. Explicit GPU batch UI 0733522 passed stage pipeline 46029485521 but failed minimum-window WPF layout; usability revision 159b7f1 also failed that layout test. Single-extraction portable download 8d7236f and guided tested-GPU shortcut 29c8d02 failed WPF control smoke at stale dynamic CPU batch label, before packaging. dacd9b1 + 859829f fix the runtime label and ready-count test; exact Windows CI 46032382823 succeeded. Intermediate pending dacd9b1 run was canceled by concurrency queue replacement. No physical GPU throughput confirmed. In-app synthetic device benchmark 060506b passed separate device screen but failed desktop build (WPF Thickness constructor). Multi-vendor resident trials and NVIDIA P1 8a7307c fix that build; three vendor device screen 46021906517 passed six CPU controls and eight GPU qualification refusals. Desktop 46021906556 initially failed FFmpeg acquisition HTTP 504; exact retry succeeded. No physical GPU speed evidence. Earlier exact fbe846c synthetic encoder throughput 45879171495 passed 42 preset and 24 motion-search encodes. Exact 001c5bf synthetic throughput 45995622007 also passed 66 encodes. Exact f55a958 synthetic throughput 45999207443 and heavy-media factorial 45999207504 passed (60 actual encodes, 30 exact validation pairs, one of six fixture/codec groups meets median 15% gate). Public confirmation cd51275 run 46002478678 completed four pinned derivative shards, 40 encodes and 20 exact pairs, but aggregate failed on both NASA HTTP 403 acquisitions. Public codec-rate grid 30ae5ec run 46003580028 completed 72 encodes across four pinned derivative shards; aggregate failed on two NASA acquisitions. Reduced-rate candidates did not meet the existing symmetric matching gate. The earlier exact d04b7a6 temporal sample search 45875335703 (3 fixtures) also passed. Motion-search candidates remain research-only. Public confirmation remains blocked by external acquisition; synthetic frontier does not establish general performance. 0.3.0 build 457eb66 remains rollback reference; interactive owner acceptance remains open.

**[Download the verified Windows x64 package (d7c1e9a)](https://github.com/WhoSia/VANTA/actions/runs/46399110767/artifacts/15367894920).** Extract the downloaded ZIP once into a new folder, then run `Vanta.App.exe`. The successful run provides one user-facing artifact (318356 bytes; SHA-256 `3ba1985c80a4bdf7017ba603d4fac73c5875eff4bfbf358a0a9fab28761333e4`; expires 2026-12-07 10:29:11 UTC). CI passed portable structure and package-install tests; downloaded archive bytes have not been independently re-extracted in this session. Optional dependency check: `./Start-VANTA.ps1 -CheckOnly` in the app directory. Requires Windows x64 .NET 10 Desktop Runtime and matching FFmpeg/FFprobe, not the SDK. Optional local installer refuses existing versions. New previews use separate folders. See [distribution](docs/DISTRIBUTION.md). Newer source may be unverified; consult [Actions](https://github.com/WhoSia/VANTA/actions). CI success does not establish interactive desktop acceptance. See the [five-case owner checklist](docs/DESKTOP_ACCEPTANCE.md#030-owner-pc-minimal-handoff-not-executed).

## Current preview

- Single video or independent multi-video batch, up to two concurrent encodes.
- Source-aware bitrate-budget tiers, editable H.264/HEVC codec, preset, height, video bitrate and target-size budget. Quality is not measured by the recommendation heuristic and final size can differ substantially.
- AAC mono/stereo/5.1/7.1 audio copy (or silent; explicit supported surround layouts), 8-bit SDR yuv420p, known stream timing; MP4 output. Unsupported streams or metadata, including display rotation/matrices, are rejected. Not all MP4/MOV/MKV inputs meet these conditions.
- Collision-safe _vanta.mp4 output names, common output directory, per-file overrides, local batch defaults, cancellation, explicit retry, aggregate actual savings, result playback, persistent single-result metrics, result folder and diagnostic copy.
- Continuous encoding default. Optional bounded CFR H.264 video-only split experiment; no consistent speedup demonstrated in matched tests, no automatic selection. Original audio is mapped once.
- Optional encoder thread request (not a CPU cap); explicit single-job hardware encoding and GPU-resident trials for NVIDIA, Intel and AMD, with device qualification and no automatic CPU fallback. Physical GPU success remains unverified. GPU batch UI passed automated desktop CI; interactive owner acceptance remains open. FPS conversion is not enabled.
- Conservative estimated local Windows scratch-space admission (not a quota).
- Live single-job encoding-only ETA with duration-aware warmup, stale-speed reset and sub-percent progress, elapsed time and previous same-setting total reference; per-job batch encoding ETA and observed plan-time ranges; verification phase labels and historical same-setting completion reference; conditional queue duration scenario from prior matching batch references (unknown if incomplete or overrun). Per-job elapsed and validation time, full decode and relative A/V timestamp validation before publication. No overwrite, no telemetry.

## Invariants

Never overwrite the source or existing output. Do not publish until validation passes. Preserve relative stream timing and copied audio; experimental segmentation never relaxes these gates. Distinguish measured, estimated and unknown values. Prefer shared trusted FFmpeg and FFprobe; no silent download or execution of unverified binaries. Record upstream provenance and license obligations before redistribution.

## Development

Main-first, small auditable commits, read-only Windows CI, no bot-authored commits. Documentation-only changes do not trigger CI. Finite release scope; no version, tag or release advancement without owner approval.

[0.4.0 acceptance plan](docs/ACCEPTANCE_0.4.0.md) · [0.3.0 acceptance plan](docs/ACCEPTANCE_0.3.0.md) · [0.2.0 acceptance](docs/ACCEPTANCE_0.2.0.md) · [Development loop](docs/DEVELOPMENT_LOOP.md) · [Validation](docs/VALIDATION.md) · [Assessment](docs/ASSESSMENT.md) · [Release scope](docs/RELEASE_SCOPE.md) · [Acceleration](docs/ACCELERATION.md) · [Recommendation evidence](docs/RECOMMENDATION_EVIDENCE.md) · [Batch UX](docs/BATCH_UX.md) · [Source consistency](docs/SOURCE_INTEGRITY.md)

### Slow compression troubleshooting

Try H.264 with fast (or veryfast), automatic encoder threads and experimental split disabled; compare actual output size and visual quality. HEVC medium may be compute-heavy; no universal speed/quality guarantee. The verified preview includes explicit Speed first shortcut and per-job encoding/validation timing plus applied settings in copied results. The verified preview includes the single-job progress card, encoding-only ETA, elapsed time and in-session same-setting timing reference. The verified build also includes plan-time references and per-job batch ETA; aggregate queue ETA is explicitly unknown. Verification-tail reference is included; newer aggregate queue scenario remains pending. Use the separate GPU trial command after selecting a matching backend; the ordinary save command uses CPU. Hardware diagnostics alone do not start compression. Report actual stage times and settings when investigating owner performance.

### Media scale coverage

Target: hundreds of MB through tens of GB, typical 1080p, common fractional/integer rates and VFR, higher resolutions. See [scale evidence and limitations](docs/research/media-scale/README.md). Local FFmpeg 11 rate checks, physical ~297MB stress input and sparse 5/20GiB chunk offsets passed; exact 7bbe57d C# Windows rate/physical and Linux offset lanes passed (physical 364MB and 1.20GB synthetic inputs); no natural-media or tens-of-GB physical throughput guarantee. Sparse files do not demonstrate physical large-media throughput. Current supported formats remain restricted; no claim of universal media support yet.

### Audio input expansion (verified preview)

After Windows AC-3 decoded-sample mismatch, ordinary copy eligibility is restricted to AAC and mono/stereo MP3 with valid timing, bitrate and layout; AC-3, E-AC-3 and ALAC remain research-only. Adds decoded PCM verification before publication in addition to existing packet/timeline checks. MKV/Opus/PCM/FLAC and other unverified cases remain restricted. See [input compatibility evidence](docs/research/input-compatibility/README.md). Ordinary Windows regression verified at d04b7a6.

### Ten-bit research

Internal full-resolution software HEVC Main10 research for explicitly tagged BT.709 SDR, with strict pixel format and color metadata checks. Not enabled in ordinary desktop compression; PQ/HLG and other HDR support remain unverified. See [research evidence](docs/research/ten-bit-and-throughput/README.md).

### Speed controls (verified preview)

Speed first selects H.264 veryfast, same resolution/bitrate; manual superfast setting added, may alter quality or size. Ultrafast not exposed; recommendations unchanged. See docs/research/throughput-loop for local screen and rejected decoder-sharing idea.

- [Speed-first interaction and competitor engineering review](docs/research/throughput-loop/competitive-design.md) — separate encoder objective, queue order and OS priority; product UX and measured acceleration roadmap.

- [Evidence-gated research priority and UX task register](docs/research/throughput-loop/decision-register.md) — independent ordinal axes, decision-changing experiments and adoption gates.
