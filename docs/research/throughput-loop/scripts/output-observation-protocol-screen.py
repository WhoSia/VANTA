"""Bounded output-observation spool and cancellation protocol screen. Research only.

Mirrors the research-only C# candidate: one FFmpeg strict AV null decode with
`-stats_enc_pre` video clock on stdout and copied-audio `framehash` SHA-256
written to a scratch spool that is streamed while FFmpeg still runs
(`-flush_packets 1`). A per-record cap, a total character cap and a record-count
cap are enforced incrementally; overflow or a malformed record fails closed.
Also exercises a mid-run cancellation cleanup and deterministic malformed-record
controls. Single Linux host, generated fixtures, no timing claim, no Windows or
production-verifier claim.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import hashlib
import json
import math
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import threading
import time
import tracemalloc

TOLERANCE = 0.00000051
MAX_RECORD_CHARS = 4096
MAX_CHARS = 8 * 1024 * 1024
MAX_RECORDS = 500_000


class SpoolError(ValueError):
    """A malformed or over-bound framehash spool record."""

    def __init__(self, code: str, detail: str = "") -> None:
        super().__init__(f"{code}: {detail}" if detail else code)
        self.code = code


@dataclass(frozen=True)
class SpoolLimits:
    """Bounds for one bounded observation spool."""

    max_record_chars: int = MAX_RECORD_CHARS
    max_chars: int = MAX_CHARS
    max_records: int = MAX_RECORDS


def run(argv: list[str]) -> subprocess.CompletedProcess[str]:
    """Run a short fixture command and require a clean zero exit with no stderr."""
    proc = subprocess.run(argv, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                          text=True, timeout=300)
    if proc.returncode != 0 or proc.stderr.strip():
        raise RuntimeError(f"command failed (rc={proc.returncode}): {proc.stderr.strip()[:400]}")
    return proc


def sha256_file(path: Path) -> str:
    """Return the lowercase hex SHA-256 of a file."""
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def parse_strict_frame(line: str, expected: int) -> float:
    """Parse one `{n} {ptsi} {tbi}` clock record; raise SpoolError on mismatch."""
    fields = line.split()
    if len(fields) != 3:
        raise SpoolError("FRAME_ROW", line[:60])
    try:
        ordinal, pts = int(fields[0]), int(fields[1])
        num_s, den_s = fields[2].split("/")
        num, den = int(num_s), int(den_s)
    except ValueError as exc:
        raise SpoolError("FRAME_ROW", f"{line[:60]} ({exc})") from exc
    if ordinal != expected or num <= 0 or den <= 0:
        raise SpoolError("FRAME_ROW", line[:60])
    seconds = pts * num / den
    if not math.isfinite(seconds):
        raise SpoolError("FRAME_PTS", line[:60])
    return seconds


class SpoolParser:
    """Incremental, bounded parser for FFmpeg copied-audio framehash text."""

    def __init__(self, track_count: int, max_record_chars: int = MAX_RECORD_CHARS,
                 max_chars: int = MAX_CHARS, max_records: int = MAX_RECORDS) -> None:
        self.track_count = track_count
        self.max_record_chars = max_record_chars
        self.max_chars = max_chars
        self.max_records = max_records
        self._line: list[str] = []
        self._line_len = 0
        self._bases: dict[int, tuple[int, int]] = {}
        self._counts: dict[int, int] = {}
        self._sha = False
        self.chars_seen = 0
        self.records = 0
        self.max_record_seen = 0
        self.tracks: list[list[tuple[float, str]]] = [[] for _ in range(track_count)]

    def feed(self, text: str) -> None:
        """Consume the next text chunk; a record may span chunks."""
        start = 0
        while start < len(text):
            newline = text.find("\n", start)
            if newline < 0:
                self._append(text[start:], False)
                return
            self._append(text[start:newline], True)
            self._complete()
            start = newline + 1

    def finish(self) -> None:
        """Require a record boundary and at least one record for every track."""
        if self._line_len:
            raise SpoolError("UNTERMINATED")
        complete = len(self._bases) == self.track_count and all(
            self._counts.get(track, 0) > 0 for track in range(self.track_count))
        if not self._sha or not complete:
            raise SpoolError("INCOMPLETE")

    def _append(self, segment: str, terminated: bool) -> None:
        self.chars_seen += len(segment) + (1 if terminated else 0)
        if self.chars_seen > self.max_chars:
            raise SpoolError("CHAR_LIMIT", str(self.chars_seen))
        if self._line_len + len(segment) > self.max_record_chars:
            raise SpoolError("RECORD_LIMIT", str(self._line_len + len(segment)))
        if segment:
            self._line.append(segment)
        self._line_len += len(segment)
        self.max_record_seen = max(self.max_record_seen, self._line_len)

    def _complete(self) -> None:
        row = "".join(self._line).rstrip("\r")
        self._line = []
        self._line_len = 0
        if not row:
            return
        if row.startswith("#hash:"):
            if self._sha or row != "#hash: SHA256":
                raise SpoolError("ALGORITHM", row[:60])
            self._sha = True
            return
        if row.startswith("#tb "):
            self._parse_timebase(row)
            return
        if row.startswith("#"):
            return
        self._parse_row(row)

    def _parse_timebase(self, row: str) -> None:
        pair = row[4:].split(":")
        ratio = pair[1].strip().split("/") if len(pair) == 2 else []
        try:
            track, num, den = int(pair[0]), int(ratio[0]), int(ratio[1])
        except (ValueError, IndexError) as exc:
            raise SpoolError("TIMEBASE", row[:60]) from exc
        if (len(ratio) != 2 or not 0 <= track < self.track_count or num <= 0 or den <= 0
                or track in self._bases):
            raise SpoolError("TIMEBASE", row[:60])
        self._bases[track] = (num, den)

    def _parse_row(self, row: str) -> None:
        fields = [x.strip() for x in row.split(",")]
        if not self._sha or len(fields) < 6:
            raise SpoolError("ROW", row[:60])
        try:
            track, pts, size = int(fields[0]), int(fields[2]), int(fields[4])
        except ValueError as exc:
            raise SpoolError("ROW", row[:60]) from exc
        payload = fields[5]
        if (track not in self._bases or size <= 0 or len(payload) != 64
                or any(ch not in "0123456789abcdefABCDEF" for ch in payload)):
            raise SpoolError("ROW", row[:60])
        num, den = self._bases[track]
        seconds = pts * num / den
        if not math.isfinite(seconds):
            raise SpoolError("ROW", row[:60])
        self.records += 1
        if self.records > self.max_records:
            raise SpoolError("RECORD_COUNT_LIMIT", str(self.records))
        self._counts[track] = self._counts.get(track, 0) + 1
        self.tracks[track].append((seconds, payload.lower()))


def reference(path: Path) -> tuple[list[float], list[list[tuple[float, str]]]]:
    """Independent ffprobe decoded-frame clock and audio packet reference."""
    frames_json = json.loads(run([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-show_frames",
        "-show_entries", "frame=best_effort_timestamp_time", "-of", "json",
        str(path)]).stdout)["frames"]
    frames = [float(f["best_effort_timestamp_time"]) for f in frames_json]
    packets_json = json.loads(run([
        "ffprobe", "-v", "error", "-select_streams", "a", "-show_packets",
        "-show_entries", "packet=stream_index,pts_time,data_hash",
        "-show_data_hash", "sha256", "-of", "json", str(path)]).stdout)["packets"]
    tracks: dict[int, list[tuple[float, str]]] = {}
    for packet in packets_json:
        pts, digest = packet.get("pts_time"), packet.get("data_hash")
        if pts is None or digest is None:
            continue
        tracks.setdefault(int(packet["stream_index"]), []).append(
            (float(pts), digest.split(":")[1].lower()))
    return frames, [tracks[k] for k in sorted(tracks)]


def selective_args(input_path: Path, audio_path: Path, paced: bool) -> list[str]:
    """Build the single-FFmpeg selective output-observation command."""
    args = ["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-copyts"]
    if paced:
        args.append("-re")
    args += ["-i", str(input_path), "-map", "0:V:0", "-map", "0:a?", "-fps_mode", "passthrough",
             "-stats_enc_pre:v", "pipe:1", "-stats_enc_pre_fmt:v", "{n} {ptsi} {tbi}",
             "-f", "null", "-",
             "-map", "0:a", "-c:a", "copy", "-avoid_negative_ts", "disabled",
             "-flush_packets", "1",
             "-f", "framehash", "-hash", "sha256", str(audio_path)]
    return args


def drain_spool(spool, parser: SpoolParser, running: bool) -> tuple[str | None, int]:
    """Read available spool bytes; return (error_code, live_chunk_count)."""
    live = 0
    while True:
        chunk = spool.read(8192)
        if not chunk:
            return None, live
        if running:
            live += 1
        try:
            parser.feed(chunk.decode("utf-8", "replace"))
        except SpoolError as exc:
            return exc.code, live


def kill_group(proc: subprocess.Popen) -> None:
    """Terminate the whole child process group like ProcessRunner's tree kill."""
    if proc.poll() is not None:
        return
    try:
        os.killpg(proc.pid, signal.SIGKILL)
    except ProcessLookupError:
        return


