# VANTA architecture overview

Status: verified 0.6.0 source cfe0d3e, Windows CI 51738567542. Bounded verification and progress records verified (b215d21, b0905f2, cfe0d3e). Selective observation screens remain research only; a local 2026-12-25 edge-integrity screen matched five generated outputs and is not Windows or natural-media evidence. This map is explanatory; AGENTS.md and ENGINEERING_STANDARD.md remain normative.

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
        WR[BatchWorkspaceRow\nadmission, progress projection, cleanup]
        SD[SelectedJobDetails\nread-only localized projection]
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
    W --> WR
    W --> SD
    WR --> SD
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
    WR -->|frozen BatchJob| B
    W -->|coordinates run| B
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
    R --> W
    W -->|dispatcher: ApplyRunUpdate| WR
    WR -->|checks policy| UP
    W -->|authoritative completion only| H[TimingHistory / CompletedRunEvidence]
    R --> L

    subgraph RS[Research only — not a production route]
        Q[TwoStageOrder\nbounded two-stage DP]
        QC[TwoStageOrderCertificate\ninterval lower bound; abstain]
        A[BatchThreadAllocator\nrequested encoder-thread leases]
    end
    B -. isolated experiments .-> Q
    Q -. candidate order .-> QC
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

`Encoder.EncodePreparedAsync` uses the route to create the execution strategy. It still owns the source read lease, scratch reservation, staging, strict verification and publication. Invalid split geometry is now rejected before source inspection; continuous calls still ignore unused segment counts for compatibility. The command test exercises seven independently specified argv arrays via the typed route, plus 1,360 split geometry combinations and GPU/CRF/motion contradictions. The exact Windows integration gate 49207581112 passed.

### Batch-run update projection (candidate 7e28882)

`BatchRunUpdatePolicy` distinguishes advisory notifications from the terminal result returned by the coordinator. The actual WPF callback uses the policy. Nonterminal updates can skip optional stages or repeat the current stage, but cannot go backwards, reopen a terminal row, or overwrite a canceling row. Terminal completion requires an EncodeReport; a failed or canceled result cannot carry one. Returned terminal outcomes remain authoritative, including a completion that won a race with cancellation.

Cancellation cleanup can still occupy a resource permit. Ordinary queue ETA is withheld while selected-job cleanup remains pending, rather than assuming that the canceled job has released its worker. The implementation adds 162 progress/cancel combinations, terminal counterexamples, and a real WPF selected-row click test with one worker and two new media sources. Exact Windows CI 49207871981 passed. The idle editing and retry rules are not migrated to a new state machine yet.

### Workspace row and selected-video projection

The selected-video details projection (57eae4a, exact Windows CI 49372361885 passed) distinguishes planned settings and estimated size from the applied plan, actual CPU/GPU route, completed bytes and verification wall time. Failed and reanalyzed rows cannot display stale completion claims.

The verified row extraction (0f31013 plus f69e9b8) moves the row view model out of the window and centralizes `CanBeginRun`, `BeginRun`, `EndRun` and `ResetForAnalysis`. It snapshots a complete source stamp and plan into a BatchJob and gives each attempt a fresh token. Incomplete rows are refused before any admission; direct reanalysis of admitted or completed rows is refused; cleanup leaves a completed report intact even if batch cancellation was requested. Admission is inside the existing try/finally boundary. Unadmitted rows are not reconciled as failed. These are application-layer rules, not new publication or verification authority. DesktopSmoke tests cover incomplete admission, canceled/retried rows, successful terminal preservation and missing terminal results. Exact Windows CI 49379759745 passed.

