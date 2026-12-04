"""撮影の走行のスクリーンショットを 4 構成で 2x2 に並べる。Pillow が要る。

使い方: python -m csbench.sheet <run_dir>
入力: raw/<label>/capture_r1/shots/<S>.png
出力: sheets/<S>_2x2.jpg(1920x1080、quality 90)
並び: 左上 u6000_3-mono、右上 u6000_3-il2cpp、左下 u7000_0-coreclr、右下 u7000_0-il2cpp
"""
import os
import sys

from PIL import Image, ImageDraw

from . import LABELS, SCENARIOS

CELL = (960, 540)
CAPTURE_DIR = "capture_r1"


def shot_path(run_dir, label, scenario):
    return os.path.join(run_dir, "raw", label, CAPTURE_DIR, "shots", f"{scenario}.png")


def make_sheet(run_dir, scenario, out_path):
    """1 シナリオ分。4 枚とも無ければ作らず False。欠けた枠は黒地に missing: <label>。"""
    paths = {l: shot_path(run_dir, l, scenario) for l in LABELS}
    if not any(os.path.isfile(p) for p in paths.values()):
        return False
    sheet = Image.new("RGB", (CELL[0] * 2, CELL[1] * 2), (0, 0, 0))
    for i, label in enumerate(LABELS):
        x, y = (i % 2) * CELL[0], (i // 2) * CELL[1]
        p = paths[label]
        if os.path.isfile(p):
            with Image.open(p) as im:
                sheet.paste(im.convert("RGB").resize(CELL, Image.LANCZOS), (x, y))
        else:
            d = ImageDraw.Draw(sheet)
            text = f"missing: {label}"
            w = d.textlength(text)
            d.text((x + (CELL[0] - w) / 2, y + CELL[1] / 2), text, fill=(200, 200, 200))
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    sheet.save(out_path, "JPEG", quality=90)
    return True


def main(argv):
    if not argv:
        print("usage: python -m csbench.sheet <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    made = 0
    for sc in SCENARIOS:
        if make_sheet(run_dir, sc, os.path.join(run_dir, "sheets", f"{sc}_2x2.jpg")):
            made += 1
    print(f"[sheet] {made} sheets")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
