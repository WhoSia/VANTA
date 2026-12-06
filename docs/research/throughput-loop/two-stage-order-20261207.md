# Bounded two-stage scheduling — 2026-12-07 KST

Current Batch.cs pipeline has max two admitted jobs, one encoder gate and one verifier gate in overlap mode. The model assumes identical fixed durations independent of overlap, no extra stages, work-conserving gates, admission and service in selected order. Actual Parallel.ForEachAsync, preparation, gate entry, device qualification, I/O and CPU contention need not satisfy those assumptions. Do not use the model as measured elapsed time or automatically reorder product jobs.

For permutation p, encoding E and validation V, stage completion recurrence is A_i=max(A_(i-1),B_(i-2))+E_i, B_i=max(A_i,B_(i-1))+V_i, initial A_0=B_0=B_-1=0. In the ideal two-inflight model A_(i+1) and B_i start at the same max(A_i,B_(i-1)), hence makespan E_first + sum max(V_previous,E_next) + V_last. Unlike unbounded buffer Johnson scheduling, the adjacent blocking term matters. Exact subset DP D[S,j] = min over i in S without j of D[S without j,i]+max(V_i,E_j), init singleton E_j, terminal min D[all,j]+V_j. O(n^2 2^n) time, O(n 2^n) storage. Limit 12 jobs. Positive integer costs, checked total, deterministic ties, read-only result order. No product scheduling change.

## Executed independent model experiment
Code-mode JavaScript deterministic 32-bit LCG seed 20261207, next=(1664525*state+1013904223) mod 2^32, cost=1+state%50, six pairs per case, 1000 cases. For each, evaluate FIFO, Johnson (E<=V first increasing E, remaining decreasing V, tie original index), subset DP and exhaustive 720 permutations using independent recurrence. Check edge expression vs recurrence for FIFO/Johnson and optimized reconstructed permutation. All 1000 DP optima equal exhaustive recurrence (720000 candidate permutations). No FFmpeg or physical speed experiment. Synthetic costs not calibrated. Results:
- FIFO total makespan 220880 units, Johnson 195761, optimal 186003.
- DP better than FIFO 994/1000, better than Johnson 755/1000, ties Johnson 245/1000.
- FIFO paired mean reduction 15.57854%, median 15.73729%, max 35.36585%. Johnson max reduction 31.61765%. Model only.
- Counterexample E,V pairs [(7,20),(21,36),(9,20),(49,32),(3,46),(5,20)]: FIFO 211, Johnson [4,5,0,2,1,3] 191, DP [4,3,1,5,2,0] 180 (zero-based), all evaluated by recurrence.
C# cbbef2b independently adds 256 exhaustive six-job tests, counterexample, single/max-size/overflow/invalid controls in KeyframePartitionScreen. CI pending; JavaScript execution is not C# verification.

## Product increment
bc973c8 distinguishes a bitrate budget above source size (advisory only) from a completed verified output actually larger than source. Bilingual selected inspector messages and boundary helper tests. No refusal of valid encodes, no automatic codec/bitrate change. New CI pending. Exact previous 8d4b757 Windows 47707154265 passed; artifact 16011589226, 351457 bytes, Actions SHA256 a1629cafaf0ff5c5f928b18475a0498aeae8656257ac7349e724563ee03a2c39. README updated. Owner hardware/interactive acceptance and independent archive inspection open.

## Next decision
- Evaluate FIFO, Johnson and DP with measured encode and verify stages on heterogeneous audio-bearing clips, identical output checks, controlled order, repeat paired runs. Compare overall makespan and mean completion latency, not only individual jobs; stage-time estimation errors may defeat the nominal optimum.
- Research robust order under bounded stage-duration uncertainty and explicit user priorities. Preserve queue order by default; any reorder requires explicit user action and visible predicted tradeoff, no active job changes. Larger queues need scalable heuristic or windowed optimization, not exponential growth.
- Model verification/encoder contention jointly. No universal speedup claim. Physical GPU evidence still needed.
Independent LIRA-style subjective latency/UX/evidence/integrity/feasibility: exact bounded oracle .65/.35/.82/.94/.95; paired real pipeline order screen .82/.45/.45/.88/.78; robust order .78/.70/.40/.90/.75; size expansion note .05/.90/.85/.96/.96; explicit sample preview .15/.96/.75/.90/.80. No sum.