def group_alive(pgid: int) -> bool:
    """Return True while any process in the child process group still exists."""
    try:
        os.killpg(pgid, 0)
        return True
    except ProcessLookupError:
        return False
    except PermissionError:
        return True


def compare(reference_frames: list[float], reference_tracks: list[list[tuple[float, str]]],
            frames: list[float], parser: SpoolParser) -> dict:
    """Compare a streamed observation with the independent ffprobe reference."""
    frame_delta = max((abs(a - b) for a, b in zip(reference_frames, frames)), default=0.0)
    frames_equal = len(reference_frames) == len(frames) and frame_delta <= TOLERANCE
    track_count_equal = len(reference_tracks) == len(parser.tracks)
    mismatches = 0
    audio_delta = 0.0
    audio_equal = track_count_equal
    for ref_track, obs_track in zip(reference_tracks, parser.tracks):
        equal, delta, track_mismatch = compare_track(ref_track, obs_track)
        audio_delta = max(audio_delta, delta)
        mismatches += track_mismatch
        audio_equal = audio_equal and equal
    return {
        "frames_equal": frames_equal,
        "audio_equal": audio_equal,
        "max_frame_delta_s": frame_delta,
        "max_audio_pts_delta_s": audio_delta,
        "hash_mismatches": mismatches,
        "reference": [len(reference_frames), [len(t) for t in reference_tracks]],
        "observation": [len(frames), [len(t) for t in parser.tracks]],
    }


