# Fixed-rate frontier replay — 2026-12-14 KST

Exact source 7d04c87cabb467077713917531d622336a90b914, [Windows synthetic throughput run 49145250892](https://github.com/WhoSia/VANTA/actions/runs/49145250892), succeeded. Downloaded [artifact 16689313516](https://github.com/WhoSia/VANTA/actions/runs/49145250892/artifacts/16689313516); archive length 8403 bytes and independently computed SHA-256 `02ca204f15a7095e288e3ce0e153342018abfdf0d4f6be59417dcb86bc2e694a` agree with Actions metadata. Contains attempt.txt, results.jsonl, results.motion.jsonl. No new default, version or release.

FFmpeg 9.1 essentials, 4 logical processors, 4 requested encoder threads, fixed nominal 8 Mbps. Matched pairs require equal frame count, absolute byte delta <=5%, mean SSIM delta <=.001 and worst-second SSIM delta <=.005. No threshold changes after observing results. Time reduction = 1 - candidate wall time / reference wall time.

## Fixed-rate comparison

Three synthetic 1080p audio-bearing fixtures: motion 60fps 8s, mixed 30fps 12s, high-rate 120fps 4s. Two repetitions, 42 encodes, 36 comparisons against HEVC medium. All-pair median is descriptive even if pairs do not meet the matching criterion.

| Candidate | Matched | All-pair median reduction | Matched median reduction | Matched >=15% |
|---|---:|---:|---:|---:|
| H.264 fast | 2/6 | 48.45% | 49.73% | 2 |
| H.264 veryfast | 4/6 | 60.78% | 62.10% | 4 |
| H.264 superfast | 0/6 | 71.53% | — | 0 |
| HEVC fast | 0/6 | 14.63% | — | 0 |
| HEVC veryfast | 0/6 | 26.99% | — | 0 |
| HEVC superfast | 0/6 | 40.33% | — | 0 |

Zero of the 36 candidates were Pareto-no-worse under the recorded bytes, mean SSIM, worst-second SSIM and time criterion. H.264 veryfast has a promising matched subset, not a universal codec advantage. Keep explicit speed/size-quality tradeoff controls.

## Motion-search comparison

Three generated fixtures (motion, mixed, texture); 24 encodes, 24 paired comparisons. Baseline H.264 veryfast default motion search; other reference H.264 superfast. Both repetitions for each fixture retained.

| Reference | Candidate | Matched | All-pair median reduction | Matched median reduction | Matched >=15% |
|---|---|---:|---:|---:|---:|
| veryfast | diamond | 6/6 | 1.55% | 1.55% | 0 |
| veryfast | diamond + subme1 | 6/6 | 24.53% | 24.53% | 4 |
| superfast | diamond | 2/6 | -37.76% | -17.90% | 0 |
| superfast | diamond + subme1 | 2/6 | -4.75% | -4.66% | 0 |

The subme1 candidate is worth retaining in research, but the superfast comparison weakens the case for a special default. Prior public-media motion evidence and the synthetic-only scope prevent general promotion. Repeated observations share underlying fixtures. A real gain must include verification, output size and perceptual quality, and should survive the simplest native-preset competitor. No physical GPU or long natural-video claims.

## Next decision

Use the typed execution request to preserve the research boundary; do not add a user-visible motion-search switch based on this replay. The existing ProcessResourceTrace collects bounded direct-child CPU and memory observations in explicit research scope, not tree-wide resource caps or disk throughput. Extend that lane for resource-contention measurements and compare queue order only when observed timing supports it.
