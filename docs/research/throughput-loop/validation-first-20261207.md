# Validation-first decision checkpoint — 2026-12-07

Owner renewed authority to prioritize speed and UX, not version promotion or integrity relaxation. Reuse engineering rules; no linear weighted score. Subjective axes [0,1]: expected impact on owner latency (I), UX value (U), evidence supporting expected gain (E), integrity confidence (S), feasibility in available environment (F). High is favorable; not probabilities or measured gain. No pooled percentage. Hard gates precede ranking.

| Candidate | I | U | E | S | F | Decision |
|---|---:|---:|---:|---:|---:|---|
| Actual per-row frame observations | .20 | .95 | .85 | .96 | .95 | implemented fc4cbc5, pending CI; not speed claim |
| Physical GPU strict output decode | .95 | .70 | .25 | .45 | .35 | research only; actual device and corrupt-media parity needed |
| Source clock FFmpeg replacement | .45 | .15 | .15 | .65 | .90 | defer; concurrent local negative results |
| Reuse source clock captured during encode | .85 | .40 | .25 | .35 | .55 | defer production; independent decoder omission detection unresolved |
| Owner matched QSV and CPU validation measurements | .90 | .80 | .75 | .95 | .40 | high information value; physical device outside CI |
| Verification-phase ETA from observed history | .25 | .96 | .40 | .88 | .70 | investigate after count observation; no fabricated denominator or rate |
| UI dispatcher coalescing | .35 | .75 | .30 | .85 | .75 | measure before adding queue complexity |
| Further preset and motion search | .40 | .25 | .45 | .80 | .90 | lower priority than validation; no unproven default |

For hardware-decoder research: keep independent source clock, every output frame clock, strict full video/audio decode, audio packet/payload checks and final publication unchanged. Predeclare matched CPU reference vs exact GPU path, no hidden software fallback, same immutable outputs and input hashes, repeated alternating order, CFR/VFR/edit-list and damaged/truncated/short controls. Capture actual decoder/backend and reject unsupported devices; CPU-only CI can verify refusal and control logic, not physical throughput. Before any product promotion compare error detection and timing on physical device, not just synthetic decode success. Existing independent source reader remains. No version change.

One high-UX implementation and one local negative screen completed. Preserve existing Actions; do not push additional build-affecting changes solely to increase commit count.