The model has no Window or Dispatcher dependency, but still uses the existing App localization helper and mutable presentation properties. This is not a complete MVVM or workspace-controller migration. The window retains queue collection ownership, settings, file dialogs, scheduling calls and dispatcher. Candidate 6d8b782 moves accepted progress application into BatchWorkspaceRow.ApplyRunUpdate: lifecycle policy, timestamps, estimator state and report reconciliation are in the row; optional timing history and performance evidence are produced only after authoritative terminal results, and their failure does not overwrite the row. Terminal event and late-cancel controls are added. The exact 0.6.0 Windows gates passed.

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
- Verified through 0.5.0: execution request, run projection, per-video cancellation, selected-video details and row lifecycle extraction. 0.6.0 candidate: version source unification, row progress projection and interval certificate. Exact 0.6.0 Windows CI passed; verified package pointer updated.
- Next: extract idle plan/retry policy, narrow display-string parsing, measure dispatcher/event overhead and investigate persistent session summaries. Keep selected-job presentation separate from execution.
- Then: make queue plan generation a testable service, preserving source stamp and collision checks. Keep file dialogs, clipboard and dispatcher in the window.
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

## 0.6.0 SOLID audit — actual dependencies, not class counts

| Principle | Current evidence | Remaining gap / next change |
|---|---|---|
| SRP | SourceInspector, Encoder, OutputVerifier, OutputStaging and row projection have distinct responsibilities | BatchWindow still owns queue planning, route choice, orchestration and aggregate rendering; extract planning before introducing a controller |
| OCP | Typed execution variants and IEncodeExecution allow specific strategy substitutions; BatchEncoder translates the legacy flags once into one validated BatchExecutionRequest before admission (no default change, deterministic control screen) | A production batch-options request from the UI still passes the existing typed entry points; no queue ordering or default change |
| LSP | Continuous and segmented strategies share the staging contract | Require the same integrity and cancellation gates; not a proof of substitutability for every media input |
| ISP | Narrow IEncodeExecution and existing IProgress contracts | Avoid adding interfaces to value objects or pure policies just for SOLID appearance |
| DIP | Core does not reference WPF; row receives Core event values | WPF still calls concrete coordinator methods; extract an application use case only once a second genuine caller/test seam requires it |

The most important dependency direction is that advisory history/export must not decide completion. Actual output publication stays owned by Encoder, and the returned BatchUpdate report remains authoritative. No automatic queue reorder. See [interval scheduling evidence](../research/throughput-loop/two-stage-certificate-20261215.md).

## 0.6.0 follow-up: presentation and recommendation boundaries

```mermaid
flowchart LR
    C[BatchEncoder: ordered notifications] --> W[BatchWindow: dispatcher]
    W --> R[BatchWorkspaceRow.ApplyRunUpdate]
    R --> P[BatchRunUpdatePolicy]
    W --> D[BatchPresentationRefresh]
    D -->|phase or terminal| S[Full queue summary and controls]
    T[Existing 1s timer] --> F[Sampled queue progress and selected details]
    R --> F
    C -->|returned terminal result| E[Authoritative reconciliation and optional evidence]
    subgraph Research only
      N[TwoStageOrder: nominal DP] --> J[TwoStageOrderRecommendation]
      I[Bounded insertion search] --> J
      B[TwoStageOrderCertificate: makespan and total completion] --> J
    end
```

88c76f6 retains synchronous row application of every event. Only phase/subphase transitions or terminal updates trigger the immediate expensive aggregate refresh. The existing timer samples elapsed/ETA and selected detail text; cancellation actions and final settlement still refresh immediately. Removed duplicate primary action evaluation. This reduces queue-wide recomputation frequency, not FFmpeg compute or dispatcher round trips; actual Windows UI timing remains unmeasured. Seven policy controls and inherited real-media/cancellation workflows run in Windows 49755896661. b0e3ebd adds the weighted total-completion certificate and bounded insertion recommendation. No production caller, no queue mutation; Windows 49756388364 pending at checkpoint. See [research details](../research/throughput-loop/dual-objective-and-decoder-screen-20261216.md).

## Planning boundary and bounded sample selection — 2026-12-16

