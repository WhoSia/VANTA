"""Streaming two-stream comparison screen for selective output observation. Research only.

The 2026-12-26 spool screen ended with one open statement: retaining per-track
packet records for comparison is still linear in packet count, so a production
consumer must compare streamed records against a concurrently streamed
reference instead of keeping both lists. This screen pre-registers and runs
that comparison shape.

Protocol (written 2026-12-29 KST, before execution):

* Sides. Output side: one FFmpeg strict AV null decode of the observed file
  with `-stats_enc_pre` video clock on stdout and copied-audio `framehash`
  SHA-256 appended to a scratch spool (`-flush_packets 1`), read incrementally
  under the existing per-record (4096 chars), total-character (8 Mi char) and
  record-count (500,000) caps. Reference side: one `ffprobe` packet listing of
  the same file (`packet=stream_index,pts_time,data_hash`, `-show_data_hash
  sha256`, `-of compact=p=1:nk=0`) read line by line from its stdout pipe under
  a 4096-char line cap. Neither side is retained as a full list.
* Comparison. Per audio track, records are compared in arrival order: payload
  SHA-256 equal exactly and |output - reference| PTS <= 0.00000051 s (the
  existing verification tolerance). Unmatched records wait in a per-track
  pending deque; the reference reader is back-pressured so pending stays under
  4 per track and 8 in total. If a side waits on a full window for more than
  10 s the run fails closed (WINDOW_TIMEOUT). At end of both streams, any
  pending record is a count mismatch. Any violation kills both process groups.
* Pre-registered criteria.
  P1 Verdict and counts: on a 20 s and an 80 s generated fixture (same recipe,
  4x duration), the streaming comparator accepts with 0 hash mismatches, 0
  count differences and the same per-track counts and maximum PTS delta
  (exactly equal float) as the full-list oracle built from the same spool text
  and an independent non-streaming `ffprobe -of json` reference.
  P2 Bounded state: on both fixtures the maximum pending depth per track is at
  most 4 and in total at most 8; the Python traced-memory peak of the 80 s run
  (4x packets) is below 1.5x the 20 s peak plus 64 KiB, while the record count
  ratio is at least 2.5x.
  P3 Controls: every deterministic control (valid, first/middle/last hash
  change, dropped record, extra record, tolerance inside 0.4 us, tolerance
  outside 0.6 us, reordered records, window overflow, out-of-range track,
  empty track at finish, protocol errors) returns its expected code, and a
  live run with one reference hash flipped mid-stream fails with MISMATCH.
  P4 Integrity: the observed file SHA-256 is unchanged after every live run
  and both child processes exit 0 with empty stderr.
* Limits. One Linux host, generated fixtures plus an optional public
  derivative; no Windows, natural-media, timing or production-verifier claim,
  and no promotion. The comparator mirrors a research candidate only.
"""
from __future__ import annotations

import argparse
from collections import deque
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
MAX_PENDING_PER_TRACK = 4
MAX_PENDING_TOTAL = 8
WINDOW_WAIT_S = 10.0
REFERENCE_FIELDS = "packet=stream_index,pts_time,data_hash"
HEX = frozenset("0123456789abcdefABCDEF")


class StreamError(ValueError):
    """A malformed, over-bound or mismatching stream record."""

    def __init__(self, code: str, detail: str = "") -> None:
        super().__init__(f"{code}: {detail}" if detail else code)
        self.code = code


class SpoolParser:
    """Incremental bounded parser for copied-audio framehash text; keeps no rows."""

    def __init__(self, track_count: int, on_record, *, max_record_chars: int = MAX_RECORD_CHARS,
                 max_chars: int = MAX_CHARS, max_records: int = MAX_RECORDS) -> None:
        self.track_count = track_count
        self.on_record = on_record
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
            raise StreamError("UNTERMINATED")
        complete = len(self._bases) == self.track_count and all(
            self._counts.get(track, 0) > 0 for track in range(self.track_count))
        if not self._sha or not complete:
            raise StreamError("INCOMPLETE")

    def _append(self, segment: str, terminated: bool) -> None:
        self.chars_seen += len(segment) + (1 if terminated else 0)
        if self.chars_seen > self.max_chars:
            raise StreamError("CHAR_LIMIT", str(self.chars_seen))
        if self._line_len + len(segment) > self.max_record_chars:
            raise StreamError("RECORD_LIMIT", str(self._line_len + len(segment)))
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
                raise StreamError("ALGORITHM", row[:60])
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
            raise StreamError("TIMEBASE", row[:60]) from exc
        if (len(ratio) != 2 or not 0 <= track < self.track_count or num <= 0 or den <= 0
                or track in self._bases):
            raise StreamError("TIMEBASE", row[:60])
        self._bases[track] = (num, den)

    def _parse_row(self, row: str) -> None:
        fields = [x.strip() for x in row.split(",")]
        if not self._sha or len(fields) < 6:
            raise StreamError("ROW", row[:60])
        try:
            track, pts, size = int(fields[0]), int(fields[2]), int(fields[4])
        except ValueError as exc:
            raise StreamError("ROW", row[:60]) from exc
        payload = fields[5]
        if (track not in self._bases or size <= 0 or len(payload) != 64
                or any(ch not in HEX for ch in payload)):
            raise StreamError("ROW", row[:60])
        num, den = self._bases[track]
        seconds = pts * num / den
        if not math.isfinite(seconds):
            raise StreamError("ROW", row[:60])
        self.records += 1
        if self.records > self.max_records:
            raise StreamError("RECORD_COUNT_LIMIT", str(self.records))
        self._counts[track] = self._counts.get(track, 0) + 1
        self.on_record(track, seconds, payload.lower())


