# Fast verification tier — measurements (2027-01-01, Linux)

Scope: `/usr/bin/ffmpeg` 6.1.1 only (the `/usr/local/bin/ffmpeg` wrapper is not used). Source and output are generated
in this run: synthetic `testsrc2` + 440 Hz sine, output `libx264 veryfast` at 2 Mbit/s (720p) or 6 Mbit/s (1080p) with
copied-audio AAC. Two cores. No Windows run and no GPU.

## Labels
- **Measured**: timed or counted in this run.
- **Derived**: arithmetic on measured values.
- **Unverified**: not run here.

## Speed (measured, median of 3, verifier process only)
| Fixture | Full wall s | Fast wall s | Wall × (derived) | Full CPU s | Fast CPU s | CPU × (derived) |
|---|---:|---:|---:|---:|---:|---:|
| 720p 60s | 5.42 | 1.13 | 4.8 | 8.15 | 1.66 | 4.9 |
| 720p 300s | 25.16 | 1.53 | 16.4 | 38.83 | 2.32 | 16.7 |
| 1080p 60s | 11.97 | 2.00 | 6.0 | 18.20 | 3.14 | 5.8 |
| 1080p 300s | 56.10 | 2.47 | 22.7 | 87.56 | 4.02 | 21.8 |

CPU time is user+sys of the verifier process tree (`getrusage` children delta). Wall and CPU include the shared
metadata probe, so the ratios are for the whole verification step, not the decode alone.

## Detection of injected corruption (measured)
One byte XOR-flipped at a seeded offset in the middle 80% of a staged output. Size is preserved. 20 cases per fixture,
seed 7. Raw per-case lines: `results-inject.txt`.

| Fixture | Full detected | Fast detected |
|---|---:|---:|
| 720p 60s | 19/20 | 5/20 |
| 1080p 60s | 17/20 | 4/20 |

Full also misses some flips. Those flips produced output that decodes without error and passes the checks that Full runs.
Fast misses most of them, because its decode windows cover only 9 s of output. **Fast is not a substitute for Full.**

## Negative controls (measured, Integration screen `--fast-verify-screen`)
Every case below is rejected by both tiers. The unmodified encode passes both.
- truncated (stream copy, 9 s of 12 s): rejected by the shared duration check.
- dropped frame (re-encoded, one frame removed): Fast rejects with `Packet count mismatch: video pts 360 vs 359`.
- audio payload changed (same length, volume × 0.5): rejected by the audio copy-hash check.
- audio length changed (trimmed to 11.5 s): rejected by the stream-timing check.

## Free Full-tier change (applied, not measured)
`DecodedAudioIdentity` now reads the source and output decodes in parallel. Its logic is otherwise unchanged. Speed: unverified.
The default `streamhash` route was left serial. Its parallel version sits behind the existing research flag, so the
default contract did not change.

## Derived
- Fast removes the full-frame decode and the per-frame text parse. In this run that meant 4.8–22.7× wall speedup, rising with duration.
- Fast's injection detection is 4–5 of 20 against Full's 17–19 of 20.

## Unverified / limits
- n=3 timing reps per cell, one synthetic source; real footage, B-frame-heavy sources and 10-bit content not measured.
- Extended audio (non-AAC) decode path and the parallel `DecodedAudioIdentity` are not timed.
- Fast detection of other corruption kinds (dropped packets inside a window, audio bit errors in frames that copy cleanly)
  was not measured separately.
- Windows and CI are unverified for this commit range until the Windows run completes.
- App flag `--verify-fast` is wired; no UI toggle is added (no Windows runtime here).