```mermaid
flowchart TD
    W[BatchWindow: capture settings and consent] --> P[BatchWorkspacePlanning]
    P --> S[SourceStamp: require unchanged]
    S -->|unchanged| B[BatchPlanSelection]
    S -->|changed or unavailable| R[Invalidate old row snapshot]
    R --> A[Explicit source reanalysis]
    B --> N[OutputNames: collision-safe suggestion]
    N -->|both plan and name resolved| J[Ready BatchWorkspaceRow]
    N -->|failure| F[Failed: metadata retained for retry]
    J --> E[BatchJob admission]
    E --> T[Encoder: independent source and publish gates]
    subgraph Isolated research
      Q[Equal-duration packet-byte bins] --> L[SampleWindowSelection]
      L --> M[Weighted representative windows]
    end
```

Planning reads shared controls once at the caller and no longer sets a plan before an output name is resolved. Missing or changed source clears the stale source-specific settings and disables retry until explicit reanalysis; ordinary output-directory failure retains source metadata and manual settings. Existing completed rows and files remain untouched. Dispatcher-owned mutable row projection remains in App, Core policies remain WPF-free. CI 49759401355 failed because of a missing IO import; repair CI 49760234205 pending full integration. The new research-only selector is pure and bounded; it does not probe media, run FFmpeg, or change plans. Its window weights are not a quality measurement or a file-size guarantee. Full source admission, lease and publication remain in Encoder. See [sample research](../research/throughput-loop/weighted-sample-window-screen-20261216.md).

## Per-pass naming ownership and sample grouping

```mermaid
flowchart TD
    W[BatchWorkspacePlanning] --> N[OutputNames.Allocator: per-pass reservation snapshot and cursor]
    N --> C[Shared name suggestion: reserve and check current filesystem]
    C --> R[Ready row plan and path]
    R --> E[Encoder: independent non-overwriting publication]
    subgraph Isolated research
      S[SampleWindowSelection] --> G[SampleLaunchGrouping: bounded model]
      G --> H[Groups of adjacent representative windows]
      U[Cost bounds and maximum span] --> G
    end
```

Planning owns one allocator for the pass; OutputNames no longer lives in the BatchEncoder file. Existing standalone API remains. Same-stem searches resume after the last allocated suffix, memory checks precede filesystem checks; newly occupied candidate names are checked. A name observed occupied may remain skipped until the next planning pass even if freed externally. No file created by naming, no change to publication authority. Tests compare 128 allocations to baseline and exercise file/directory collisions, reservation isolation, external change, fresh pass and exhaustion. This is not a Windows UI latency claim. Research grouping is a pure bounded DP, not a runner. It maximizes conditional lower savings by grouping neighboring windows only if the assumed saved launch cost exceeds extra decoded gap cost. A full-source single-launch experiment regressed sharply for widely spaced samples. See [local screening](../research/throughput-loop/naming-and-sample-launch-20261216.md).

## Selective-demux research boundary

```mermaid
flowchart TD
    A[Source read lease] --> S[Source demux: research candidate]
    S --> V[Independent decoded video clocks]
    S --> H[Copied AAC packet hashes and PTS]
    E[Encoder writes closed staged candidate] --> O[Output demux: research candidate]
    O --> D[Strict full video and audio decode]
    O --> K[Copied AAC packet hashes and PTS]
    V --> C[Compare frame clocks and track packet evidence]
    H --> C
    D --> C
    K --> C
    C -. future integration only .-> M[Mandatory metadata and integrity gates]
    M --> P[Encoder-controlled publish]
```