class ReferenceParser:
    """Line parser for streamed ffprobe `compact` packet records."""

    def __init__(self, audio_indices: list[int], on_record, *,
                 max_record_chars: int = MAX_RECORD_CHARS, max_records: int = MAX_RECORDS) -> None:
        self.track_of = {stream: track for track, stream in enumerate(audio_indices)}
        self.on_record = on_record
        self.max_record_chars = max_record_chars
        self.max_records = max_records
        self.records = 0
        self.skipped = 0
        self.max_record_seen = 0
        self.tracks_seen: set[int] = set()

    def feed_line(self, raw: str) -> None:
        """Parse one compact ffprobe line; raise StreamError on malformed input."""
        line = raw.rstrip("\r\n")
        if not line.strip():
            return
        self.max_record_seen = max(self.max_record_seen, len(line))
        if len(line) > self.max_record_chars:
            raise StreamError("REF_RECORD_LIMIT", str(len(line)))
        if not line.startswith("packet|"):
            raise StreamError("REF_ROW", line[:60])
        fields: dict[str, str] = {}
        for part in line.split("|")[1:]:
            key, sep, value = part.partition("=")
            if not sep:
                raise StreamError("REF_ROW", line[:60])
            if "/" in key:
                continue
            fields.setdefault(key, value)
        pts_text, digest = fields.get("pts_time"), fields.get("data_hash")
        if pts_text is None or digest is None:
            self.skipped += 1
            return
        if not digest.startswith("SHA256:") or len(digest) != 71 or any(
                ch not in HEX for ch in digest[7:]):
            raise StreamError("REF_HASH", line[:60])
        try:
            stream = int(fields["stream_index"])
            seconds = float(pts_text)
        except (KeyError, ValueError) as exc:
            raise StreamError("REF_ROW", line[:60]) from exc
        if stream not in self.track_of or not math.isfinite(seconds):
            raise StreamError("REF_TRACK", line[:60])
        self.records += 1
        if self.records > self.max_records:
            raise StreamError("REF_COUNT_LIMIT", str(self.records))
        track = self.track_of[stream]
        self.tracks_seen.add(track)
        self.on_record(track, seconds, digest[7:].lower())

    def finish(self) -> None:
        """Require at least one record per audio track."""
        if len(self.tracks_seen) != len(self.track_of):
            raise StreamError("REF_INCOMPLETE")


@dataclass
class CompareSummary:
    matched: int
    matched_by_track: list[int]
    max_delta_s: float
    hash_mismatches: int
    max_pending_track: int
    max_pending_total: int


