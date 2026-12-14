# VANTA architecture overview

Status: current architecture map and incremental design target, reviewed 2026-12-14 KST. Candidate source map: 7e28882 (execution boundary 5745354). Windows CI 49207581112 and 49207871981 are pending or running at this checkpoint. Last fully verified package: 7d04c87; this document is explanatory and does not grant permission to bypass the engineering contract in `AGENTS.md`, `ENGINEERING_STANDARD.md` or `DEVELOPMENT_LOOP.md`.

## What the supplied diagram gets right — and what it obscures

The major responsibilities are correctly identified: desktop intake and planning, media inspection, encoding execution, external tools, independent output verification, and result/timing presentation. The strongest existing boundary is the output transaction:

- `Encoder` owns the source read lease, staging lifetime, execution strategy, verification call and final commit.
- `OutputVerifier` checks the staged candidate; it has no publication authority.
- `OutputStaging` owns temporary sibling cleanup and a non-overwriting final move; it does not encode or verify.
- `ProcessRunner` owns bounded child-process execution and required output parsing. UI progress observers are advisory, not authoritative.
- `Probe` is shared by source inspection and output verification. `Timeline` and `PacketTimeline` provide distinct metadata and packet/timeline checks.

Two details in the supplied diagram need updating:

1. The default product is already a **single list-first workspace**: `App.CreateWorkspace` opens `BatchWindow` for one or many videos. `MainWindow` remains a legacy single-video compatibility path (including its old route into a batch window), not an equal second primary workspace.
2. The diagram shows a broad fan-out from the desktop windows into Core. That reflects current orchestration, but it is also the next maintainability problem: the WPF windows still own substantial workflow state, command routing, cancellation, ETA and result projection. Both windows remain substantial code-behind files. The goal is not to split them by line count; it is to move cohesive, testable use-case/state responsibilities out of the windows.

## Current topology

```mermaid
flowchart TB
    U[Video user]

    subgraph UI[Presentation — WPF]
        W[Primary list-first workspace\nBatchWindow]
        L[Legacy single compatibility\nMainWindow]
        D[Batch plan dialog]
    end

    subgraph AD[Admission and planning]
        TI[Toolchain discovery\nmatching FFmpeg + FFprobe + codecs]
        SI[SourceInspector\nsource stamp → probe → recheck]
        P[Probe / MediaDetails]
        PL[Compression + plan selection]
        GU[GPU diagnostics and hardware policy]
    end

    subgraph EX[Execution]
        B[BatchEncoder\nqueue snapshot and bounded admission]
        ADP[Legacy entrypoints / validated adapters]
        REQ[EncodeExecutionRequest\ncontinuous CPU / segmented CPU / hardware]
        VP[VerificationRequest]
        E[Encoder transaction\nsource lease + scratch + verify + commit]
        X[IEncodeExecution\ncontinuous or experimental segmented]
        PR[ProcessRunner]
        F[FFmpeg]
    end

    subgraph VR[Verification and publication]
        V[OutputVerifier]
        TL[Timeline / PacketTimeline / audio identity]
        FP[FFprobe]
        ST[OutputStaging\ntemporary candidate and non-overwrite commit]
        R[EncodeReport / BatchUpdate]
        UP[BatchRunUpdatePolicy\nprogress projection / terminal reconciliation]
    end

    U --> W
    U -. legacy entry .-> L
    W --> D
    W --> TI
    L --> TI
    W --> SI
    L --> SI
    SI --> P
    P --> FP
    W --> PL
    D --> PL
    PL --> W
    W --> GU
    L --> GU
    GU --> F
    W --> B
    B --> ADP
    L --> ADP
    ADP --> REQ
    ADP --> VP
    REQ --> E
    VP --> E
    E --> ST
    E --> X
    X --> PR
    PR --> F
    E --> V
    V --> P
    V --> TL
    TL --> FP
    TL --> F
    ST --> O[Published MP4]
    E --> R
    R --> UP
    UP --> W
    R --> L

    subgraph RS[Research only — not a production route]
        Q[TwoStageOrder\nbounded two-stage DP]
        A[BatchThreadAllocator\nrequested encoder-thread leases]
    end
    B -. isolated experiments .-> Q
    B -. adaptive research lane .-> A
```

The diagram is intentionally responsibility-oriented, not a complete call graph. In particular, `SourceInspector` and `OutputVerifier` share `Probe`, but they have different trust purposes: the former guards a plan against source changes during analysis; the latter inspects a staged output as one part of the publication gate.

## Boundaries strengthened in this increment

### Shared source admission

Before this change, both workspaces independently performed the same sequence:

1. Capture `SourceStamp`.
2. Run `Probe.InspectAsync`.
3. Check the stamp again before accepting the metadata.

That duplication risks drift in a safety-relevant rule. `SourceInspector.InspectAsync` now owns the sequence and returns a `SourceInspection(Details, Stamp)` record snapshot. Both the primary list workspace and legacy single workspace consume that result. It checks cancellation before and after probing and rejects a source changed during inspection.

The record freezes its two top-level references, not every nested collection. This is deliberately **not** a read lease. It is a lightweight stale-plan guard; the encoding transaction still acquires and holds its own read-only source lease.

### Typed lifecycle semantics

The old progress surface carries a string for display (for example, `Encoding 12%`, `Validating`, or `Waiting for encoder`). The UI was also interpreting those strings to decide whether a row was running, settled, or awaiting validation.

`JobPhase` and `JobPhaseRules` now provide one shared semantic projection for single and batch progress. `EncodeProgress` and `BatchUpdate` expose the typed phase; both workspaces use it for lifecycle decisions. The original stage string remains the display/compatibility payload.

This is an incremental boundary, **not yet a complete state machine**. The row view model still stores its compatibility state string; the batch-run projection now has the monotonicity and terminal reconciliation rules described below. Unrecognized strings generally map to `Unknown`; the legacy encoding-prefix classifier still needs a narrower protocol.


### Per-video cancellation

