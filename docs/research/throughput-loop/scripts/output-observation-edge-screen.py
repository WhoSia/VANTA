"""Output-shaped selective observation integrity edge screen. Research only.

Checks, on generated edge-case outputs, whether the single FFmpeg strict AV
decode plus copied-audio framehash matches an independent FFprobe reference,
and how truncated or corrupted outputs are reported. No timing claim, no
production verifier, no Windows evidence.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
from fractions import Fraction

TOLERANCE = 0.00000051


def run(argv, check=True):
    p = subprocess.run(argv, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                       text=True, timeout=180)
    if check and (p.returncode != 0 or p.stderr.strip()):
        raise RuntimeError(f"command failed (rc={p.returncode}): {p.stderr.strip()[:400]}")
    return p


def sha(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def reference(path):
    frames_json = json.loads(run([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-show_frames",
        "-show_entries", "frame=best_effort_timestamp_time", "-of", "json",
        str(path)]).stdout)["frames"]
    frames = [float(f["best_effort_timestamp_time"]) for f in frames_json]
    packets_json = json.loads(run([
        "ffprobe", "-v", "error", "-select_streams", "a", "-show_packets",
        "-show_entries", "packet=stream_index,pts_time,data_hash",
        "-show_data_hash", "sha256", "-of", "json", str(path)]).stdout)["packets"]
    tracks = {}
    for p in packets_json:
        tracks.setdefault(int(p["stream_index"]), []).append(
            (float(p["pts_time"]), p["data_hash"].split(":")[1].lower()))
    ordered = [tracks[k] for k in sorted(tracks)]
    return frames, ordered


def parse_observation(text, audio_text):
    frames = []
    for line in text.splitlines():
        n, pts, tb = line.split()
        if int(n) != len(frames):
            raise ValueError("non-sequential frame record")
        frames.append(float(int(pts) * Fraction(tb)))
    bases, tracks = {}, {}
    algorithm = False
    for line in audio_text.splitlines():
        if line.startswith("#hash:"):
            if line != "#hash: SHA256":
                raise ValueError("unexpected framehash algorithm")
            algorithm = True
        elif line.startswith("#tb "):
            track, base = line[4:].split(":")
            bases[int(track)] = Fraction(base.strip())
        elif line and not line.startswith("#"):
            fields = [x.strip() for x in line.split(",")]
            idx = int(fields[0])
            if len(fields) < 6 or len(fields[5]) != 64:
                raise ValueError("malformed framehash row")
            tracks.setdefault(idx, []).append(
                (float(int(fields[2]) * bases[idx]), fields[5].lower()))
    if not algorithm:
        raise ValueError("missing framehash algorithm")
    return frames, [tracks[k] for k in sorted(tracks)]


def observe(path, scratch):
    """One FFmpeg process: strict full AV null decode plus copied audio framehash."""
    dest = Path(scratch) / "audio.framehash"
    dest.unlink(missing_ok=True)
    args = [
        "ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-copyts",
        "-threads", "4", "-i", str(path),
        "-map", "0:V:0", "-map", "0:a?", "-fps_mode", "passthrough",
        "-stats_enc_pre:v", "pipe:1", "-stats_enc_pre_fmt:v", "{n} {ptsi} {tbi}",
        "-f", "null", "-",
        "-map", "0:a", "-c:a", "copy", "-avoid_negative_ts", "disabled",
        "-f", "framehash", "-hash", "sha256", str(dest)]
    result = run(args, check=False)
    if result.returncode != 0:
        return None, result
    return parse_observation(result.stdout, dest.read_text()), result


def compare(ref, obs):
    ref_frames, ref_tracks = ref
    obs_frames, obs_tracks = obs
    frame_delta = max((abs(a - b) for a, b in zip(ref_frames, obs_frames)), default=0.0)
    frames_equal = len(ref_frames) == len(obs_frames) and frame_delta <= TOLERANCE
    track_count_equal = len(ref_tracks) == len(obs_tracks)
    audio_equal = track_count_equal
    hash_mismatches = 0
    audio_delta = 0.0
    for ref_track, obs_track in zip(ref_tracks, obs_tracks):
        if len(ref_track) != len(obs_track):
            audio_equal = False
            continue
        for (rp, rh), (op, oh) in zip(ref_track, obs_track):
            audio_delta = max(audio_delta, abs(rp - op))
            if rh != oh:
                hash_mismatches += 1
            if abs(rp - op) > TOLERANCE or rh != oh:
                audio_equal = False
    return {
        "frames_equal": frames_equal,
        "audio_equal": audio_equal and track_count_equal,
        "max_frame_delta_s": frame_delta,
        "max_audio_pts_delta_s": audio_delta,
        "hash_mismatches": hash_mismatches,
        "reference": [len(ref_frames), [len(t) for t in ref_tracks]],
        "observation": [len(obs_frames), [len(t) for t in obs_tracks]],
    }


def fixture(root, name):
    out = Path(root) / (name + ".mp4")
    ff = ["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n"]
    if name == "bframes":
        run(ff + ["-f", "lavfi", "-i", "testsrc2=s=320x180:r=30:d=3",
                  "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=3",
                  "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-profile:v", "high",
                  "-bf", "3", "-g", "15", "-crf", "20", "-pix_fmt", "yuv420p",
                  "-c:a", "aac", "-ac", "2", "-movflags", "+faststart", str(out)])
        return out, "H.264 High with B-frames (-bf 3), one AAC track, faststart"
    if name == "vfr_two_audio":
        run(ff + ["-f", "lavfi", "-i", "testsrc2=s=320x180:r=30:d=4",
                  "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=4",
                  "-itsoffset", "0.15", "-f", "lavfi",
                  "-i", "sine=frequency=880:sample_rate=48000:duration=3.85",
                  "-map", "0:v", "-map", "1:a", "-map", "2:a",
                  "-vf", r"select=not(mod(n\,2))+not(mod(n\,5))", "-fps_mode", "vfr",
                  "-c:v", "libx264", "-bf", "2", "-pix_fmt", "yuv420p",
                  "-c:a", "aac", "-movflags", "+faststart", str(out)])
        return out, "VFR selected frames, two AAC tracks with a delayed second track"
    if name == "delayed_audio":
        run(ff + ["-f", "lavfi", "-i", "testsrc2=s=320x180:r=24000/1001:d=3",
                  "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=44100:duration=3",
                  "-itsoffset", "0.35", "-f", "lavfi",
                  "-i", "sine=frequency=660:sample_rate=48000:duration=2.65",
                  "-map", "0:v", "-map", "1:a", "-map", "2:a",
                  "-c:v", "libx264", "-bf", "2", "-crf", "22", "-pix_fmt", "yuv420p",
                  "-c:a", "aac", "-movflags", "+faststart", str(out)])
        return out, "Fractional NTSC rate, two AAC tracks at 44.1/48 kHz with delayed start"
    if name == "negative_audio_pts":
        run(ff + ["-f", "lavfi", "-i", "testsrc2=s=320x180:r=30:d=2",
                  "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2",
                  "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-bf", "2", "-crf", "20",
                  "-pix_fmt", "yuv420p", "-c:a", "aac",
                  "-output_ts_offset", "-0.3", "-movflags", "+faststart", str(out)])
        return out, "Negative audio packet PTS from output offset and AAC priming"
    raise KeyError(name)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = {"ffmpeg": run(["ffmpeg", "-version"]).stdout.splitlines()[0],
              "logical_cpus": os.cpu_count(), "fixtures": [], "corruption": []}
    with tempfile.TemporaryDirectory(prefix="vanta-edge-") as temp:
        root = Path(temp)
        scratch = root / "scratch"
        scratch.mkdir()
        built = {}
        references = {}
        for name in ["bframes", "vfr_two_audio", "delayed_audio", "negative_audio_pts"]:
            path, description = fixture(root, name)
            before = sha(path)
            ref = reference(path)
            references[name] = ref
            obs, process = observe(path, scratch)
            entry = {"name": name, "description": description,
                     "bytes": path.stat().st_size, "sha256": before,
                     "reference_counts": {"frames": len(ref[0]),
                         "audio_packets": [len(t) for t in ref[1]],
                         "last_audio_hash": ref[1][-1][-1][1] if ref[1] and ref[1][-1] else None},
                     "exit_code": process.returncode}
            if obs is None:
                entry["observation_failed"] = process.stderr.strip()[:400]
            else:
                entry["compare"] = compare(ref, obs)
                entry["checksum_unchanged"] = sha(path) == before
            result["fixtures"].append(entry)
            built[name] = path
        # A trimmed stream copy starts video and audio at a shared non-zero offset.
        trimmed = root / "trimmed_copy.mp4"
        run(["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-copyts",
             "-ss", "0.5", "-i", str(built["bframes"]), "-map", "0", "-c", "copy",
             "-avoid_negative_ts", "disabled", "-movflags", "+faststart", str(trimmed)])
        before = sha(trimmed)
        ref = reference(trimmed)
        obs, process = observe(trimmed, scratch)
        entry = {"name": "trimmed_copy", "description":
                 "Copy-trimmed at 0.5 s: first video PTS 0.500, audio 0.426667",
                 "bytes": trimmed.stat().st_size, "sha256": before,
                 "reference_counts": {"frames": len(ref[0]),
                     "audio_packets": [len(t) for t in ref[1]],
                     "last_audio_hash": ref[1][-1][-1][1] if ref[1] and ref[1][-1] else None},
                 "exit_code": process.returncode}
        if obs is None:
            entry["observation_failed"] = process.stderr.strip()[:400]
        else:
            entry["compare"] = compare(ref, obs)
            entry["checksum_unchanged"] = sha(trimmed) == before
        result["fixtures"].append(entry)
        # Damage controls derived from one valid faststart output.
        base = built["bframes"]
        data = base.read_bytes()
        damages = {
            "truncated_tail_10pct": data[:len(data) - len(data) // 10],
            "truncated_tail_1pct": data[:len(data) - len(data) // 100],
            "truncated_tail_64bytes": data[:-64],
            "flipped_middle_byte": data[:len(data) // 2] +
                bytes([data[len(data) // 2] ^ 0x5A]) + data[len(data) // 2 + 1:],
        }
        for name, damaged_bytes in damages.items():
            path = root / (name + ".mp4")
            path.write_bytes(damaged_bytes)
            try:
                ref = reference(path)
                ref_error = None
            except Exception as error:  # noqa: BLE001 - recorded as evidence
                ref, ref_error = None, str(error)[:300]
            try:
                obs, process = observe(path, scratch)
                obs_error = None if obs is not None else process.stderr.strip()[:300]
            except Exception as error:  # noqa: BLE001 - recorded as evidence
                obs, process, obs_error = None, None, str(error)[:300]
            entry = {"name": name, "bytes": path.stat().st_size,
                     "reference_error": ref_error,
                     "observation_exit_code": None if process is None else process.returncode,
                     "observation_error": obs_error}
            if ref is not None:
                entry["reference_counts"] = {
                    "frames": len(ref[0]),
                    "audio_packets": [len(t) for t in ref[1]],
                    "last_audio_hash": ref[1][-1][-1][1] if ref[1] and ref[1][-1] else None}
                entry["reference_equals_intact_bframes"] = ref == references["bframes"]
            if ref is not None and obs is not None:
                entry["compare"] = compare(ref, obs)
            result["corruption"].append(entry)
            path.unlink()
    args.output.write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
