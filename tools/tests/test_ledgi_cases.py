"""ケース表(#7)の一致を確かめる: LgCases.cs / lg_common.ps1 / tools/ledgi/__init__.py。"""
import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

from ledgi import (  # noqa: E402
    CAPTURE_CASES, CAPTURE_LABELS, LABELS, MEASURE_CASES, SHOT_ONLY_CASES, SHOT_TIMES)

CS = ROOT / "LedGiBench" / "Runtime" / "LgCases.cs"
PS1 = ROOT / "tools" / "winpc" / "lg_common.ps1"
UPSTREAM = ROOT / "LedGiBench" / "upstream.json"


def ps1_list(name):
    text = PS1.read_text(encoding="utf-8-sig")
    m = re.search(r"\$" + name + r"\s*=\s*@\(([^)]*)\)", text)
    assert m, f"{name} not found in lg_common.ps1"
    return re.findall(r"'([^']*)'", m.group(1))


class CasesTest(unittest.TestCase):
    def test_cs_ids_match_python(self):
        ids = re.findall(r'Id\s*=\s*"([^"]+)"', CS.read_text(encoding="utf-8-sig"))
        self.assertEqual(ids, MEASURE_CASES + SHOT_ONLY_CASES)

    def test_ps1_measure_cases(self):
        self.assertEqual(ps1_list("LgMeasureCases"), MEASURE_CASES)

    def test_ps1_shot_only_cases(self):
        self.assertEqual(ps1_list("LgShotOnlyCases"), SHOT_ONLY_CASES)

    def test_ps1_capture(self):
        self.assertEqual(ps1_list("LgCaptureLabels"), CAPTURE_LABELS)
        self.assertEqual(ps1_list("LgCaptureCases"), CAPTURE_CASES)

    def test_ps1_labels(self):
        text = PS1.read_text(encoding="utf-8-sig")
        labels = re.findall(r"Label = '([^']+)'", text)
        self.assertEqual(labels, LABELS)

    def test_shot_times(self):
        text = CS.read_text(encoding="utf-8-sig")
        m = re.search(r"ShotTimes\s*=\s*\{([^}]*)\}", text)
        self.assertIsNotNone(m)
        times = [float(x.strip().rstrip("fF")) for x in m.group(1).split(",") if x.strip()]
        self.assertEqual(times, SHOT_TIMES)

    def test_upstream_commit(self):
        info = json.loads(UPSTREAM.read_text(encoding="utf-8"))
        self.assertRegex(info["commit"], r"^[0-9a-f]{40}$")


if __name__ == "__main__":
    unittest.main()