def compare_track(ref_track: list[tuple[float, str]],
                  obs_track: list[tuple[float, str]]) -> tuple[bool, float, int]:
    """Compare one audio track's packet timestamps and payload hashes."""
    if len(ref_track) != len(obs_track):
        return False, 0.0, abs(len(ref_track) - len(obs_track))
    delta = 0.0
    mismatches = 0
    for (ref_pts, ref_hash), (obs_pts, obs_hash) in zip(ref_track, obs_track):
        delta = max(delta, abs(ref_pts - obs_pts))
        if ref_hash != obs_hash:
            mismatches += 1
        if abs(ref_pts - obs_pts) > TOLERANCE or ref_hash != obs_hash:
            return False, delta, mismatches
    return True, delta, mismatches


def watch_spool(audio_path: Path, proc: subprocess.Popen, parser: SpoolParser,
                deadline: float | None) -> tuple[dict, object]:
    """Poll the growing spool until exit, a bound violation or the deadline."""
    stats: dict = {"polls": 0, "live_reads": 0, "max_spool_bytes": 0,
                   "aborted": None, "process_alive_at_abort": False}
    spool = None
    while True:
        stats["polls"] += 1
        if spool is None and audio_path.exists():
            spool = audio_path.open("rb", buffering=0)
        if spool is not None:
            running = proc.poll() is None
            code, live = drain_spool(spool, parser, running)
            stats["live_reads"] += live
            stats["max_spool_bytes"] = max(stats["max_spool_bytes"], spool.tell())
            if code:
                stats["aborted"] = code
                stats["process_alive_at_abort"] = running
        if stats["aborted"] or proc.poll() is not None:
            return stats, spool
        if deadline and time.perf_counter() >= deadline:
            stats["aborted"] = "CANCELLED"
            stats["process_alive_at_abort"] = True
            return stats, spool
        time.sleep(0.005)


