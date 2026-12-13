# Queue DAG and resource-governed scheduling — research proposal

Date: 2026-12-14 KST. Status: hypotheses and experiment design only. No production scheduler promotion.

## Current evidence and limits

- Product batch execution uses `BatchEncoder`, with a maximum of two admitted jobs. Ordinary CPU jobs can overlap. Research lanes add encoder/validation gates and an adaptive encoder-thread request allocator.
- `ThreadBudget` is a request to FFmpeg's encoder, not an OS process-tree CPU cap. It does not bound decoder, filter, x265 worker-pool, memory, disk, or total process threads.
- `QueueTiming` and `TimingHistory` produce conditional reference ranges, not calibrated resource-contention forecasts.
- `TwoStageOrder` is exact only for its simplified deterministic two-stage recurrence. It is disconnected from production queue ordering. The 1,000-cohort synthetic test validates the recurrence, not actual FFmpeg scheduling.
- A new per-job cancellation path is implemented in 7d04c87 but its exact Windows/FFmpeg CI is still pending. It must be verified before calling it a delivered feature.
- Existing source-stamp, timeline, audio identity, full decode and non-overwriting publication checks remain mandatory. A scheduling algorithm may not remove or weaken them.

## Why a two-stage model is not enough

The simplified model treats every video as one encoder stage followed by one verifier stage. Actual work has a precedence graph:

```text
source admission
      |
   encoding
      |
 output metadata
      |
  +---+------------------+
  |                      |
video/audio timeline   audio identity
  |                      |
  +----------+-----------+
             |
        full decode
             |
       final publish
```

The actual verifier can have alternative strategies, some with different subprocess counts and resource overlap. They are not interchangeable if their evidence differs. The DAG above is a research abstraction; the exact dependencies and selected verification route must be extracted from `OutputVerifier` and `VerificationRequest` before implementation.

The resource-constrained project scheduling problem (RCPSP) is a better general abstraction than a single two-machine flow shop. Tasks have precedence constraints and consume multiple resources over time. Exact optimization becomes expensive quickly; a heuristic must be compared with FIFO and the current bounded DP, not assumed better because it is more sophisticated.

## Proposed algorithm family

### Resource-observed task model

Represent a task with:
- expected duration distribution, not a single point;
- CPU demand and observed process-tree CPU time;
- peak working set / private bytes;
- read/write bytes and observed disk throughput;
- hardware encoder/decoder identity where available;
- required predecessor tasks and verification evidence.

Unknown measurements remain unknown. Do not silently substitute zero or a generic CPU count. Initially cap admitted video jobs at the existing limit of two.

### Risk-adjusted HEFT candidate

Use a HEFT-like upward rank over the task DAG, with a risk term:

```
rank(task) = expected_duration
           + lambda * duration_uncertainty
           + max(rank(successor))
```

Schedule the highest-rank ready task at its earliest feasible resource slot. Use original user order as the deterministic tie-breaker. Resource feasibility is based on measured/known budgets; if a required resource estimate is unknown, either retain FIFO or mark the recommendation unavailable.

Compare:
- FIFO (current user-visible order);
- Johnson order (only where its assumptions apply);
- bounded two-stage DP;
- minimax-regret order across plausible resource regimes;
- risk-adjusted HEFT.

Do not assume HEFT is optimal. For six to twelve independent jobs, exact permutation/DP or a small CP-SAT model can serve as an oracle in controlled tests; for larger queues, use heuristics and report their regret against sampled small instances.

### Abstention is a feature

Do not reorder when:
- the predicted improvement is smaller than model uncertainty;
- two candidate orders have overlapping outcome intervals;
- resource observations are incomplete or stale;
- the order improves makespan but materially worsens the user's selected priority (for example, one urgent video);
- the estimated benefit is below the cost of changing the queue.

A recommendation should state its expected makespan range, per-video completion tradeoff, confidence/coverage and reason. Apply only after explicit user confirmation. Never reorder an active job.

## Experiment design

### Corpus

Build a held-out set of representative local media with varied:
- duration and frame rate (CFR/VFR);
- resolution and bitrate;
- codec and GOP structure;
- static, high-motion and scene-cut content;
- silent, AAC stereo, multi-track and surround audio;
- short and long verification tails.

Keep source files immutable and record a content hash for the research corpus only. Do not upload private media.

### Paired runs

For each queue, alternate or randomize run order to reduce cache, thermal and background-load bias. Compare FIFO and candidate ordering on the same job set and same per-job plans. Repeat enough times to estimate variability; hold out some source videos from timing-model fitting.

Record:
- wall-clock makespan;
- mean, median and p90 per-job completion time;
- per-job encode and verification durations;
- process-tree CPU time and peak memory;
- disk bytes and throughput where measurable;
- GPU telemetry only when a supported provider reports it;
- actual output size, quality measurements, timeline/audio checks and full-decode outcome.

A faster run that changes verification coverage, quality or output integrity is rejected. Distinguish summed job time from wall-clock queue time.

### Promotion gate (provisional)

A scheduling recommendation is worth showing only if held-out paired runs demonstrate a positive lower confidence bound on makespan improvement, no material regression in per-job tail latency under the chosen user priority, and identical integrity gates. Use bootstrap intervals over paired queue runs and report the corpus/coverage. A provisional 5% lower-bound threshold may be tested, but should be calibrated against run-to-run noise rather than treated as a universal constant.

## Adjacent high-value ideas

| Idea | Benefit | Main risk | First experiment |
|---|---|---|---|
| Per-job cancellation | Stop one bad/incorrect queue item without wasting sibling work | Race with publication and cleanup | Cancel during encode, validation and queued admission; prove siblings continue and no partial final output remains |
| Typed execution request | Replace long boolean argument lists with explicit mutually exclusive routes | Accidental behavior drift in research adapters | Map every existing call site to a typed request and compare generated FFmpeg argv |
| Verification DAG | Reduce unnecessary serialization while retaining every required check | CPU/disk contention can make it slower | Shadow schedule independent checks; compare evidence and total validation wall time |
| Content-aware preview | Better size/quality planning than source bitrate heuristics | Sampling bias around GOP and scene cuts | Stratified multi-window sample with exact packet coverage and held-out full encodes |
| Result evidence inspector | Explain what was actually checked and why an output was accepted | Overstating a partial check as full verification | Render from immutable `EncodeReport` and verifier results only |

## LIRA-style priorities

Independent subjective 0–1 scores; do not sum.

| Candidate | User value | Evidence readiness | Integrity confidence | Feasibility |
|---|---:|---:|---:|---:|
| Per-job cancellation | .90 | .65 pending CI | .90 | .85 |
| Typed execution request | .80 | .55 | .92 | .72 |
| Verification DAG | .78 | .35 | .88 | .65 |
| Resource-observed scheduler | .92 | .25 | .86 | .60 |
| Content-aware preview | .85 | .35 | .80 | .68 |
| Result evidence inspector | .90 | .50 | .94 | .85 |

## Decision

The next product increment should finish and verify per-job cancellation first. In parallel, map the full `Encoder` option surface into a typed immutable request, preserving legacy research entrypoints as adapters. Resource-observed scheduling and the verification DAG remain research until the paired corpus and process telemetry exist. The production default remains user order, bounded concurrency, strict verification and non-overwriting publication.
