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

try:
    from wavemesh import plot
except ImportError:  # matplotlib が無い環境では飛ばす
    plot = None


def make_run(d, label, variant):
    p = os.path.join(d, "raw", label, variant, "measure_r1")
    os.makedirs(p)
    rows = []
    for i in range(60):
        rows.append({"run_id": "t", "label": label, "variant": variant, "mode": "measure",
                     "run_index": 1, "frame": i, "phase": "run", "t_ms": i * 16.7,
                     "frame_ms": 16.7 + (20.0 if i % 20 == 0 else 0.0), "script_ms": 3.0,
                     "get_ms": 1.0, "calc_ms": 1.0, "set_ms": 1.0, "hud_ms": 0.1,
                     "gc0_delta": 1 if i % 20 == 0 else 0, "gc1_delta": 0, "gc2_delta": 0,
                     "alloc_script_est": -1, "alloc_frame_bytes": -1})
    write_csv(os.path.join(p, "frames.csv"), fr.FRAME_COLUMNS, rows)
    with open(os.path.join(p, "meta.json"), "w", encoding="utf-8") as f:
        json.dump({"refresh_hz": 60}, f)


@unittest.skipUnless(plot is not None, "matplotlib is not installed")
class PlotTest(unittest.TestCase):
    def test_main_makes_pngs(self):
        with tempfile.TemporaryDirectory() as d:
            for label in ("u6000_3-mono", "u7000_0-coreclr"):
                for variant in ("legacy", "improved9"):
                    make_run(d, label, variant)
            self.assertEqual(ag.main([d]), 0)
            self.assertEqual(plot.main([d]), 0)
            pngs = [Path(d, "charts", n) for n in (
                "frametime_u6000_3-mono.png", "frametime_u7000_0-coreclr.png", "summary.png")]
            for p in pngs:
                self.assertTrue(p.is_file(), p.name)
                self.assertEqual(p.read_bytes()[:4], b"\x89PNG")
            # 足りない構成は飛ばす
            self.assertFalse(Path(d, "charts", "frametime_u6000_3-il2cpp.png").exists())


if __name__ == "__main__":
    unittest.main()