def finish_spool(proc: subprocess.Popen, spool, parser: SpoolParser,
                 aborted: str | None) -> tuple[str | None, float | None]:
    """Cancel or wait for the producer, drain the tail and finish the parse."""
    if aborted == "CANCELLED" or (aborted and proc.poll() is None):
        started = time.perf_counter()
        kill_group(proc)
        proc.wait(timeout=10)
        return aborted, round((time.perf_counter() - started) * 1000, 1)
    proc.wait(timeout=120)
    if spool is not None and not aborted:
        code, _ = drain_spool(spool, parser, False)
        if code:
            aborted = code
    if not aborted:
        try:
            parser.finish()
        except SpoolError as exc:
            aborted = exc.code
    return aborted, None


class StdoutClockReader:
    """Background line reader for FFmpeg `-stats_enc_pre` video clock records."""

    def __init__(self, stream) -> None:
        self.frames: list[float] = []
        self.error: str | None = None
        self._thread = threading.Thread(target=self._run, args=(stream,), daemon=True)
        self._thread.start()

    def _run(self, stream) -> None:
        for raw in stream:
            line = raw.rstrip("\r\n")
            if not line:
                continue
            try:
                self.frames.append(parse_strict_frame(line, len(self.frames)))
            except SpoolError as exc:
                self.error = str(exc)
                return

    def join(self) -> None:
        """Wait for the stdout reader thread to finish draining."""
        self._thread.join(timeout=10)


def observe_streaming(input_path: Path, walk_dir: Path, track_count: int,
                      limits: SpoolLimits = SpoolLimits(), paced: bool = False,
                      cancel_after_s: float | None = None) -> tuple[dict, SpoolParser, list[float]]:
    """Run one selective observation while streaming the growing framehash spool."""
    audio_path = walk_dir / "audio.framehash"
    args = selective_args(input_path, audio_path, paced)
    proc = subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            text=True, start_new_session=True)
    clock = StdoutClockReader(proc.stdout)
    parser = SpoolParser(track_count, limits.max_record_chars, limits.max_chars, limits.max_records)
    tracemalloc.start()
    started = time.perf_counter()
    deadline = started + cancel_after_s if cancel_after_s else None
    stats, spool = watch_spool(audio_path, proc, parser, deadline)
    aborted, cancel_wait_ms = finish_spool(proc, spool, parser, stats["aborted"])
    if spool is not None:
        spool.close()
    _, peak_bytes = tracemalloc.get_traced_memory()
    tracemalloc.stop()
    elapsed_ms = round((time.perf_counter() - started) * 1000, 1)
    clock.join()
    stderr = proc.stderr.read() if proc.stderr else ""
    stats.update({
        "exit_code": proc.returncode,
        "aborted": aborted,
        "frames": len(clock.frames),
        "frame_error": clock.error,
        "records": parser.records,
        "chars_seen": parser.chars_seen,
        "max_record_chars_seen": parser.max_record_seen,
        "python_peak_bytes": peak_bytes,
        "elapsed_ms": elapsed_ms,
        "cancel_wait_ms": cancel_wait_ms,
        "stderr": stderr.strip()[:300],
    })
    return stats, parser, clock.frames


def make_fixture(root: Path, name: str, seconds: int = 20) -> Path:
    """Generate a synthetic 320x180 H.264 output with two AAC tracks."""
    out = root / name
    run(["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n",
         "-f", "lavfi", "-i", f"testsrc2=s=320x180:r=30:d={seconds}",
         "-f", "lavfi", "-i", f"sine=frequency=440:sample_rate=48000:duration={seconds}",
         "-itsoffset", "0.15", "-f", "lavfi", "-i",
         f"sine=frequency=880:sample_rate=48000:duration={seconds - 0.15}",
         "-map", "0:v", "-map", "1:a", "-map", "2:a",
         "-c:v", "libx264", "-preset", "ultrafast", "-crf", "24", "-pix_fmt", "yuv420p",
         "-c:a", "aac", "-b:a", "96k", "-movflags", "+faststart", str(out)])
    return out


