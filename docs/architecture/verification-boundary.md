# Verification responsibility boundary (2026-12-02)

Incremental refactor, not a new encoding algorithm. The public API, legacy research entrypoints and default policy remain unchanged. Encoder owns source lifetime, scratch reservation, FFmpeg encode, queue admission and atomic publication. VerificationPolicy resolves metadata-dependent route selection without I/O. OutputVerifier owns output metadata, strict timeline/decode, copied audio and decoded PCM checks; it cannot publish. VerificationMeasurements is the result contract. Existing timing laps are supplied by the transaction, retaining measurement boundaries. No new external dependency or runtime container. Retain preflight compatibility guards in Encoder until a subsequent explicit request-model migration; do not change invalid combination semantics in this increment.

SRP: separate policy, validation execution, encode/publish transaction. OCP: future route changes are localized within verification subsystem; not yet a pluggable strategy registry. LSP: every selectable verifier must satisfy common validation contract; existing independent oracle and negative cases retained. ISP: no new public research flags, existing narrow product facades stay. DIP: policy is pure and tested without subprocesses; concrete FFmpeg calls are still inside verifier, deliberately not introduce mock-heavy interfaces prematurely. Further extraction should be justified by testability or actual change pressure, not class count.

Test plan: existing full Windows, real desktop workflows, integration and negative controls plus pure policy boundary checks (14 automatic, four explicit routes, two invalid track counts). No verification skip, no default promotion, no new version. Exact CI pending.

## Exact-source audit

Compared 405660b with 7d754da through GitHub exact revisions. All six structural comparisons pass (see verification-boundary-audit.json). This establishes preserved source statements and transaction boundaries, not runtime equivalence or compilation. Encoder.cs line count 261 -> 170; extracted verifier 104 lines. Total code grows from policy and tests; line count not a SOLID score. New CI 46683759888 running, synthetic throughput 46683759647 pending at observation. Previous a2454b9 CI 46681967563 passes; retain its package until refactor is verified. Next address the legacy boolean request adapter and explicit immutable policy construction, then consider a small injected verification executor only if a test requires substitution. Do not claim complete DIP or LSP verification before runtime negative tests.


## 2026-12-02 verified architecture milestone

Exact 7d754da Windows CI 46683759888 success; artifact 15507932280, 323189 bytes, SHA256 c7bd48283b5bb4a9b25201100b6937e3cb1dd26a9c5f587785ecb90c8fbc6ce5. Full desktop/core/real media/integration/package tests pass, including policy boundary controls. Synthetic encoder throughput a2454b9 and 7d754da both passed, 66 encodes each and 136 rows each. Same five matched >=15% groups in both; 7d754da AVC fast motion 47.49%, veryfast motion 58.58%, veryfast120 53.28%, subme1 motion 30.18%, texture 32.01%. Not a paired before/after architecture performance experiment; no speed improvement attributed to refactor. Public motion transfer still rejects universal custom mode. Default, version, physical GPU and owner gates unchanged.


## Typed request boundary

Replace the verifier's boolean input surface with immutable VerificationRequest and exclusive RequestedVerification / SerialAudioHash enums. Private constructors prevent arbitrary resolved-policy construction. Legacy flag adapter preserves old rejection order and messages after cross-domain auto/motion guards; old public/research signatures remain compatible. The executor consumes only resolved policy. Test 512 legacy flag combinations using an independent route-family oracle, four invalid typed requests, and existing 20 metadata/route controls. No encoding argument, verification algorithm or file transaction changes. The remaining encoder-specific option flags and direct FFmpeg dependency are deferred; avoid artificial abstraction. Exact CI pending.


## Continuous command construction

Extract ContinuousEncodeCommand with distinct software and hardware factories and immutable prepared argument storage. Preserve exact ordering, argument token boundaries (including spaces and Korean paths), input mapping, rate/preset, source-clock passthrough, audio copy, container tags and no-overwrite. Encoder still owns preflight, scratch, split dispatch, process execution, verifier admission and publication. The preflight remains authoritative; command builder is not a public entrypoint. The preparation and encoding timing boundary remains between preparing command and creating staging-output argv. Seven exact expected argv controls (ordinary AVC, resize+motion, CRF, ten-bit HEVC, QSV CPU decode, QSV resident, NVENC resident), plus repeated-output immutability tests; hardware argv tests do not claim physical device execution. No new public interface or package dependency. Pending full Windows/integration CI.


## 2026-12-02 regression repair

Windows 46692447852 (61bb0d8), 46692664540 (fc43a83), throughput 46692447707 and 46692664503 all failed integration-project compilation with CS0136, VerificationPolicyScreen.cs line 39: inner `serial` conflicts with outer local. Desktop/core/real-media steps passed in both Windows runs; no new package. Rename the inner oracle predicate only; no production behavior or test logic changes. Exact rerun required, last fully verified package remains 7d754da. Do not describe the failed runs as runtime regression evidence.


## Verified repair and evidence export

Exact e0f20ff Windows 46868176088 and d8a5600 Windows 46868458175 completed successfully, including integration and package checks. Repaired local-name collision only; 512 legacy combinations, typed request controls, seven exact command argv cases and real-media regression pass. d8a5600 artifact 15596359881, 329657 bytes, SHA256 6ce59bc9a8a38afed84109ce99a5d9867f313c42f96bae486bab72d158f2b7a7, expires 2026-12-09 11:22:33 UTC. Path-free single-job export passes core and WPF tests. No independent package extraction here, physical GPU or owner-PC measurement yet. Earlier failed throughput runs remain failed; integration success is not a fresh throughput result. Version/default unchanged.