class StreamingComparator:
    """Bounded in-order comparison of two record streams with back-pressure."""

    def __init__(self, track_count: int, *, tolerance: float = TOLERANCE,
                 max_pending_per_track: int = MAX_PENDING_PER_TRACK,
                 max_pending_total: int = MAX_PENDING_TOTAL,
                 window_wait_s: float = WINDOW_WAIT_S) -> None:
        if track_count < 1:
            raise ValueError("track_count")
        self.track_count = track_count
        self.tolerance = tolerance
        self.max_pending_per_track = max_pending_per_track
        self.max_pending_total = max_pending_total
        self.window_wait_s = window_wait_s
        self._pending = [{"output": deque(), "reference": deque()} for _ in range(track_count)]
        self._pending_total = 0
        self._cond = threading.Condition()
        self._closed = False
        self.matched = 0
        self.matched_by_track = [0] * track_count
        self.max_delta = 0.0
        self.hash_mismatches = 0
        self.peak_pending_track = 0
        self.peak_pending_total = 0

    def feed(self, side: str, track: int, seconds: float, sha: str) -> None:
        """Add one record; block while the track window is full, then drain."""
        if side not in ("output", "reference"):
            raise ValueError("side")
        if not 0 <= track < self.track_count:
            raise StreamError("TRACK_RANGE", str(track))
        deadline = time.monotonic() + self.window_wait_s
        other_side = "reference" if side == "output" else "output"
        with self._cond:
            while True:
                if self._closed:
                    raise StreamError("CLOSED")
                full_track = len(self._pending[track][side]) >= self.max_pending_per_track
                # A record that meets a waiting counterpart frees two slots, so the
                # total bound only holds back a side when nothing can be matched yet.
                full_total = (self._pending_total >= self.max_pending_total
                              and not self._pending[track][other_side])
                if not full_track and not full_total:
                    break
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    raise StreamError("WINDOW_TIMEOUT", f"track={track} side={side}")
                self._cond.wait(min(remaining, 0.25))
            queue = self._pending[track][side]
            queue.append((seconds, sha))
            self._pending_total += 1
            self._drain(track)
            depth = max(max(len(entry["output"]), len(entry["reference"]))
                        for entry in self._pending)
            self.peak_pending_track = max(self.peak_pending_track, depth)
            self.peak_pending_total = max(self.peak_pending_total, self._pending_total)
            self._cond.notify_all()

    def _drain(self, track: int) -> None:
        out, ref = self._pending[track]["output"], self._pending[track]["reference"]
        while out and ref:
            observed, expected = out.popleft(), ref.popleft()
            self._pending_total -= 2
            delta = abs(observed[0] - expected[0])
            self.max_delta = max(self.max_delta, delta)
            if observed[1] != expected[1]:
                self.hash_mismatches += 1
                raise StreamError("MISMATCH", f"track={track} reason=hash")
            if delta > self.tolerance:
                raise StreamError("MISMATCH", f"track={track} delta={delta:.9g}")
            self.matched += 1
            self.matched_by_track[track] += 1

    def abort(self) -> None:
        """Close the window so a blocked feeder wakes with CLOSED."""
        with self._cond:
            self._closed = True
            self._cond.notify_all()

    def finish(self) -> CompareSummary:
        """Drain nothing further; any pending record is a count mismatch."""
        with self._cond:
            self._closed = True
            self._cond.notify_all()
            if self._pending_total:
                detail = ",".join(
                    f"{track}:{len(entry['output'])}/{len(entry['reference'])}"
                    for track, entry in enumerate(self._pending))
                raise StreamError("COUNT_MISMATCH", detail)
            if any(count == 0 for count in self.matched_by_track):
                raise StreamError("EMPTY_TRACK", str(self.matched_by_track))
            return CompareSummary(self.matched, list(self.matched_by_track),
                                  self.max_delta, self.hash_mismatches,
                                  self.peak_pending_track, self.peak_pending_total)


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
    """Parse one `{n} {ptsi} {tbi}` clock record; raise StreamError on mismatch."""
    fields = line.split()
    if len(fields) != 3:
        raise StreamError("FRAME_ROW", line[:60])
    try:
        ordinal, pts = int(fields[0]), int(fields[1])
        num_s, den_s = fields[2].split("/")
        num, den = int(num_s), int(den_s)
    except ValueError as exc:
        raise StreamError("FRAME_ROW", f"{line[:60]} ({exc})") from exc
    if ordinal != expected or num <= 0 or den <= 0:
        raise StreamError("FRAME_ROW", line[:60])
    seconds = pts * num / den
    if not math.isfinite(seconds):
        raise StreamError("FRAME_PTS", line[:60])
    return seconds


def audio_indices(path: Path) -> list[int]:
    """Sorted audio stream indices of the input, in `-map 0:a` order."""
    out = run(["ffprobe", "-v", "error", "-select_streams", "a",
               "-show_entries", "stream=index", "-of", "csv=p=0", str(path)]).stdout
    indices = sorted(int(line.strip().rstrip(",")) for line in out.splitlines() if line.strip())
    if not indices:
        raise RuntimeError("fixture has no audio stream")
    return indices


def selective_args(input_path: Path, audio_path: Path) -> list[str]:
    """Build the single-FFmpeg selective output-observation command."""
    return ["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-copyts",
            "-i", str(input_path), "-map", "0:V:0", "-map", "0:a?", "-fps_mode", "passthrough",
            "-stats_enc_pre:v", "pipe:1", "-stats_enc_pre_fmt:v", "{n} {ptsi} {tbi}",
            "-f", "null", "-",
            "-map", "0:a", "-c:a", "copy", "-avoid_negative_ts", "disabled",
            "-flush_packets", "1",
            "-f", "framehash", "-hash", "sha256", str(audio_path)]


def reference_args(input_path: Path) -> list[str]:
    """Build the streaming ffprobe copied-audio packet reference command."""
    return ["ffprobe", "-v", "error", "-select_streams", "a", "-show_packets",
            "-show_entries", REFERENCE_FIELDS, "-show_data_hash", "sha256",
            "-of", "compact=p=1:nk=0", str(input_path)]


def kill_group(proc: subprocess.Popen | None) -> None:
    """Terminate the whole child process group like ProcessRunner's tree kill."""
    if proc is None or proc.poll() is not None:
        return
    try:
        os.killpg(proc.pid, signal.SIGKILL)
    except ProcessLookupError:
        return


