"""Audit downloaded public-preview evidence, not the underlying media bytes."""
import argparse
import json
import math
import pathlib
import statistics
import sys

IDS = ("animation-bbb", "waterfall-portrait", "screen-recording", "slow-motion-drops")
MISSING = ("earth-1080p60", "earth-4k60")

def check(ok, message):
    if not ok:
        raise ValueError(message)

def one(rows, kind):
    chosen = [r for r in rows if r.get("kind") == kind]
    check(len(chosen) == 1, f"Expected one {kind}")
    return chosen[0]

def number(value, positive=False):
    check(type(value) in (int, float) and math.isfinite(value) and (not positive or value > 0), "Invalid numeric evidence")
    return value

def sha(value):
    check(isinstance(value, str) and len(value) == 64 and all(c in "0123456789abcdefABCDEF" for c in value), "Invalid SHA-256")
    return value.lower()

def audit(fixture, commit, pin, intake, rows):
    check(len(intake) == 1, "Expected one intake record")
    record = intake[0]
    check(record["id"] == fixture and record["origin"] == "public" and record["status"] == "ready", "Intake identity/status")
    check(sha(record["sha256"]) == sha(record["raw_sha256"]) == sha(pin), "Pinned original mismatch")
    env, source, summary = (one(rows, k) for k in ("environment", "fixture", "fixture-summary"))
    check(env["commit"] == commit and env["productPreview"] is True and env["requestedFixture"] == fixture, "Wrong build or lane")
    check(source["id"] == fixture and source["origin"] == "normalized-public" and sha(source["rawSha"]) == sha(pin) and sha(source["sourceSha"]) == sha(record["fixture_sha256"]), "Derivative identity")
    check(summary["id"] == fixture and summary["productPreview"] is True, "Wrong summary")
    final = one(rows, "summary")
    check(final["completed"] == final["required"] == 1 and final["requestedFixture"] == fixture, "Incomplete shard")
    trials, pairs = {}, {}
    for r in rows:
        if r.get("kind") == "trial":
            key = (r["rep"], r["candidate"])
            check(r["id"] == fixture and r["productPreview"] is True and type(r["rep"]) is int and 0 <= r["rep"] < 5 and type(r["candidate"]) is bool and key not in trials, "Wrong or duplicate trial")
            number(r["seconds"], True); number(r["bytes"], True); sha(r["sha"])
            check(r["Frames"] == source["expectedFrames"] and r["Frames"] > 0, "Frame count")
            check(all(0 <= number(r[k]) <= 1 for k in ("Mean", "WorstSecond")), "SSIM range")
            trials[key] = r
        elif r.get("kind") == "pair":
            check(r["id"] == fixture and type(r["rep"]) is int and r["rep"] not in pairs, "Wrong or duplicate pair")
            pairs[r["rep"]] = r
    check(len(trials) == 10 and set(pairs) == set(range(5)), "Incomplete pairs")
    gains, exact, matched = [], 0, 0
    for rep in range(5):
        a, b = trials[rep, False], trials[rep, True]
        delta = b["bytes"] / a["bytes"] - 1
        m = abs(delta) <= .05 and abs(b["Mean"] - a["Mean"]) <= .001 and abs(b["WorstSecond"] - a["WorstSecond"]) <= .005
        e = sha(a["sha"]) == sha(b["sha"])
        gain = 1 - b["seconds"] / a["seconds"]
        p = pairs[rep]
        check(p["matched"] is m and p["exact"] is e and math.isclose(number(p["timeReduction"]), gain, rel_tol=1e-9, abs_tol=1e-10), "Pair conflicts with trials")
        exact += e; matched += m; gains.append(gain)
    median = statistics.median(gains)
    gate = exact == matched == 5 and median >= .15
    check(summary["exact"] == exact and summary["matched"] == matched and math.isclose(number(summary["median"]), median, rel_tol=1e-9, abs_tol=1e-10) and summary["screeningGate"] is gate, "Summary conflicts with trials")
    check(final["qualified"] == int(gate), "Final qualification conflicts")
    return {"fixture": fixture, "status": "complete", "pairs": 5, "exact": exact, "matched": matched, "medianReduction": median, "min": min(gains), "max": max(gains), "strictGate": gate}

def aggregate(root, commit, catalog):
    pins = {r["id"]: r["sha256"] for r in catalog}
    results = []
    for fixture in IDS:
        path = root / ("VANTA-public-preview-confirmation-" + fixture)
        try:
            intake = json.loads((path / "intake.json").read_text(encoding="utf-8-sig"))
            rows = [json.loads(line) for line in (path / "results.jsonl").read_text(encoding="utf-8-sig").splitlines() if line.strip()]
            results.append(audit(fixture, commit, pins[fixture], intake, rows))
        except (OSError, ValueError, KeyError, TypeError, OverflowError, IndexError) as exc:
            results.append({"fixture": fixture, "status": "incomplete", "error": str(exc)})
    complete = sum(r["status"] == "complete" for r in results)
    return {"commit": commit, "complete": complete, "required": len(IDS), "strictGateCount": sum(r.get("strictGate", False) for r in results), "historicallyMissingOutsideCohort": list(MISSING), "releaseAuthorized": False, "scope": "Previously observed normalized public derivatives; audit of reported evidence, not independent media verification", "fixtures": results}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=pathlib.Path, help="Directory containing extracted named shard artifacts")
    parser.add_argument("--commit", required=True)
    parser.add_argument("--catalog", type=pathlib.Path, default=pathlib.Path("tests/corpus/sources.json"))
    args = parser.parse_args()
    result = aggregate(args.root, args.commit, json.loads(args.catalog.read_text(encoding="utf-8-sig")))
    print(json.dumps(result, indent=2))
    return 0 if result["complete"] == result["required"] else 1

if __name__ == "__main__":
    sys.exit(main())
