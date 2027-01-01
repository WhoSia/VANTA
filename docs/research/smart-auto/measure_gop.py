# GOP-aligned split encode: baseline vs two keyframe-aligned halves encoded concurrently,
# joined with a stream copy. Checks frame count, durations and timestamp monotonicity.
# Linux libx264 + native aac, 60 s 1280x720 synthetic, n=2 timing repeats. Research only:
# not a product path; chunk concatenation stays behind the explicit experiment contract.
import json, os, subprocess, tempfile, time
FF, FP = "/usr/bin/ffmpeg", "/usr/bin/ffprobe"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "results-gop.json")
THREADS = os.cpu_count()

def ff(args):
    subprocess.run([FF, "-hide_banner", "-loglevel", "error", "-y", *args], check=True)

def ffp(path, extra):
    out = subprocess.run([FP, "-v", "error", *extra, "-of", "json", path],
                         capture_output=True, text=True, check=True).stdout
    return json.loads(out)

def keyframes(path):
    pk = ffp(path, ["-select_streams", "v:0", "-show_entries", "packet=pts_time,flags"])
    return [float(p["pts_time"]) for p in pk["packets"] if "K" in p["flags"] and "pts_time" in p]

def stream_facts(path):
    v = ffp(path, ["-select_streams", "v:0", "-count_packets",
                   "-show_entries", "stream=nb_read_packets,duration,start_time"])["streams"][0]
    a = ffp(path, ["-select_streams", "a:0", "-show_entries", "stream=duration,start_time"])["streams"][0]
    pts = ffp(path, ["-select_streams", "v:0", "-show_entries", "frame=pts_time"])
    times = [float(f["pts_time"]) for f in pts["frames"] if "pts_time" in f]
    mono = all(b > a_ for a_, b in zip(times, times[1:]))
    return {"frames": len(times), "video_s": float(v["duration"]), "audio_s": float(a["duration"]),
            "video_start": float(v["start_time"]), "audio_start": float(a["start_time"]),
            "pts_monotonic": mono, "bytes": os.path.getsize(path)}

def encode_cmd(src, out, start=None, dur=None, threads=1):
    args = []
    if start is not None:
        args += ["-ss", str(start)]
    args += ["-i", src]
    if dur is not None:
        args += ["-t", str(dur)]
    return args + ["-c:v", "libx264", "-preset", "medium", "-crf", "23", "-threads", str(threads),
                   "-c:a", "aac", "-b:a", "128k", out]

def main():
    tmp = tempfile.mkdtemp(prefix="gop-")
    src = os.path.join(tmp, "src.mp4")
    ff(["-f", "lavfi", "-i", "testsrc2=size=1280x720:rate=30", "-f", "lavfi", "-i",
        "sine=frequency=440:sample_rate=48000", "-t", "60", "-c:v", "libx264", "-preset", "veryfast",
        "-crf", "20", "-g", "60", "-keyint_min", "60", "-sc_threshold", "0", "-c:a", "aac",
        "-b:a", "128k", src])
    keys = keyframes(src)
    cut = min((k for k in keys if k > 0), key=lambda k: abs(k - 30.0))
    results = {"scope": "Linux libx264 medium crf23 + aac, 60 s 720p, n=2, cores=%d" % THREADS,
               "keyframes_s": keys, "cut_s": cut, "baseline": [], "split": []}
    for rep in range(2):
        base = os.path.join(tmp, f"base{rep}.mp4")
        t0 = time.monotonic()
        ff(encode_cmd(src, base, threads=THREADS))
        base_wall = time.monotonic() - t0
        a, b = os.path.join(tmp, f"a{rep}.mp4"), os.path.join(tmp, f"b{rep}.mp4")
        t0 = time.monotonic()
        p1 = subprocess.Popen([FF, "-hide_banner", "-loglevel", "error", "-y", *encode_cmd(src, a, 0, cut, 1)])
        p2 = subprocess.Popen([FF, "-hide_banner", "-loglevel", "error", "-y", *encode_cmd(src, b, cut, 60 - cut, 1)])
        p1.wait(); p2.wait()
        split_wall = time.monotonic() - t0
        lst = os.path.join(tmp, f"list{rep}.txt")
        with open(lst, "w") as f:
            f.write(f"file '{a}'\nfile '{b}'\n")
        joined = os.path.join(tmp, f"joined{rep}.mp4")
        ff(["-f", "concat", "-safe", "0", "-i", lst, "-c", "copy", joined])
        results["baseline"].append({"wall_s": round(base_wall, 2), **stream_facts(base)})
        results["split"].append({"wall_s": round(split_wall, 2), **stream_facts(joined)})
    with open(OUT, "w") as f:
        json.dump(results, f, separators=(",", ":"))
    print(json.dumps(results))

if __name__ == "__main__":
    main()
