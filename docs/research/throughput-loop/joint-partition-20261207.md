# Joint partition and schedule checkpoint — 2026-12-07 KST

Owner requests continuing adaptive segmentation and product research. No version or release change. Prior d629f6d Windows CI 47690110758 completed successfully. C# maintained.

## Model and evidence

Minimax over contiguous chunks minimizes the largest predicted job, not necessarily the maximum load of W workers when N>W. Graham LPT orders predicted costs descending and assigns to least-loaded identical machine; classical bound 4/3-1/(3W) applies only to known independent jobs on identical machines. Reference: Della Croce and Scatamacchia, Journal of Scheduling 23(2), 2020, https://arxiv.org/abs/1801.05489 ; Av1an longest chunk scheduling https://rust-av.github.io/Av1an/Cli/encoding.html . Real encoder times depend on concurrency, I/O, preroll, threading and contention; no approximation guarantee for VANTA runtime.

Executed local Python model (not C# or FFmpeg): random.Random(62026), 2,000 independent generated length-12 integer positive cost vectors, each value randrange(1,30), N=4, W=2, min chunk length 2, all integer cut points admissible. Exhaustively enumerate feasible cuts. Baseline lexicographically earliest minimum max-chunk-cost partition, then LPT. Joint reference lexicographically earliest minimizer of (LPT makespan, max chunk cost, cuts). Independent oracle enumerates all 2^4 worker assignments for each feasible partition. Result: 1405/2000 lower predicted makespan, 595 ties, no regressions; joint reached exact assignment optimum 2000/2000 in this narrow cohort. Relative improvement median 1.886792%, mean 2.714030%, maximum 21.311475%. Not video performance, population estimate, or proof for other N/W. Baseline tie policy is explicit; not asserted to reproduce C# Weighted ties.

Counterexample weights [5,1,1,26,4,28,22,17,24,24,16,23]. Minimax cuts [0,2,6,9,12], costs [6,59,63,63], LPT 122. Joint cuts [0,4,6,9,12], costs [33,32,63,63], LPT 96, exact optimum 96. Same maximum segment cost 63, different makespan. Total 191, ceil(total/2)=96. This example shows minimax ties can hide a better schedule; it does not show a strictly larger maximum segment is required.

## Implementation

cf00f71 adds small bounded exhaustive Joint research oracle returning partition, deterministic LPT order, predicted makespan and visited nodes, or null on infeasibility/budget exhaustion. Limits 2–16 segments, 1–8 workers, 4096 default / 65536 hard max visited nodes, existing bounded weighted grid validation. No partial optimum on exhaustion. No runtime caller or default policy change. Tests counterexample, exhausted search, infeasibility, 256 independently enumerated two-worker assignment bounds; pending new CI. Exact optimum over LPT schedules only, not arbitrary assignments. Future practical planner: start weighted minimax, bounded local cut moves with best-so-far, compare lower bound and exact small oracle; test larger grids and cost uncertainty.

e22a1f0 adds selected-row source size and budget vs verified actual output bytes, bilingual, unknown hidden, failed/canceled/skipped rows do not display prospective budget as result. Existing desktop smoke asserts ready vs complete distinction. New Windows CI pending; no visual acceptance. Previous package not replaced until verified.

Attempted new FFmpeg factorial screen but container streaming execution unsupported, command did not start; no new media timing in this checkpoint. Retain previous 8-second screen negative result. Next actual test predeclare equal vs weighted x chronological vs cost-LPT at fixed N/W/threads plus continuous anchor, separate joint candidate, rotate order, same quality and size gate, 5 matched pairs on longer 1080p heterogeneous sources including audio. Timer includes source analysis, seek/preroll, all part checks, merge and strict full verification. No fake speed numbers.

## LIRA-style provisional independent axes
L latency, U UX, E evidence, S integrity confidence, F feasibility, high favorable, no sum or probability.
| Candidate | L | U | E | S | F | Decision |
|---|---:|---:|---:|---:|---:|---|
| Joint small reference oracle | .55 | .15 | .78 | .96 | .95 | implemented; model evidence only |
| Bounded local search and robust estimated costs | .78 | .25 | .55 | .90 | .85 | next algorithm experiment |
| Long real-media factorial | .85 | .35 | .63 | .88 | .75 | next evidence; no promotion |
| Safe indexed seek/preroll | .80 | .25 | .40 | .60 | .65 | negative and closed-GOP controls |
| Selected size inspector | .10 | .94 | .92 | .96 | .95 | implemented pending CI |
| Requeue all retryable jobs | .12 | .90 | .80 | .90 | .86 | later; stamp and no hidden start |
| GPU strict output decode | .95 | .70 | .25 | .45 | .35 | hardware parity gate |
| Continuous + combined/overlap | .85 | .75 | .80 | .88 | .80 | existing route, measure broader cohorts |

No changes to publication, source preservation, output verification or hardware fallback. No physical GPU claim.