import csv
import math
import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

try:
    from PIL import Image
    from ledgi import imgdiff
except ImportError:  # Pillow / numpy が無い環境では飛ばす
    imgdiff = None


@unittest.skipIf(imgdiff is None, "Pillow/numpy not installed")
class DiffStatsTest(unittest.TestCase):
    def test_same_image(self):
        a = Image.new("RGB", (4, 4), (10, 20, 30))
        s = imgdiff.diff_stats(a, a.copy())
        self.assertEqual(s["status"], "ok")
        self.assertEqual(s["mean_abs"], 0.0)
        self.assertEqual(s["max_abs"], 0)
        self.assertEqual(s["ratio_gt8"], 0.0)
        self.assertTrue(math.isinf(s["psnr_db"]))
        self.assertEqual((s["width"], s["height"]), (4, 4))

    def test_one_pixel_changed(self):
        a = Image.new("RGB", (4, 4), (0, 0, 0))
        b = a.copy()
        b.putpixel((1, 1), (30, 0, 0))
        s = imgdiff.diff_stats(a, b)
        self.assertAlmostEqual(s["mean_abs"], 30 / (16 * 3))
        self.assertEqual(s["max_abs"], 30)
        self.assertAlmostEqual(s["ratio_gt8"], 1 / 16)
        mse = 900 / 48
        self.assertAlmostEqual(s["psnr_db"], 10 * math.log10(255 ** 2 / mse))

    def test_threshold_is_strictly_greater_than_8(self):
        a = Image.new("RGB", (2, 1), (0, 0, 0))
        b = a.copy()
        b.putpixel((0, 0), (8, 0, 0))
        b.putpixel((1, 0), (0, 0, 9))
        self.assertAlmostEqual(imgdiff.diff_stats(a, b)["ratio_gt8"], 0.5)

    def test_size_mismatch(self):
        s = imgdiff.diff_stats(Image.new("RGB", (4, 4)), Image.new("RGB", (5, 4)))
        self.assertEqual(s, {"status": "size_mismatch"})

    def test_diff_image_gain_and_clip(self):
        a = Image.new("RGB", (2, 1), (0, 0, 0))
        b = a.copy()
        b.putpixel((0, 0), (5, 0, 0))
        b.putpixel((1, 0), (100, 0, 0))
        d = imgdiff.diff_image(a, b)
        self.assertEqual(d.getpixel((0, 0)), (40, 0, 0))
        self.assertEqual(d.getpixel((1, 0)), (255, 0, 0))

    def test_compare_sheet_size_and_file(self):
        a = Image.new("RGB", (320, 180), (10, 10, 10))
        b = Image.new("RGB", (320, 180), (20, 10, 10))
        with tempfile.TemporaryDirectory() as d:
            out = os.path.join(d, "s", "x.jpg")
            sheet = imgdiff.make_compare_sheet(a, b, "A label", "B label", out)
            self.assertEqual(sheet.size, (960 * 3, 540 + 32))
            self.assertTrue(os.path.isfile(out))
            with Image.open(out) as im:
                self.assertEqual(im.size, (2880, 572))
                self.assertEqual(im.format, "JPEG")

    def test_compare_sheet_custom_cell_and_mismatch(self):
        a = Image.new("RGB", (100, 100))
        b = Image.new("RGB", (50, 50))
        with tempfile.TemporaryDirectory() as d:
            sheet = imgdiff.make_compare_sheet(a, b, "a", "b", os.path.join(d, "x.jpg"), cell=(160, 90))
            self.assertEqual(sheet.size, (480, 90 + 32))

    def test_overview_size(self):
        a = Image.new("RGB", (320, 180))
        with tempfile.TemporaryDirectory() as d:
            rows = [(f"case{i}", a, a) for i in range(7)]
            sheet = imgdiff.make_overview(rows, os.path.join(d, "o.jpg"))
            self.assertEqual(sheet.size, (480 * 3, 32 + 270 * 7))

    def test_main_writes_csv_and_sheets(self):
        with tempfile.TemporaryDirectory() as d:
            for label in ("u6000_3-mono", "u7000_0-coreclr"):
                for t in ("04", "11"):
                    p = os.path.join(d, "raw", label, "set-shadow", "measure_r1")
                    os.makedirs(p, exist_ok=True)
                    Image.new("RGB", (64, 36), (5, 5, 5)).save(os.path.join(p, f"shot_t{t}.png"))
            self.assertEqual(imgdiff.main([d]), 0)
            with open(os.path.join(d, "ledgi_imgdiff.csv"), newline="") as f:
                rows = list(csv.DictReader(f))
            self.assertEqual(len(rows), 7 * 2 * 4)
            ok = [r for r in rows if r["status"] == "ok"]
            self.assertEqual(len(ok), 2)  # set-shadow の版の比較 x 2 時刻
            self.assertTrue(all(r["pair_kind"] == "version" and r["psnr_db"] == "inf" for r in ok))
            self.assertTrue(all(r["status"] in ("ok", "missing") for r in rows))
            self.assertTrue(os.path.isfile(os.path.join(d, "sheets", "set-shadow_t04.jpg")))
            self.assertTrue(os.path.isfile(os.path.join(d, "sheets", "overview_t11.jpg")))


if __name__ == "__main__":
    unittest.main()
