# Bounded packet probe counterexample and everyday workflow — 2026-12-07 KST

0.5.0 first Windows CI 47703081682 and later 47703821507 success. Latest verified package 30ee33a artifact 16010047747. Native factorial 47703821524 failed before encoding at Chocolatey HTTP 503; no Windows factorial observations. af98325 repairs bounded acquisition and actual executable presence check; README download pointer updated and previous long status archived. d233468 preserves an immutable latest-run snapshot (terminal counts, elapsed wall time, completed bytes, summed job time) separate from current row totals, survives clear/retry/language changes during session. New desktop smoke exercises successful and canceled runs and mutation of queue after settlement. No persistent disk history or new encoding path. New CI pending.

## Local packet-window feasibility screen

FFmpeg/ffprobe 7.1.5-0+deb13u1, Python 3.13.5, Linux CPU cgroup 400000/100000. Create two 12-second silent 640x360 24fps fixtures using 4s gray, 4s testsrc2, 4s blue, concat filter, libx264 veryfast CRF18 threads4 yuv420p g/keyint_min=48 or 96, sc_threshold=0. Both have 288 packets, B frames not disabled. Source SHA256 unchanged throughout:
- GOP48 503112 bytes, 017fc21d0b00edacfae1b8677a21496545f3d4256a4589c1a97b8dc629b802d5
- GOP96 495067 bytes, 4f8ba09b416785d60bc22eab734d859759664cd47e18c7fbde6302c142b4dca0

Probe command: ffprobe -v error -select_streams v:0 -show_packets -show_entries packet=pts_time,dts_time,size,flags -of json [-read_intervals START%END] FILE. Full packet enumeration is reference. For each interval, compare the ordered tuple (PTS,DTS,size,flags) of returned packets filtered to requested half-open presentation interval against the equivalent full reference. Packet fields are metadata, not payload hashes. Single full call plus three separate sample calls per fixture, no warmup or repeat. Timer includes subprocess startup and JSON parse. Clean exits and diagnostics. Raw outcomes:

| GOP | Requested s | Observed PTS min–max | All returned | Outside | Expected inside | Actual inside | Exact tuple sequence | Sample seconds |
|---|---|---|---:|---:|---:|---:|---|---:|
|48|1.3–2|0–1.958333|48|32|16|16|yes|.060715|
|48|5.3–6|4–5.958333|48|32|16|16|yes|.084065|
|48|9.3–10|8–9.958333|48|32|16|16|yes|.061460|
|96|1.3–2|0–1.833333|45|32|16|13|no|.057609|
|96|5.3–6|4–5.875|46|32|16|14|no|.061708|
|96|9.3–10|8–9.833333|45|32|16|13|no|.057704|

Full probe wall GOP48 .060481s, GOP96 .075820s; three individual probe calls .206240s/.177021s. Startup dominates these tiny fixtures; do not generalize to large files. Important negative result: trimming out-of-window PTS alone does not restore missing packets; long-GOP fixture returned only 40/48 intended packets. No output encoded, no content-complexity/encode-time correlation tested. Never use this partial sample as an integrity proof or a complete packet index. Next compare single multi-interval call, bounded read past end with DTS/PTS reorder guard, and keyframe-indexed full metadata enumeration; validate against exhaustive packet reference before using for cost prediction. VFR, B-frame reorder, nonzero starts, edit lists and long seek cost are separate controls. Reference ffprobe read_intervals documentation https://ffmpeg.org/ffprobe.html.

## Updated independent subjective scores
| Candidate | Latency potential | UX | Evidence | Integrity | Feasibility |
|---|---:|---:|---:|---:|---:|
| Latest-run immutable summary | .10 | .93 | .85 | .96 | .95 |
| Dependency acquisition recovery | .10 | .65 | .95 | .93 | .95 |
| Packet features with coverage oracle | .60 | .50 | .50 | .80 | .82 |
| Resource envelope factorial | .82 | .65 | .55 | .90 | .78 |
| Explicit trial preview | .15 | .96 | .75 | .90 | .80 |
| Verified independent chunk resume | .50 | .95 | .60 | .55 | .60 |

No performance promotion, no source/encoder/publication gate change, no version bump or tagged release. Research and product verification remain independent.