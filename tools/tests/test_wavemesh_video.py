import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from wavemesh.video import (  # noqa: E402
    DEFAULT_HERO_LABEL, build_gif_cmd, build_grid_cmd, build_hero_cmd,
    pick_hero_label, segment_offset)


def agg_row(label, variant, p99):
    return {"label": label, "variant": variant, "frame_ms_p99_median": p99}


class VideoTest(unittest.TestCase):
    def test_segment_offset(self):
        events = [
            {"phase": "start", "utc_ms": 1000},
            {"phase": "warm", "utc_ms": 4000},
            {"phase": "run", "utc_ms": 100000},
        ]
        # (100000 + 10000 - 90000) / 1000
        self.assertAlmostEqual(segment_offset(events, 90000, 10000), 20.0)
        self.assertIsNone(segment_offset(events[:2], 90000, 10000))

    def test_hero_cmd(self):
        cmd = build_hero_cmd("ffmpeg", ("l.mp4", 10.0), ("r.mp4", 11.0), "t", "hero.mp4")
        joined = " ".join(cmd)
        self.assertEqual(cmd.count("-ss"), 2)
        self.assertEqual(cmd.count("-i"), 2)
        self.assertIn("hstack", joined)
        self.assertIn("drawtext", joined)
        i = cmd.index("-t")
        self.assertEqual(cmd[i + 1], "12")
        self.assertIn("libx264", cmd)
        self.assertEqual(cmd[-1], "hero.mp4")

    def test_gif_cmd(self):
        cmd = build_gif_cmd("ffmpeg", "hero.mp4", "hero.gif")
        self.assertIn("palettegen", " ".join(cmd))
        self.assertNotIn("-t", cmd)
        small = build_gif_cmd("ffmpeg", "hero.mp4", "s.gif", fps=20, width=720, duration=10)
        j = " ".join(small)
        self.assertIn("fps=20", j)
        self.assertIn("scale=720", j)
        self.assertEqual(small[small.index("-t") + 1], "10")

    def test_grid_2x4(self):
        inputs = [(f"c{i}.mp4", 10.0) for i in range(8)]
        cmd = build_grid_cmd("ffmpeg", inputs, 4, 2, "o.mp4")
        joined = " ".join(cmd)
        self.assertIn("xstack=inputs=8", joined)
        self.assertIn("2880_540", joined)
        self.assertEqual(cmd.count("-ss"), 8)

    def test_grid_2x2(self):
        inputs = [(f"c{i}.mp4", 10.0) for i in range(4)]
        joined = " ".join(build_grid_cmd("ffmpeg", inputs, 2, 2, "o.mp4"))
        self.assertIn("xstack=inputs=4", joined)
        self.assertIn("960_540", joined)

    def test_grid_needs_matching_inputs(self):
        with self.assertRaises(ValueError):
            build_grid_cmd("ffmpeg", [("a", 0.0)], 2, 2, "o")

    def test_pick_hero_label(self):
        agg = [
            agg_row("u6000_3-mono", "legacy", 40.0), agg_row("u6000_3-mono", "improved9", 30.0),
            agg_row("u7000_0-coreclr", "legacy", 50.0), agg_row("u7000_0-coreclr", "improved9", 20.0),
            agg_row("u6000_3-il2cpp", "legacy", 90.0),  # improved9 が無い構成は選ばない
        ]
        self.assertEqual(pick_hero_label(agg), "u7000_0-coreclr")

    def test_pick_hero_label_default(self):
        self.assertEqual(pick_hero_label([]), DEFAULT_HERO_LABEL)
        self.assertEqual(DEFAULT_HERO_LABEL, "u6000_3-mono")


if __name__ == "__main__":
    unittest.main()
