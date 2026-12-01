"""Synthetic audit controls; no measured media evidence."""
import importlib.util
import copy
import tempfile
import pathlib

spec = importlib.util.spec_from_file_location("audit", pathlib.Path(__file__).with_name("aggregate-public-preview.py"))
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)
f = m.IDS[0]
commit, pin, fixture, out = "a"*40, "b"*64, "c"*64, "d"*64
intake = [dict(id=f, origin="public", status="ready", sha256=pin, raw_sha256=pin, fixture_sha256=fixture)]
rows = [dict(kind="environment", commit=commit, productPreview=True, requestedFixture=f), dict(kind="fixture", id=f, origin="normalized-public", rawSha=pin, sourceSha=fixture, expectedFrames=100), dict(kind="fixture-summary", id=f, productPreview=True, exact=5, matched=5, median=.2, screeningGate=True), dict(kind="summary", completed=1, required=1, requestedFixture=f, qualified=1)]
for rep in range(5):
    for cand in (False, True):
        rows.append(dict(kind="trial", rep=rep, candidate=cand, id=f, productPreview=True, seconds=8 if cand else 10, bytes=1000, sha=out, Frames=100, Mean=.98, WorstSecond=.97))
    rows.append(dict(kind="pair", rep=rep, id=f, matched=True, exact=True, timeReduction=.2))
assert m.audit(f, commit, pin, intake, rows)["strictGate"]
for desc, mut in [("wrong commit", lambda r:r[0].update(commit="wrong")), ("missing trial", lambda r:r.pop(4)), ("duplicate trial", lambda r:r.append(r[4])), ("forged pair", lambda r:r[6].update(timeReduction=.5)), ("wrong summary", lambda r:r[2].update(exact=4)), ("wrong hash", lambda r:r[1].update(sourceSha="e"*64)), ("wrong route", lambda r:r[4].update(productPreview=False)), ("wrong frame count", lambda r:r[4].update(Frames=99))]:
    r = copy.deepcopy(rows)
    mut(r)
    try:
        m.audit(f, commit, pin, intake, r)
    except ValueError:
        print("PASS refusal:", desc)
    else:
        raise AssertionError(desc)
with tempfile.TemporaryDirectory() as d:
    assert m.aggregate(pathlib.Path(d), commit, [dict(id=x, sha256=pin) for x in m.IDS])["complete"] == 0
print("PASS valid synthetic record, 8 corruptions, missing shard aggregation")