The primary list workspace now gives each admitted row its own cancellation token, linked to the batch-wide token. A user can cancel one queued or running video while sibling jobs continue. The row enters `Canceling` while cleanup is pending; stale progress events cannot overwrite that state. Terminal `Complete`, `Failed` or `Canceled` outcomes still win, so an output already committed is never mislabeled as canceled. The batch-wide cancel remains a separate action. The Core integration test cancels one active encode and requires its sibling to finish, the canceled output to remain unpublished, and the source and staging directory to remain intact. Exact Windows CI [49145250827](https://github.com/WhoSia/VANTA/actions/runs/49145250827) passed the build, WPF control smoke, real-media workflow, FFmpeg integration and package gates. The integration test cancels one active job, verifies its sibling completes, checks no final/staging output leaks, and confirms the source hash is unchanged.

### Validated execution request (candidate 5745354)

The legacy Encoder entrypoints and their research flags remain callable. The adapter constructs one route object before entering the transaction: `ContinuousCpu`, `SegmentedCpu`, or `Hardware`. Hardware input-path intent is explicit: CPU decode, required resident, or automatic qualification. The request carries no GPU-only options into a CPU route, and vice versa. The existing cross-domain verification and media restrictions remain at their respective boundaries.

`Encoder.EncodePreparedAsync` uses the route to create the execution strategy. It still owns the source read lease, scratch reservation, staging, strict verification and publication. Invalid split geometry is now rejected before source inspection; continuous calls still ignore unused segment counts for compatibility. The command test exercises seven independently specified argv arrays via the typed route, plus 1,360 split geometry combinations and GPU/CRF/motion contradictions. The exact Windows integration gate has not completed at this checkpoint.

### Batch-run update projection (candidate 7e28882)

`BatchRunUpdatePolicy` distinguishes advisory notifications from the terminal result returned by the coordinator. The actual WPF callback uses the policy. Nonterminal updates can skip optional stages or repeat the current stage, but cannot go backwards, reopen a terminal row, or overwrite a canceling row. Terminal completion requires an EncodeReport; a failed or canceled result cannot carry one. Returned terminal outcomes remain authoritative, including a completion that won a race with cancellation.

Cancellation cleanup can still occupy a resource permit. Ordinary queue ETA is withheld while selected-job cleanup remains pending, rather than assuming that the canceled job has released its worker. The candidate adds 162 progress/cancel combinations, terminal counterexamples, and a real WPF selected-row click test with one worker and two new media sources. The idle editing and retry rules are not migrated to a new state machine yet.

## What must remain separate

- Source admission is not the encode-time source lease.
- Encoding is not verification.
- Verification is not publication.
- Progress observation is not authoritative completion.
- A successful Windows CI build is not physical GPU qualification or owner-PC acceptance.
- An ETA/reference is not a guaranteed prediction.
- A requested encoder-thread count is not an OS CPU, decoder, filter, memory or total-process cap.
- `TwoStageOrder` is a mathematical research prototype only. It is not wired into production queue ordering and has not demonstrated real-video wall-time improvement.

The current transaction and verification boundaries are more valuable than cosmetic class-count reduction. Do not add an interface or project for every box in the diagram.

## Highest-value next architecture changes

| Priority | Change | Why it matters | Gate |
|---|---|---|---|
| P1 | Batch lifecycle candidate verification | Confirm actual UI and terminal reconciliation; later model idle editing/retry independently | Windows integration and routed selected-cancel test |
| P1 | Typed execution candidate verification | Validate continuous, segmented and hardware adapter behavior | Exact argv and actual media CI; no new physical GPU claim |
| P1 | Extract batch workspace state/controller incrementally | Reduce the window's ownership of queue rules, state transitions and execution coordination | Pure tests; unchanged actual WPF workflow and queue semantics |
| P1 | Shared job detail/progress projection | Avoid single/batch divergence in ETA wording, verification stages, size estimates and final result interpretation | Both workspace paths tested against the same phase/result fixtures |
| P2 | Resource-observation contract | Extend existing research-only ProcessResourceTrace (direct-child CPU/RSS) with contention evidence before changing admission | Windows paired real-media runs; missing metrics reported as unknown |
| P2 | Queue-order recommendation, not auto-reorder | Show a predicted makespan and per-job completion tradeoff while preserving user order by default | Held-out stage estimates, measured paired queues, explicit user confirmation |
| P2 | Result evidence inspector | Make source, chosen route, actual output size, timeline/audio/decode checks and failure reason understandable | Evidence remains path-free and cannot affect publication |

### Queue optimization decision

The bounded two-stage DP is exact for its simplified recurrence and passed the model's exhaustive permutation checks. Real encodes violate its most important assumption when jobs contend for CPU, memory bandwidth, decoder threads and storage. Stage estimates are also uncertain. Therefore:

- Preserve FIFO/user order as the production default.
- Collect paired per-job encode and verification durations on representative audio-bearing media.
- Evaluate makespan, mean completion time, worst completion time and resource peaks together.
- Test estimate error on held-out videos and abstain when the expected benefit is not robust.
- If a recommendation is eventually exposed, show the original order, suggested order and predicted tradeoff; apply only after an explicit user action.
- Do not connect `TwoStageOrder` to `BatchEncoder` based on synthetic scheduling wins alone.

## UX direction

The product should feel like a media-workflow tool, not a thin FFmpeg command builder. The most useful next interaction is a selected-job inspector with four stable sections:

- **Source:** filename, duration, dimensions, frame rate, audio tracks, source-change status.
- **Plan:** codec, resolution, preset, bitrate/size budget, and a clear “estimate, not guarantee” label.
- **Execution:** actual CPU/GPU route, queue/admission state, elapsed time, observed rate, and honest unknowns.
- **Result:** actual bytes and savings, validation outcome, output location, and actionable recovery.

Keep the list as the navigation surface. Do not bury common actions in advanced expanders. Keep device-specific choices explicit and preserve the no-silent-fallback rule. Separate “retry this failed job”, “reanalyze changed source”, and “start the queue”; they are different actions with different side effects.

## Incremental implementation sequence

- Completed in this increment: shared source inspection boundary; typed job-phase projection across single and batch progress; isolated per-video cancellation with Windows FFmpeg integration and package verification.
- Candidate: validated execution request and monotone batch-run projection with real WPF click regression. Check exact CI before changing the verified package pointer.
- Next: separate idle row/retry state from the active-run projection; narrow display-string parsing and extract a testable selected-job presentation model.
- Then: extract the batch row/state projection from `BatchWindow` into a WPF-independent model. Keep file dialogs, clipboard, dispatcher and localization in the window.
- Only after the batch model has a stable contract: consider a small workspace application coordinator shared by the primary and legacy routes. Do not introduce a new project solely to satisfy a diagram.
- In parallel: gather resource and queue evidence. Keep research-only algorithms disconnected until real evidence passes the promotion gate.

## LIRA-style priority vectors

Subjective 0–1 assessments; axes are independent and must not be summed.

| Candidate | User value | Evidence | Integrity confidence | Feasibility |
|---|---:|---:|---:|---:|
| Shared source inspection | .80 | .95 | .95 | .98 |
| Typed phase projection | .75 | .90 | .92 | .95 |
| Per-video cancellation | .90 | .95 | .96 | .90 |
| Typed execution request candidate | .80 | .65 | .92 | .85 |
| Batch-run projection candidate | .85 | .65 | .90 | .85 |
| Batch workspace controller extraction | .80 | .55 | .88 | .72 |
| Resource-observed queue policy | .90 | .30 | .85 | .65 |
| User-confirmed queue recommendation | .80 | .35 | .90 | .78 |
| Selected-job result inspector | .90 | .45 | .92 | .85 |

These scores rank the next experiments, not completed quality claims. Source inspection, typed phases and per-video cancellation have passed their exact Windows CI gates. Interactive owner acceptance, physical GPU throughput and representative real-queue scheduling remain separate evidence requirements.
