# Output decoder thread screen — 2026-12-07 KST

VANTA 5 owner reconfirmed GPU encoding speed is satisfactory; verification is the bottleneck. Exact inspected source 53fcd920b0040cb3c840f8d660d9dabfbc2c5779. OutputVerifier uses PacketTimeline.VideoOriginAsync / CompareAsync: independent source ffprobe and strict output FFmpeg concurrently, then audio packet comparison for interleaved route. No production change.

## Local executed screen

FFmpeg 7.1.5 Debian Linux, cgroup quota 400000/100000 (4 CPU equivalents). Synthetic 1920x1080 AVC 30000/1001, approximately 6s, AAC mono 48kHz, CFR and VFR (drop n mod 5 == 2), fixed HEVC ABR 4 Mbps outputs with copied AAC. Four cyclically rotated blocks per fixture, auto/1/2/4 output video decoder threads; source ffprobe unchanged. 32 trials, each four subprocesses. Concurrent source clock and strict output decoder, then concurrent audio packet reads. Materialized Python process proxy, not the streaming C# implementation; single audio track, no metadata/publish or hardware encode overlap. All compared clocks at six decimals exactly equal independently read ffprobe references, relative timestamp tolerance 2ms, packet payload hashes/relative timestamps equal, ordinal/count checks, clean stderr and exit success, input/output SHA unchanged after every trial; no corrupt media controls. Timings exclude fingerprint and independent oracle, include launch/Python parsing. Full decode includes audio. Retain automatic decoder threads; no promotion. Tool returned a timeout after printing completed results; persisted JSON was subsequently read, 32/32 complete rows exact. No Windows or physical GPU evidence.

Source argv: ffprobe -v error -select_streams v:0 -show_frames -show_entries frame=best_effort_timestamp_time -of compact=p=0:nk=0 INPUT
Output argv: ffmpeg -v error -xerror -nostdin -copyts [-threads:v N] -i OUTPUT -map 0:V:0 -map 0:a? -fps_mode passthrough -stats_enc_pre:v pipe:1 -stats_enc_pre_fmt:v "{n} {ptsi} {tbi}" -f null -
Audio argv (each input): ffprobe -v error -select_streams a -show_packets -show_entries packet=stream_index,pts_time,data_hash -show_data_hash sha256 -of compact=p=1:nk=0 FILE

Fixture generation:
- ffmpeg -f lavfi -i testsrc2=size=1920x1080:rate=30000/1001:duration=6 -f lavfi -i sine=frequency=880:sample_rate=48000:duration=6 -c:v libx264 -threads:v 4 -preset veryfast -crf 20 -c:a aac -shortest cfr.mp4
- ffmpeg -i cfr.mp4 -vf 'select=not(eq(mod(n\,5)\,2))' -fps_mode vfr -c:v libx264 -threads:v 4 -preset veryfast -crf 20 -c:a copy vfr.mp4
- ffmpeg -i INPUT [-fps_mode passthrough for VFR] -c:v libx265 -preset veryfast -x265-params pools=4:frame-threads=2:log-level=error -b:v 4M -c:a copy OUTPUT

| File | Bytes | SHA-256 |
|---|---:|---|
| cfr.mp4 | 5418064 | b24951471cac0fe24197a2a236e896e2fa9ac5c686000daaa775b2537029a844 |
| cfr_out.mp4 | 3101500 | f3f0241c43af1c82ec3c49b65947fdeee826b44593fcc405880550416b5a8b8a |
| vfr.mp4 | 4143137 | 07ab68c074f2f768ef58221860e0eae580995964055427b258e946b13670600f |
| vfr_out.mp4 | 2483420 | 389bc79d6373533dc1454c141605a03ee73c467b0bc014f9a7ce74a457b9d034 |

Paired total validation proxy reduction 100*(1-candidate/auto), median and range, percent:

| Fixture | Threads | Median | Min | Max |
|---|---:|---:|---:|---:|
| CFR | 1 | -28.7094 | -37.4804 | -13.0247 |
| CFR | 2 | 0.9537 | -4.7650 | 7.0106 |
| CFR | 4 | 0.7365 | -1.1088 | 10.0455 |
| VFR | 1 | -21.4434 | -32.5124 | -9.9236 |
| VFR | 2 | -4.1287 | -29.1141 | 4.0880 |
| VFR | 4 | 3.5773 | 2.1745 | 10.5902 |

All raw trial rows, rounded to 6 decimals in seconds; 0=automatic. All exact.

```csv
fixture,block,threads,video_seconds,audio_seconds,total_seconds,frames,audio_packets
cfr,0,0,0.925394,0.102397,1.027791,179,283
cfr,0,1,1.185821,0.083499,1.269320,179,283
cfr,0,2,0.902900,0.073465,0.976365,179,283
cfr,0,4,0.947067,0.070297,1.017365,179,283
cfr,1,1,1.164721,0.073671,1.238393,179,283
cfr,1,2,0.895991,0.072806,0.968797,179,283
cfr,1,4,0.845318,0.075176,0.920494,179,283
cfr,1,0,0.852231,0.072502,0.924733,179,283
cfr,2,2,0.875867,0.074425,0.950292,179,283
cfr,2,4,0.849181,0.070096,0.919277,179,283
cfr,2,0,0.946308,0.075628,1.021936,179,283
cfr,2,1,1.063859,0.091181,1.155040,179,283
cfr,3,4,0.937980,0.076474,1.014454,179,283
cfr,3,0,0.925922,0.077406,1.003329,179,283
cfr,3,1,1.306119,0.073262,1.379380,179,283
cfr,3,2,0.934600,0.099794,1.034394,179,283
vfr,0,0,0.720859,0.107119,0.827978,143,283
vfr,0,1,0.835859,0.074284,0.910143,143,283
vfr,0,2,0.772874,0.070036,0.842910,143,283
vfr,0,4,0.636932,0.103361,0.740293,143,283
vfr,1,1,0.857826,0.070034,0.927860,143,283
vfr,1,2,0.714604,0.071931,0.786536,143,283
vfr,1,4,0.651446,0.071213,0.722658,143,283
vfr,1,0,0.664505,0.074345,0.738850,143,283
vfr,2,2,0.665031,0.095152,0.760182,143,283
vfr,2,4,0.679133,0.074114,0.753247,143,283
vfr,2,0,0.713055,0.079528,0.792583,143,283
vfr,2,1,0.858089,0.071653,0.929741,143,283
vfr,3,4,0.664743,0.067248,0.731991,143,283
vfr,3,0,0.677958,0.070305,0.748262,143,283
vfr,3,1,0.910820,0.080720,0.991540,143,283
vfr,3,2,0.869327,0.096785,0.966112,143,283
```

## Next decision

Do not force a decoder thread cap or expose a new option. Prioritize physical hardware strict decoder parity (independent source oracle, error-detection negative controls, actual device/no fallback), and independent source-clock capture overlapped with GPU encode using existing bounded snapshot and exact identity checks, not reuse of encoder output timestamps as an oracle. Compare whole-job latency including capture, admission, hashing and resource contention. Avoid unbounded source snapshots; no weaker checks or version change.

fc4cbc5 exact Windows 47680509943, stage 47680509836, encoder throughput 47680509883 observed completed/success. No independent package extraction or physical GPU acceptance.