class ClockCounter:
    """Background reader for the FFmpeg video-clock stdout; counts and validates only."""

    def __init__(self, stream) -> None:
        self.frames = 0
        self.error: str | None = None
        self._thread = threading.Thread(target=self._run, args=(stream,), daemon=True)
        self._thread.start()

    def _run(self, stream) -> None:
        try:
            for raw in stream:
                line = raw.rstrip("\r\n")
                if not line:
                    continue
                try:
                    parse_strict_frame(line, self.frames)
                except StreamError as exc:
                    self.error = str(exc)
                    return
                self.frames += 1
        except ValueError:
            return

    def join(self) -> None:
        """Wait for the stdout reader thread to finish draining."""
        self._thread.join(timeout=15)


class ReferenceReader:
    """Background line reader of the ffprobe packet stream feeding the comparator."""

    def __init__(self, stream, audio: list[int], comparator: StreamingComparator,
                 *, corrupt_index: int | None = None) -> None:
        self.error: str | None = None
        self.corrupted = 0
        self.parser = ReferenceParser(audio, self._on_record)
        self._stream = stream
        self._comparator = comparator
        self._corrupt_index = corrupt_index
        self._thread = threading.Thread(target=self._run, daemon=True)
        self._thread.start()

    def _on_record(self, track: int, seconds: float, sha: str) -> None:
        if self._corrupt_index is not None and self.parser_records() - 1 == self._corrupt_index:
            sha = ("1" if sha[0] == "0" else "0") + sha[1:]
            self.corrupted += 1
        self._comparator.feed("reference", track, seconds, sha)

    def parser_records(self) -> int:
        return self.parser.records

    def _run(self) -> None:
        try:
            for raw in self._stream:
                self.parser.feed_line(raw)
            self.parser.finish()
        except StreamError as exc:
            self.error = str(exc)
            self._comparator.abort()
        except (ValueError, OSError):
            self.error = "REF_CLOSED"
            self._comparator.abort()

    def join(self) -> None:
        """Wait for the reference reader thread to finish draining."""
        self._thread.join(timeout=15)


def watch_output(spool_dir: Path, audio_path: Path, proc: subprocess.Popen,
                 comparator: StreamingComparator, track_count: int,
                 spool_limits: dict) -> tuple[SpoolParser, str | None, dict]:
    """Poll the growing spool and feed its records to the comparator."""
    stats = {"polls": 0, "live_reads": 0, "max_spool_bytes": 0}
    parser = SpoolParser(track_count, lambda track, sec, sha: comparator.feed("output", track, sec, sha),
                         **spool_limits)
    stream = None
    error: str | None = None

    def drain() -> None:
        nonlocal error
        while True:
            chunk = stream.read(8192)
            if not chunk:
                return
            stats["live_reads"] += 1
            try:
                parser.feed(chunk.decode("utf-8", "replace"))
            except StreamError as exc:
                error = str(exc)
                comparator.abort()
                return

    while True:
        stats["polls"] += 1
        if stream is None and audio_path.exists():
            stream = audio_path.open("rb", buffering=0)
        if stream is not None:
            drain()
            stats["max_spool_bytes"] = max(stats["max_spool_bytes"], stream.tell())
            if error:
                break
        if proc.poll() is not None:
            if stream is not None:
                drain()
                stats["max_spool_bytes"] = max(stats["max_spool_bytes"], stream.tell())
            if not error:
                try:
                    parser.finish()
                except StreamError as exc:
                    error = str(exc)
            break
        if error:
            break
        time.sleep(0.002)
    if stream is not None:
        stream.close()
    return parser, error, stats


