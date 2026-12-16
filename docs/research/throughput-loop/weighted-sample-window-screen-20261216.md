# Weighted representative-window screening — 2026-12-16

## Scope and protocol

Executed local Linux FFmpeg 7.1.5, cgroup CPU quota 4. Synthetic **silent** 320×180 CFR 24fps AVC fixtures, input libx264 veryfast CRF18, threads 4, g=24, keyint_min=24, sc_threshold=0, yuv420p. Three 12-second clips are cyclic permutations of gray4s, testsrc2 4s, and testsrc2+noise (alls=35, allf=t+u, all_seed=27) 4s. Fourth 24-second clip: gray2, noisy testsrc2 2, gray5, testsrc2 7, gray8 seconds. Generated sources only; not independent natural-media corpus.

Full encode libx264 veryfast CRF23/28, input decoder threads 2, encoder threads 4, no audio, yuv420p. Sample seek -ss before input and -t 1 or 3, same settings. FFprobe sums video packet bytes (not file size); estimate sample bytes scaled by represented duration. Strict decode of every output, packet counts 288 or 576 for full and 24 or 72 for samples, exit zero/empty stderr; source file SHA-256 unchanged. No exact frame-identity, timestamp comparison, audio or SSIM/VMAF claim. Timing measures encode invocation only (including process startup and mux); excludes source profile extraction, packet measurement and strict decode. Fixed execution order, single repetition per cell; noisy timings cannot establish comparative speed. No output publication via VANTA.

12s methods: one 3s sample at 4.5s; three 1s temporal samples at 1,5,9; or each 4s stratum's one-second bin closest to arithmetic mean source packet bytes (ties earliest), weighted by four. 24s rare-burst methods: three temporal samples at 4,12,20 (weight 8 each); sort 24 one-second bins by source packet bytes, three equal-count groups with nearest-median representative (weight 8); or split sorted profile at two largest log gaps, select nearest-median representative (ties earliest) and weight by group size. Sample estimates are not final container bytes.

## All 24 comparison cells

Each tuple is predicted video bytes / encode seconds. Full columns give measured video payload bytes / encode seconds. Time rounded to six decimals; calculations made from unrounded local measurements. Eight full encodes, 60 sample encodes, 68 output encodes total.

| Fixture | CRF | Full | Middle | Temporal strata | Temporal packet medoid |
|---|---:|---|---|---|---|
|flat-motion-texture|23|836173 / 1.508699|315464 / .314923|835660 / 1.029595|846664 / 1.165505|
|flat-motion-texture|28|303173 / 1.085105|212772 / .338360|305648 / 1.149871|317372 / .837685|
|texture-flat-motion|23|830393 / .610148|7108 / .534946|838244 / .843188|841540 / .842915|
|texture-flat-motion|28|300110 / 1.146299|7092 / .256233|311180 / .637905|318940 / .877064|
|motion-texture-flat|23|840709 / 1.303406|2188096 / .813406|834732 / .848322|846664 / .947824|
|motion-texture-flat|28|305069 / .946149|666364 / .648601|306736 / 1.037456|317372 / .576201|

| Rare-burst CRF | Full | Temporal | Equal packet rank | Weighted log gap |
|---|---|---|---|---|
|23|554095 / 1.026301|269536 / .744977|240432 / .908575|571507 / 1.265470|
|28|245792 / .847429|196520 / .664980|178240 / .777984|255063 / .737346|

Source files:

| Fixture | Bytes | SHA256 |
|---|---:|---|
|flat-motion-texture|2211610|2c71307e8d9468d701795af1de6cf500c5ba61f13921e9b1304fb484547ba938|
|texture-flat-motion|2205047|2cc9481b1a731ad29d2bb13bac6132bc1d995317dc77f95409df1e53cb09be0b|
|motion-texture-flat|2210783|5460d0ea440d0c80e9a6903d3724a22df3657bea306fb96bf0e50ae05a54bc53|
|rare-burst|1332047|41ddf50a9955a9eb66fffb96954bfa94db2b0f5cbd860c7a0cb4fa47920e275f|

12s medoid windows: [1,6,8], [1,4,10], [2,4,8] respectively. Rare profile bins: [1104,418,507955,506036,418,418,418,418,418,40769,42353,42757,48066,42233,41644,45592,418,418,418,418,418,418,418,418]. Equal rank reps [1,18,11]; log-gap reps and weights [(1,15),(10,7),(2,2)]. All durations in seconds.

## Interpretation

|12s approach|Mean absolute relative error|Maximum absolute relative error|Median sample/full encode wall-time ratio|
|---|---:|---:|---:|
|Middle|94.5951%|160.2679%|46.7942%|
|Temporal strata|1.1282%|3.6886%|87.1062%|
|Temporal packet medoid|3.0493%|6.2744%|76.8556%|

The aligned temporal strata benefit from deliberately scene-aligned fixture construction. Packet medoid is not better here. For rare-burst CRF23, temporal -51.36%, equal packet rank -56.61%, weighted log gap +3.14%; at CRF28 -20.05%, -27.48%, +3.77%. Log-gap is promising only as a hypothesis for rare groups; CRF23 sample encode alone cost 123.30% of full encode, CRF28 87.01%. No speed win. Group selection ignores codec/GOP biases, local motion and scene-cut cost; equal-duration input bins require validated coverage. Short samples include extra startup/intra-frame effects. Current production uses ABR planning and copied audio; CRF payload extrapolation is a separate research question. No claim about ABR target size, full visual quality or long-video accuracy.

## Implementation and next gate

066c22d adds research-only SampleWindowSelection.ByPacketLogGap. O(B log B), 1–21600 positive equal-duration bins, 1–8 representative windows, ties deterministic; integer-safe median, no empty groups, weight sum equals B. Constant profile uses one representative rather than repeated duplicates. C# tests replay rare case, uniform and long boundaries, invalid inputs and 512 deterministic cases. CI pending. No product caller.

Next: measure full-job sampling overhead on longer held-out media (including sparse motion, VFR and long GOP); account for probing, seek/preroll, independently validated sampled-frame coverage and audio/mux estimate. Compare a no-sample plan and simpler temporal selection. A sample route must abstain when expected cost or uncertainty outweighs user value. Current experiment gives no basis for automatically starting samples or changing compression defaults.
