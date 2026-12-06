# Single-call packet coverage and duplicate counterexample — 2026-12-07 KST

Follow-up to packet-window-coverage-20261207.md; local Linux FFmpeg 7.1.5. Reused those exact two generated 12s/288-packet fixtures, no mutation. Full ordered metadata tuple (PTS,DTS,size,flags) is reference, not a content hash. Requested windows [1.3,2), [5.3,6), [9.3,10). For sample lanes one ffprobe invocation with comma-separated absolute START%END intervals; extend each end by 0, .25, .5, or 1 seconds, then crop by presentation time to the original windows. Full probe comparator included. Four cyclic order repetitions per fixture, 40 actual calls, plus independent full references. Timer includes process launch and JSON parsing. Check clean exit/stderr, exact tuple sequences and source SHA unchanged.

| GOP | Lane | Exact trials/4 | Packets returned | Intended counts | Median wall s |
|---|---|---:|---:|---|---:|
|48|full|4|288|16,16,16|.067931|
|48|multi raw|4|144|16,16,16|.060528|
|48|pad .25|4|159|16,16,16|.060684|
|48|pad .5|4|171|16,16,16|.062113|
|48|pad 1|4|207|16,16,16|.061494|
|96|full|4|288|16,16,16|.062712|
|96|multi raw|0|136|13,14,13|.059776|
|96|pad .25|4|160|16,16,16|.061849|
|96|pad .5|4|172|16,16,16|.063936|
|96|pad 1|4|210|16,16,16|.063119|

GOP96 raw still misses 8 of 48 requested packets. Padded .25 passes these fixtures only. Small time difference, no general speed claim; startup cost dominates. No encoding-time model evaluated.

Additional negative control: disjoint requested windows [0.5,.7), [1.3,2), probe intervals 0.5%0.95,1.3%2.25. Include pos in metadata identity (PTS,DTS,size,flags,pos). Both sources return 74 records, 53 unique tuple records. Before dedup: cropped counts [10,16], reference [5,16]. Stable exact tuple dedup yields [5,16] matching reference for both. Even disjoint windows can return repeated packets because keyframe seeks revisit prior range. This does not establish general packet identity for missing pos or equal timestamps. No production sampler or automatic complexity decision. Next extend to B-frame reorder, variable GOP/VFR, large files, and actual held-out encode costs; explicit sample coverage confidence is needed. Do not conflate sampling with full validation. ffprobe documentation: https://ffmpeg.org/ffprobe.html .

## Priorities
Independent provisional 0–1 axes: latency/UX/evidence/integrity/feasibility, no sum.
| Candidate | L | U | E | S | F |
|---|---:|---:|---:|---:|---:|
| In-place explicit reanalysis | .10 | .94 | .85 | .94 | .94 |
| Verified preview download | .05 | .96 | .95 | .95 | .98 |
| Padded multi-window cost features | .55 | .50 | .55 | .75 | .80 |
| Native thread setting default | .30 | .25 | .82 | .90 | .90 |
| Whole queue resource budget | .85 | .65 | .55 | .90 | .80 |
| Optional visual trial | .15 | .96 | .75 | .90 | .80 |

Windows factorial negative result shifts priority from fixed native knobs to queue-wide resource budgeting. Maintain integrity gates and development 0.5.0.