# Output-name allocation and sample-launch grouping — 2026-12-16

## Product naming path

99c95a8 moves OutputNames to its own file and introduces a per-planning-pass Allocator used by BatchWorkspacePlanning. The existing static API remains. Cursor per normalized destination stem; private case-insensitive reserved set seeded with source paths and completed outputs. Current file/directory collisions checked before suggestion. At most 10000 suffixes; exhausted requests fail, repeated exhausted requests may scan again. Names previously passed are not revisited until a new pass (a concurrent external removal may leave a hole); publication still independently refuses overwrite.

Python filesystem proxy on local Linux temporary directory: create 64 occupied clip_vanta names; no outputs created during allocation, 32/128/512 identical-stem requests, old candidate order from 1 each time and filesystem-before-reserved; new cursor and reserved-before-filesystem. Count candidate iterations and is_file/is_dir invocations (not measured kernel syscalls). Three repetitions old/new, new/old, old/new, matching name sequences on every pair. Wall clock excludes fixture generation and final equality comparison. Proxy uses Python pathlib, not C# or Windows UI.

|Requests|Old candidates|New candidates|Old filesystem predicates|New predicates|Old seconds (3)|New seconds (3)|
|---:|---:|---:|---:|---:|---|---|
|32|2576|96|3104|128|.014871,.012930,.012615|.000509,.000521,.000497|
|128|16448|192|24704|320|.100974,.088753,.095552|.001106,.001102,.001092|
|512|164096|576|295424|1088|1.111793,1.032295,1.039082|.004014,.003741,.004139|

Under static occupancy for N same-stem names and K consecutive existing names, old candidate count NK+N(N+1)/2, new K+N. Unique stems gain little; no encode throughput claim. C# actual path tests pending exact Windows gate.

## FFmpeg sample launch comparison

Linux FFmpeg 7.1.5, cgroup quota 4. Generated silent testsrc2 320x180 24fps CFR, x264 veryfast CRF18 threads4 g24/keyint_min24/sc_threshold0 yuv420p, durations 24 and 120s. Source 24s 1055237 bytes SHA256 72435745283974ed13d8e53207bd1c69b6fb7bc9f0ac440b176a9a23158ae1fd; 120s 5294623 bytes SHA256 ca33176f11caa34e992b6201f48317a67aeafa31754bb60634c4f6d495053b63. Every sample x264 veryfast CRF23 encoder threads2, decoder threads2, yuv420p fps_mode passthrough video_track_timescale90000 no audio. Separate: -ss before input, -t 1 per sample, 3 sequential processes. One: one input from start, filter_complex_threads1, split=3, trim=start_frame=(24*s):end_frame=(24*(s+1)), setpts=PTS-STARTPTS per branch, separate MP4 outputs. This one-process graph may decode whole input; not yet a bounded-seek group runner. All outputs checked via strict framemd5 and packet count/bytes; timer includes encode invocations and output mux, excludes reference checks/source generation. No exact source-to-sample frame identity check, no SSIM or audio, no end-to-end application claim.

Initial exact-equivalence attempt stopped at first pair: early windows 1/2/10s, separate .259716s, one .186491s. Decoded frame hashes identical for 3 samples but payload bytes [26889,27906,26627] versus [26890,27906,26627]. The original exact byte-count criterion failed. Follow-up is descriptive, not a relaxed promotion test: six pairs on 24s and three on 120s, alternating order. All 27 paired sample framemd5 data-record digests (including ordinal/timing fields) equal; 24 decoded frames and 24 packets per output; all exit0 and empty stderr, both source SHA unchanged within follow-up. Packet size differences: early rep1 +1 on first sample, spread rep1 +1, sparse rep1 -1 and rep2 +1; other sample differences zero. No exact file/bitstream equality claim.

|Fixture|Starts(s)|Separate(s), reps 0/1/2|One(s), reps 0/1/2|Median paired time reduction|
|---|---|---|---|---:|
|24s early|1,2,10|.333461,.279120,.267887|.208177,.176108,.235429|36.9060%|
|24s spread|1,12,23|.261380,.262049,.299300|.247078,.214463,.264821|11.5198%|
|120s sparse|1,60,119|.293944,.250552,.284027|.710532,.622158,.583585|-141.7235%|

Three repetitions per pattern, one generated content family, no independence across repetitions. Sparse full-source decode is a decisive counterexample to universal batching. Need representative long GOP/VFR/audio and accurate seek, explicit input cutoff, validated sample frame coverage, memory and process CPU; do not automatically batch samples based on these timings.

## Conditional hybrid launch research

4195a3c SampleLaunchGrouping accepts 1–8 distinct sorted unit-duration window starts, positive extra decode cost upper bound, nonnegative saved launch cost lower bound, max span 1–21600. If a group contains k samples over span S bins, conditional saved cost lower bound is (k-1)*L-(S-k)*D. Assumes grouping seeks to first window, decodes through last, with all other incremental grouping costs already accounted in L or D. No empirical calibration from above experiment. Maximize summed positive gains by prefix DP O(n²), singleton feasible and preferred on ties; all windows retained once, no group beyond max span. Checked arithmetic bounds. Test 512 generated cases against every partition mask and dense/sparse/hybrid, cap, duplicate, overflow controls. Research only, no FFmpeg execution caller. Next test bounded seek group runner versus separate and full-source graph, then cost budget including profile extraction, sample verification and final plan uncertainty. Default no automatic samples.
