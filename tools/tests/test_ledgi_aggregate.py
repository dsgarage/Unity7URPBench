import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench.csvio import write_csv  # noqa: E402
from ledgi import aggregate as ag  # noqa: E402
from ledgi import runs as rn  # noqa: E402

FRAME_COLS = "run_id,label,case,mode,run_index,frame,phase,t_ms,frame_ms,scene_t".split(",")
FTM_COLS = ("run_id,label,case,mode,run_index,phase,frame_start_ts,cpu_frame_ms,cpu_main_ms,"
            "cpu_render_ms,present_wait_ms,gpu_ms,sync_interval").split(",")


def fr(i, phase="run", ms=10.0):
    return {"frame": i, "phase": phase, "frame_ms": ms}


def ft(phase="run", gpu=5.0, cf=8.0, cm=4.0, cr=3.0, pw=0.1):
    return {"phase": phase, "gpu_ms": gpu, "cpu_frame_ms": cf, "cpu_main_ms": cm,
            "cpu_render_ms": cr, "present_wait_ms": pw}


def good_meta(case="set-shadow", **kw):
    s = ag.CASE_SETTINGS[case]
    m = {"refresh_hz": 60.0, "frames_overflow": 0, "ftm_overflow": 0, "ftm_supported": True,
         "screen_w": 1920, "screen_h": 1080, "graphics_device": "Direct3D11",
         "applied_debug_mode": s["debug_mode"], "applied_shadowed": bool(s["shadowed"]),
         "applied_fog": bool(s["fog"]), "stage_found": True, "motion_found": True,
         "motion_driven": True, "volume_found": True, "fog_shader_found": True,
         "depth_shader_found": True, "scene": s["scene"]}
    m.update(kw)
    return m


