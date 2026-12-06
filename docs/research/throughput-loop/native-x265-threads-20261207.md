# Native x265 thread frontier — 2026-12-07 KST

Executed locally after owner requested continuing research and version advancement. Reference: x265 threading documentation https://x265.readthedocs.io/en/master/threading.html and CLI https://x265.readthedocs.io/en/master/cli.html . Frame threading and WPP interact with rate-distortion decisions and scheduling; thread count is not a CPU cap.

Environment: FFmpeg 7.1.5-0+deb13u1, Linux cgroup quota 400000/100000. One synthetic silent 1280x720 24fps 3s testsrc2, 72 frames. Source libx264 veryfast threads4 yuv420p, 895077 bytes SHA256 4d37e57c1301a0145680ceca80754651414e1b12f019f69377f8cbb272d4334f. All lanes encode libx265 fast CRF26, FFmpeg -threads 4, yuv420p, passthrough FPS, hvc1 tag, 90000 timescale. Baseline x265 log-level=error only, candidates additionally pools=4:frame-threads=1/2/4. Pool configuration and frame threads change together relative to baseline; no isolated causal claim. Encoder info suppressed; exact effective auto frame-thread count not observed. Two reverse-order rounds, eight actual encodes. Timing from before encode to encode completion and then ffprobe decoded PTS plus strict full output decode. Independent source clock, source/output hashes and SSIM measured outside timer; no audio, application metadata, publication, physical GPU or Windows. Clean stderr/exit for all subprocesses, source hash unchanged, 72 exact six-decimal source timestamps each, 72 SSIM rows. No negative controls in this screen; keep existing regression gates. Initial attempt with unsupported streaming container call did not execute; non-streaming command succeeded.

| Rep | Mode | Encode s | Verified proxy s | Bytes | Mean SSIM | Worst SSIM | Output SHA256 |
|---|---|---:|---:|---:|---:|---:|---|
| 0 | auto | 1.214725 | 1.639197 | 771143 | .994099472 | .992714 | 6925fc2a9b35ef83fa8a3b795f25ba3bcb567c2a8523c5babb87a67fab7eed1c |
| 0 | p4f1 | 1.489828 | 1.908307 | 771771 | .994099014 | .992735 | afdac59c25ae9cd3954143d695097bb1f871691c8e1d9106056dc3b8f2723bca |
| 0 | p4f2 | 1.094309 | 1.594252 | 771143 | .994099472 | .992714 | aef9a03b54f9fc0cbc168a250af64b37bb3fedbea744986afedd9f475c64bbd6 |
| 0 | p4f4 | 1.022790 | 1.496082 | 771143 | .994099472 | .992714 | 1f9cd5895d6f79e9bb98e7478e2637280fdc2ec64bc73830c9120ee472dca08b |
| 1 | p4f4 | 1.003306 | 1.423098 | 771143 | .994099472 | .992714 | 1f9cd5895d6f79e9bb98e7478e2637280fdc2ec64bc73830c9120ee472dca08b |
| 1 | p4f2 | 1.042465 | 1.472563 | 771143 | .994099472 | .992714 | aef9a03b54f9fc0cbc168a250af64b37bb3fedbea744986afedd9f475c64bbd6 |
| 1 | p4f1 | 1.440807 | 1.839608 | 771771 | .994099014 | .992735 | afdac59c25ae9cd3954143d695097bb1f871691c8e1d9106056dc3b8f2723bca |
| 1 | auto | 1.018839 | 1.459703 | 771143 | .994099472 | .992714 | 6925fc2a9b35ef83fa8a3b795f25ba3bcb567c2a8523c5babb87a67fab7eed1c |

p4f4 verified proxy reductions 8.73% and 2.51%, paired mean/median approximately 5.62%, not 15% gate. SSIM and bytes match observed baseline for p4f2/p4f4, file hashes differ; no claim of exact decoded pixel equality. p4f1 slower in both trials. No general promotion. Next use longer diverse fixtures, separately vary pools and frame-threads with observed x265 info, rotate five matched pairs, include full audio/transaction and batch contention, reject regressions. Avoid spending more on a costly analysis than benefit.

## Reproduction
Create source with ffmpeg -v error -xerror -nostdin -f lavfi -i testsrc2=s=1280x720:r=24:d=3 -c:v libx264 -preset veryfast -threads 4 -pix_fmt yuv420p src.mp4. Encode with ffmpeg -v error -xerror -nostdin -i src.mp4 -map 0:v:0 -an -c:v libx265 -preset fast -crf 26 -threads 4 -x265-params log-level=error[:pools=4:frame-threads=N] -pix_fmt yuv420p -fps_mode passthrough -tag:v hvc1 -video_track_timescale 90000 out.mp4. Decode timestamps with ffprobe -v error -select_streams v:0 -show_entries frame=best_effort_timestamp_time -of csv=p=0; strict decode ffmpeg -v error -xerror -nostdin -i out.mp4 -map 0:v:0 -an -f null -. SSIM ffmpeg -v error -xerror -nostdin -i src.mp4 -i out.mp4 -filter_complex [0:v][1:v]ssim=stats_file=out.ssim -an -f null -. Parse all All: entries, independent hash. Use distinct temporary paths; delete only generated files.

## Provisional 0–1 axes (subjective)
| Candidate | Latency | UX | Evidence | Integrity | Feasibility | Decision |
|---|---:|---:|---:|---:|---:|---|
| Native x265 frame threading | .72 | .40 | .62 | .90 | .90 | expand matched screen; no default |
| Batch recovery and queue clarity | .10 | .94 | .88 | .95 | .95 | verify new preview |
| Persistent terminal summary | .10 | .91 | .78 | .96 | .90 | next UX |
| Optional sample preview | .15 | .96 | .75 | .90 | .80 | separate scope |
| Joint adaptive split | .55 | .40 | .48 | .65 | .60 | research only |
| Verified chunk resume | .50 | .95 | .60 | .55 | .60 | manifest first |

No sum, empirical speedup distinct from subjective potential. 0.5.0 advancement does not promote the tested settings or modify verification.