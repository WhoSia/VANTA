# Competitive transfer and staged GOP extraction — 2026-12-07 KST

Owner requests creative alternatives and competitive learning. Prior d629f6d Windows success; e22a1f0 Windows 47693018795 still in progress at check. Keep 0.4.0, C#/WPF, no version or release promotion. No build-affecting push while useful CI running.

## Competitive design sources
- Av1an https://github.com/rust-av/Av1an/wiki/Chunk-Method and https://rust-av.github.io/Av1an/Cli/encoding.html : hybrid chooses segment extraction at suitable source keyframes and select otherwise, scene-based chunks, order and resume. Transfer the idea, not code. Source keyframe is insufficient to prove independently decodable closed GOP.
- HandBrake https://handbrake.fr/docs/en/latest/workflow/preview-settings.html : short explicit preview before full encode. Consider bounded opt-in preview with original vs compressed playback, disposable isolated output, no silent change of settings.
- ab-av1 https://github.com/alexheretic/ab-av1 : sample-encode and CRF search, VMAF, predicted bytes/time. Consider calibrated prediction interval, no sample guarantee; existing short sample overhead was negative.
- StaxRip https://staxrip.readthedocs.io/usage.html : parallel independent jobs/chunks and external encoders. Preserve total resource budget.
- Tdarr https://docs.tdarr.io/docs/nodes/workers/ and https://docs.tdarr.io/docs/plugins/flow-plugins/index/video/Run%20Health%20Check/ : resource-class workers and GPU health check. No inference of VANTA-equivalent full validation; never adopt replacement of source originals.
- Netflix Dynamic Optimizer https://netflixtechblog.com/dynamic-optimizer-a-perceptual-video-encoding-optimization-framework-e19f1e3a277f : per-shot rate-distortion frontier and constant-slope allocation. Research bounded sample-based per-segment budget at fixed resolution/codec, compare whole-video ABR/CRF under same size/time/quality. Full many-point search can be prohibitively expensive for interactive compression.
- x265 https://x265.readthedocs.io/en/master/threading.html : native WPP, frame threads and worker pools; compare native continuous parallelism rather than automatically splitting. FFmpeg https://ffmpeg.org/ffmpeg-formats.html documents segment muxer and closed GOP constraint.

No upstream code imported, no direct competitor benchmark. Ideas: hybrid input extraction; independent chunk checkpoint manifest; risk-aware optional sample decision (only when expected saved time exceeds analysis cost); separate verification admission tokens for CPU/IO/GPU; quality floor with per-shot rate allocation. Do not present a successful probe as proof of physical device throughput.

