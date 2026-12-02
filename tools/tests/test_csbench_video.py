import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from csbench.video import build_concat_cmd, build_stage_cmd, segment_offset  # noqa: E402


class VideoTest(unittest.TestCase):
    def test_segment_offset(self):
        events = [
            {"phase": "cell", "scenario": "S1", "utc_ms": 1000},
            {"phase": "present", "scenario": "S1", "utc_ms": 100000},
            {"phase": "present", "scenario": "S2", "utc_ms": 110000},
        ]
        # (110000 + 1000 - 90000) / 1000
        self.assertAlmostEqual(segment_offset(events, 90000, "S2"), 21.0)
        self.assertIsNone(segment_offset(events, 90000, "S9"))

    def test_stage_cmd(self):
        inputs = [(f"c{i}.mp4", 10.0 + i) for i in range(4)]
        cmd = build_stage_cmd("ffmpeg", inputs, 6, "S1 params", "out.mp4")
        self.assertEqual(cmd[0], "ffmpeg")
        self.assertEqual(cmd.count("-ss"), 4)
        self.assertEqual(cmd.count("-i"), 4)
        i = cmd.index("-t")
        self.assertEqual(cmd[i + 1], "6")
        joined = " ".join(cmd)
        self.assertIn("xstack=inputs=4", joined)
        self.assertIn("drawtext", joined)
        self.assertEqual(cmd[-1], "out.mp4")

    def test_stage_cmd_needs_four_inputs(self):
        with self.assertRaises(ValueError):
            build_stage_cmd("ffmpeg", [("a", 0.0)], 6, "t", "o")

    def test_concat_cmd(self):
        cmd = build_concat_cmd("ffmpeg", "list.txt", "o.mp4")
        self.assertIn("concat", cmd)
        self.assertEqual(cmd[-1], "o.mp4")


if __name__ == "__main__":
    unittest.main()
