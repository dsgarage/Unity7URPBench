import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from ledgi import video  # noqa: E402


def make_capture(root, label, case, run_utc=100000, start_ms=90000, write_events=True):
    d = os.path.join(root, "raw", label, case, "capture_r1")
    os.makedirs(d)
    open(os.path.join(d, "capture.mp4"), "wb").close()
    with open(os.path.join(d, "capture_start.txt"), "w") as f:
        f.write(str(start_ms))
    if write_events:
        with open(os.path.join(d, "events.csv"), "w", newline="") as f:
            f.write("run_id,label,case,mode,run_index,phase,utc_ms\n")
            f.write(f"t,{label},{case},capture,1,warm,{run_utc - 5000}\n")
            f.write(f"t,{label},{case},capture,1,run,{run_utc}\n")
    return d


class CapturePairsTest(unittest.TestCase):
    def test_pairs_and_offsets(self):
        with tempfile.TemporaryDirectory() as d:
            for lb in ("L", "R"):
                make_capture(d, lb, "c1")
            r = video.capture_pairs(d, ["c1"], "L", "R")
            self.assertEqual(len(r), 1)
            case, (lm, loff), (rm, roff) = r[0]
            self.assertEqual(case, "c1")
            self.assertTrue(lm.endswith("capture.mp4"))
            # (100000 + 5000 - 90000) / 1000
            self.assertAlmostEqual(loff, 15.0)
            self.assertAlmostEqual(roff, 15.0)

    def test_missing_side_is_dropped(self):
        with tempfile.TemporaryDirectory() as d:
            make_capture(d, "L", "c1")
            make_capture(d, "R", "c1")
            make_capture(d, "L", "c2")  # 右が無い
            make_capture(d, "L", "c3")
            make_capture(d, "R", "c3", write_events=False)  # events が無い
            r = video.capture_pairs(d, ["c1", "c2", "c3", "c4"], "L", "R")
            self.assertEqual([x[0] for x in r], ["c1"])

    def test_negative_offset_is_dropped(self):
        with tempfile.TemporaryDirectory() as d:
            make_capture(d, "L", "c1", run_utc=1000, start_ms=90000)
            make_capture(d, "R", "c1")
            self.assertEqual(video.capture_pairs(d, ["c1"], "L", "R"), [])

    def test_empty(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(video.capture_pairs(d, ["c1"], "L", "R"), [])


class CmdTest(unittest.TestCase):
    def test_compare_cmd(self):
        cmd = video.build_compare_cmd("ffmpeg", ("l.mp4", 10.0), ("r.mp4", 11.5), "set-shadow-fog", "o.mp4")
        joined = " ".join(cmd)
        self.assertEqual(cmd.count("-ss"), 2)
        self.assertEqual(cmd.count("-i"), 2)
        self.assertIn("hstack", joined)
        self.assertIn("drawtext", joined)
        self.assertIn("set-shadow-fog", joined)
        self.assertIn("6000.3.28f1 Mono", joined)
        self.assertIn("7000.0.0a23 CoreCLR", joined)
        self.assertEqual(cmd[cmd.index("-t") + 1], "20")
        self.assertIn("libx264", cmd)
        self.assertEqual(cmd[-1], "o.mp4")
        self.assertTrue(all(ord(ch) < 128 for ch in joined))

    def test_main_skips_without_captures(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(video.main([d, "--ffmpeg", "ffmpeg-not-run"]), 0)


if __name__ == "__main__":
    unittest.main()
