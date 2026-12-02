import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench import csvio  # noqa: E402
from csbench.aggregate import AGG_COLUMNS  # noqa: E402

try:
    from csbench import plot
except ImportError:  # matplotlib が無い環境(Air など)では飛ばす
    plot = None

NS = [10, 100, 1000, 10000]


def agg_rows():
    rows = []
    for label in ("u6000_3-mono", "u7000_0-coreclr"):
        for sc in ("S1", "S2"):
            for variant, tier in (("legacy", "legacy"), ("imp", "improved9")):
                for n in NS:
                    r = {"label": label, "scenario": sc, "variant": variant, "tier": tier, "n": n, "runs": 3}
                    for m in ("alloc_bytes_per_op", "ns_per_elem_median", "gc0_per_10m_elem"):
                        base = 0.0 if tier == "improved9" and m == "alloc_bytes_per_op" else 5.0 + n / 100.0
                        r[f"{m}_median"] = r[f"{m}_min"] = r[f"{m}_max"] = base
                    rows.append(r)
    return rows


@unittest.skipUnless(plot is not None, "matplotlib is not installed")
class PlotTest(unittest.TestCase):
    def test_main_makes_pngs(self):
        with tempfile.TemporaryDirectory() as d:
            csvio.write_csv(os.path.join(d, "aggregate.csv"), AGG_COLUMNS, agg_rows())
            self.assertEqual(plot.main([d]), 0)
            pngs = sorted(Path(d, "charts").rglob("*.png"))
            # 2 構成 x 2 シナリオ + cross 2 + 要約 3
            self.assertEqual(len(pngs), 4 + 2 + 3)
            for p in pngs:
                self.assertEqual(p.read_bytes()[:4], b"\x89PNG", p.name)
            self.assertTrue(Path(d, "charts", "u6000_3-mono", "S1.png").is_file())
            self.assertTrue(Path(d, "charts", "cross", "S2.png").is_file())
            self.assertFalse(Path(d, "charts", "u6000_3-il2cpp").exists())


if __name__ == "__main__":
    unittest.main()
