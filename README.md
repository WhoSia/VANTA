# VANTA

**Video Adaptive Native Transcoding Architecture**

A lightweight, FFmpeg-powered video compressor with adaptive compression planning, granular encoding controls, and audio-video synchronization integrity.

## Status and download

**0.6.0 — Product Architecture & Adaptive Execution.** Verified development preview `4f854b6`. Windows CI [52962086914](https://github.com/WhoSia/VANTA/actions/runs/52962086914) passed all 22 steps (build, Core/WPF control smoke, real-media desktop workflow, FFmpeg integration, ten-bit SDR refusal, publish, package build, installation and single-extraction download checks). No stable tag, no GitHub Release and no LICENSE file yet. Physical GPU throughput and owner-PC acceptance remain unverified. [Architecture overview](docs/architecture/overview.md) · [0.6.0 gate](docs/ACCEPTANCE_0.6.0.md).

**[Download the verified 0.6.0 Windows x64 preview (4f854b6)](https://github.com/WhoSia/VANTA/actions/runs/52962086914/artifacts/18328652659).** Actions reports 379288 bytes and SHA-256 `aa38110b19765a2598ba985222f7459dd18e1b83227f081996a2d87d5f7a5e74`; the artifact expires 2027-01-07 12:16:52 UTC. The archive bytes are not independently downloaded here. After expiry, use the artifact of a newer successful [Windows CI](https://github.com/WhoSia/VANTA/actions/workflows/windows-ci.yml) run if available, or build from source below. [Distribution](docs/DISTRIBUTION.md) · [Actions](https://github.com/WhoSia/VANTA/actions).

## Current state — 2027-01-02 (HEAD `b153b042`)

- **CI on main:** [Windows CI 53143601128](https://github.com/WhoSia/VANTA/actions/runs/53143601128) **SUCCESS** at `b153b04` (2027-01-01); the earlier main run 53138685254 at `5a314d0` also succeeded. The 4f854b6 artifact above is the last linked download; take a newer artifact from the latest successful Windows CI run.
- **On main since the 4f854b6 preview:** one-click quick-tier buttons with a recommended badge; waiting rows stay editable during a run and intake can append to the queue beside an active run; opt-in overlapped CPU batch runner; theme tokens consolidated into shared resource dictionaries; empty-state drop zone and opt-in batch checkboxes.
- **Research only (no default change):** Smart Auto advice — `SmartResourcePlanner`, `ThreePointProbe`, `ProbeCache`, `SmartAutoOrchestrator`, `GopKeyframeScanner` — with Linux x264 measurements (`81 MiB + 157 B/px + 20 B/px·thread`) and a Windows calibration checklist still pending ([smart-auto](docs/research/smart-auto/WINDOWS_FINISH_20270101.md)); fast verification tier — 4.8–22.7× wall speedup but corruption detection 4–5/20 against full decode's 17–19/20, so **Fast is not a substitute for Full** ([verify-fast](docs/research/verify-fast/VERIFY_FAST_20270101.md)).

## Install, run and verify

1. **Download the artifact** above (GitHub sign-in required; Actions artifacts expire after 7 days). Verify it in PowerShell:

   ```powershell
   Get-FileHash .\VANTA-0.6.0-win-x64-package.zip -Algorithm SHA256
   # Expected: AA38110B19765A2598BA985222F7459DD18E1B83227F081996A2D87D5F7A5E74 (outer ZIP digest reported by Actions)
   ```

2. **Extract once into a new folder** (for example `C:\Users\<you>\VANTA\0.6.0-4f854b6`). The artifact is the application folder itself — there is no inner ZIP. Keep the DLL and JSON files together and keep earlier folders for rollback. `package.json` records the exact commit.
3. **Check dependencies** in PowerShell from that folder:

   ```powershell
   .\Start-VANTA.ps1 -CheckOnly
   ```

   VANTA needs the **Windows x64 .NET 10 Desktop Runtime** and a matching **FFmpeg/FFprobe** pair with an H.264 or HEVC encoder. It does not need the SDK.

   - Add `-InstallMissing` to install missing packages through the official WinGet manifests (`Microsoft.DotNet.DesktopRuntime.10`, `Gyan.FFmpeg`); reopen PowerShell after PATH changes.
   - FFmpeg/FFprobe are also discovered beside the app in `tools\ffmpeg\bin`, in an absolute `VANTA_FFMPEG_DIR` folder, or on PATH.
   - No fallback and no silent download.
4. **Run `Vanta.App.exe`** (or `.\Start-VANTA.ps1`). Drag in one video or several. Review the three estimated plans or edit codec, preset, height, bitrate and target size; then press the start button that names the active route (CPU or a uniquely qualified GPU plus combined verification). Cancel anytime; completed outputs are kept.
5. **Find the output** beside the source as `<name>_vanta.mp4` (or in the chosen output folder). An existing file is never overwritten; the output is published only after full decode and A/V timestamp validation.

### Build and test from source

Requires the .NET 10 SDK on Windows and FFmpeg/FFprobe on PATH. Windows CI runs exactly these commands plus package, install and portable checks (`.github/workflows/windows-ci.yml`):

```powershell
dotnet build src/Vanta.App/Vanta.App.csproj -c Release
dotnet run --project tests/Vanta.Smoke/Vanta.Smoke.csproj -c Release
dotnet run --project tests/Vanta.DesktopSmoke/Vanta.DesktopSmoke.csproj -c Release
dotnet run --project tests/Vanta.DesktopSmoke/Vanta.DesktopSmoke.csproj -c Release -- --media   # real FFmpeg media workflow
dotnet run --project tests/Vanta.Integration/Vanta.Integration.csproj -c Release
dotnet run --project tests/Vanta.Integration/Vanta.Integration.csproj -c Release -- --ten-bit
dotnet publish src/Vanta.App/Vanta.App.csproj -c Release -r win-x64 --self-contained false -o artifacts/VANTA
```

Build a local package (outside `artifacts/VANTA`) with `scripts/Build-VANTA-Package.ps1`; its hash, installation and single-extraction checks run in CI (`tests/Build-VANTA.Tests.ps1`, `tests/Install-VANTA.Tests.ps1`, `tests/Portable-VANTA.Tests.ps1`).

## Current preview

- **Inputs:** one video or an independent multi-video batch, with up to two concurrent encodes.
- **Plans and controls:** three estimated plans from source-aware bitrate-budget tiers. Codec (H.264/HEVC), preset, height, video bitrate and target-size budget are editable. Quality is not measured by the recommendation heuristic, and final size can differ substantially.
- **Audio copy:** AAC (mono, stereo, 5.1, 7.1) or MP3 (mono, stereo) with valid timing, bitrate, sample rate and layout, or no audio track. Surround layouts must be explicit. AC-3, E-AC-3 and ALAC remain research-only (see [Audio input expansion](#audio-input-expansion)).
- **Container and video:** MP4 output, 8-bit SDR yuv420p, known stream timing. Unsupported streams or metadata, including display rotation/matrices, are rejected. Not all MP4/MOV/MKV inputs meet these conditions.
- **Outputs and batch controls:** collision-safe `_vanta.mp4` output names, common output directory, per-file overrides, local batch defaults, cancellation, explicit retry, aggregate actual savings, result playback, persistent single-result metrics, result folder and diagnostic copy.
- **Source inspection:** shared by the single and batch workspaces, with a source stamp captured before FFprobe and rechecked before the analysis result is accepted.
- **UI state:** shared typed lifecycle phases for progress, queue state classification and terminal-result presentation; formatted display strings remain separate from semantic state.
- **Cancellation:** per-video cancellation inside a batch, isolated from sibling jobs, plus the existing global cancel. Closing either window during a job cancels it and closes once cleanup completes.
- **Encoding:** continuous encoding by default. Optional bounded CFR H.264 video-only split experiment: no consistent speedup demonstrated in matched tests, no automatic selection. Original audio is mapped once.
- **Threads and GPU:** optional encoder thread request (not a CPU cap). Explicit single-job hardware encoding and GPU-resident trials for NVIDIA, Intel and AMD, with device qualification and no automatic CPU fallback. FPS conversion is not enabled. Physical GPU success remains unverified; GPU batch UI passed automated desktop CI, and interactive owner acceptance remains open.
- **Scratch space:** conservative estimated local Windows scratch-space admission (not a quota).
- **Time estimates:** live single-job encoding-only ETA with duration-aware warmup, stale-speed reset and sub-percent progress, plus elapsed time and a previous same-setting total reference. Per-job batch encoding ETA, observed plan-time ranges, verification phase labels and a historical same-setting completion reference. Conditional queue duration scenario from prior matching batch references (unknown if incomplete or overrun).
- **Validation:** per-job elapsed and validation time, full decode and relative A/V timestamp validation before publication. No overwrite, no telemetry.

## Troubleshooting

- **Startup says runtime or FFmpeg is missing** — run `.\Start-VANTA.ps1 -CheckOnly`. With an explicit `VANTA_FFMPEG_DIR` set, a broken pair is reported instead of falling back; fix or unset it.
- **FFmpeg/FFprobe rejected** — both binaries must report the same matching version and list a usable H.264/HEVC encoder. Mixed or incomplete installs are refused.
- **Compression is slow** — try H.264 with `fast` or `veryfast`, automatic encoder threads and experimental split off; compare actual size and visual quality. HEVC `medium` may be compute-heavy; no universal speed/quality guarantee.
- **Input rejected** — the supported set is narrow by design (see Current preview). Unsupported streams, metadata or rotation matrices are refused before work starts rather than encoded approximately.
- **Output exists** — VANTA never overwrites. Choose a new name, a different output folder, or remove/move the old file yourself.
- **No GPU route** — hardware trials and GPU-resident paths are explicit and experimental; there is no silent CPU retry after a device failure and no guessed device among multiple passed candidates. Use the CPU button or run diagnostics first.
- **Window is unsigned** — this is an unsigned development preview; no guidance is given to bypass Windows security warnings.
- **Artifact expired or missing** — download from a newer successful Windows CI run; check `package.json` inside for the exact commit. The Actions digest identifies the downloaded ZIP, not a publisher.

## Invariants

Never overwrite the source or existing output. Do not publish until validation passes. Preserve relative stream timing and copied audio; experimental segmentation never relaxes these gates. Distinguish measured, estimated and unknown values. Prefer shared trusted FFmpeg and FFprobe; no silent download or execution of unverified binaries. Record upstream provenance and license obligations before redistribution.

## Development

Main-first, small auditable commits, read-only Windows CI, no bot-authored commits. Documentation-only changes do not trigger CI. Finite release scope; no version, tag or release advancement without owner approval.

**Open owner decisions before a 1.0 release:** adding a `LICENSE` (none exists — default all-rights-reserved), the distribution channel (expiring Actions artifact vs. an owner-approved GitHub Release with checksums), and whether to advance the version in `Directory.Build.props` (currently `0.6.0`) and tag `v1.0`.

[0.6.0 acceptance plan](docs/ACCEPTANCE_0.6.0.md) · [0.5.0 acceptance plan](docs/ACCEPTANCE_0.5.0.md) · [0.4.0 acceptance plan](docs/ACCEPTANCE_0.4.0.md) · [0.3.0 acceptance plan](docs/ACCEPTANCE_0.3.0.md) · [0.2.0 acceptance](docs/ACCEPTANCE_0.2.0.md) · [Development loop](docs/DEVELOPMENT_LOOP.md) · [Validation](docs/VALIDATION.md) · [Assessment](docs/ASSESSMENT.md) · [Release scope](docs/RELEASE_SCOPE.md) · [Acceleration](docs/ACCELERATION.md) · [Recommendation evidence](docs/RECOMMENDATION_EVIDENCE.md) · [Batch UX](docs/BATCH_UX.md) · [Source consistency](docs/SOURCE_INTEGRITY.md) · [Speed-first review](docs/research/throughput-loop/competitive-design.md) · [Research priority register](docs/research/throughput-loop/decision-register.md)

### Media scale coverage

Target: hundreds of MB through tens of GB, typical 1080p, common fractional/integer rates and VFR, higher resolutions. See [scale evidence and limitations](docs/research/media-scale/README.md).

Local FFmpeg 11 rate checks, physical ~297MB stress input and sparse 5/20GiB chunk offsets passed; exact 7bbe57d C# Windows rate/physical and Linux offset lanes passed (physical 364MB and 1.20GB synthetic inputs). No natural-media or tens-of-GB physical throughput guarantee: sparse files do not demonstrate physical large-media throughput. Current supported formats remain restricted; no claim of universal media support yet.

### Audio input expansion

After a Windows AC-3 decoded-sample mismatch, ordinary copy eligibility is restricted to AAC (mono, stereo, 5.1, 7.1) and MP3 (mono, stereo) with valid timing, bitrate, sample rate and layout. AC-3, E-AC-3 and ALAC remain research-only. Non-AAC audio copy adds decoded PCM verification before publication, in addition to the existing packet and timeline checks. MKV, Opus, PCM, FLAC and other unverified cases remain restricted. See [input compatibility evidence](docs/research/input-compatibility/README.md).

### Ten-bit research

Internal full-resolution software HEVC Main10 research for explicitly tagged BT.709 SDR, with strict pixel format and color metadata checks. Not enabled in ordinary desktop compression; PQ/HLG and other HDR support remain unverified. See [research evidence](docs/research/ten-bit-and-throughput/README.md).

### Speed controls

Speed first selects H.264 veryfast, same resolution/bitrate; manual superfast setting added, may alter quality or size. Ultrafast not exposed; recommendations unchanged. See `docs/research/throughput-loop` for local screen and rejected decoder-sharing idea.

### Legacy single window

Source 332ccd6 starts in the list workspace; one video is a one-row queue. The legacy single window can still be launched with `--single` for compatibility and research.
