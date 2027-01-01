# VANTA vs comparable encoders — feature gap (2027-01-01)

Scope: desk comparison from public documentation and release notes. **No benchmark was run
against these tools.** Per DEVELOPMENT_LOOP's comparative rule, this table is a design
comparison, not an executed one. Cells marked *unverified* were not found in the sources
checked. VANTA column cites repository files (PLANNER.md, AGENTS.md, BENCH, Smart Auto docs).

| Area | VANTA (this repo) | Av1an | HandBrake | Shutter Encoder |
| --- | --- | --- | --- | --- |
| Parallel chunked encoding | Research GOP split only; default path is continuous, opt-in experiment | Splits, encodes chunks in parallel, merges: [Av1an on SourceForge](https://sourceforge.net/mirror/av1an/) | Batch queueing of encodes: [HandBrake features](https://handbrake.fr/features.php) | *unverified* |
| Resume after interruption | Not implemented | Resumes without losing encoded progress, once encoding has started: [Av1an 1.10.3](https://pypi.org/project/Av1an/1.10.3) | *unverified* | *unverified* |
| Rate control | Target-size single-pass ABR; probe rate advisory only | Per-scene quality encoding, with a VMAF target option: [Av1an 4.2](https://pypi.org/project/Av1an/4.2) and [Av1an fork](https://github.com/n9Mtq4/Av1an) | Constant quality by default: [HandBrake docs](https://handbrake.fr/docs/en/1.0.0/workflow/adjust-quality.html) | *unverified* |
| Hardware encoders | Explicit backend only, no silent CPU fallback, unverified on physical GPUs | Software encoders such as SVT-AV1 and AOM: [Av1an on SourceForge](https://sourceforge.net/mirror/av1an/) | Optional hardware encoding: [HandBrake features](https://handbrake.fr/features.php) | NVENC, AMD AMF, Intel, Media Foundation, Vulkan: [Shutter changelog](https://videohelp.com/software/Shutter-Encoder/version-history) |
| Audio | AAC copy or none only (PLANNER.md) | Audio via ffmpeg options: [Av1an 1.9](https://pypi.org/project/Av1an/1.9.0.post1) | Audio passthrough for AC-3, DTS, AAC, Opus and others: [HandBrake features](https://handbrake.fr/features.php) | *unverified* |
| Input breadth | H.264/HEVC MP4 with one video stream (Probe.cs rules) | ffmpeg-backed input | Wide, with device presets: [HandBrake features](https://handbrake.fr/features.php) | "100+ formats" from a third-party listing: [SaaS Finder](https://saas-finder-site.pages.dev/tool/shutter-encoder) |
| Output integrity | Frame/timestamp, audio, strict full decode, no-overwrite, staging cleanup (AGENTS.md) | *unverified* | *unverified* | *unverified* |
| License | Repository license not checked here | *unverified* | *unverified* | GPLv3: [SourceForge](https://sourceforge.net/mirror/shutter-encoder/) |

## What this says about the gap

- **Chunking and resume** are the largest functional gap. Av1an already ships both. VANTA has
  a verified keyframe scanner and a research split, but no resume path and no default chunking.
  Any chunked route must keep the output-integrity gates, which the sources above do not show
  for competitors. That is a differentiator to keep, not one to claim without evidence.
- **Quality-targeted rate control** is where Av1an goes further: it encodes per scene with a
  VMAF target option. VANTA's probe is a bitrate estimate with a confidence gate, and its bias on
  low-rate content is measured but not yet corrected (see `BENCH_20270101.md`).
- **Hardware breadth** favors Shutter Encoder, which lists several GPU APIs. VANTA keeps the
  stricter explicit-only policy, and no physical GPU has been exercised in this work.
- **Usability** favors HandBrake and Shutter Encoder as GUI tools. VANTA's one-button "Smart
  Auto" UI is still pending Windows work.

## Not measured

Speed, size and quality have not been compared against any of these tools. The comparison
above states features from public sources only.
