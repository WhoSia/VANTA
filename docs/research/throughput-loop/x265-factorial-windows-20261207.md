# Windows native x265 factorial — completed 2026-12-07 KST

Exact d233468c34a8144257dcfdaa24805a1e41d7734c, workflow 47704900246, job 146257074979. Prior 47703821524 failed before encode (HTTP503 acquisition). This retry succeeded. Raw 84 JSONL records (environment, sources, 40 attempts, 40 results, complete) extracted from job log, not downloaded archive. Evidence artifact 16010059255, 2048 bytes, Actions SHA256 98e84a94afd7d42b768f028477ea5111a0e2956868a5759f8f7743e1a11cdffc. FFmpeg/ffprobe 9.1 essentials, Python3.12.10, four logical CPUs. Two synthetic silent 720p 8s/192-frame fixtures, five rotated blocks each. All output clocks match, strict decode and clean diagnostics, source SHA unchanged, SSIM rows complete as enforced by script. Every output hash identical within each fixture across settings. Effective x265 settings not inspected, so this is not proof all knobs changed actual execution. Timer encode + output clock + strict output decode; excludes source reference, hashes, SSIM, app transaction/audio. Static fixture output larger than input; not a compression recommendation.

Paired reduction vs Auto in same fixture/block, positive faster:
| Fixture | Mode | Median % | Min % | Max % | Wins/5 | Output SHA equal |
|---|---|---:|---:|---:|---:|---|
| motion | pool | -7.181 | -14.339 | 2.182 | 1 | yes |
| motion | frames | 2.100 | -5.296 | 5.418 | 4 | yes |
| motion | both | -0.100 | -20.341 | 5.239 | 2 | yes |
| static | pool | 0.213 | -24.099 | 3.844 | 4 | yes |
| static | frames | -0.924 | -23.682 | 2.729 | 2 | yes |
| static | both | -0.408 | -0.932 | 3.317 | 2 | yes |

No candidate meets a robust >=15% median whole-job gate. Keep auto; do not infer a speed advantage from isolated Linux short tests. Negative results useful. Next evaluate resource allocation for one vs two simultaneous jobs, including real audio and verification contention, instead of deeper single-clip knob tuning. No default/version change.

## Product
0e95f25 adds explicit selected-source reanalysis for ready/failed/canceled/skipped rows. It preserves queue position, clears old source stamp and source-specific plan, re-discovers tools and reuses source admission, recomputes collision-safe output, never starts encoding. Completed rows excluded even direct call. New tests missing source, restore, changed source, old run snapshot preservation, no output creation. New CI pending; no visual owner claim.