## Executed local experiment: stream-copy staged chunks vs current early seek
Linux FFmpeg 7.1.5-0+deb13u1, cgroup CPU quota 400000/100000. Python command-level harness (not C# application). Source synthetic gray 3s + testsrc2 6s + blue 3s, each 640x360 24fps, concat filter, libx264 veryfast CRF18 threads4 g24 keyint_min24 sc_threshold0 bf0 yuv420p, silent MP4. Source 844589 bytes SHA256 c783a5a617e2342bfd2ef57c79af471a20d4db8ebe3bce98d4f2b9e37c0b1eec. Fixed cuts [0,72,144,216,288], N4 W2, two reverse-order rounds continuous/seek/staged and staged/seek/continuous. All encode x264 medium CRF23, 90000 video timescale, passthrough FPS. Continuous threads4; each split worker threads2. Strict -v error -xerror -nostdin.
- Seek: -ss max(0,a/24-1) -copyts -i SOURCE -vf trim=start=max(0,(a-.5)/24),setpts=PTS-STARTPTS -frames:v b-a. Video only.
- Staged: -i SOURCE -map 0:v:0 -an -c copy -f segment -segment_times 3,6,9 -reset_timestamps 1 input%02d.mp4; each part uses -i inputNN.mp4 -vf setpts=PTS-STARTPTS -frames:v 72.
- Split: verify each part count via ffprobe best_effort_timestamp_time, concatenate chronological relative filenames with duration 3, -f concat -safe 1 -map 0:v:0 -c copy -video_track_timescale 90000.
- Timed proxy includes source clock probe (all lanes), extraction, encoding, part counts, concat, final clock probe and strict output decode. Excludes independent source/output hash and SSIM, fixture generation, staged input pixel oracle, real app metadata/publication/audio. Independently assert source SHA unchanged, each output clock exactly same at rounded microseconds, count 288, strict decode success. For staged inputs concatenate ordered decoded framemd5 digests and require equality to entire source. Measure all-frame SSIM outside timer. No GPU/Windows or long real media; no speed promotion.

| Rep | Mode | Prep s | Through encode/mux s | Verified proxy s | Bytes | Mean SSIM | Worst SSIM |
|---|---|---:|---:|---:|---:|---:|---:|
| 0 | continuous | 0 | .869780 | 1.199031 | 502787 | .997629948 | .993875 |
| 0 | seek | 0 | 1.323766 | 1.661680 | 507438 | .997598743 | .993494 |
| 0 | staged | .067078 | 1.291171 | 1.634331 | 507438 | .997598743 | .993494 |
| 1 | staged | .070860 | 1.258823 | 1.568120 | 507438 | .997598743 | .993494 |
| 1 | seek | 0 | 1.130998 | 1.440037 | 507438 | .997598743 | .993494 |
| 1 | continuous | 0 | .764279 | 1.070322 | 502787 | .997629948 | .993875 |

Continuous output SHA256 672f9db1027d5d3c4b191a798cc90e425145f222cbf0cafc6e52de1f6116807b; seek and staged all four identical SHA256 86809488dfbfb6b7cd210c7c5b475777e24a0927ae37c3d218ba9429675c6820. Staged vs seek mixed (+1.65%, -8.89% reduction); continuous faster both rounds. Reject speed promotion; staged might provide independent input units for resume but extra disk and verification are real costs.

## Executed negative control: open GOP
Same environment; two 8s 640x360 24fps testsrc2 x264 veryfast threads4 g48 keyint_min48 sc_threshold0, x264-params open-gop=0:bframes=3 vs open-gop=1:bframes=3. Stream-copy segment at 2,4,6 seconds reset timestamps. Decode original and each staged input with ffmpeg -v error -xerror -nostdin -map 0:v:0 -an -f framemd5 -. Closed GOP: 192 source frames, chunks [48,48,48,48], all exit 0, empty diagnostics, ordered pixel digests exact. Open GOP: 192 source frames, chunks [46,45,46,48] =185, all exits 0 but decoder mmco unref short failure diagnostics on three chunks, ordered pixel hashes differ. No final encode performed for this control. This is concrete counterexample to trusting successful exit and mux segmentation alone. A production hybrid lane requires verified independent access, exact decoded source frame identity and timeline, and negative controls. Never infer from key_frame=1 alone. Closed positive is one synthetic fixture, not universal proof.

## Provisional LIRA-style axes
L latency potential, U user value, E evidence, S integrity confidence, F feasibility. Subjective 0–1; no sum. Hard gates before ranking.
| Candidate | L | U | E | S | F | Decision |
|---|---:|---:|---:|---:|---:|---|
| Explicit short visual preview | .15 | .96 | .80 | .92 | .85 | design product lane after CI |
| Staged hybrid input extraction | .55 | .45 | .58 | .50 | .80 | negative speed and open GOP; research only |
| Native x265 parallelism frontier | .78 | .25 | .75 | .87 | .85 | compare continuous before more split |
| Bounded value-of-information sampling | .70 | .80 | .55 | .88 | .75 | avoid expensive automatic probes |
| Per-shot R-D allocation | .45 | .83 | .70 | .70 | .60 | small bounded research, fixed codec/resolution |
| Verified resumable independent chunks | .50 | .95 | .65 | .55 | .65 | manifest and failure tests before product |
| Requeue all retryable jobs | .12 | .90 | .80 | .90 | .86 | next product function once CI settled |
| GPU verification parity | .95 | .70 | .30 | .45 | .35 | actual hardware required |

No default, source, output publication or version change. Preserve verified package.