## Output staging lifetime

Extract OutputStaging from Encoder: sibling temp naming, source-stamp and cancellation checks at commit, non-overwriting move, and idempotent cleanup. Encoder retains authority to call Publish only after OutputVerifier returns, with source lease held and the original progress/timing boundary preserved. This is a scoped lifetime helper, not a second validation path or a cryptographic capability. Dispose after successful publication no longer deletes a subsequently created file at the retired staging name. Tests use tiny local byte fixtures for abandon, cancel, late destination collision, stale stamp, success, repeated/disposed publication, and ownership; real media integration still required. Existing final move, source identity and cancellation contract retained. No public API or default change. Pending exact CI.


## Encoding execution strategies

Introduce internal IEncodeExecution with two implementations: ContinuousExecution (CPU or GPU command) and SegmentedExecution (experimental partition/mux). Contract is to produce a candidate at caller-owned staging path, propagate failures and cancellation; no verification/publication authority and no ownership of leases. Existing preflight, two-pass rejection, prepared-command construction, progress parser and ProcessRunner error check are retained. Encoder selects the execution strategy, then runs the same verifier and publication sequence. Do not introduce separate CPU/GPU subclasses when only argv differs. The existing continuous/split/hardware refusal, cancellation, and independent verification integration tests are the contract tests; GPU argv/control success does not imply physical GPU execution. Pending exact Windows and throughput CI. No new default or version.


## GPU combined-verification preview

Owner reports roughly 1–2 minutes encoding ~1GB files and validation comparable or longer (unpaired observation; codec, route, duration and exact timings unknown). Prior CPU-only preview excludes GPU. Add explicit single-job GPU+combined-verification button and narrow VerificationPreview.EncodeHardwareAsync facade. Existing device qualification and resident selection run unchanged; the typed automatic policy is passed only by the qualified hardware wrapper; legacy incompatible research flags remain rejected. CPU verifier still fully decodes output and compares independent source clock and copied audio. No new GPU decoder or skipped checks, no automatic default change. UI guards for wrong codec, split, threads and pending target are tested; actual device throughput/acceptance remains owner-only. No new version. Pending Windows CI.


## GPU batch combined preview (2026-12-03)

Extend the verified single-job qualified GPU preview through the existing queue admission model. Separate public facade RunHardwareVerificationPreviewAsync; ordinary GPU/CPU actions unchanged. Same per-source qualification, device family, optional resident and overlap settings, source and output gates, and common CPU verifier. No silent CPU encoder fallback. Distinct internal flag from CPU factorial avoids widening its contract. UI guards for device, family, thread budget and running state share ordinary GPU policy; direct mismatched preview call refused. No physical GPU execution measured. Pending exact Windows and stage-pipeline CI.


## Unified primary action (2026-12-03)

Normal list workspace exposes one primary action with actual device and combined-verification caption. Unique matching passed GPU uses existing mandatory per-file qualification and automatic resident selection; overlap enabled for two or more ready videos. No unique result (including pending diagnostics/mixed codec/manual threads) means explicitly labeled CPU combined path, never an automatic CPU retry after failed GPU. Ordinary CPU retained under resource settings, explicit CPU and GPU choices retained. Legacy --single and legacy modal batch behavior unchanged. Policy isolated in WorkspaceRoute. New tests cover selection and one actual primary CPU job; no physical GPU execution. This changes the primary UX route per owner request, not old core API defaults. Combined preview still experimental; CI pending.


## List usability and validation observability

Move add/clear out of scrollable settings so file intake stays reachable, reduce output name column allocation and expand plan column. Show elapsed validation time per row starting at first validation event, independent of encoding progress; no invented percent or ETA. Completed row captures path-free JSON through the existing CompletedRunEvidence allowlist at completion; separate button, no clipboard action in tests, no telemetry. Report generation cannot fail a published job. New run clears evidence; completed row retains it when other jobs run. New smoke tests cover primary Add visibility and completed row evidence. Pending Windows CI; no owner visual/DPI acceptance yet.


Exact 332ccd6 Windows 47096787306 succeeded all steps; artifact 15713819310, 335987 bytes, SHA256 df83db1c7364babcf7d37392df01e4075b0410283b38cf264d852a7cd9234ed4. Startup 1b6b3e2 also passed 47096355335. Intermediate b4c7940 canceled; changes included in verified final candidate. See targeted audit and engineering standard; no owner-PC acceptance or new version.


## Observed video-frame progress

Source/output clock comparison forwards actual matched frame counts to the advisory progress channel, including snapshot, ordinary and combined paths. OutputVerifier samples first frame and every 32 frames at most once per 750ms thereafter; no denominator derived from metadata FPS/duration, no fabricated percentage or ETA, no change to validation conditions. Phase transition clears count; count does not certify decoder exit, audio or publication. Both UIs display it; batch forwarding retains it. Existing public PacketTimeline.ValidateAsync signature retained. Ordinary and combined VFR integration controls distinguish phase and count events. No speed claim; UI overhead bounded by cadence, actual overhead unmeasured. Pending exact Windows CI.
