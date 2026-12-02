"""measure_r1 の shot.png を 2 行(書き方)x 4 列(LABELS)に並べる。Pillow が要る。

使い方: python -m wavemesh.sheet <run_dir>
入力: raw/<label>/<variant>/measure_r1/shot.png
出力: sheets/wave_2x4.jpg(1920x540、quality 90)。行が書き方、列が LABELS
"""
import os
import sys

from PIL import Image, ImageDraw

from . import LABELS, VARIANTS

CELL = (480, 270)


def shot_path(run_dir, label, variant):
    return os.path.join(run_dir, "raw", label, variant, "measure_r1", "shot.png")


def make_sheet(run_dir, out_path, labels=None):
    """8 枠すべて無ければ作らず False。欠けた枠は黒地に missing: <label>/<variant>。"""
    labels = labels or LABELS
    paths = {(l, v): shot_path(run_dir, l, v) for l in labels for v in VARIANTS}
    if not any(os.path.isfile(p) for p in paths.values()):
        return False
    sheet = Image.new("RGB", (CELL[0] * len(labels), CELL[1] * len(VARIANTS)), (0, 0, 0))
    d = ImageDraw.Draw(sheet)
    for r, variant in enumerate(VARIANTS):
        for c, label in enumerate(labels):
            x, y = c * CELL[0], r * CELL[1]
            p = paths[(label, variant)]
            if os.path.isfile(p):
                with Image.open(p) as im:
                    sheet.paste(im.convert("RGB").resize(CELL, Image.LANCZOS), (x, y))
            else:
                text = f"missing: {label}/{variant}"
                w = d.textlength(text)
                d.text((x + (CELL[0] - w) / 2, y + CELL[1] / 2), text, fill=(200, 200, 200))
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    sheet.save(out_path, "JPEG", quality=90)
    return True


def main(argv):
    if not argv:
        print("usage: python -m wavemesh.sheet <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    ok = make_sheet(run_dir, os.path.join(run_dir, "sheets", "wave_2x4.jpg"))
    print(f"[sheet] {'1 sheet' if ok else 'no shots'}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
