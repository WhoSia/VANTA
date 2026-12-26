# VANTA

**Video Adaptive Native Transcoding Architecture**

A lightweight, FFmpeg-powered video compressor with adaptive compression planning, granular encoding controls, and audio-video synchronization integrity.

## Status and download

**0.6.0 — Product Architecture & Adaptive Execution.** Verified development preview `4f50244`, Windows CI [51906019318](https://github.com/WhoSia/VANTA/actions/runs/51906019318) passed, including bounded verification and progress records with drain-through-failure cleanup, stale-source edit admission, the prior indexed batch intake and the research-only bounded framehash spool and cancellation candidate. Selective-demux research remains research only. No stable tag, physical GPU throughput or owner-PC acceptance. No new verification default. [Architecture overview](docs/architecture/overview.md) · [0.6.0 gate](docs/ACCEPTANCE_0.6.0.md).

**[Download the verified 0.6.0 Windows x64 preview (4f50244)](https://github.com/WhoSia/VANTA/actions/runs/51906019318/artifacts/17896235797).** Extract once into a new folder and run `Vanta.App.exe`. Actions reports 375192 bytes, SHA-256 `64065424797be5691320ac939b1820dbbb95aa65b76bab4fbe853b43c49a8e1c`, expiry 2027-01-02 06:04:40 UTC. Archive bytes not independently downloaded here. After expiry see [Windows CI](https://github.com/WhoSia/VANTA/actions/workflows/windows-ci.yml) for a newer successful artifact, if available. Requires Windows x64 .NET 10 Desktop Runtime and matching FFmpeg/FFprobe, not SDK. Optional `./Start-VANTA.ps1 -CheckOnly`. Keep prior extraction for rollback. [Distribution](docs/DISTRIBUTION.md) · [Actions](https://github.com/WhoSia/VANTA/actions).

## Current preview

- Single video or independent multi-video batch, up to two concurrent encodes.
- Source-aware bitrate-budget tiers, editable H.264/HEVC codec, preset, height, video bitrate and target-size budget. Quality is not measured by the recommendation heuristic and final size can differ substantially.
- AAC mono/stereo/5.1/7.1 audio copy (or silent; explicit supported surround layouts), 8-bit SDR yuv420p, known stream timing; MP4 output. Unsupported streams or metadata, including display rotation/matrices, are rejected. Not all MP4/MOV/MKV inputs meet these conditions.
- Collision-safe _vanta.mp4 output names, common output directory, per-file overrides, local batch defaults, cancellation, explicit retry, aggregate actual savings, result playback, persistent single-result metrics, result folder and diagnostic copy.
- Shared source inspection for single and batch workspaces, with a source stamp captured before FFprobe and rechecked before the analysis result is accepted.
- Shared typed lifecycle phases for progress, queue state classification and terminal-result presentation; formatted display strings remain separate from semantic state.
- Per-video cancellation inside a batch, isolated from sibling jobs; the existing global cancel remains available.
- Continuous encoding default. Optional bounded CFR H.264 video-only split experiment; no consistent speedup demonstrated in matched tests, no automatic selection. Original audio is mapped once.
- Optional encoder thread request (not a CPU cap); explicit single-job hardware encoding and GPU-resident trials for NVIDIA, Intel and AMD, with device qualification and no automatic CPU fallback. Physical GPU success remains unverified. GPU batch UI passed automated desktop CI; interactive owner acceptance remains open. FPS conversion is not enabled.
- Conservative estimated local Windows scratch-space admission (not a quota).
- Live single-job encoding-only ETA with duration-aware warmup, stale-speed reset and sub-percent progress, elapsed time and previous same-setting total reference; per-job batch encoding ETA and observed plan-time ranges; verification phase labels and historical same-setting completion reference; conditional queue duration scenario from prior matching batch references (unknown if incomplete or overrun). Per-job elapsed and validation time, full decode and relative A/V timestamp validation before publication. No overwrite, no telemetry.

## Invariants

Never overwrite the source or existing output. Do not publish until validation passes. Preserve relative stream timing and copied audio; experimental segmentation never relaxes these gates. Distinguish measured, estimated and unknown values. Prefer shared trusted FFmpeg and FFprobe; no silent download or execution of unverified binaries. Record upstream provenance and license obligations before redistribution.

## Development

Main-first, small auditable commits, read-only Windows CI, no bot-authored commits. Documentation-only changes do not trigger CI. Finite release scope; no version, tag or release advancement without owner approval.

[0.5.0 acceptance plan](docs/ACCEPTANCE_0.5.0.md) · [0.4.0 acceptance plan](docs/ACCEPTANCE_0.4.0.md) · [0.3.0 acceptance plan](docs/ACCEPTANCE_0.3.0.md) · [0.2.0 acceptance](docs/ACCEPTANCE_0.2.0.md) · [Development loop](docs/DEVELOPMENT_LOOP.md) · [Validation](docs/VALIDATION.md) · [Assessment](docs/ASSESSMENT.md) · [Release scope](docs/RELEASE_SCOPE.md) · [Acceleration](docs/ACCELERATION.md) · [Recommendation evidence](docs/RECOMMENDATION_EVIDENCE.md) · [Batch UX](docs/BATCH_UX.md) · [Source consistency](docs/SOURCE_INTEGRITY.md)

### Slow compression troubleshooting

Try H.264 with fast (or veryfast), automatic encoder threads and experimental split disabled; compare actual output size and visual quality. HEVC medium may be compute-heavy; no universal speed/quality guarantee. The verified preview includes explicit Speed first shortcut and per-job encoding/validation timing plus applied settings in copied results. The verified preview includes the single-job progress card, encoding-only ETA, elapsed time and in-session same-setting timing reference. The verified build includes plan-time references, per-job batch ETA and conditional aggregate queue scenarios; unsupported or overrun estimates remain unknown. In the primary list workspace, check the route named by the start button; use explicit CPU or device choices when needed. Hardware diagnostics alone do not start compression. Report actual stage times and settings when investigating owner performance.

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


### Unified workspace (verified download above)

Owner requested a single list-first window. Source 332ccd6 starts in the list workspace; one video is a one-row queue. The primary button names the selected CPU or uniquely qualified GPU plus combined verification, with overlap for two or more GPU jobs. Ordinary CPU and explicit device choices remain available in settings. No device is guessed between multiple passed candidates, and no CPU-only retry after device failure. Legacy single window can be launched with `--single` for compatibility/research. Exact Windows CI 47096787306 passed all steps; owner visual/physical GPU acceptance remains open. No version change.