def parse_spool_text(text: str, track_count: int, max_record_chars: int = MAX_RECORD_CHARS,
                     max_chars: int = MAX_CHARS,
                     max_records: int = MAX_RECORDS) -> tuple[SpoolParser, str | None]:
    """Feed complete text through the bounded parser; return (parser, error_code)."""
    parser = SpoolParser(track_count, max_record_chars, max_chars, max_records)
    try:
        parser.feed(text)
        parser.finish()
        return parser, None
    except SpoolError as exc:
        return parser, exc.code


def drop_track(text: str, track: int) -> str:
    """Remove data rows belonging to one audio track from framehash text."""
    kept = [row for row in text.splitlines()
            if row.startswith("#") or not row.strip() or row.split(",")[0].strip() != str(track)]
    return "\n".join(kept) + "\n"


def parser_controls(valid_text: str, track_count: int, total_records: int) -> list[dict]:
    """Deterministic malformed-record and bound controls for the spool parser."""
    valid_parser, valid_code = parse_spool_text(valid_text, track_count)
    cases = [
        ("wrong_algorithm", valid_text.replace("#hash: SHA256", "#hash: MD5"), {}, "ALGORITHM"),
        ("malformed_row", valid_text + "0, 0, 0, 0, 0, invalid\n", {}, "ROW"),
        ("oversized_unterminated_record", valid_text + "x" * 5000 + "\n", {}, "RECORD_LIMIT"),
        ("unterminated_tail", valid_text + "x", {}, "UNTERMINATED"),
        ("repeated_header", valid_text + valid_text, {}, "ALGORITHM"),
        ("char_limit", valid_text, {"max_chars": len(valid_text) - 1}, "CHAR_LIMIT"),
        ("record_count_limit", valid_text, {"max_records": max(1, total_records - 1)},
         "RECORD_COUNT_LIMIT"),
        ("record_length_cap", valid_text, {"max_record_chars": 32}, "RECORD_LIMIT"),
        ("missing_track", drop_track(valid_text, track_count - 1), {}, "INCOMPLETE"),
    ]
    results = [{"name": "valid_spool", "expected": None, "observed": valid_code,
                "rejected_as_expected": valid_code is None and valid_parser.records == total_records}]
    for name, text, options, expected in cases:
        _, code = parse_spool_text(text, track_count, **options)
        results.append({"name": name, "expected": expected, "observed": code,
                        "rejected_as_expected": code == expected})
    return results


def cancellation_control(input_path: Path, root: Path) -> dict:
    """Cancel a paced selective observation mid-run and check process/scratch cleanup."""
    cancel_dir = root / "cancel"
    cancel_dir.mkdir(exist_ok=True)
    audio_path = cancel_dir / "audio.framehash"
    before = sha256_file(input_path)
    if audio_path.exists():
        audio_path.unlink()
    args = selective_args(input_path, audio_path, paced=True)
    proc = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE,
                            text=True, start_new_session=True)
    time.sleep(0.15)
    spool_bytes = audio_path.stat().st_size if audio_path.exists() else 0
    started = time.perf_counter()
    kill_group(proc)
    proc.wait(timeout=10)
    wait_ms = round((time.perf_counter() - started) * 1000, 1)
    alive = group_alive(proc.pid)
    leftover = audio_path.exists()
    if leftover:
        audio_path.unlink()
    cancel_dir.rmdir()
    return {
        "cancel_after_s": 0.15,
        "spool_bytes_at_cancel": spool_bytes,
        "cancel_wait_ms": wait_ms,
        "exit_code": proc.returncode,
        "process_group_alive_after": alive,
        "scratch_leftover_before_cleanup": leftover,
        "scratch_removed": not audio_path.exists() and not cancel_dir.exists(),
        "source_sha_unchanged": before == sha256_file(input_path),
    }


