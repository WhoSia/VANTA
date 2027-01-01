# Linux/libx264 measurement harness for SmartResourcePlanner and ThreePointProbe
# hypotheses. Not VANTA's Windows encoder path; results are labeled as such.
import json, os, subprocess, sys, time, tempfile

FF = "/usr/bin/ffmpeg"  # real FFmpeg; /usr/local/bin/ffmpeg is a wrapper that rewrites x264 settings
FP = "/usr/bin/ffprobe"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "results-linux.json")

def run_measured(args):
    """Run ffmpeg, return (wall_seconds, peak_rss_bytes, returncode)."""
    t0 = time.monotonic()
    p = subprocess.Popen([FF, "-hide_banner", "-loglevel", "error", "-y", *args])
    _, status, usage = os.wait4(p.pid, 0)
    wall = time.monotonic() - t0
    return wall, usage.ru_maxrss * 1024, os.waitstatus_to_exitcode(status)

def ffprobe_duration(path):
    out = subprocess.run([FP, "-v", "error", "-show_entries", "format=duration",
                          "-of", "csv=p=0", path], capture_output=True, text=True, check=True)
    return float(out.stdout.strip())

def make_source(tmp, kind, seconds=30, size="1280x720"):
    """Lossless source so sample windows are re-encoded identically from the same pixels."""
    src = os.path.join(tmp, f"{kind}.mkv")
    lavfi = {"flat": "color=c=gray:size=" + size + ":rate=30", "testsrc": "testsrc2=size=" + size + ":rate=30",
             "mandel": "mandelbrot=size=" + size + ":rate=30"}[kind]
    run_measured(["-f", "lavfi", "-i", lavfi, "-t", str(seconds), "-c:v", "ffv1", src])
    return src

def encode_bits(src, start=None, length=None, crf=23):
    """Encode (optionally a window) at constant quality; return output bits per second."""
    out = src + f".{start}.{length}.mp4"
    args = []
    if start is not None:
        args += ["-ss", str(start), "-t", str(length)]
    args += ["-i", src, "-c:v", "libx264", "-preset", "medium", "-crf", str(crf),
             "-pix_fmt", "yuv420p", "-an", out]
    wall, rss, rc = run_measured(args)
    if rc != 0:
        raise RuntimeError("encode failed")
    dur = ffprobe_duration(out)
    return os.path.getsize(out) * 8 / dur, wall

def probe_positions(duration, sample=3.0):
    # 10% / 45% / 80% starts, clamped so each window stays inside the file.
    return [min(max(0.0, f * duration), duration - sample) for f in (0.10, 0.45, 0.80)]

def main():
    results = {"scope": "Linux " + subprocess.run([FF, "-version"], capture_output=True,
                text=True).stdout.splitlines()[0], "cores": os.cpu_count(),
               "memory": [], "probe": []}
    # 1) peak RSS vs resolution, libx264 medium, 3 s clip, 1 thread and all threads
    tmp = tempfile.mkdtemp(prefix="smartauto-")
    for size in ["1280x720", "1920x1080", "3840x2160"]:
        src = os.path.join(tmp, f"mem-{size}.mkv")
        run_measured(["-f", "lavfi", "-i", f"testsrc2=size={size}:rate=30", "-t", "3", "-c:v", "ffv1", src])
        for threads in [1, os.cpu_count()]:
            wall, rss, rc = run_measured(["-i", src, "-c:v", "libx264", "-preset", "medium",
                "-crf", "23", "-threads", str(threads), "-an", src + f".{threads}.mp4"])
            results["memory"].append({"size": size, "threads": threads, "wall_s": round(wall, 3),
                "peak_rss_mb": round(rss / 2**20, 1), "rc": rc})
    # 2) does a 3-point 3 s probe predict the full-file bitrate at constant quality?
    for kind in ["flat", "testsrc", "mandel"]:
        src = make_source(tmp, kind)
        dur = ffprobe_duration(src)
        full_bps, full_wall = encode_bits(src)
        samples, probe_wall = [], 0.0
        for s in probe_positions(dur):
            bps, w = encode_bits(src, start=round(s, 3), length=3)
            samples.append(bps); probe_wall += w
        results["probe"].append({"kind": kind, "duration_s": dur, "full_bps": round(full_bps),
            "full_wall_s": round(full_wall, 3), "sample_bps": [round(x) for x in samples],
            "probe_wall_s": round(probe_wall, 3),
            "median_ratio_vs_full": round(sorted(samples)[1] / full_bps, 3),
            "spread_max_over_min": round(max(samples) / min(samples), 3)})
    # 3) two 1-thread jobs vs one job with all threads, same 1080p 3 s input (throughput test)
    src = os.path.join(tmp, "conc-1080p.mkv")
    run_measured(["-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=30", "-t", "3", "-c:v", "ffv1", src])
    def timed_parallel(n_jobs, threads):
        procs = [subprocess.Popen([FF, "-hide_banner", "-loglevel", "error", "-y", "-i", src,
                  "-c:v", "libx264", "-preset", "medium", "-crf", "23", "-threads", str(threads),
                  "-an", src + f".c{n_jobs}.{i}.mp4"]) for i in range(n_jobs)]
        t0 = time.monotonic()
        for p_ in procs:
            p_.wait()
        return time.monotonic() - t0
    results["concurrency"] = []
    for n_jobs, threads in [(1, 2), (2, 1), (1, 1)]:
        wall = timed_parallel(n_jobs, threads)
        results["concurrency"].append({"jobs": n_jobs, "threads_each": threads,
            "wall_s": round(wall, 3), "clips_per_s": round(n_jobs / wall, 3)})
    with open(OUT, "w") as f:
        json.dump(results, f, separators=(",", ":"))
    print(json.dumps(results))

if __name__ == "__main__":
    main()
