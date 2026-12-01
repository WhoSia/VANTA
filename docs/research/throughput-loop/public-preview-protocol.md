# Preview verification — public-content confirmation protocol

Frozen 2026-12-02 KST, before the new experiment. No default promotion.

## Question

Does the exact user-facing VerificationPreview.EncodeAsync reduce whole-job time on pinned public-content derivatives compared with Encoder.EncodeAsync at the same plan, thread count and source? The isolated replay establishes a verifier-stage effect, not a whole-job guarantee. A/A/B demonstrated baseline output variability, so distinguish exact SHA identity from quality/size matching. Neither metric substitutes for strict independent decode, timeline and audio identity.

## Design

Use four existing pinned public-content derivatives (animation-bbb, waterfall-portrait, screen-recording, slow-motion-drops). Reacquire and verify original SHA-256, normalize using the existing versioned recipe, seal derivative SHA and environment. These are previously observed contents, not held-out natural footage. NASA 1080p60/4k60 remain missing because of historical HTTP 403; do not replace or count them as successful. Future new natural footage and high resolution are separate cohorts.

Per source: five counterbalanced pairs; same fixed ABR plan, original dimensions, four requested encoder threads, output codec as existing cohort, identical source. Baseline public API versus exact preview public API, no tracing within timed pairs. Independent full decode/frame timeline/audio payload and stream hash for every output outside timing; size/SSIM mean/worst-second/frame count; exact SHA; report complete pairs and source/tool hashes. Strict exact promotion gate requires 5/5 exact, 5/5 symmetric matches and median whole-job reduction >=15% per source. A matched-only screen is descriptive; no release promotion from four derivatives. Record positive and negative results. No retry of failed correctness checks; missing acquisition fails the shard. Existing six-shard historical experiment remains available and unchanged.

## Product acceptance

Single preview CI 46677748567: WPF real media passed, integration and packaging not yet complete at this checkpoint. User-PC test remains open. 0.5.0 proposal remains unapproved. Separate experimental verification mode is not default. Keep evidence and derived claims scoped to source, machine, codec and measurement endpoint.


## Post-run audit

Extract each named shard into its own directory under a common evidence root, then from the repository root run `python docs/research/throughput-loop/scripts/aggregate-public-preview.py EVIDENCE_ROOT --commit fd370eb4abfdae5aa00e2c02ad1859efc2d81bf7`. The auditor requires all four named outputs, validates pinned original and derivative identities in reports, exact run commit and product lane, recomputes five pair gates and summaries. Missing/invalid shard returns nonzero; insufficient speed is distinct from invalid evidence. The script does not re-decode media or authenticate logs. `python docs/research/throughput-loop/scripts/test_aggregate_public_preview.py` exercises synthetic controls only.
