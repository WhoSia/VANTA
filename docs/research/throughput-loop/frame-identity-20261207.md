# Decoded frame identity and safe extraction — 2026-12-07 KST

Owner requests no unintended frame loss. Previous e22a1f0 Windows CI 47693018795 completed successfully. No version or release change. Lossy compression pixel changes are distinct from frame loss or extraction changes. Existing output validation, audio and timeline gates unchanged.

## Executed local screen

FFmpeg 7.1.5 Debian Linux, 4 CPU quota. Two silent 640x360 24fps 8s testsrc2 AVC inputs, x264 veryfast threads4 g48 keyint_min48 sc_threshold0, x264-params open-gop=0:bframes=3 and open-gop=1:bframes=3, yuv420p. Original 192 decoded frames each. Source file SHA256 closed 7a3a2d2a2f56352ef8f6e1106d9269bf6fc303dab86743df783744f5a2119dc4; open 237b606e39c0d89892481f03e4cae1557e74ec12eec8c7b76f4255a30463933b. Both unchanged after all lanes.

Three extraction paths, four 48-frame intervals: staged stream-copy segment at 2,4,6 seconds reset timestamps; early seek max(0,a/24-1) copyts then trim start max(0,(a-.5)/24),setpts=PTS-STARTPTS, frames:v 48; same trim but no input seek (decode from start). Independent full source framehash SHA256 reference. Each extract maps video only, -an -fps_mode passthrough -c:v rawvideo -threads:v 1 -f framehash -hash sha256 -. Strict -v error -xerror -nostdin. Compare ordered frame digests per interval, counts, exit, stderr. Single sequential pass each, times exclude fixture creation, source reference and stream-copy staging; NOT full encode/verification or a performance comparison.

| GOP | Mode | Counts | All four exact | All stderr clean | Wall s |
|---|---|---|---|---|---:|
| Closed | staged | 48,48,48,48 | yes | yes | .572346 |
| Closed | early seek | 48,48,48,48 | yes | yes | .618728 |
| Closed | from start | 48,48,48,48 | yes | yes | .632130 |
| Open | staged | 46,45,46,48 | no | no (3 chunks) | .566090 |
| Open | early seek | 48,48,48,48 | yes | no (2 chunks) | .596454 |
| Open | from start | 48,48,48,48 | yes | yes | .621670 |

Every child exit was zero. Open GOP early seek still logged mmco unref short failure on third/fourth intervals despite identical decoded hashes. Do not waive diagnostics. From-start is reference/control only, potentially quadratic repeated prefix decoding; not a proposed default. Future bounded earlier verified independent access or sequential single-decode dispatch must retain exact source reference and clean diagnostics. No audio, VFR, edit lists, full job or physical GPU evidence.

Second executed negative control: closed source vs staged chunks with raw yuv420p SHA256 framehash, digest = SHA256(concatenated fixed 32-byte frame digests). All three sequences 192 frames. Ordered [0,1,2,3] matches source (bc1dd5b0f5a162e64c6fd8eae46c9a499f3d25d2184e0fa4467717ea2922f192); swapped [1,0,2,3] rejected (46558207e95245be9b0e956ec2ca7876c8c08fbb69147fadc783ed234efeecdb); duplicated [0,0,2,3] rejected (5d1f9571450acf69ddd86d7c440cf4d2c5c52a2e46435d21e62bd6e75df62462).

## Code

5698272 adds ResearchFrameIdentity, research-only staged decoded identity guard: stream FFmpeg framehash records, fixed SHA256 format/dimensions/raw frame size, exact per-chunk count, ordered aggregate digest, clean diagnostics and exit, cancellation. Constant frame-count memory, 2–16 chunks, at most 2M frames. Explicit yuv420p normalization limits claim to decoded 8-bit 4:2:0 pixels; actual format admission, independent timestamp/audio checks, source lease and binding checked bytes to later encode still required for product. Not wired into ExperimentalSplit or any product path. Integration KeyframePartitionScreen adds closed GOP actual positive and same-count swapped/duplicate negatives, logs open GOP result without assuming all FFmpeg versions reproduce loss, pre-cancel. No local dotnet installed; new CI pending. Independent Python/FFmpeg evidence not C# execution. No automatic fallback or new output.

## Priorities (provisional LIRA-style, independent 0–1, high favorable)

| Candidate | Latency | UX | Evidence | Integrity | Feasible |
|---|---:|---:|---:|---:|---:|
| Ordered decoded identity gate | .10 | .65 | .95 | .97 | .90 |
| Safe from-start reference | .10 | .15 | .85 | .94 | .95 |
| One decoder bounded fan-out to encoders | .80 | .40 | .35 | .70 | .55 |
| Proven indexed random access | .80 | .30 | .45 | .65 | .65 |
| Verified resume manifest | .50 | .95 | .65 | .55 | .65 |
| Continuous + combined validation | .85 | .75 | .80 | .88 | .80 |

Hard gates first; no weighted sum or speed claim. Keep current continuous route. Next investigate a single source decode with bounded backpressure and per-chunk encoder input identity, exact timing and audio; do not hold raw whole videos in memory.