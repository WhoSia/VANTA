# Probe bias vs bitrate: 3-window median vs full constant-quality encode, Linux libx264.
# Reuses measure.py helpers. Synthetic content, n=1 per cell. Not VANTA's Windows path.
import json, os, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from measure import run_measured, ffprobe_duration, encode_bits, probe_positions

SIZE = os.environ.get("RATE_SIZE", "1280x720")
CRFS = [int(c) for c in os.environ.get("RATE_CRF", "23,35,45").split(",")]
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "results-rate-%s.json" % SIZE)
SOURCES = {"flat": "color=c=gray:size=%s:rate=30" % SIZE,
           "gradients": "gradients=size=%s:rate=30" % SIZE,
           "testsrc": "testsrc2=size=%s:rate=30" % SIZE,
           "mandel": "mandelbrot=size=%s:rate=30" % SIZE}

def main():
    tmp = tempfile.mkdtemp(prefix="rate-")
    srcs = {}
    for kind, lavfi in SOURCES.items():
        path = os.path.join(tmp, kind + ".mkv")
        run_measured(["-f", "lavfi", "-i", lavfi, "-t", "30", "-c:v", "ffv1", path])
        srcs[kind] = path
    rows = []
    for crf in CRFS:
        for kind, src in srcs.items():
            dur = ffprobe_duration(src)
            full_bps, _ = encode_bits(src, crf=crf)
            samples = [encode_bits(src, start=round(s, 3), length=3, crf=crf)[0]
                       for s in probe_positions(dur)]
            med = sorted(samples)[1]
            rows.append({"crf": crf, "kind": kind, "full_kbps": round(full_bps / 1000, 2),
                         "median_ratio": round(med / full_bps, 3),
                         "spread": round(max(samples) / min(samples), 3)})
            print(json.dumps(rows[-1]), flush=True)
    with open(OUT, "w") as f:
        json.dump({"scope": "Linux libx264 medium, %s, 30 fps, 30 s, n=1" % SIZE, "rows": rows},
                  f, separators=(",", ":"))

if __name__ == "__main__":
    main()
