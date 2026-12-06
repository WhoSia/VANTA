import argparse
import hashlib
import json
import os
import pathlib
import re
import statistics
import subprocess
import sys
import tempfile
import time


def run(args, cwd=None, timeout=120):
    result = subprocess.run(args, cwd=cwd, stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, timeout=timeout, check=False)
    if result.returncode or result.stderr.strip():
        raise RuntimeError(f"{args[0]} exit={result.returncode}: "
                           + result.stderr.decode(errors="replace")[-3000:])
    return result.stdout


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def clock(path):
    raw = run(["ffprobe", "-v", "error", "-select_streams", "v:0",
               "-show_entries", "frame=best_effort_timestamp_time", "-of", "csv=p=0", str(path)])
    lines = [line.strip().strip(",") for line in raw.decode().splitlines()
             if line.strip().strip(",")]
    return [round(float(line) * 1_000_000) for line in lines]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=pathlib.Path, required=True)
    parser.add_argument("--quick", action="store_true")
    args = parser.parse_args()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    modes = {"auto": "", "pool": "pools=4", "frames": "frame-threads=4",
             "both": "pools=4:frame-threads=4"}
    size, duration, reps = ("640x360", 3, 2) if args.quick else ("1280x720", 8, 5)
    ff = ["ffmpeg", "-hide_banner", "-v", "error", "-xerror", "-nostdin", "-n"]
    quota = pathlib.Path("/sys/fs/cgroup/cpu.max")
    with args.output.open("x", encoding="utf-8") as log, tempfile.TemporaryDirectory(prefix="vanta-x265-") as tmp:
        root = pathlib.Path(tmp)
        def emit(row):
            log.write(json.dumps(row, sort_keys=True) + "\n")
            log.flush()
            print(json.dumps(row), flush=True)

        emit({"kind": "environment", "ffmpeg": run(["ffmpeg", "-version"]).decode().splitlines()[0],
              "ffprobe": run(["ffprobe", "-version"]).decode().splitlines()[0],
              "python": sys.version.split()[0], "cpu_count": os.cpu_count(),
              "cpu_quota": quota.read_text().strip() if quota.exists() else None,
              "size": size, "duration": duration, "reps": reps,
              "commit": os.environ.get("GITHUB_SHA"), "modes": modes})
        for fixture, pattern in [("motion", f"testsrc2=s={size}:r=24:d={duration}"),
                                 ("static", f"color=c=navy:s={size}:r=24:d={duration}")]:
            source = root / (fixture + ".mp4")
            run(ff + ["-f", "lavfi", "-i", pattern, "-c:v", "libx264", "-preset", "veryfast",
                      "-crf", "18", "-threads", "4", "-pix_fmt", "yuv420p", str(source)])
            reference, sha = clock(source), digest(source)
            if len(reference) != 24 * duration:
                raise RuntimeError("source count mismatch")
            emit({"kind": "source", "fixture": fixture, "bytes": source.stat().st_size,
                  "sha256": sha, "frames": len(reference)})
            for rep in range(reps):
                keys = list(modes)
                order = keys[rep % 4:] + keys[:rep % 4]
                # Preserve the executed quick screen order. Full screen uses a
                # four-block cyclic design plus a fifth reversed block.
                if (args.quick and rep % 2) or (not args.quick and rep == 4):
                    order.reverse()
                for mode in order:
                    output = root / f"{fixture}-{rep}-{mode}.mp4"
                    stats = root / "stats.txt"
                    stats.unlink(missing_ok=True)
                    emit({"kind": "attempt", "fixture": fixture, "rep": rep, "mode": mode})
                    start = time.perf_counter()
                    run(ff + ["-i", str(source), "-map", "0:v:0", "-an", "-c:v", "libx265",
                              "-preset", "fast", "-crf", "26", "-threads", "4", "-x265-params",
                              "log-level=error" + (":" + modes[mode] if modes[mode] else ""),
                              "-pix_fmt", "yuv420p", "-fps_mode", "passthrough", "-tag:v", "hvc1",
                              "-video_track_timescale", "90000", str(output)])
                    encode = time.perf_counter() - start
                    actual = clock(output)
                    run(ff + ["-i", str(output), "-map", "0:v:0", "-an", "-f", "null", "-"])
                    elapsed = time.perf_counter() - start
                    if actual != reference:
                        raise RuntimeError("clock mismatch")
                    run(ff + ["-i", str(source), "-i", str(output), "-filter_complex",
                              "[0:v][1:v]ssim=stats_file=stats.txt", "-an", "-f", "null", "-"], cwd=root)
                    values = [float(value) for value in re.findall(r"\bAll:([0-9.]+)", stats.read_text())]
                    if len(values) != len(reference) or digest(source) != sha:
                        raise RuntimeError("quality count or source hash mismatch")
                    emit({"kind": "result", "fixture": fixture, "rep": rep, "mode": mode,
                          "encode_s": encode, "verified_s": elapsed, "bytes": output.stat().st_size,
                          "mean_ssim": statistics.mean(values), "worst_ssim": min(values),
                          "frames": len(actual), "sha256": digest(output)})
                    output.unlink()
        emit({"kind": "complete", "results": 2 * reps * len(modes)})


if __name__ == "__main__":
    main()