def stream_compare(input_path: Path, work_dir: Path, *, corrupt_index: int | None = None,
                   keep_spool: bool = False) -> dict:
    """Run one bounded two-stream comparison of the observed file against itself."""
    work_dir.mkdir(parents=True, exist_ok=True)
    audio_path = work_dir / "audio.framehash"
    if audio_path.exists():
        audio_path.unlink()
    audio = audio_indices(input_path)
    track_count = len(audio)
    comparator = StreamingComparator(track_count)
    before = sha256_file(input_path)
    spool_limits = {"max_record_chars": MAX_RECORD_CHARS, "max_chars": MAX_CHARS,
                    "max_records": MAX_RECORDS}
    tracemalloc.start()
    started = time.perf_counter()
    ffmpeg = subprocess.Popen(selective_args(input_path, audio_path), stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, text=True, start_new_session=True)
    probe = subprocess.Popen(reference_args(input_path), stdout=subprocess.PIPE,
                             stderr=subprocess.PIPE, text=True, start_new_session=True)
    clock = ClockCounter(ffmpeg.stdout)
    reference = ReferenceReader(probe.stdout, audio, comparator, corrupt_index=corrupt_index)
    error: str | None = None
    stats: dict = {}
    parser = None
    try:
        parser, error, stats = watch_output(work_dir, audio_path, ffmpeg, comparator,
                                            track_count, spool_limits)
        reference.join()
        probe.wait(timeout=120)
        ffmpeg.wait(timeout=120)
        if reference.error:
            error = reference.error
        elif error is None and clock.error:
            error = clock.error
        if error is None:
            if ffmpeg.returncode != 0 or (ffmpeg.stderr.read().strip() if ffmpeg.stderr else ""):
                error = "FFMPEG_EXIT"
            elif probe.returncode != 0 or (probe.stderr.read().strip() if probe.stderr else ""):
                error = "FFPROBE_EXIT"
    finally:
        if error is not None:
            kill_group(ffmpeg)
            kill_group(probe)
            comparator.abort()
            reference.join()
        for proc in (ffmpeg, probe):
            try:
                proc.wait(timeout=15)
            except subprocess.TimeoutExpired:
                kill_group(proc)
        clock.join()
    summary = None
    if error is None:
        try:
            summary = comparator.finish()
        except StreamError as exc:
            error = str(exc)
    _, peak_bytes = tracemalloc.get_traced_memory()
    tracemalloc.stop()
    elapsed_ms = round((time.perf_counter() - started) * 1000, 1)
    spool_text = audio_path.read_text() if audio_path.exists() else ""
    result = {
        "error": error,
        "frames": clock.frames,
        "output_records": parser.records if parser is not None else 0,
        "reference_records": reference.parser.records,
        "reference_skipped": reference.parser.skipped,
        "reference_max_line": reference.parser.max_record_seen,
        "spool_chars": len(spool_text),
        "spool_max_record_chars": parser.max_record_seen if parser is not None else 0,
        "polls": stats.get("polls", 0),
        "live_reads": stats.get("live_reads", 0),
        "max_spool_bytes": stats.get("max_spool_bytes", 0),
        "python_peak_bytes": peak_bytes,
        "elapsed_ms": elapsed_ms,
        "source_sha_unchanged": before == sha256_file(input_path),
        "corrupted_reference_records": reference.corrupted,
    }
    if summary is not None:
        result.update({
            "matched": summary.matched,
            "matched_by_track": summary.matched_by_track,
            "max_delta_s": summary.max_delta_s,
            "hash_mismatches": summary.hash_mismatches,
            "max_pending_track": summary.max_pending_track,
            "max_pending_total": summary.max_pending_total,
        })
    if not keep_spool and audio_path.exists():
        audio_path.unlink()
    return result


def full_list_oracle(input_path: Path, spool_text: str, track_count: int) -> dict:
    """Existing full-list comparison from the same spool text and a JSON ffprobe reference."""
    observed: list[list[tuple[float, str]]] = [[] for _ in range(track_count)]

    def keep(track: int, seconds: float, sha: str) -> None:
        observed[track].append((seconds, sha))

    spool_parser = SpoolParser(track_count, keep)
    spool_parser.feed(spool_text)
    spool_parser.finish()
    packets = json.loads(run([
        "ffprobe", "-v", "error", "-select_streams", "a", "-show_packets",
        "-show_entries", REFERENCE_FIELDS, "-show_data_hash", "sha256",
        "-of", "json", str(input_path)]).stdout)["packets"]
    by_stream: dict[int, list[tuple[float, str]]] = {}
    for packet in packets:
        pts, digest = packet.get("pts_time"), packet.get("data_hash")
        if pts is None or digest is None:
            continue
        by_stream.setdefault(int(packet["stream_index"]), []).append(
            (float(pts), digest.split(":")[1].lower()))
    reference = [by_stream[key] for key in sorted(by_stream)]
    counts_match = [len(x) for x in observed] == [len(x) for x in reference]
    equal = counts_match and len(reference) == track_count
    max_delta = 0.0
    mismatches = 0
    if equal:
        for ref_track, obs_track in zip(reference, observed):
            for (ref_pts, ref_hash), (obs_pts, obs_hash) in zip(ref_track, obs_track):
                delta = abs(ref_pts - obs_pts)
                max_delta = max(max_delta, delta)
                if ref_hash != obs_hash or delta > TOLERANCE:
                    mismatches += 1
                    equal = False
    return {
        "equal": equal,
        "counts": [len(x) for x in observed],
        "reference_counts": [len(x) for x in reference],
        "max_delta_s": max_delta,
        "hash_mismatches": mismatches,
    }


