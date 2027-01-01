# Linux measurement: Full vs Fast verification. Uses /usr/bin/ffmpeg explicitly.
# CPU time = user+sys of the verifier process tree (getrusage children delta).
import json, os, resource, statistics, subprocess, sys, time
FF, FP = "/usr/bin/ffmpeg", "/usr/bin/ffprobe"
DLL = "/home/claude/vanta/tests/Vanta.Integration/bin/Release/net10.0/Vanta.Integration.dll"
WORK = "/tmp/vbench"
OUT = "/home/claude/vanta/docs/research/verify-fast/results-verify.json"
FIXTURES = [("720p", 1280, 720, 2000, 60), ("720p", 1280, 720, 2000, 300),
            ("1080p", 1920, 1080, 6000, 60), ("1080p", 1920, 1080, 6000, 300)]
os.makedirs(WORK, exist_ok=True)

def run(cmd):
    t = time.time(); r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode: raise SystemExit(f"FAILED {cmd[:3]}: {r.stderr[-400:]}")
    return time.time() - t

def usage_child():
    r = resource.getrusage(resource.RUSAGE_CHILDREN); return r.ru_utime + r.ru_stime

def fixture(label, w, h, kbps, secs):
    tag = f"{label}-{secs}s"; src = f"{WORK}/{tag}-src.mp4"; out = f"{WORK}/{tag}-out.mp4"
    if not os.path.exists(out):
        run([FF, "-v", "error", "-nostdin", "-n", "-f", "lavfi", "-i", f"testsrc2=s={w}x{h}:r=30:d={secs}",
             "-f", "lavfi", "-i", f"sine=f=440:r=48000:d={secs}", "-c:v", "libx264", "-preset", "ultrafast",
             "-crf", "23", "-g", "60", "-c:a", "aac", "-b:a", "128k", "-shortest", src])
        run([FF, "-v", "error", "-nostdin", "-n", "-i", src, "-c:v", "libx264", "-preset", "veryfast",
             "-b:v", f"{kbps}k", "-c:a", "copy", out])
    return src, out

results = []
for label, w, h, kbps, secs in FIXTURES:
    src, out = fixture(label, w, h, kbps, secs)
    for tier in ["Full", "Fast"]:
        reps = []
        for rep in range(3):
            before = usage_child(); t = time.time()
            r = subprocess.run(["dotnet", DLL, "--verify-bench", FF, FP, src, out, tier, "1"], capture_output=True, text=True)
            wall = time.time() - t; cpu = usage_child() - before
            if r.returncode: raise SystemExit(r.stderr[-600:])
            line = [l for l in r.stdout.splitlines() if l.startswith("VERIFY_BENCH")][-1]
            reps.append({"wall_s": round(wall, 3), "cpu_s": round(cpu, 3), "verify_s": float(line.split("seconds=")[1])})
        results.append({"fixture": f"{label} {secs}s", "tier": tier,
                        "wall_median_s": round(statistics.median(x["wall_s"] for x in reps), 3),
                        "cpu_median_s": round(statistics.median(x["cpu_s"] for x in reps), 3),
                        "verify_median_s": round(statistics.median(x["verify_s"] for x in reps), 3),
                        "reps": reps})
        print(json.dumps(results[-1]), flush=True)
    with open(OUT, "w") as f: json.dump({"scope": "Linux, libx264 veryfast, 2 cores, n=3 per cell", "rows": results}, f)
print("DONE", flush=True)