def natural_derivative_control(derivative: Path, root: Path, fixture_id: str) -> dict:
    """Encode a VANTA-like output from a public normalized derivative and stream its observation."""
    out_dir = root / "natural"
    out_dir.mkdir()
    output = out_dir / "output.mp4"
    run(["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-i", str(derivative),
         "-map", "0:v:0", "-map", "0:a:0", "-c:v", "libx264", "-preset", "veryfast",
         "-b:v", "1000k", "-c:a", "copy", "-movflags", "+faststart", str(output)])
    before = sha256_file(output)
    ref_frames, ref_tracks = reference(output)
    stats, parser, frames = observe_streaming(output, out_dir, len(ref_tracks))
    stats["compare"] = compare(ref_frames, ref_tracks, frames, parser)
    stats["source_sha_unchanged"] = sha256_file(output) == before
    stats.update({
        "fixture_id": fixture_id,
        "provenance": ("previously observed public normalized derivative from tests/corpus; "
                       "not unseen natural footage and not an upstream original"),
        "derivative_sha256": sha256_file(derivative),
        "derivative_bytes": derivative.stat().st_size,
        "output_bytes": output.stat().st_size,
        "output_sha256": before,
        "output_recipe": "libx264 veryfast 1000k video, AAC copy, faststart; 7 s 1280x720 24fps",
    })
    return stats


def synthetic_controls(root: Path, result: dict) -> None:
    """Run the generated-fixture streaming, cap-abort, cancellation and parser controls."""
    fixture = make_fixture(root, "protocol.mp4")
    before = sha256_file(fixture)
    result["fixture"] = {
        "bytes": fixture.stat().st_size, "sha256": before, "seconds": 20,
        "description": "synthetic 320x180 30fps H.264 ultrafast + two AAC 96k tracks",
    }
    ref_frames, ref_tracks = reference(fixture)
    track_count = len(ref_tracks)
    result["reference"] = {"frames": len(ref_frames),
                           "audio_packets": [len(t) for t in ref_tracks]}
    stream_dir = root / "stream"
    stream_dir.mkdir()
    stats, stream_parser, frames = observe_streaming(fixture, stream_dir, track_count)
    stats["compare"] = compare(ref_frames, ref_tracks, frames, stream_parser)
    stats["source_sha_unchanged"] = sha256_file(fixture) == before
    result["streaming"] = stats
    valid_text = (stream_dir / "audio.framehash").read_text()
    result["spool_text_chars"] = len(valid_text)
    result["streaming"]["all_spool_text_chars"] = len(valid_text)
    result["streaming"]["bounded_line_buffer_ratio"] = round(
        stream_parser.max_record_seen / max(1, len(valid_text)), 4)
    cap_dir = root / "cap"
    cap_dir.mkdir()
    cap = 16000
    cap_stats, _, _ = observe_streaming(fixture, cap_dir, track_count, SpoolLimits(max_chars=cap),
                                        paced=True)
    cap_stats["cap_chars"] = cap
    cap_stats["source_sha_unchanged"] = sha256_file(fixture) == before
    result["cap_abort"] = cap_stats
    result["cancellation"] = cancellation_control(fixture, root)
    result["parser_controls"] = parser_controls(valid_text, track_count, stream_parser.records)


def main() -> int:
    """Run the spool protocol screen and write the JSON evidence file."""
    cli = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    cli.add_argument("output", type=Path)
    cli.add_argument("--natural", type=Path, default=None,
                     help="optional normalized public derivative for a natural-content output control")
    cli.add_argument("--natural-id", default="public-normalized-derivative")
    args = cli.parse_args()
    result: dict = {
        "ffmpeg": run(["ffmpeg", "-version"]).stdout.splitlines()[0],
        "logical_cpus": os.cpu_count(),
        "python": sys.version.split()[0],
        "notes": ("Linux single-host generated-fixture screen; mirrors the research-only "
                  "C# bounded spool candidate. No timing, Windows or production-verifier claim."),
    }
    with tempfile.TemporaryDirectory(prefix="vanta-spool-") as temp:
        root = Path(temp)
        synthetic_controls(root, result)
        if args.natural is not None:
            result["natural_derivative"] = natural_derivative_control(
                args.natural, root, args.natural_id)
    args.output.write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