def oracle_check(input_path: Path, work_dir: Path) -> dict:
    """Run the streaming comparison and compare it with the full-list oracle."""
    work_dir.mkdir(parents=True, exist_ok=True)
    audio_path = work_dir / "audio.framehash"
    result = stream_compare(input_path, work_dir, keep_spool=True)
    spool_text = audio_path.read_text() if audio_path.exists() else ""
    if audio_path.exists():
        audio_path.unlink()
    oracle = full_list_oracle(input_path, spool_text, len(audio_indices(input_path)))
    result["oracle"] = oracle
    result["agrees_with_oracle"] = (
        result["error"] is None and oracle["equal"] and result["hash_mismatches"] == 0
        and result["matched_by_track"] == oracle["counts"]
        and clock_equal(result["max_delta_s"], oracle["max_delta_s"])
        and result["output_records"] == result["reference_records"] == sum(oracle["counts"]))
    return result


def make_fixture(root: Path, name: str, seconds: int) -> Path:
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


def clock_equal(left: float, right: float) -> bool:
    """Exact float equality of two computed maximum deltas."""
    return left == right


def comparator_controls() -> list[dict]:
    """Deterministic in-memory controls for the bounded streaming comparator."""
    def recs(track: int, count: int, start: float = 0.0, step: float = 0.1):
        return [(track, start + step * i, f"{i:064x}") for i in range(count)]

    def run_case(name: str, expected: str | None, feed) -> dict:
        comparator = StreamingComparator(2)
        code: str | None = None
        try:
            feed(comparator)
            comparator.finish()
        except StreamError as exc:
            code = exc.code
        return {"name": name, "expected": expected, "observed": code,
                "control_passed": code == expected}

    def equal_feed(comparator: StreamingComparator) -> None:
        for track, seconds, sha in recs(0, 5):
            comparator.feed("output", track, seconds, sha)
            comparator.feed("reference", track, seconds, sha)
        for track, seconds, sha in recs(1, 4, start=0.05):
            comparator.feed("output", track, seconds, sha)
            comparator.feed("reference", track, seconds, sha)

    def flipped(index: int) -> object:
        def feed(comparator: StreamingComparator) -> None:
            rows = recs(0, 5)
            for k, (track, seconds, sha) in enumerate(rows):
                if k == index:
                    comparator.feed("output", track, seconds, sha)
                    comparator.feed("reference", track, seconds, "f" * 64)
                else:
                    comparator.feed("output", track, seconds, sha)
                    comparator.feed("reference", track, seconds, sha)
            for track, seconds, sha in recs(1, 2):
                comparator.feed("output", track, seconds, sha)
                comparator.feed("reference", track, seconds, sha)
        return feed

    def shifted(delta: float) -> object:
        def feed(comparator: StreamingComparator) -> None:
            for track, seconds, sha in recs(0, 3):
                comparator.feed("output", track, seconds, sha)
                comparator.feed("reference", track, seconds + delta, sha)
            for track, seconds, sha in recs(1, 2):
                comparator.feed("output", track, seconds, sha)
                comparator.feed("reference", track, seconds, sha)
        return feed

    cases = [
        ("valid_equal", None, equal_feed),
        ("first_hash_flipped", "MISMATCH", flipped(0)),
        ("middle_hash_flipped", "MISMATCH", flipped(2)),
        ("last_hash_flipped", "MISMATCH", flipped(4)),
        ("tolerance_0_4us_accepted", None, shifted(0.0000004)),
        ("tolerance_0_6us_rejected", "MISMATCH", shifted(0.0000006)),
    ]

    def dropped_record(comparator: StreamingComparator) -> None:
        rows = recs(0, 4)
        for k, (track, seconds, sha) in enumerate(rows):
            comparator.feed("output", track, seconds, sha)
            if k != 1:
                comparator.feed("reference", track, seconds, sha)
        comparator.feed("output", 1, 0.0, "0" * 64)
        comparator.feed("reference", 1, 0.0, "0" * 64)
    cases.append(("dropped_middle_reference_record", "MISMATCH", dropped_record))

    def dropped_last_record(comparator: StreamingComparator) -> None:
        rows = recs(0, 4)
        for k, (track, seconds, sha) in enumerate(rows):
            comparator.feed("output", track, seconds, sha)
            if k != 3:
                comparator.feed("reference", track, seconds, sha)
        comparator.feed("output", 1, 0.0, "0" * 64)
        comparator.feed("reference", 1, 0.0, "0" * 64)
    cases.append(("dropped_last_reference_record", "COUNT_MISMATCH", dropped_last_record))

    def extra_output(comparator: StreamingComparator) -> None:
        for track, seconds, sha in recs(0, 3):
            comparator.feed("output", track, seconds, sha)
            comparator.feed("reference", track, seconds, sha)
        comparator.feed("output", 0, 0.5, "a" * 64)
        comparator.feed("reference", 1, 0.5, "b" * 64)
    cases.append(("extra_output_record", "COUNT_MISMATCH", extra_output))

    def reordered(comparator: StreamingComparator) -> None:
        rows = recs(0, 3)
        comparator.feed("output", *rows[0])
        comparator.feed("output", *rows[2])
        comparator.feed("output", *rows[1])
        for row in rows:
            comparator.feed("reference", *row)
    cases.append(("reordered_records", "MISMATCH", reordered))

    def out_of_range(comparator: StreamingComparator) -> None:
        comparator.feed("output", 2, 0.0, "0" * 64)
    cases.append(("out_of_range_track", "TRACK_RANGE", out_of_range))

    def empty_track(comparator: StreamingComparator) -> None:
        for track, seconds, sha in recs(0, 2):
            comparator.feed("output", track, seconds, sha)
            comparator.feed("reference", track, seconds, sha)
    cases.append(("empty_track_at_finish", "EMPTY_TRACK", empty_track))

    results = [run_case(name, expected, feed) for name, expected, feed in cases]

    # Window bound: with no reference record arriving, the fifth pending output record blocks.
    comparator = StreamingComparator(2, window_wait_s=0.05)
    code = None
    try:
        for k in range(MAX_PENDING_PER_TRACK + 1):
            comparator.feed("output", 0, k * 0.1, "0" * 64)
        comparator.finish()
    except StreamError as exc:
        code = exc.code
    results.append({"name": "window_overflow_wait_timeout", "expected": "WINDOW_TIMEOUT",
                    "observed": code, "control_passed": code == "WINDOW_TIMEOUT"})

    # Spool and reference parser controls.
    valid_spool = ("#format: frame checksums\n#version: 2\n#hash: SHA256\n#tb 0: 1/48000\n"
                   "#tb 1: 1/48000\n0, 0, 0, 1024, 10, " + "a" * 64 + "\n"
                   "1, 48, 48, 1024, 10, " + "b" * 64 + "\n")

    def spool_code(text: str, **options) -> str | None:
        parser = SpoolParser(2, lambda *_: None, **options)
        try:
            parser.feed(text)
            parser.finish()
            return None
        except StreamError as exc:
            return exc.code

    parser_cases = [
        ("spool_valid", None, spool_code(valid_spool)),
        ("spool_wrong_algorithm", "ALGORITHM", spool_code(valid_spool.replace("SHA256", "MD5"))),
        ("spool_unterminated", "UNTERMINATED", spool_code(valid_spool + "0, 0")),
        ("spool_record_limit", "RECORD_LIMIT", spool_code(valid_spool + "0, " + "x" * 5000 + "\n")),
        ("spool_char_limit", "CHAR_LIMIT", spool_code(valid_spool, max_chars=len(valid_spool) - 1)),
        ("spool_missing_track", "INCOMPLETE",
         spool_code(valid_spool.splitlines()[0] + "\n" + "\n".join(
             line for line in valid_spool.splitlines() if not line.startswith("1,")) + "\n")),
    ]
    for name, expected, code in parser_cases:
        results.append({"name": name, "expected": expected, "observed": code,
                        "control_passed": code == expected})

    def reference_code(lines: list[str]) -> str | None:
        parser = ReferenceParser([1, 2], lambda *_: None)
        try:
            for line in lines:
                parser.feed_line(line)
            parser.finish()
            return None
        except StreamError as exc:
            return exc.code

    good = "packet|stream_index=1|pts_time=0.000000|data_hash=SHA256:" + "a" * 64
    good2 = "packet|stream_index=2|pts_time=0.010000|data_hash=SHA256:" + "b" * 64
    reference_cases = [
        ("reference_valid", None, reference_code([good, good2])),
        ("reference_side_data_ignored", None, reference_code(
            [good + "|side_datum/skip_samples:side_data_type=Skip Samples|side_datum/x=1", good2])),
        ("reference_bad_row", "REF_ROW", reference_code(["frame|stream_index=1"])),
        ("reference_bad_hash", "REF_HASH", reference_code(
            ["packet|stream_index=1|pts_time=0.0|data_hash=MD5:" + "a" * 64, good2])),
        ("reference_unknown_track", "REF_TRACK", reference_code(
            ["packet|stream_index=9|pts_time=0.0|data_hash=SHA256:" + "a" * 64, good2])),
        ("reference_record_limit", "REF_RECORD_LIMIT", reference_code([good + "x" * 5000, good2])),
        ("reference_missing_track", "REF_INCOMPLETE", reference_code([good])),
    ]
    for name, expected, code in reference_cases:
        results.append({"name": name, "expected": expected, "observed": code,
                        "control_passed": code == expected})
    return results


