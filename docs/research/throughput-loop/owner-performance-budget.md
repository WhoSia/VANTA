# Owner-PC measurement and encoding break-even budget

2026-12-02. Based on fd370eb public-preview 46678941881, 20 exact measured pairs. This is a derived sensitivity calculation, not a new encoding result. Let A be ordinary total seconds, B preview total seconds, E preview encoding seconds. With other preview times held fixed, a fractional encoding time reduction r yields total B-rE. To meet the original 15% whole-job threshold, r >= max(0,(B-0.85A)/E). If r>1 the target is impossible under this model. Compute each pair before taking medians.

| Known derivative | Preview whole-job median | Additional encoding reduction median | Min–max |
|---|---:|---:|---:|
| animation-bbb | 5.22% | 13.89% | 11.63–23.97% |
| waterfall-portrait | 4.45% | 15.18% | 5.42–15.94% |
| screen-recording | 6.80% | 10.53% | 0.00–12.53% |
| slow-motion-drops | 4.41% | 12.94% | 0.00–13.23% |

The measured preview validation speed differs by input; separate-stage medians do not imply additive speedups. Earlier motion-search tests used different codec/preset/rate combinations; do not add those results to this estimate. Hardware acceleration may change output bytes or quality and validation cost, so this is only a target for an actual matched experiment, not a predicted GPU gain.

## Owner procedure

Use a locally held expendable video; keep originals and existing outputs. Use the same video, codec, resolution, bitrate, preset, requested threads and package for ordinary CPU and accelerated CPU preview. Alternate ordering across at least three pairs, close unrelated heavy jobs, use AC power if normally used. Save each successful output under a unique filename. Record the package commit from README/Actions and check playback. New path-free performance details copy (d8a5600 candidate) records measured settings and times; review before sharing. It contains no paths or names, but metadata can still be sensitive. No source hash, so owner attestation of identical input is required. GPU may be tested separately with the same codec/height/rate, recording actual backend and preset; GPU presets are not equivalent to software presets. Require independent size/quality checks before claiming matched speed. Do not conflate CI synthetic hardware refusal with physical GPU acceptance.

No default or version change. New export feature pending exact Windows CI.


## Paired owner evidence utility

Node.js 22+: `node docs/research/throughput-loop/scripts/owner-preview-compare.mjs --self-test`. To compare actual records, create a local JSON array of objects with `ordinary` and `preview` containing complete copied JSON objects, plus `sameLocalSource: true` and `playbackChecked: true` only after confirming both conditions. Run the same script with that JSON file as the sole argument. Require identical reported build, FFmpeg version, logical processor count, source metadata and continuous CPU settings within and across pairs. Reject inconsistent timings, missing fields, mixed groups and GPU paths. Report paired median/range, size symmetry, and fallback; at least three pairs for a descriptive screen. No content hash or independent quality proof, no release authorization. Code-mode executed the actual embedded comparison/self-test functions against five valid/screen controls and ten invalid controls; Node CLI wrapper not executed here. No user measurement collected.