def make_run(d, label, case, mode, k, frames, ftm, meta, done=True, shots=True):
    p = os.path.join(d, "raw", label, case, f"{mode}_r{k}")
    os.makedirs(p)
    write_csv(os.path.join(p, "frames.csv"), FRAME_COLS,
              [dict(r, run_id="t", label=label, case=case, mode=mode, run_index=k, t_ms=0.0, scene_t=0.0)
               for r in frames])
    write_csv(os.path.join(p, "ftm.csv"), FTM_COLS,
              [dict(r, run_id="t", label=label, case=case, mode=mode, run_index=k,
                    frame_start_ts=1, sync_interval=0) for r in ftm])
    with open(os.path.join(p, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f)
    if done:
        open(os.path.join(p, "done.flag"), "w").close()
    if shots:
        for t in ag.SHOT_TIMES:
            open(os.path.join(p, ag.shot_name(t)), "wb").close()
    return p


class RunMetricsTest(unittest.TestCase):
    def test_only_run_phase_used(self):
        frames = [fr(0, "warm", 100.0), fr(1, "run", 10.0), fr(2, "run", 20.0), fr(3, "end", 500.0)]
        ftm = [ft("warm", gpu=99.0), ft("run", gpu=4.0), ft("run", gpu=6.0), ft("end", gpu=99.0)]
        m = ag.run_metrics(frames, ftm, 60.0, True)
        self.assertEqual(m["n_frames"], 2)
        self.assertAlmostEqual(m["run_sec"], 0.03)
        self.assertAlmostEqual(m["frame_ms_mean"], 15.0)
        self.assertEqual(m["frame_ms_max"], 20.0)
        self.assertEqual(m["ftm_n"], 2)
        self.assertAlmostEqual(m["gpu_ms_mean"], 5.0)
        self.assertEqual(m["invalid"], 0)

    def test_gpu_zero_rows_excluded_and_ratio(self):
        ftm = [ft(gpu=0.0)] * 2 + [ft(gpu=4.0)] * 8
        m = ag.run_metrics([fr(i) for i in range(10)], ftm, 60.0, True)
        self.assertAlmostEqual(m["gpu_valid_ratio"], 0.8)
        self.assertAlmostEqual(m["gpu_ms_mean"], 4.0)
        self.assertEqual(m["invalid"], 1)

    def test_gpu_valid_ratio_boundary(self):
        ftm = [ft(gpu=0.0)] + [ft(gpu=4.0)] * 9
        m = ag.run_metrics([fr(i) for i in range(10)], ftm, 60.0, True)
        self.assertAlmostEqual(m["gpu_valid_ratio"], 0.9)
        self.assertEqual(m["invalid"], 0)

    def test_no_ftm_is_invalid(self):
        m = ag.run_metrics([fr(0)], [], 60.0, True)
        self.assertEqual(m["gpu_valid_ratio"], 0.0)
        self.assertEqual(m["invalid"], 1)
        self.assertIsNone(m["gpu_ms_p50"])

    def test_no_frames_is_invalid(self):
        m = ag.run_metrics([fr(0, "warm")], [ft()], 60.0, True)
        self.assertEqual(m["n_frames"], 0)
        self.assertEqual(m["invalid"], 1)
        self.assertIsNone(m["fps_avg"])

    def test_applied_not_ok_is_invalid(self):
        m = ag.run_metrics([fr(0)], [ft()], 60.0, False)
        self.assertEqual(m["applied_ok"], 0)
        self.assertEqual(m["invalid"], 1)

    def test_vsync_suspect(self):
        frames = [fr(i, ms=1000.0 / 60.0) for i in range(60)]
        ftm = [ft()] * 60
        self.assertEqual(ag.run_metrics(frames, ftm, 60.0, True)["vsync_suspect"], 1)
        self.assertEqual(ag.run_metrics(frames, ftm, 144.0, True)["vsync_suspect"], 0)
        self.assertEqual(ag.run_metrics(frames, ftm, None, True)["vsync_suspect"], 0)
        # vsync 同期でなければ疑わない(fps 100)
        self.assertEqual(ag.run_metrics([fr(i, ms=10.0) for i in range(10)], [ft()] * 10, 60.0, True)["vsync_suspect"], 0)

    def test_percentiles_nearest_rank(self):
        ftm = [ft(gpu=float(i)) for i in range(1, 101)]
        m = ag.run_metrics([fr(0)], ftm, 60.0, True)
        self.assertEqual(m["gpu_ms_p50"], 50.0)
        self.assertEqual(m["gpu_ms_p99"], 99.0)


class AppliedTest(unittest.TestCase):
    def test_match_and_mismatch(self):
        self.assertEqual(ag.applied_mismatches("set-shadow", good_meta("set-shadow")), [])
        bad = ag.applied_mismatches("set-shadow", good_meta("set-shadow", applied_debug_mode=0))
        self.assertEqual(len(bad), 1)
        self.assertTrue(ag.applied_mismatches("set-shadow-fog", good_meta("set-shadow-fog", applied_fog=False)))
        self.assertTrue(ag.applied_mismatches("set-merged", good_meta("set-merged", applied_shadowed=True)))

    def test_min_volume_ignores_shadow_and_fog(self):
        m = good_meta("min-volume", applied_shadowed=True, applied_fog=True)
        self.assertEqual(ag.applied_mismatches("min-volume", m), [])

    def test_missing_value_and_unknown_case(self):
        m = good_meta("set-shadow")
        del m["applied_fog"]
        self.assertTrue(ag.applied_mismatches("set-shadow", m))
        self.assertTrue(ag.applied_mismatches("nope", m))
        self.assertTrue(ag.applied_mismatches("set-shadow", None))


def run_row(label, case, k, invalid=0, **kw):
    r = {"label": label, "case": case, "run_index": k, "invalid": invalid}
    r.update(kw)
    return r


class AggregateTest(unittest.TestCase):
    def test_median_min_max_and_invalid_excluded(self):
        rows = [
            run_row("u6000_3-mono", "set-shadow", 1, fps_avg=100.0, gpu_ms_p50=5.0),
            run_row("u6000_3-mono", "set-shadow", 2, fps_avg=120.0, gpu_ms_p50=7.0),
            run_row("u6000_3-mono", "set-shadow", 3, invalid=1, fps_avg=1.0, gpu_ms_p50=999.0),
        ]
        out = ag.aggregate(rows)
        self.assertEqual(len(out), 1)
        r = out[0]
        self.assertEqual((r["version"], r["backend"]), ("u6000_3", "mono"))
        self.assertEqual(r["runs"], 2)
        self.assertEqual(r["runs_invalid"], 1)
        self.assertEqual(r["fps_avg_median"], 110.0)
        self.assertEqual(r["fps_avg_min"], 100.0)
        self.assertEqual(r["fps_avg_max"], 120.0)
        self.assertEqual(r["gpu_ms_p50_median"], 6.0)
        self.assertIsNone(r["gpu_ms_p99_median"])

    def test_all_invalid_group_kept_with_none(self):
        out = ag.aggregate([run_row("u7000_0-coreclr", "set-mask", 1, invalid=1, fps_avg=5.0)])
        self.assertEqual(out[0]["runs"], 0)
        self.assertEqual(out[0]["runs_invalid"], 1)
        self.assertIsNone(out[0]["fps_avg_median"])

    def test_compare_rows(self):
        agg = [
            {"label": "u6000_3-mono", "case": "set-shadow", "gpu_ms_p50_median": 4.0, "fps_avg_median": 100.0},
            {"label": "u7000_0-coreclr", "case": "set-shadow", "gpu_ms_p50_median": 5.0, "fps_avg_median": 80.0},
            {"label": "u6000_3-il2cpp", "case": "set-shadow", "gpu_ms_p50_median": 4.0},
        ]
        rows = ag.compare_rows(agg)
        self.assertTrue(all(r["pair"] == "default" for r in rows))  # il2cpp の相手が無い
        g = next(r for r in rows if r["metric"] == "gpu_ms_p50_median")
        self.assertEqual((g["base"], g["new"], g["ratio"], g["delta"]), (4.0, 5.0, 1.25, 1.0))
        c = next(r for r in rows if r["metric"] == "cpu_main_ms_p50_median")
        self.assertIsNone(c["ratio"])
        self.assertIsNone(c["delta"])


class BuildChecksTest(unittest.TestCase):
    def build(self, d):
        run_rows, metas = ag.gather(d)
        return ag.build_checks(d, metas, run_rows), run_rows

    def setup_ok(self, d, case="set-shadow", label="u6000_3-mono", **meta_kw):
        frames = [fr(i, ms=10.0) for i in range(20)]
        return make_run(d, label, case, "measure", 1, frames, [ft()] * 20, good_meta(case, **meta_kw))

    def test_all_ok(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d)
            lines, _ = self.build(d)
            self.assertEqual(lines[-1], "ng_total=0", "\n".join(lines))
            self.assertNotIn("NG", "\n".join(lines))

    def test_applied_mismatch(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d, applied_debug_mode=0)
            lines, rows = self.build(d)
            self.assertTrue(any(l.startswith("applied: NG") for l in lines))
            self.assertEqual(rows[0]["invalid"], 1)
            self.assertEqual(lines[-1], "ng_total=1")

    def test_shots_missing(self):
        with tempfile.TemporaryDirectory() as d:
            p = self.setup_ok(d)
            os.remove(os.path.join(p, "shot_t11.png"))
            lines, _ = self.build(d)
            ng = [l for l in lines if l.startswith("shots: NG")]
            self.assertEqual(len(ng), 1)
            self.assertIn("shot_t11.png", ng[0])
            self.assertNotIn("shot_t04.png", ng[0])

    def test_shots_not_required_for_measure_r2(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d)
            make_run(d, "u6000_3-mono", "set-shadow", "measure", 2, [fr(0)] * 5, [ft()] * 5,
                     good_meta("set-shadow"), shots=False)
            lines, _ = self.build(d)
            self.assertIn("shots: OK", lines)

    def test_shot_item_requires_shots(self):
        with tempfile.TemporaryDirectory() as d:
            make_run(d, "u6000_3-mono", "min-volume", "shot", 1, [], [], good_meta("min-volume"), shots=False)
            lines, _ = self.build(d)
            self.assertTrue(any(l.startswith("shots: NG") and "min-volume/shot_r1" in l for l in lines))

    def test_missing_done_flag(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d)
            make_run(d, "u7000_0-coreclr", "set-shadow", "measure", 1, [fr(0)] * 5, [ft()] * 5,
                     good_meta("set-shadow"), done=False)
            plan = [{"label": "u6000_3-mono", "case": "set-shadow", "mode": "measure", "run": 1},
                    {"label": "u7000_0-coreclr", "case": "set-shadow", "mode": "measure", "run": 1},
                    {"label": "u7000_0-il2cpp", "case": "set-shadow", "mode": "measure", "run": 1}]
            with open(os.path.join(d, "plan.json"), "w", encoding="utf-8") as f:
                json.dump(plan, f)
            lines, _ = self.build(d)
            self.assertIn("missing_done_flag: NG count=2", lines)
            self.assertIn("  u7000_0-coreclr/set-shadow/measure_r1", lines)
            self.assertIn("  u7000_0-il2cpp/set-shadow/measure_r1", lines)
            self.assertNotIn("  u6000_3-mono/set-shadow/measure_r1", lines)

    def test_missing_done_flag_ok_without_plan(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d)
            lines, _ = self.build(d)
            self.assertIn("missing_done_flag: OK", lines)

    def test_meta_flag_checks(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d, frames_overflow=3, ftm_supported=False, screen_w=1280,
                          graphics_device="Direct3D12", stage_found=False, motion_driven=False,
                          fog_shader_found=False)
            lines, _ = self.build(d)
            for name in ("frames_overflow", "ftm_supported", "screen", "graphics_device",
                         "stage", "motion_driven", "shaders"):
                self.assertTrue(any(l.startswith(f"{name}: NG") for l in lines), name)
            self.assertIn("ftm_overflow: OK", lines)
            self.assertIn("volume: OK", lines)
            self.assertEqual(lines[-1], "ng_total=7")

    def test_volume_check(self):
        with tempfile.TemporaryDirectory() as d:
            make_run(d, "u6000_3-mono", "min-volume", "shot", 1, [], [],
                     good_meta("min-volume", volume_found=False))
            lines, _ = self.build(d)
            self.assertTrue(any(l.startswith("volume: NG") for l in lines))
            self.assertIn("stage: OK", lines)

    def test_gpu_valid_ng(self):
        with tempfile.TemporaryDirectory() as d:
            make_run(d, "u6000_3-mono", "set-shadow", "measure", 1, [fr(i) for i in range(10)],
                     [ft(gpu=0.0)] * 10, good_meta("set-shadow"))
            lines, _ = self.build(d)
            self.assertTrue(any(l.startswith("gpu_valid: NG") for l in lines))

    def test_vsync_suspect_is_warn_only(self):
        with tempfile.TemporaryDirectory() as d:
            frames = [fr(i, ms=1000.0 / 60.0) for i in range(60)]
            make_run(d, "u6000_3-mono", "set-shadow", "measure", 1, frames, [ft()] * 60, good_meta("set-shadow"))
            lines, _ = self.build(d)
            self.assertTrue(any("vsync_suspect" in l and "WARN" in l for l in lines))
            self.assertEqual(lines[-1], "ng_total=0")

    def test_player_log_exception(self):
        with tempfile.TemporaryDirectory() as d:
            p = self.setup_ok(d)
            with open(os.path.join(p, "player.log"), "w", encoding="utf-8") as f:
                f.write("ok\nNullReferenceException: x\nwarning CS0618: y\n")
            lines, _ = self.build(d)
            self.assertTrue(any(l.startswith("player_log: NG") and "exceptions=1" in l for l in lines))

    def test_player_log_clean(self):
        with tempfile.TemporaryDirectory() as d:
            p = self.setup_ok(d)
            with open(os.path.join(p, "player.log"), "w", encoding="utf-8") as f:
                f.write("Error: not an exception pattern?\nhello\n")
            lines, _ = self.build(d)
            # "Error:" は logscan のエラーだが、例外の行ではないので player_log は NG にしない
            self.assertIn("player_log: OK", lines)

    def test_backend_pair_diff_warn(self):
        with tempfile.TemporaryDirectory() as d:
            self.setup_ok(d)
            cols = "case,t,pair_kind,a_label,b_label,width,height,mean_abs,max_abs,ratio_gt8,psnr_db,status".split(",")
            write_csv(os.path.join(d, ag.IMGDIFF_CSV), cols, [
                {"case": "set-shadow", "t": 4, "pair_kind": "backend", "a_label": "a", "b_label": "b",
                 "mean_abs": 0.5, "status": "ok"},
                {"case": "set-mask", "t": 4, "pair_kind": "backend", "a_label": "a", "b_label": "b",
                 "mean_abs": 0.49, "status": "ok"},
                {"case": "set-mask", "t": 4, "pair_kind": "version", "a_label": "a", "b_label": "b",
                 "mean_abs": 9.0, "status": "ok"},
            ])
            lines, _ = self.build(d)
            warns = [l for l in lines if l.startswith("backend_pair_diff")]
            self.assertEqual(len(warns), 1)
            self.assertIn("set-shadow", warns[0])
            self.assertEqual(lines[-1], "ng_total=0")


class MainTest(unittest.TestCase):
    def test_main_writes_outputs_and_checks_only(self):
        with tempfile.TemporaryDirectory() as d:
            for label in ("u6000_3-mono", "u7000_0-coreclr"):
                make_run(d, label, "set-shadow", "measure", 1, [fr(i, ms=10.0) for i in range(20)],
                         [ft(gpu=4.0)] * 20, good_meta("set-shadow"))
            self.assertEqual(ag.main([d]), 0)
            for name in ("ledgi_runs.csv", "ledgi_aggregate.csv", "ledgi_compare.csv", "checks.txt"):
                self.assertTrue(os.path.isfile(os.path.join(d, name)), name)
            with open(os.path.join(d, "ledgi_runs.csv"), encoding="utf-8") as f:
                header = f.readline().strip().split(",")
            self.assertEqual(header, ag.RUN_COLUMNS)
            os.remove(os.path.join(d, "checks.txt"))
            os.remove(os.path.join(d, "ledgi_runs.csv"))
            self.assertEqual(ag.main([d, "--checks-only"]), 0)
            self.assertTrue(os.path.isfile(os.path.join(d, "checks.txt")))
            self.assertFalse(os.path.isfile(os.path.join(d, "ledgi_runs.csv")))

    def test_usage(self):
        self.assertEqual(ag.main([]), 2)


class RunsTest(unittest.TestCase):
    def test_run_dirs_includes_shot_and_skips_incomplete(self):
        with tempfile.TemporaryDirectory() as d:
            for name in ("measure_r1", "capture_r1", "shot_r1", "measure_r2", "_incomplete_measure_r3", "other"):
                os.makedirs(os.path.join(d, "raw", "L", "c", name))
            got = sorted((m, k) for _, _, m, k, _ in rn.run_dirs(d))
            self.assertEqual(got, [("capture", 1), ("measure", 1), ("measure", 2), ("shot", 1)])


if __name__ == "__main__":
    unittest.main()