def natural_derivative_control(derivative: Path, root: Path, fixture_id: str) -> dict:
    """Encode a VANTA-like output from a public normalized derivative and compare it."""
    out_dir = root / "natural"
    out_dir.mkdir()
    output = out_dir / "output.mp4"
    run(["ffmpeg", "-v", "error", "-xerror", "-nostdin", "-n", "-i", str(derivative),
         "-map", "0:v:0", "-map", "0:a:0", "-c:v", "libx264", "-preset", "veryfast",
         "-b:v", "1000k", "-c:a", "copy", "-movflags", "+faststart", str(output)])
    result = oracle_check(output, out_dir / "work")
    result.update({
        "fixture_id": fixture_id,
        "provenance": ("public normalized derivative from tests/corpus; "
                       "not unseen natural footage and not an upstream original"),
        "derivative_sha256": sha256_file(derivative),
        "derivative_bytes": derivative.stat().st_size,
        "output_bytes": output.stat().st_size,
        "output_sha256": sha256_file(output),
        "output_recipe": "libx264 veryfast 1000k video, AAC copy, faststart",
    })
    return result


def synthetic_controls(root: Path) -> dict:
    """Run the 20 s and 80 s generated-fixture comparisons plus the live mismatch control."""
    out: dict = {}
    short = make_fixture(root, "short.mp4", 20)
    long = make_fixture(root, "long.mp4", 80)
    out["fixtures"] = {
        "short": {"seconds": 20, "bytes": short.stat().st_size, "sha256": sha256_file(short)},
        "long": {"seconds": 80, "bytes": long.stat().st_size, "sha256": sha256_file(long)},
        "description": "synthetic 320x180 30fps H.264 ultrafast + two AAC 96k tracks (second delayed 0.15 s)",
    }
    out["short"] = oracle_check(short, root / "short-work")
    out["long"] = oracle_check(long, root / "long-work")
    mismatch_mini = make_fixture(root, "mismatch.mp4", 6)
    out["live_hash_mismatch"] = stream_compare(mismatch_mini, root / "mismatch-work",
                                               corrupt_index=40)
    return out


