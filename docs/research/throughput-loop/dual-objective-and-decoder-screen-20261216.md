# Dual-objective queue recommendation and decoder-pair screening

2026-12-16 KST. Research-only scheduling; no automatic ordering or decoder-thread default changes.

## Dual certificate

For the existing deterministic two-inflight model, let C_k be completion of job at position k, E_k encode cost and V_k verification cost. Then C_k = E_1 + sum_{i=2..k} max(V_{i-1},E_i) + V_k. Summing over k yields n E_1 + sum_{i=2..n}(n-i+1)max(V_{i-1},E_i) + sum V_i. The last term cancels between permutations. Match terms by encoder identity. If the predecessor is shared, bound the difference in weights using the appropriate interval endpoint. Otherwise use the old predecessor lower and new predecessor upper; the difference of weighted maxima is piecewise linear in the common encoder cost. Check interval endpoints and clamped breakpoints to get a conservative term minimum. Sum. Arithmetic bounds require n times the total upper cost fit in Int64. Complexity O(n) per certificate. Positive makespan lower improvement and nonnegative total-completion lower improvement protect both metrics for every cost in the assumed interval box, conditional on the model. Neither guarantee individual urgent-job latency, nor real contention.

Candidate b0e3ebd compares the nominal exact DP and a bounded insertion search: at each move choose the first largest positive makespan certificate with nonnegative completion certificate, at most six moves by default; sum certified improvements along the path and take the maximum with direct bound. Global nominal candidate replaces local only if its makespan lower bound is strictly greater and total-completion bound nonnegative. Otherwise preserve baseline or the certified local candidate. Independent recurrence exhaustive tests extend 64 small interval fixtures; overflow and abstention controls. C# CI pending. Complexity O(m n^3 + n^2 2^n), n<=12, m<=12. No new package dependencies.

## Executed JavaScript model screening

Same six-job LCG cohorts and interval construction as two-stage-certificate-20261215.md (1000 cohorts per d=0,2,5,10,20, seed 20261215, first lexicographic nominal tie). All 720 orders enumerated for nominal; at most six insertion moves. Compare baseline FIFO, global makespan-only certificate, local insertion makespan-only, hybrid makespan-only and dual-objective hybrid. The JavaScript oracle uses lexicographic nominal ties, whereas the C# DP may choose a different tie; not a direct benchmark of C#. Mean reductions include abstentions. Mean completion regression counts compare sum of completion times for same n.

| d | Global makespan-only accepted | Local insertion accepted | Dual accepted | Global mean makespan reduction | Dual mean makespan reduction | Global mean-completion regressions | Dual mean-completion regressions |
|---|---:|---:|---:|---:|---:|---:|---:|
|0|985|977|962|15.6324%|15.1164%|142|0|
|2|928|929|879|15.3859%|13.4713%|116|0|
|5|527|721|520|9.9760%|7.3265%|47|0|
|10|14|144|40|0.2341%|0.5361%|1|0|
|20|0|0|0|0%|0%|0|0|

All certified policies had zero makespan regressions in 5000 constructed in-box cases. Dual average completion-time reductions were 13.8831%, 13.8754%, 8.9653%, 0.7858%, 0%. At d=5 the makespan-only hybrid accepted 737 with 10.6829% mean reduction but 96 mean-completion regressions; at d=10 it accepted 146 with 1.9500% reduction and 21 mean-completion regressions. Local insertion improves coverage but does not dominate global. A wider box produces abstention. Not a real FFmpeg performance result; duration boxes constructed to contain truth. User priority, empirical calibration, and contention remain open.

## Concurrent source clock and strict output decoder screen

Linux FFmpeg 7.1.5, cgroup CPU quota 4. First attempt generating 8s 1080p HEVC timed out at 45s and produced 7.1s output: **excluded**, no timing inference. Successful fixture: 4s 1280x720 30fps testsrc2 AVC ultrafast CRF20 4 threads plus sine 523Hz 48kHz AAC 128kbps; HEVC ultrafast CRF24, encoder threads 4, pools=2:frame-threads=2:log-level=error, audio stream copy. Source 4425483 bytes SHA256 40976e1f16422dfcb88cdf37951421591fba7af79e700b96af989fdd0c3f02a5; output 1465250 bytes SHA256 18764e6915004847922241eefac95062a952c4f982618368f2b37ff275f81ff7.

Replay source ffprobe -v error [-threads N] -select_streams v:0 -show_frames -show_entries frame=best_effort_timestamp_time -of compact=p=0:nk=0 source; concurrent output ffmpeg -v error -xerror -nostdin -copyts [-threads M] -i output -map 0:V:0 -map 0:a? -fps_mode passthrough -stats_enc_pre:v pipe:1 -stats_enc_pre_fmt:v '{n} {ptsi} {tbi}' -f null -. Python ThreadPoolExecutor max_workers=2, subprocess.run capture both, timer includes launches and drains but not parser/hash/audio comparisons. Not C# streaming or entire validation/job; audio streamhash SHA256 equality separately checked, no audio packet-timeline check in timed proxy. All 18 runs clean exit and empty stderr, 120 source/output frames, exact output ordinal, six-decimal timestamps identical to first pair and within 2ms relative origin, both file SHA256 unchanged. Three rotated/reversed blocks. 0 means omitted/auto. Raw times seconds:

| Source/output threads | r0 | r1 | r2 | paired reduction median | min/max |
|---|---:|---:|---:|---:|---:|
|auto/auto|1.169499|1.767258|1.595609|0%|0%|
|1/1|.768775|1.837744|1.488012|6.74%|-3.99/34.26%|
|2/2|1.063846|1.582497|1.726147|9.03%|-8.18/10.45%|
|2/1|1.326493|1.935488|1.091462|-9.52%|-13.42/31.60%|
|1/2|1.274446|1.885170|.963658|-6.67%|-8.97/39.61%|
|4/4|1.506075|1.468289|1.245404|16.92%|-28.78/21.95%|

Paired reduction = 1 - mode seconds / same block auto seconds. Each fixed policy loses in at least one block; small noisy fixture; no default change. Next representative Windows audio-bearing and larger media paired test with resource trace; do not conflate decoder threads with whole-job resource caps.

## Product decision

Presentation refresh candidate is real WPF call-path change, not measured encode acceleration. Research queue candidate remains disconnected. Keep strict validation; next isolate queue planning and perform a measured UI workload before asynchronous progress buffering. No weakening of verifier or source lease.
