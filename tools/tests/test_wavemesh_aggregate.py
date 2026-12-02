import csv
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench.csvio import write_csv  # noqa: E402
from wavemesh import aggregate as ag  # noqa: E402
from wavemesh import frames as fr  # noqa: E402


def frame(i, phase="run", fms=16.7, sms=2.0, gc0=0, gc2=0, alloc=-1):
    return {"frame": i, "phase": phase, "frame_ms": fms, "script_ms": sms,
            "get_ms": 1.0, "calc_ms": 0.5, "set_ms": 0.5, "hud_ms": 0.1,
            "gc0_delta": gc0, "gc1_delta": 0, "gc2_delta": gc2,
            "alloc_script_est": alloc, "alloc_frame_bytes": -1}


def make_run(d, label, variant, mode, k, rows, meta, done=True):
    p = os.path.join(d, "raw", label, variant, f"{mode}_r{k}")
    os.makedirs(p)
    full = []
    for r in rows:
        x = dict(r)
        x.update({"run_id": "t", "label": label, "variant": variant, "mode": mode,
                  "run_index": k, "t_ms": 0.0})
        full.append(x)
    write_csv(os.path.join(p, "frames.csv"), fr.FRAME_COLUMNS, full)
    with open(os.path.join(p, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f)
    if done:
        open(os.path.join(p, "done.flag"), "w").close()
    return p


def meta(**kw):
    m = {"refresh_hz": 60, "getter_new_array": True, "probe_sum_y_legacy": 1.5,
         "probe_sum_y_improved9": 1.5, "frames_overflow": 0, "alloc_method": "thread"}
    m.update(kw)
    return m


class RunMetricsTest(unittest.TestCase):
    def test_warm_and_end_excluded(self):
        rows = [frame(0, "warm", 100.0), frame(1, "run", 10.0), frame(2, "run", 20.0),
                frame(3, "end", 500.0)]
        m = ag.run_metrics(rows, 60)
        self.assertEqual(m["n_frames"], 2)
        self.assertAlmostEqual(m["run_sec"], 0.03)
        self.assertAlmostEqual(m["frame_ms_mean"], 15.0)
        self.assertEqual(m["frame_ms_max"], 20.0)

    def test_no_run_rows(self):
        self.assertIsNone(ag.run_metrics([frame(0, "warm")], 60))

    def test_percentile_nearest_rank(self):
        rows = [frame(i, fms=float(i + 1)) for i in range(100)]
        m = ag.run_metrics(rows, 60)
        self.assertEqual(m["frame_ms_p50"], 50.0)
        self.assertEqual(m["frame_ms_p99"], 99.0)

    def test_gc_per_min_and_ratio(self):
        # 600 フレーム x 100ms = 60 秒。GC は 3 フレームで各 1 回
        rows = [frame(i, fms=100.0, gc0=1 if i in (10, 20, 30) else 0) for i in range(600)]
        rows[30]["gc2_delta"] = 1
        m = ag.run_metrics(rows, 60)
        self.assertAlmostEqual(m["run_sec"], 60.0)
        self.assertAlmostEqual(m["gc_per_min"], 3.0)
        self.assertEqual(m["gc_count"], 3)
        self.assertEqual(m["gc_frames"], 3)
        self.assertAlmostEqual(m["gc_frame_ratio"], 3 / 600)
        self.assertEqual(m["gc2_count"], 1)

    def test_gc_frame_means(self):
        rows = [frame(0, fms=30.0, gc0=1), frame(1, fms=10.0), frame(2, fms=20.0)]
        m = ag.run_metrics(rows, 60)
        self.assertAlmostEqual(m["gc_frame_ms_mean"], 30.0)
        self.assertAlmostEqual(m["nogc_frame_ms_mean"], 15.0)
        m2 = ag.run_metrics([frame(0, fms=10.0)], 60)
        self.assertIsNone(m2["gc_frame_ms_mean"])

    def test_hitch(self):
        # refresh 60 なら 25.0 ms を超えたもの(25.0 ちょうどは含まない)
        rows = [frame(0, fms=16.7), frame(1, fms=25.0), frame(2, fms=25.1),
                frame(3, fms=40.0, gc0=1)]
        m = ag.run_metrics(rows, 60)
        self.assertEqual(m["hitch_frames"], 2)
        self.assertEqual(m["hitch_with_gc"], 1)
        # refresh 120 なら 12.5 ms
        m120 = ag.run_metrics(rows, 120)
        self.assertEqual(m120["hitch_frames"], 4)

    def test_alloc_excludes_negative(self):
        rows = [frame(0, alloc=-1), frame(1, alloc=1000), frame(2, alloc=3000), frame(3, alloc=-1)]
        m = ag.run_metrics(rows, 60)
        self.assertEqual(m["alloc_script_median"], 2000)
        self.assertAlmostEqual(m["alloc_valid_ratio"], 0.5)
        m2 = ag.run_metrics([frame(0, alloc=-1)], 60)
        self.assertIsNone(m2["alloc_script_median"])
        self.assertEqual(m2["alloc_valid_ratio"], 0.0)


class PacingTest(unittest.TestCase):
    def test_steady_is_valid(self):
        rows = [frame(i, fms=1000.0 / 60) for i in range(100)]
        m = ag.run_metrics(rows, 60, 1)
        self.assertEqual(m["pacing_invalid"], 0)
        self.assertAlmostEqual(m["nonhitch_mean_ms"], 1000.0 / 60)
        self.assertEqual(m["int_ms_ratio"], 0.0)

    def test_alternating_15_16_is_invalid(self):
        rows = [frame(i, fms=15.0 if i % 2 == 0 else 16.0) for i in range(100)]
        m = ag.run_metrics(rows, 60, 1)
        self.assertEqual(m["int_ms_ratio"], 1.0)
        self.assertEqual(m["pacing_invalid"], 1)

    def test_vsync0_is_never_invalid(self):
        rows = [frame(i, fms=15.0 if i % 2 == 0 else 16.0) for i in range(100)]
        self.assertEqual(ag.run_metrics(rows, 60, 0)["pacing_invalid"], 0)

    def test_mean_off_is_invalid(self):
        rows = [frame(i, fms=17.5) for i in range(100)]
        self.assertEqual(ag.run_metrics(rows, 60, 1)["pacing_invalid"], 1)

    def test_main_excludes_invalid_runs(self):
        with tempfile.TemporaryDirectory() as d:
            good = [frame(i, fms=1000.0 / 60) for i in range(50)]
            bad = [frame(i, fms=15.0 if i % 2 == 0 else 16.0) for i in range(50)]
            make_run(d, "u6000_3-mono", "legacy", "measure", 1, good, meta())
            make_run(d, "u6000_3-mono", "legacy", "measure", 2, bad, meta())
            ag.main([d])
            agg = ag.read_aggregate(os.path.join(d, "wave_aggregate.csv"))
            self.assertEqual(agg[0]["runs"], 1)
            self.assertEqual(agg[0]["runs_invalid"], 1)
            self.assertAlmostEqual(agg[0]["frame_ms_mean_median"], 1000.0 / 60)
            with open(os.path.join(d, "checks.txt"), encoding="utf-8") as f:
                text = f.read()
            self.assertIn("pacing_invalid u6000_3-mono/legacy/r2: NG", text)
            self.assertIn("pacing_invalid_total=1", text)


class MainTest(unittest.TestCase):
    def build(self, d, probe_b=1.5):
        for label in ("u6000_3-mono", "u7000_0-coreclr"):
            for variant in ("legacy", "improved9"):
                for k in (1, 2, 3):
                    rows = [frame(i, "warm") for i in range(3)] + \
                           [frame(i, fms=10.0 * k, gc0=1 if i == 0 else 0) for i in range(10)]
                    make_run(d, label, variant, "measure", k, rows,
                             meta(probe_sum_y_improved9=probe_b, vsync=0))
                make_run(d, label, variant, "capture", 1, [frame(0)], meta())

    def test_main_writes_three_files(self):
        with tempfile.TemporaryDirectory() as d:
            self.build(d)
            self.assertEqual(ag.main([d]), 0)
            for name in ("wave_runs.csv", "wave_aggregate.csv", "checks.txt"):
                self.assertTrue(os.path.isfile(os.path.join(d, name)), name)
            with open(os.path.join(d, "wave_runs.csv"), newline="", encoding="utf-8") as f:
                runs = list(csv.DictReader(f))
            self.assertEqual(len(runs), 12)  # capture は入らない
            agg = ag.read_aggregate(os.path.join(d, "wave_aggregate.csv"))
            self.assertEqual(len(agg), 4)
            self.assertIn("resident_mb", runs[0])
            self.assertIn("vsync", runs[0])
            self.assertEqual(runs[0]["vsync"], "0")
            self.assertIn("pacing_invalid", runs[0])
            self.assertIn("runs_invalid", agg[0])
            self.assertIn("resident_mb", agg[0])
            self.assertIn("vsync", agg[0])
            r = next(x for x in agg if x["label"] == "u6000_3-mono" and x["variant"] == "legacy")
            self.assertEqual(r["runs"], 3)
            self.assertAlmostEqual(r["frame_ms_mean_median"], 20.0)
            self.assertAlmostEqual(r["frame_ms_mean_min"], 10.0)
            self.assertAlmostEqual(r["frame_ms_mean_max"], 30.0)
            with open(os.path.join(d, "checks.txt"), encoding="utf-8") as f:
                text = f.read()
            self.assertIn("getter_new_array u6000_3-mono: OK", text)
            self.assertIn("probe_sum_y u6000_3-mono: OK", text)
            self.assertIn("alloc_method u6000_3-mono: thread", text)
            self.assertIn("ng_total=0", text)

    def test_probe_mismatch_is_ng(self):
        with tempfile.TemporaryDirectory() as d:
            self.build(d, probe_b=1.6)
            ag.main([d])
            with open(os.path.join(d, "checks.txt"), encoding="utf-8") as f:
                text = f.read()
            self.assertIn("probe_sum_y u6000_3-mono: NG", text)

    def test_missing_done_flag_from_plan(self):
        with tempfile.TemporaryDirectory() as d:
            self.build(d)
            plan = {"items": [
                {"label": "u6000_3-mono", "variant": "legacy", "mode": "measure", "run": 1},
                {"label": "u6000_3-mono", "variant": "legacy", "mode": "measure", "run": 9},
            ]}
            with open(os.path.join(d, "plan.json"), "w", encoding="utf-8") as f:
                json.dump(plan, f)
            ag.main([d])
            with open(os.path.join(d, "checks.txt"), encoding="utf-8") as f:
                text = f.read()
            self.assertIn("missing_done_flag: NG count=1", text)
            self.assertIn("u6000_3-mono/legacy/measure_r9", text)

    def test_overflow_is_ng(self):
        with tempfile.TemporaryDirectory() as d:
            make_run(d, "u6000_3-mono", "legacy", "measure", 1, [frame(0)], meta(frames_overflow=5))
            ag.main([d])
            with open(os.path.join(d, "checks.txt"), encoding="utf-8") as f:
                self.assertIn("frames_overflow u6000_3-mono: NG", f.read())


if __name__ == "__main__":
    unittest.main()