Current combined verification already merges output video clock and strict decode, but separately probes source/output audio packets. Selective FFmpeg null output plus copied-audio framehash can obtain both observations with one demux process per file; output still fully decodes video and audio. Tests compare each observation to independent FFprobe reference on existing small CFR and VFR fixtures, including actual encoded outputs, negative observations, source hash and scratch cleanup. Bounded stdout capture is suitable for fixture tests only. No new Core verifier strategy or publication authority. Local proxy 24.30% and 61.88% median validation-kernel reductions on two synthetic fixtures, but changing source decoder from FFprobe to FFmpeg and auto threading are confounders: on the high-bitrate source, FFprobe 4-thread control also materially reduced time. Do not generalize or add improvements. Later screens rejected blanket source fusion and a mixed single-pipe transport as not robust (2026-12-23), matched five generated edge outputs where 64-byte tail truncation was accepted by the FFprobe reference but caught by strict decode (2026-12-25), and added a bounded incremental spool and cancellation candidate (4f50244): `-flush_packets 1` grows the copied-audio framehash while FFmpeg runs, a per-record, total-character and record-count cap fails closed and kills the producer, a paced mid-run cancellation removed scratch with the process group gone, and one previously observed public normalized derivative matched the reference exactly. Exact Windows CI 51906019318 passed. A 2026-12-29 research-only Python screen then compared the growing spool against a concurrently streamed ffprobe packet reference under back-pressure with bounded pending deques (4 per track, 8 total); verdict, per-track counts and maximum PTS delta matched the full-list oracle on 20 s and 80 s generated outputs and on a public derivative, with a flat Python traced-memory peak (76,825 vs 76,022 bytes). No production consumer exists. Unseen natural outputs, matched Windows resource evidence and measured product wall time remain open. See [raw evidence and limitations](../research/throughput-loop/selective-demux-20261216.md).


## Intake and plan-editor source validity

```mermaid
flowchart TD
    I[AddAsync] --> H[Full path case-insensitive hash index]
    H -->|new path| A[Analyze source and stamp]
    H -->|duplicate| J[Skip]
    A --> F[Finally: one replan]
    J --> F
    E[Edit selected plan] --> C[RequireCurrentSource]
    F --> C
    C -->|current| P[Ready plan or edit dialog]
    C -->|missing or changed| R[Invalidate metadata; failed row]
    R --> X[Explicit reanalysis]
    P --> L[Encoder source lease and publication gates]
```

Indexed intake replaces repeated queue scans with expected O(n + m) membership work for n existing rows and m incoming paths; the underlying media probes and file IO remain. The previous successful path performed a second replan in finally. Exact ff6a322 CI passed, not a measured Windows latency result. 93953c6 shares source-stamp admission before the editor and replan; it clears stale metadata, manual plan and ready status if missing or changed, and exposes explicit reanalysis. Real-media routed edit regression added; exact Windows CI 51284344673 passed. The dialog remains a planning aid, not a source lease.


## Bounded machine-record transport (verified b215d21, b0905f2, cfe0d3e)

```mermaid
flowchart TD
    A[Source FFprobe or strict output FFmpeg] --> B[BoundedLineReader: 4096-char input buffer]
    B -->|record within 64 Ki characters| C[Existing timestamp or packet parser]
    B -->|oversized record| F[InvalidDataException]
    C --> D[Existing count, clock and hash comparison]
    D --> V[Other mandatory verification gates]
    V --> P[Encoder publication authority]
    F --> X[Existing process finally: kill and join]
    E[FFmpeg -progress pipe:1] --> G[BoundedLineReader]
    G -->|record within 64 Ki characters| H[Existing progress parser]
    G -->|oversized record or observer failure| I[Discard to end in fixed memory]
    I --> J[Surface first failure after child exit; no publication]
```

This bounds individual records independent of media duration, including lines without a terminator. Existing ordinary per-track, strict output, source snapshot and interleaved probes consume the reader. Overflow is malformed observation, not an interleave-buffer refusal; it cannot select weaker fallback. The cap is in UTF-16 characters, not bytes; real working allocation includes buffer, current record, parser and diagnostics. No change to comparison tolerance, source lease or output publish. The progress observer path now shares the cap (cfe0d3e): overflow stops observation, the remaining stream is discarded in a fixed 4 Ki-character buffer so a writing child cannot block, and the first failure surfaces after EOF through the existing kill/join cleanup. Observer exceptions keep draining and remain advisory inside Encoder through AdvisoryProgress. Live fake-child tests cover normal bounded lines and an overflow larger than a pipe buffer; unit controls cover discard after overflow. Exact Windows CI 51286387963 (b215d21), 51286969540 (b0905f2) and 51738567542 (cfe0d3e) passed. No measured throughput claim.