def evaluate(result: dict) -> dict:
    """Apply the pre-registered criteria to the measured result."""
    short, long = result["synthetic"]["short"], result["synthetic"]["long"]
    controls = result["controls"]
    mismatch = result["synthetic"]["live_hash_mismatch"]
    p1 = bool(short.get("agrees_with_oracle") and long.get("agrees_with_oracle"))
    peak_short, peak_long = short.get("python_peak_bytes", 0), long.get("python_peak_bytes", 0)
    count_short = short.get("output_records", 0)
    count_long = long.get("output_records", 0)
    ratio = count_long / max(1, count_short)
    p2 = bool(
        short.get("max_pending_track", 99) <= MAX_PENDING_PER_TRACK
        and long.get("max_pending_track", 99) <= MAX_PENDING_PER_TRACK
        and short.get("max_pending_total", 99) <= MAX_PENDING_TOTAL
        and long.get("max_pending_total", 99) <= MAX_PENDING_TOTAL
        and peak_long < peak_short * 1.5 + 65536 and ratio >= 2.5)
    p3 = bool(all(c["control_passed"] for c in controls)
              and str(mismatch.get("error") or "").startswith("MISMATCH"))
    p4 = bool(short.get("error") is None and long.get("error") is None
              and short.get("source_sha_unchanged") and long.get("source_sha_unchanged")
              and mismatch.get("source_sha_unchanged"))
    return {
        "P1_verdict_and_counts_match_oracle": p1,
        "P2_bounded_state_and_memory": p2,
        "P3_controls_all_expected": p3,
        "P4_integrity_and_clean_exit": p4,
        "record_count_ratio": round(ratio, 3),
        "peak_short_bytes": peak_short,
        "peak_long_bytes": peak_long,
        "all_passed": p1 and p2 and p3 and p4,
    }


def main() -> int:
    """Run the streaming comparison screen and write the JSON evidence file."""
    cli = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    cli.add_argument("output", type=Path)
    cli.add_argument("--natural", type=Path, default=None,
                     help="optional normalized public derivative for a natural-content control")
    cli.add_argument("--natural-id", default="public-normalized-derivative")
    args = cli.parse_args()
    result: dict = {
        "ffmpeg": run(["ffmpeg", "-version"]).stdout.splitlines()[0],
        "ffprobe": run(["ffprobe", "-version"]).stdout.splitlines()[0],
        "logical_cpus": os.cpu_count(),
        "python": sys.version.split()[0],
        "tolerance_s": TOLERANCE,
        "max_pending_per_track": MAX_PENDING_PER_TRACK,
        "max_pending_total": MAX_PENDING_TOTAL,
        "notes": ("Linux single-host generated-fixture screen of a bounded streaming two-stream "
                  "comparison. No timing, Windows, natural-media or production-verifier claim."),
    }
    with tempfile.TemporaryDirectory(prefix="vanta-stream-") as temp:
        root = Path(temp)
        result["synthetic"] = synthetic_controls(root)
        result["controls"] = comparator_controls()
        if args.natural is not None:
            result["natural_derivative"] = natural_derivative_control(
                args.natural, root, args.natural_id)
    result["criteria"] = evaluate(result)
    args.output.write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result["criteria"], indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
