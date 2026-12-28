# Selective-demux verification screening — 2026-12-16 KST

## Goal and constraints

Current OutputVerifier supports ordinary serial, parallel, single-decode and interleaved verification. The combined route compares independent decoded source clocks with strict decoded output clocks, then compares per-track audio packets; mandatory metadata and Encoder publication remain independent. Hypothesis: one source demux and one output demux may produce equivalent video and audio observations while keeping full output video/audio decoding. No packet-PTS-only substitute for decoded frame clocks, no weakening of source lease or publication. Native libavformat could dispatch by stream identity (FFmpeg API https://ffmpeg.org/doxygen/7.1/group__lavf__decoding.html, https://ffmpeg.org/doxygen/trunk/group__lavc__decoding.html); local development headers unavailable. CLI-based test is smaller and has no new dependency.

## Environment and corpus

Linux FFmpeg/FFprobe 7.1.5, cgroup CPU quota 4. Three generated sources, 8bit yuv420p AVC + two AAC 96kbps 48kHz sine tracks (440/880 Hz). Source CFR testsrc2 640x360 30fps 8s, x264 veryfast CRF19 threads4. VFR derivative selects frames where n mod 7 != 0, fps_mode vfr, x264 veryfast threads4 with audio copy. High fixture testsrc2 1280x720 30fps 4s plus noise=alls=35:allf=t+u:all_seed=27, x264 ultrafast CRF15 threads4, intentionally very high compressed bitrate, not representative natural media. No private media.

| Fixture | Bytes | SHA256 | Decoded frames | Packets per audio track |
|---|---:|---|---:|---:|
| CFR |1213702|86dc5a01bd071d132691843647d8f19b9427588c197b0a38399b52a37cfdc577|240|376|
| VFR |799408|fdc44be54779494fcb96739aa372397a035acfe3d6dda898bc70010a4b724887|205|376|
| High |68513481|c6669fa9c81c3490f4540c385142875362d28bee78cdcf1868017aaf3d6f7b96|120|189|

## Source-observation experiments

Separate: sequential ffprobe -v error -select_streams v:0 -show_frames -show_entries frame=media_type,stream_index,best_effort_timestamp_time and ffprobe -v error -select_streams a -show_packets -show_entries packet=codec_type,stream_index,pts_time,data_hash -show_data_hash sha256, both compact=p=1:nk=0. Fused FFprobe: one invocation, both show_frames and show_packets, both entry lists joined with colon, all streams; hash all packet payloads, including unnecessary video. Parse relevant video frame and audio packet observations. All records exactly match independent separate reference. No output encode, all source hashes unchanged. Timer includes launch, capture and parsing; reference and final comparisons/hash outside timed interval. Alternating paired order. Source-observation seconds (each row same-repetition pairs), rounded to six decimals:

| Fixture | Separate | Fused FFprobe | Paired reduction median |
|---|---|---|---:|
|CFR|.362000,.365678,.421258,.386127|.309655,.302881,.333463,.368872|15.816%|
|VFR|.288090,.392445,.421221,.353235|.246088,.346847,.317701,.248861|19.578%|
|High|2.589226,2.500625,2.513378|2.499375,2.763863,2.733701|-8.766%|

Counterexample: high source all-packet hashing loses in two of three repeats. Do not assume fewer processes implies faster.

Selective FFmpeg: -v error -xerror -nostdin -n -copyts -i INPUT -map 0:V:0 -an -fps_mode passthrough -stats_enc_pre:v pipe:1 -stats_enc_pre_fmt:v '{n} {ptsi} {tbi}' -f null - -map 0:a -c:a copy -avoid_negative_ts disabled -f framehash -hash sha256 TEMP_AUDIO_FILE. Audio framehash stream numbers map to source audio order (1,2 in these fixtures); time base from #tb, payload SHA-256 from main field, side-data hashes are not claimed equivalent. Video ordinals exact. Audio counts/hashes exact; timestamps within 0.51 microseconds of separate six-decimal reference, both source hashes unchanged. Successful exit, no error stderr. Temporary directory deleted after each run; source observation timed inclusive of capture, parse and scratch. New independent three paired repetitions alternating order:

| Fixture | Separate | Selective FFmpeg | Paired reduction median |
|---|---|---|---:|
|CFR|.462991,.445379,.441905|.281425,.437428,.256246|39.216%|
|VFR|.363502,.385944,.355411|.357569,.201240,.220951|37.832%|
|High|2.590537,2.649689,2.246155|.855314,.813069,.839511|66.983%|

Different CLI decode implementation/thread configuration is a material confound, not solely an I/O fusion effect.

## Critical-path counterexample: early source observation

CFR source. x264 ultrafast or medium ABR600k, input decoder threads2, encoder threads4, timescale90000, fps passthrough, audio copied. Both treatments independently fuse source FFprobe observations. Post: encode, source fused observation and output strict AV decoder overlap, then output audio packet probe. Early: overlap source observation with encode, then output strict decoder, then output audio probe. Three alternating pairs each. Timer includes all processes and parser; comparisons/hash outside. Exact source and output observations against reference, output timestamps/audio vs source common origin <=2ms; identical output file hashes for each preset across all six runs (ultrafast bf4d665903822f799e4bacab7a0ddb3c35467ae9758ada20a9c157bf499c32cc 824283 bytes; medium ce58ae3517ab3558e929d065d0db61ee7416762bf0c807c7ad8be609d2fb4c24 797451 bytes). Source hash unchanged.

| Preset | Post seconds | Early seconds | Paired reduction median |
|---|---|---|---:|
|ultrafast|.856090,1.151188,.756346|1.057890,.641994,.874590|-15.634%|
|medium|1.450544,1.365144,1.582759|1.545939,1.639708,1.420135|-6.576%|

Encoder-return seconds post/early respectively: ultrafast [.392979,.682885,.356009]/[.704776,.308697,.549936], medium [.915307,.897099,1.094285]/[1.026617,1.187933,1.095150]. No general early-overlap promotion, CPU resource competition and run variability. Physical GPU path not measured.

## Verification-kernel replay

Fixed outputs of CFR and high source generated libx264 veryfast ABR1500k threads4, decoder threads4, timescale90000, fps passthrough, audio copied. CFR output 1627901 bytes SHA256 714cd7229be6d6a21c747a8acb65b539b957dd22abfc0f6a699725999d298297 (larger than source, not a compression/quality success); high output 837103 bytes SHA256 d647a23b188c9bf9b4121b64e167d6677fdcbf5907580c1ccc79ff028734a312 (no perceptual quality measurement). All output/source hashes immutable, independent reference decoded clocks and per-track payload hashes checked; common origin timestamp difference within 2ms. Baseline proxy: concurrently run source FFprobe decoded clocks and strict FFmpeg output AV decode with clock observation, then concurrently run source and output audio FFprobes. Selective: two concurrent FFmpeg invocations, one selective observation per file; output null mapping includes all audio streams, full strict AV decode; both audio framehash records copied. All measured observations match separate reference within 0.51 microseconds and exact counts/hashes; clean diagnostics. Python capture/parse and temporary scratch included, no production OutputVerifier metadata/side-data, app/lease, publication or independent quality test timing; not C# streaming. Six pairs across two fixtures.

| Fixture | Baseline seconds | Selective seconds | Paired reduction median |
|---|---|---|---:|
|CFR|.482918,.461132,.405482|.364068,.349072,.328327|24.301%|
|High|2.278601,2.160048,2.582450|.905373,.823397,.896725|61.881%|

Per-pair reductions: CFR 24.611%,24.301%,19.028%; high 60.266%,61.881%,65.276%. Good candidate, but narrow synthetic source family and short durations, all repeated same media. No universal performance claim.

## Decoder-policy confound control

High source only. Three rotated blocks, separate observation baseline, FFprobe video -threads 4 with same independent audio probe, and FFmpeg strict video-only decoder clock (same stats_enc_pre settings) followed by separate FFprobe audio. All observations equivalent, source hash unchanged. Seconds:

| Method | Reps 0/1/2 | Median |
|---|---|---:|
|FFprobe default|2.540556,2.327196,3.015474|2.540556|
|FFprobe video threads4|.976356,1.235237,1.151379|1.151379|
|FFmpeg video + separate audio probe|1.594736,1.004646,1.011934|1.011934|

A large portion of apparent selective win can be recovered without fusion by changing decoder policy. The selective prior-block high median .839511 is descriptively lower, but not a directly paired comparison against tuned controls. Do not combine improvement percentages or attribute causation solely to fusion. Next paired factorial: auto vs bounded decoder threads, separate vs selective on same decoder executable/arguments, observe CPU time and memory, scale with independent natural video, source and output, and actual Windows route.

## Implemented evidence boundary and next gates

6eebed7 adds differential fused FFprobe observation tests on existing independently offset AAC CFR/VFR integration sources. 16684f7 adds selective framehash capture and strict clock reference comparison; ff6acc33 extends to real encoded CFR/VFR outputs with full AV decode. Exact C# Windows CI pending. Uses bounded ProcessRunner capture and fixture-only temporary file; the file size cap is checked after capture, not a production real-time disk cap. Tests deliberately reject changed/missing frames, changed payload hash, missing clock field, wrong framehash algorithm and malformed record. No production caller, no new verification policy, no default or stable tag. Need a bounded streaming/spool protocol, explicit track mapping and timebase checks including edits, B-frames, VFR, negative timestamps, AAC priming, malformed/truncated media, unsupported codecs, resource limits, process/cancellation cleanup, and independent source/output validation. The required metadata/audio layout/timestamp/full decode and publication gates stay unchanged. For long videos, avoid retaining unbounded packet hashes or using a final staged file without strict decode. Consider source observation during GPU encode only after measured contention and exact integrity; current CPU early-overlap evidence is negative.

## Matched decoder/fusion factorial — 2026-12-23 KST

[Reproducible Linux screen](scripts/selective-demux-factorial.py) · [raw results](selective-demux-factorial-20261223.json). FFmpeg 7.1.6, same executable and requested decoder thread count (1 or 4), same input, same independent audio framehash muxer, same strict video clock command; two invocations versus one. In full AV mode the video null output also decodes all audio in both treatments. Four rotated blocks per fixture/mode, 64 treatment executions (32 matched pairs), verification not including compression, output metadata, publication or GUI. Source bytes SHA-256 verified after every treatment. Every video frame instant and every audio packet instant matched independent FFprobe within 0.51 microseconds; all per-track hashes and counts exactly matched. Ordinary CFR fixture 5,009,236 bytes, 180 frames, 260 packets per audio track; noisy CFR fixture 154,155,160 bytes, 120 frames, 174 packets per track. Both are synthetic clips with two AAC tracks, not independent natural-video/population samples. Timing includes process launches, parsing and the temporary audio file; comparisons and source hashing outside timer, no cold-cache claim. Child CPU seconds are summed user/system CPU, not a thread limit or memory metric.

| Fixture | Strict AV decode | Decoder threads | Separate wall median s | Fused wall median s | Paired median wall reduction | Median paired child CPU reduction | Winning pairs |
|---|---|---:|---:|---:|---:|---:|---:|
| Ordinary | No | 1 | .692 | .504 | 16.33% | 15.85% | 3/4 |
| Ordinary | No | 4 | .574 | .381 | 28.76% | 28.54% | 4/4 |
| Ordinary | Yes | 1 | .666 | .455 | 36.56% | 26.58% | 3/4 |
| Ordinary | Yes | 4 | .518 | .387 | 27.98% | 14.52% | 4/4 |
| Noisy | No | 1 | 5.529 | 6.750 | -3.23% | 0.07% | 1/4 |
| Noisy | No | 4 | 3.751 | 4.164 | -5.08% | -20.46% | 1/4 |
| Noisy | Yes | 1 | 6.996 | 5.152 | 29.57% | 25.97% | 3/4 |
| Noisy | Yes | 4 | 4.570 | 4.187 | 10.40% | 9.40% | 4/4 |

**Decision:** reject blanket source fusion. Its apparent earlier large speedup is not robust to matching the decoder for this high-complexity source; see raw per-pair variability. The strict AV output-shaped observation lane is more promising (4/4 positive for both fixtures at 4 requested threads). This is only a replay of fixed inputs, not actual VANTA output verification or end-to-end improvement. Prefer an asymmetric experiment: leave source observation independent for high-cost sources, investigate fused output observation while keeping full AV decoding, exact video/audio timing, metadata and publication gates. No production rule based on these two fixtures, no new decoder default, no stable tag. Next discriminating step: bounded streaming/spool protocol, corruption/cancel and timestamp edge controls, independently selected real output media, matched Windows resource evidence, and measured product wall time. Do not claim an adaptive threshold without held-out evidence.

## Single-pipe tagged output transport — 2026-12-23 KST

A potential way to eliminate framehash scratch is to tag video records with `V ` in `-stats_enc_pre_fmt:v` and send both video-clock records and the audio framehash muxer to `pipe:1`. Two independent FFmpeg writers do not establish an atomic record-framing contract: even a clean short screen cannot prove arbitrary-length/platform integrity. Do not adopt this as production transport.

[Executable screen](scripts/mixed-observation-screen.py) · [first block, parser scratch replay](mixed-observation-parser-spool-20261223.json) · [second block, in-memory mixed parser](mixed-observation-20261223.json). Same FFmpeg, strict full AV null decode, two copied AAC tracks, matched requested decoder threads, four alternating pairs per fixture/thread/block (64 executions, 32 matched pairs). CFR120: 1440 frames, 518 packets per track, 9,247,581 bytes; VFR: 463 frames, 777 packets per track, 4,236,625 bytes. Every execution passed independent frame clock and audio payload/timestamp comparison, unchanged source SHA-256 verified after each. Strict decoder exit and stderr checked. Mixed stdout was demultiplexed by prefix and parsed only after capture. No streaming memory guarantee; no Windows ABI, corruption or cancellation test for mixed transport.

| Parser block | Fixture | Threads | Separate-stream wall median s | Mixed wall median s | Paired median reduction |
|---|---|---:|---:|---:|---:|
| Scratch replay | CFR120 | 1 | 1.081 | 1.573 | 1.23% |
| Scratch replay | CFR120 | 4 | 1.390 | 1.561 | -25.08% |
| Scratch replay | VFR | 1 | .800 | .498 | 26.44% |
| Scratch replay | VFR | 4 | .641 | .723 | -16.70% |
| In-memory mixed | CFR120 | 1 | .739 | 1.671 | -125.98% |
| In-memory mixed | CFR120 | 4 | 1.348 | 1.835 | -31.63% |
| In-memory mixed | VFR | 1 | .615 | .589 | -17.54% |
| In-memory mixed | VFR | 4 | .665 | .545 | 18.10% |

The first block wrote demultiplexed mixed audio text to temporary storage solely to reuse the fixture parser; the second removed that instrumentation cost, while retaining separate-path audio scratch. The paired median differs from the ratio of treatment medians, especially with small samples and variable runs. Results change sign under repeat blocks. **Reject mixed pipe as near-term product path:** no robust speed advantage, and byte-interleaving/cross-platform risk is not justified. A temporary local C# fixture candidate was discarded without committing because no transport contract was established. Next candidate is an independently framed/bounded side channel or separate strict decode plus streaming audio check; benchmark against current production, not against obsolescent controls. No default changes or speedup claim.

Separately, b215d21 addresses the existing production verification record-size hole using a 64 Ki-character line cap and the existing cleanup path. b0905f2 adds a live two-child oversized unterminated record refusal/cleanup test, not a mixed-pipe test. Their exact Windows results are pending at checkpoint.

## Output observation integrity edge screen — 2026-12-25 KST

[Executable screen](scripts/output-observation-edge-screen.py) · [raw results](output-observation-edges-20261225.json). Single Linux host, FFmpeg n9.0.2-17-g2a571b6068-20260930, 4 logical CPUs, five generated 160–320p MP4 fixtures. No timing, Windows, natural-media or production-verifier claim. One FFmpeg process per output: strict full AV null decode (`-xerror -copyts -threads 4 -map 0:V:0 -map 0:a? -fps_mode passthrough`) plus `-stats_enc_pre` frame clock to stdout and copied-audio `framehash` SHA-256 to a temporary scratch file, compared with an independent FFprobe frame/packet reference (tolerance 0.51 µs, exact payload hash). Each fixture SHA-256 was rechecked after observation and was unchanged.

| Fixture | Bytes | Frames | Audio packets | Max frame delta s | Max audio PTS delta s | Hash mismatches |
|---|---:|---:|---|---:|---:|---:|
| H.264 High B-frames (-bf 3) + AAC | 187364 | 90 | 142 | 3.333e-7 | 3.333e-7 | 0 |
| VFR selected frames, two AAC tracks (delayed second) | 170616 | 72 | 189, 182 | 3.333e-7 | 3.333e-7 | 0 |
| NTSC 24000/1001, 44.1/48 kHz AAC, delayed second track | 147068 | 72 | 131, 126 | 3.333e-7 | 4.989e-7 | 0 |
| Negative audio packet PTS (-0.3 s output offset, AAC priming) | 99190 | 51 | 95 | 3.333e-7 | 3.333e-7 | 0 |
| Copy-trimmed at 0.5 s (video starts 0.500, audio 0.426667) | 157869 | 75 | 121 | 3.333e-7 | 3.333e-7 | 0 |

All five valid edge outputs matched the reference exactly in frame count, packet count, per-track payload hash and timestamps. Damage controls derived from the faststart B-frame fixture were all rejected by the strict observation command with exit 183: 10% tail truncation, 1% tail truncation and a flipped middle payload byte also made the FFprobe reference call error. **64-byte tail truncation did not:** FFprobe exited 0 and still listed 90 frames and 142 audio packets, but the final audio packet hash changed (`e5732e…` versus intact `c323b5…`) and the strict observation failed explicitly (`corrupt input packet in stream 1`). A reference-only equality check that misses the source comparison would therefore report a payload change instead of a container corruption; strict decode caught it. This is a positive integrity screen on tiny generated media, not a promotion: independently sourced natural outputs, bounded streaming/spool protocol, malformed-record/cancellation cleanup, matched Windows resource evidence and measured product wall time remain open.

## Bounded spool and cancellation protocol screen — 2026-12-26 KST

[Executable screen](scripts/output-observation-protocol-screen.py) · [raw results](output-observation-spool-20261226.json). Single Linux host, FFmpeg n9.0.2-17-g2a571b6068-20260930, 4 logical CPUs. One generated 20 s 320x180 30fps H.264 ultrafast + two AAC 96 kbps output (2,280,446 bytes, SHA-256 `0fef8256…`; 600 frames, 939/932 audio packets) and one previously observed public normalized derivative (tests/corpus `animation-bbb`, 7 s 1280x720 24fps; output libx264 veryfast 1000k + AAC copy, 890,933 bytes). No timing, Windows, unseen-natural-media or production-verifier claim, and no promotion.

Protocol candidate: the selective output observation command is unchanged except `-flush_packets 1` on the copied-audio framehash muxer, so the spool file grows while FFmpeg still strict-decodes the output. A bounded incremental parser reads only newly appended text under three caps — 4096 characters per record, 8 MiB characters total and 500,000 records — and keeps no raw spool text. A violation fails closed and kills the producing process group, like ProcessRunner's tree kill. Without `-flush_packets 1` the framehash spool stays 0 bytes until process exit (observed in a paced run), so a pre-exit cap would never see the growing file.

Research candidate `src/Vanta.Core/FrameHashSpoolReader.cs` (19764d2) mirrors the parser; 4f50244 makes FusedSourceProbeScreen consume the growing spool through it, adds the malformed/bound negatives and a paced `-re` mid-run cancellation control. Exact Windows CI [51906019318](https://github.com/WhoSia/VANTA/actions/runs/51906019318) passed (05:57:37Z → 06:04:44Z); the Windows log records four probe calls with live chunks 4/4/19/18 and cancellation waits 208–222 ms with scratch removed. Local Roslyn-compiled Linux integration suite passed in 154 s (live chunks 0/5/15/18, cancel 203–205 ms); it does not replace Windows CI.

| Control | Result |
|---|---|
| Streaming valid observation (synthetic, unpaced) | 600 frames, 1,871 records, 210,273 spool chars; max record 192 chars (0.09% of the spool); 49 live reads over 11 polls; Python tracemalloc peak 402,733 bytes; equal to independent ffprobe reference (max frame delta 3.33e-7 s, max audio PTS delta 3.33e-7 s, 0 hash mismatches); source SHA unchanged |
| Natural derivative output (animation-bbb) | 168 frames, 330 records, 37,467 spool chars; max record 192 chars; 21 live reads; equal reference (3.33e-7 s, 0 mismatches); source SHA unchanged |
| Cap abort (`max_chars=16000`, paced) | `CHAR_LIMIT` at 16,096 chars (900 ms) with producer alive; process group killed, exit -9, 1.4 ms; source SHA unchanged |
| Mid-run cancellation (paced, 0.15 s) | 8,144 spool bytes existed at cancel; kill+reap 3.2 ms; process group gone; scratch removed; source SHA unchanged |
| Deterministic parser controls (10) | valid accepted; wrong algorithm, malformed row, oversized unterminated record, unterminated tail, repeated header, total character cap, record-count cap, record-length cap and missing track rejected with their expected codes 10/10 |

Resident text stays at one record while the spool grows with media duration; retaining per-track packet records for comparison is still linear in packet count, so a production consumer must compare streamed records against a concurrently streamed reference instead of retaining both. Unseen independently sourced natural outputs, matched Windows resource evidence and measured product wall time remain open.

## Streaming two-stream comparison screen — 2026-12-29 KST

[Executable screen](scripts/output-observation-stream-compare-screen.py) · [deterministic controls](scripts/test_output_observation_stream_compare.py) · [raw results](output-observation-stream-compare-20261229.json). Single Linux host, FFmpeg/FFprobe n9.0.2-17-g2a571b6068-20260930, 4 logical CPUs, Python 3.12.16. This screen answers the open statement of the 2026-12-26 spool section: it compares the growing copied-audio spool against a concurrently streamed reference without retaining either list. Output side is the same selective observation command (`-flush_packets 1`, copied-audio `framehash` SHA-256 to a scratch spool, `-stats_enc_pre` video clock on stdout, counted only). Reference side is one `ffprobe` packet stream (`packet=stream_index,pts_time,data_hash`, `-show_data_hash sha256`, `-of compact=p=1:nk=0`) read line by line under a 4096-char line cap. Per track, records are compared in arrival order (exact payload SHA-256, |PTS delta| <= 0.51 µs); unmatched records wait in a pending deque and the reference reader is back-pressured so pending stays within 4 per track and 8 in total; a 10 s wait on a full window fails closed (`WINDOW_TIMEOUT`) and any violation kills both process groups. Protocol, pass criteria and controls were written in the script docstring before execution. No production verifier uses this code and there is no C# candidate in this round.

| Fixture | Output records (per track) | Matched | Max PTS delta s | Hash mismatches | Peak pending (track / total) | Python traced peak | Elapsed ms |
|---|---:|---:|---:|---:|---:|---:|---:|
| Generated 20 s, 2 AAC tracks (2,280,446 B, SHA-256 `0fef8256…`) | 1,871 (939, 932) | 1,871 | 3.333e-7 | 0 | 4 / 8 | 76,825 B | 129.8 |
| Generated 80 s, same recipe (9,069,925 B, SHA-256 `7c0010ca…`) | 7,495 (3,751, 3,744) | 7,495 | 3.333e-7 | 0 | 4 / 8 | 76,022 B | 434.9 |
| Public normalized derivative `animation-bbb` output (890,933 B, SHA-256 `8f4fd7db…`, 1 AAC track) | 330 (330) | 330 | 3.333e-7 | 0 | 4 / 4 | 71,658 B | 106.1 |

All three runs agree with the full-list oracle built from the same spool text and an independent non-streaming `ffprobe -of json` reference (same per-track counts, 0 mismatches, exactly equal maximum delta) and left the observed file SHA-256 unchanged. Record count grew 4.006x from 20 s to 80 s while the Python traced-memory peak did not grow (76,022 vs 76,825 bytes); the 20 s fixture SHA-256 and spool character count (210,273, max record 192 chars) reproduce the 2026-12-26 screen. Deterministic controls: 26/26 returned their expected code (valid, first/middle/last hash change, dropped middle and dropped last reference record, extra output record, 0.4 µs accepted and 0.6 µs rejected, reordered records, out-of-range track, empty track at finish, window wait timeout, five spool parser and seven reference parser cases). Live mismatch control: a 6 s fixture with reference record 40's hash flipped failed with `MISMATCH: track=1 reason=hash` after 41 reference records. One implementation detail rejected a naive first draft: a total-window check that also held back a record that would immediately match deadlocked both sides, so the total bound now applies only when the feeding side has nothing to match against.

**Decision:** retain as a research screen only. It shows that a bounded in-order two-stream comparison is feasible on generated media and one public derivative; it is not a production consumer, and unseen natural outputs, matched Windows resource evidence, measured product wall time and any C# integration remain open. No default, verifier, version or publication change.
