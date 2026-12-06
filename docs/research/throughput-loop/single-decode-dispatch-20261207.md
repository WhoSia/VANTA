# Bounded single-decode dispatch and batch retry — 2026-12-07 KST

Prior frame identity commit 5698272 Windows CI 47694604816 succeeded. Owner requests continuing development with no unintended losses. No version/release or default changes.

## Actual command-level proxy
Linux FFmpeg 7.1.5-0+deb13u1, CPU cgroup quota 400000/100000. Synthetic silent 640x360 24fps 12s testsrc2, 288 frames, source libx264 veryfast CRF18 g48 keyint_min48 sc_threshold0 x264-params open-gop=1:bframes=3 threads4 yuv420p. Input 1474637 bytes, SHA256 d60983b39ac4cb37dfa414b6a118c43e122048ee2bb3730c88d4381bbcb706b3, unchanged throughout. Four 72-frame intervals, two encoder processes max, x264 medium CRF23 threads2 for split and threads4 continuous, yuv420p, fps_mode passthrough, video_track_timescale 90000. Two reverse-order repetitions, continuous/from_start/dispatch then reverse.

- Continuous: single ffmpeg input, video only.
- From start: two concurrent workers, each input starts at frame zero, trim=start_frame=i*72,setpts=PTS-STARTPTS, frames:v 72. Each independently decodes prefix.
- Dispatch: one ffmpeg decoder outputs rawvideo yuv420p via stdout, passthrough, rawvideo threads:v 1. Python reads exactly 345600 bytes per frame, computes SHA256 and compares to independently obtained full-source framehash SHA256 sequence; writes bytes to current encoder stdin (rawvideo yuv420p 640x360 framerate24). Close stdin after 72 frames, keep at most two encoders alive, wait oldest before starting next if two active. Blocking pipes bound dispatch memory; one actively fed encoder, possible overlap with previous encoder draining. No claim of sustained two-way encoding or bounded entire child-process RAM. Check exact EOF, child exits, clean stderr, source count. This proof-of-concept used stderr pipes read at child completion; unsuitable for arbitrary corrupt input because a full stderr pipe can stall. Future implementation drains stderr concurrently, kills/joins all children and handles partial writes, cancellation and truncated input. No production use.
- Both split modes: count each output part via ffprobe, ordered safe concat with duration 3 per part, stream copy. All lanes independently compare final best_effort_timestamp_time at printed precision to source, strict output decode, source SHA unchanged. All 288 frames and clocks match. Timer includes encodes, dispatch hashes, part counts, merge, final clock/decode; excludes source reference precomputation (shared), fixture generation and final file hashing. No SSIM/VMAF or boundary quality measurements this time; not a matched quality speed gate. Silent CFR only, no app metadata/publication/audio, no Windows/GPU. Raw pipeline reconstructs CFR timestamps and cannot be generalized to VFR.

| Rep | Route | Encode/part/mux s | Verified proxy s | Bytes | Input hashes checked |
|---|---|---:|---:|---:|---:|
| 0 | continuous | .784124 | 1.138478 | 973036 | — |
| 0 | from_start | 1.662966 | 2.038710 | 971487 | — |
| 0 | dispatch | 1.455179 | 1.807343 | 971466 | 288 |
| 1 | dispatch | 1.462815 | 1.827698 | 971466 | 288 |
| 1 | from_start | 1.617752 | 1.965469 | 971487 | — |
| 1 | continuous | .679878 | 1.049804 | 973036 | — |

Output SHA256 continuous 99ca8b37da521da0e660526a4f34d9bebc597e62eaa9d09c22a92eee8cae5060; from_start bd3b354a3370c61a7974b23fb12655817ad109b6b2d8ef8fceadea72f6d105c1; dispatch 897aabe51c15e9ccc99180080c5a59f271696ada8f6349d0780e4d04509dd0dd. Identical within modes, different between modes. Dispatch was faster than repeated start decode in both rounds, slower than continuous both rounds. No speed or quality promotion. Future prototype requires bounded concurrent queue, exact timestamp transport or explicit CFR restriction, audio/source stamp, actual encoder-side input binding, cancellation/error tests, quality and end-to-end measurement. Do not buffer full raw clips.

## Product change
bba1142 adds explicit idle-only Prepare all retries (bilingual). Only analyzed failed/canceled jobs with captured source stamp considered, existing Replan rechecks source stamp, output collision and plan constraints, leaves completed rows alone and does not start encoding. UI shows prepared/eligible count. Desktop smoke adds empty guard and actual canceled queue with one disposable fixture changed after analysis; unchanged source ready, changed source failed, no output generated, changed source not rewritten. New Windows CI pending. Existing single retry unchanged; changed sources need re-add. No physical WPF visual acceptance.

## Provisional LIRA-style 0–1 independent axes
| Candidate | Latency | UX | Evidence | Integrity | Feasible |
|---|---:|---:|---:|---:|---:|
| Bounded sequential raw dispatch | .45 | .30 | .65 | .72 | .70 |
| Concurrent bounded frame queue | .70 | .35 | .30 | .65 | .55 |
| Continuous with native parallelism | .80 | .65 | .75 | .90 | .85 |
| Prepare all retries | .08 | .90 | .85 | .94 | .95 |
| Preview bounded sample | .15 | .96 | .75 | .90 | .80 |
| Verified resume | .50 | .95 | .60 | .55 | .60 |
| Physical GPU verification parity | .95 | .70 | .25 | .45 | .35 |

No sum; scores subjective, hard integrity gates. Prefer native continuous/verification optimization for product until matched long-media evidence supports split.