"""Deterministic controls for the streaming two-stream comparison screen; no media.

Run: python docs/research/throughput-loop/scripts/test_output_observation_stream_compare.py
"""
import importlib.util
import pathlib
import sys


def load():
    path = pathlib.Path(__file__).with_name("output-observation-stream-compare-screen.py")
    spec = importlib.util.spec_from_file_location("stream_compare_screen", path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def main():
    m = load()
    controls = m.comparator_controls()
    failed = [c for c in controls if not c["control_passed"]]
    for control in failed:
        print("FAIL:", control)
    assert not failed, failed
    names = {c["name"] for c in controls}
    for required in ("valid_equal", "first_hash_flipped", "middle_hash_flipped",
                     "last_hash_flipped", "tolerance_0_4us_accepted",
                     "tolerance_0_6us_rejected", "dropped_middle_reference_record",
                     "dropped_last_reference_record", "extra_output_record",
                     "reordered_records", "out_of_range_track", "empty_track_at_finish",
                     "window_overflow_wait_timeout", "spool_valid", "reference_valid",
                     "reference_side_data_ignored"):
        assert required in names, required

    # A matched run reports the matched count, zero mismatches and the observed delta.
    comparator = m.StreamingComparator(1)
    for i in range(5):
        comparator.feed("output", 0, i * 0.1, f"{i:064x}")
        comparator.feed("reference", 0, i * 0.1 + 0.0000004, f"{i:064x}")
    summary = comparator.finish()
    assert summary.matched == 5 and abs(summary.max_delta_s - 0.0000004) < 1e-12
    assert 0.00000039 < summary.max_delta_s <= m.TOLERANCE
    assert summary.hash_mismatches == 0 and summary.max_pending_track == 1

    # A side that falls behind within the window still matches after interleaving.
    comparator = m.StreamingComparator(2)
    for i in range(6):
        comparator.feed("output", i % 2, i * 0.05, f"{i:064x}")
    for i in range(6):
        comparator.feed("reference", i % 2, i * 0.05, f"{i:064x}")
    summary = comparator.finish()
    assert summary.matched == 6 and summary.max_pending_track <= m.MAX_PENDING_PER_TRACK

    print(f"PASS streaming comparison controls: {len(controls)} deterministic cases, "
          "interleaved match and summary checks")


if __name__ == "__main__":
    main()
