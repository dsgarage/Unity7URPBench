import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench import csvio  # noqa: E402
from csbench.aggregate import aggregate, check_checksums, main, percentile  # noqa: E402


def cell(label="u6000_3-mono", scenario="S1", variant="legacy", tier="legacy", n=100,
         run_index=1, mode="measure", alloc=100.0, ns=10.0, gc=5.0, checksum=42, ok=1):
    r = {c: "" for c in csvio.CELL_COLUMNS}
    r.update(run_id="t", label=label, unity_version="x", runtime="rt", backend="Mono", mode=mode,
             run_index=run_index, scenario=scenario, variant=variant, tier=tier, n=n,
             alloc_method="thread", alloc_bytes_per_op=alloc, ns_per_elem_median=ns,
             gc0_per_10m_elem=gc, checksum=checksum, ok=ok, note="")
    return r


class AggregateTest(unittest.TestCase):
    def test_median_min_max_runs(self):
        rows = [cell(run_index=1, alloc=10, ns=3.0, gc=1),
                cell(run_index=2, alloc=30, ns=1.0, gc=3),
                cell(run_index=3, alloc=20, ns=2.0, gc=2)]
        out = aggregate(rows)
        self.assertEqual(len(out), 1)
        o = out[0]
        self.assertEqual(o["runs"], 3)
        self.assertEqual(o["alloc_bytes_per_op_median"], 20)
        self.assertEqual(o["alloc_bytes_per_op_min"], 10)
        self.assertEqual(o["alloc_bytes_per_op_max"], 30)
        self.assertEqual(o["ns_per_elem_median_median"], 2.0)
        self.assertEqual(o["ns_per_elem_median_min"], 1.0)
        self.assertEqual(o["ns_per_elem_median_max"], 3.0)
        self.assertEqual(o["gc0_per_10m_elem_median"], 2)

    def test_excludes_capture_and_not_ok(self):
        rows = [cell(run_index=1), cell(run_index=2, mode="capture"), cell(run_index=3, ok=0)]
        out = aggregate(rows)
        self.assertEqual(out[0]["runs"], 1)

    def test_groups_by_label_scenario_variant_n(self):
        rows = [cell(n=100), cell(n=1000), cell(label="u7000_0-coreclr"),
                cell(variant="improved9", tier="improved9")]
        self.assertEqual(len(aggregate(rows)), 4)

    def test_checksum_mismatch_detected(self):
        ok_rows = [cell(label="a", checksum=7), cell(label="b", variant="v2", tier="improved9", checksum=7)]
        self.assertEqual(check_checksums(ok_rows), [])
        bad = ok_rows + [cell(label="c", checksum=8)]
        problems = check_checksums(bad)
        self.assertEqual(len(problems), 1)
        self.assertIn("S1", problems[0])
        # n が違えば別の組として扱う
        self.assertEqual(check_checksums([cell(n=100, checksum=1), cell(n=200, checksum=2)]), [])

    def test_percentile_nearest_rank(self):
        self.assertEqual(percentile(list(range(1, 101)), 95), 95)
        self.assertEqual(percentile([5], 99), 5)
        self.assertEqual(percentile([3, 1, 2], 50), 2)

    def test_main_writes_three_files(self):
        with tempfile.TemporaryDirectory() as d:
            for k in (1, 2):
                rd = Path(d, "raw", "u6000_3-mono", f"measure_r{k}")
                rd.mkdir(parents=True)
                csvio.write_csv(str(rd / "cells.csv"), csvio.CELL_COLUMNS,
                                [cell(run_index=k, checksum=1), cell(run_index=k, variant="b", tier="improved9", checksum=2)])
            self.assertEqual(main([d]), 0)
            for f in ("cells_all.csv", "aggregate.csv", "checks.txt"):
                self.assertTrue(os.path.isfile(os.path.join(d, f)), f)
            self.assertEqual(len(csvio.read_cells(d)), 4)
            checks = Path(d, "checks.txt").read_text(encoding="utf-8")
            self.assertIn("checksum_mismatch=1", checks)
            self.assertIn("measure_ok_ratio=1.000", checks)
            header = Path(d, "cells_all.csv").read_text(encoding="utf-8").splitlines()[0]
            self.assertEqual(header, ",".join(csvio.CELL_COLUMNS))


if __name__ == "__main__":
    unittest.main()
