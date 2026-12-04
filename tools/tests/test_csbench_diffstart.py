import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench.diffstart import compute_cross, compute_diffstart  # noqa: E402

NS = [10, 100, 1000, 10000]


def agg(label, scenario, variant, tier, per_n):
    """per_n: {n: (alloc, ns)}"""
    return [{"label": label, "scenario": scenario, "variant": variant, "tier": tier, "n": n, "runs": 3,
             "alloc_bytes_per_op_median": a, "ns_per_elem_median_median": ns}
            for n, (a, ns) in per_n.items()]


def find(rows, **kw):
    return next(r for r in rows if all(r[k] == v for k, v in kw.items()))


class DiffStartTest(unittest.TestCase):
    def test_diff_from_1k_continues(self):
        legacy = {10: (0, 10.0), 100: (0, 10.0), 1000: (0, 10.0), 10000: (0, 10.0)}
        imp = {10: (0, 10.0), 100: (0, 9.5), 1000: (0, 5.0), 10000: (0, 5.0)}
        rows = agg("L", "S1", "a", "legacy", legacy) + agg("L", "S1", "b", "improved9", imp)
        self.assertEqual(find(compute_diffstart(rows), variant="b")["time_from_n"], 1000)

    def test_diff_reverts_midway_gives_next_n(self):
        legacy = {n: (0, 10.0) for n in NS}
        # 100 では差があるが 1000 で戻る -> 10000 から
        imp = {10: (0, 10.0), 100: (0, 5.0), 1000: (0, 10.0), 10000: (0, 5.0)}
        rows = agg("L", "S1", "a", "legacy", legacy) + agg("L", "S1", "b", "improved9", imp)
        self.assertEqual(find(compute_diffstart(rows), variant="b")["time_from_n"], 10000)

    def test_no_diff_is_none(self):
        legacy = {n: (0, 10.0) for n in NS}
        imp = {n: (0, 9.9) for n in NS}
        rows = agg("L", "S1", "a", "legacy", legacy) + agg("L", "S1", "b", "improved9", imp)
        self.assertEqual(find(compute_diffstart(rows), variant="b")["time_from_n"], "none")

    def test_alloc_boundary_1024(self):
        legacy = {10: (1023.0, 1.0), 100: (1024.0, 1.0), 1000: (5000.0, 1.0)}
        imp = {10: (0.0, 1.0), 100: (0.0, 1.0), 1000: (0.0, 1.0)}
        rows = agg("L", "S1", "a", "legacy", legacy) + agg("L", "S1", "b", "modern", imp)
        r = find(compute_diffstart(rows), variant="b")
        self.assertEqual(r["alloc_from_n"], 100)
        legacy2 = {10: (1023.0, 1.0)}
        rows2 = agg("L", "S1", "a", "legacy", legacy2) + agg("L", "S1", "b", "modern", {10: (0.0, 1.0)})
        self.assertEqual(find(compute_diffstart(rows2), variant="b")["alloc_from_n"], "none")

    def test_legacy_rows_not_listed(self):
        rows = agg("L", "S1", "a", "legacy", {10: (0, 1.0)})
        self.assertEqual(compute_diffstart(rows), [])

    def test_cross_compares_with_mono_legacy(self):
        mono = {n: (2048.0, 20.0) for n in NS}
        core = {n: (0.0, 10.0) for n in NS}
        rows = agg("u6000_3-mono", "S1", "a", "legacy", mono) + agg("u7000_0-coreclr", "S1", "a", "legacy", core)
        out = compute_cross(rows)
        self.assertEqual(len(out), 1)
        self.assertEqual(out[0]["label"], "u7000_0-coreclr")
        self.assertEqual(out[0]["time_from_n"], 10)
        self.assertEqual(out[0]["alloc_from_n"], 10)


if __name__ == "__main__":
    unittest.main()
