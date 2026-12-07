"""スクリーンショットの比較(版の比較とバックエンドの比較)。Pillow と numpy が要る。

使い方: python -m ledgi.imgdiff <run_dir>
入力: raw/<label>/<case>/measure_r1/shot_t04.png と shot_t11.png(min-volume だけ shot_r1/)
出力:
  ledgi_imgdiff.csv         case,t,pair_kind,a_label,b_label,width,height,mean_abs,max_abs,ratio_gt8,psnr_db,status
  sheets/<case>_t<TT>.jpg   主の組(VERSION_PAIRS の先頭)だけ。左から A | B | diff x8
  sheets/overview_t11.jpg   7 行(ケース)x 3 列、各 480x270
図・画像の文字は ASCII だけ。
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from csbench.csvio import write_csv

from . import BACKEND_PAIRS, MEASURE_CASES, SHOT_ONLY_CASES, SHOT_TIMES, VERSION_PAIRS
from .aggregate import shot_name

CSV_COLUMNS = ("case,t,pair_kind,a_label,b_label,width,height,"
               "mean_abs,max_abs,ratio_gt8,psnr_db,status").split(",")
BAND_H = 32
CELL = (960, 540)
OVERVIEW_CELL = (480, 270)
GAIN = 8
JPEG_QUALITY = 90
ALL_CASES = MEASURE_CASES + SHOT_ONLY_CASES


def _arr(img):
    return np.asarray(img.convert("RGB"), dtype=np.int16)


def diff_stats(a, b):
    """PIL の RGB 画像 2 枚の差の統計(dict)。純関数。大きさが違うときは {"status": "size_mismatch"}。"""
    if a.size != b.size:
        return {"status": "size_mismatch"}
    d = np.abs(_arr(a) - _arr(b))
    mse = float(np.mean(d.astype(np.float64) ** 2))
    return {
        "width": a.size[0],
        "height": a.size[1],
        "mean_abs": float(d.mean()),
        "max_abs": int(d.max()) if d.size else 0,
        "ratio_gt8": float((d.max(axis=2) > 8).mean()) if d.size else 0.0,
        "psnr_db": float("inf") if mse == 0 else 10.0 * float(np.log10(255.0 ** 2 / mse)),
        "status": "ok",
    }


def diff_image(a, b, gain=GAIN):
    """|a-b| x gain を 0..255 に切り詰めた RGB 画像。大きさが同じ前提。"""
    d = np.clip(np.abs(_arr(a) - _arr(b)) * gain, 0, 255).astype(np.uint8)
    return Image.fromarray(d, "RGB")


def _font(size):
    try:
        return ImageFont.load_default(size=size)
    except TypeError:
        return ImageFont.load_default()


def _band(draw, x, w, h, text, size=18):
    draw.rectangle([x, 0, x + w, h], fill=(0, 0, 0))
    draw.text((x + 8, max(0, (h - size) // 2 - 2)), text, fill=(255, 255, 255), font=_font(size))


def _cells(a, b, cell):
    if a.size == b.size:
        d = diff_image(a, b)
    else:
        d = Image.new("RGB", cell, (64, 0, 0))
    return [x.convert("RGB").resize(cell) for x in (a, b, d)]


def make_compare_sheet(a, b, title_a, title_b, out, cell=CELL):
    """A | B | diff x8 を横に並べ、上に 32px の帯を付けて JPEG(quality 90)で書く。戻り値は書いた画像。"""
    w, h = cell
    sheet = Image.new("RGB", (w * 3, h + BAND_H), (0, 0, 0))
    draw = ImageDraw.Draw(sheet)
    for i, (img, title) in enumerate(zip(_cells(a, b, cell), (title_a, title_b, f"diff x{GAIN}"))):
        sheet.paste(img, (i * w, BAND_H))
        _band(draw, i * w, w, BAND_H, title)
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    sheet.save(out, "JPEG", quality=JPEG_QUALITY)
    return sheet


def make_overview(rows, out, cell=OVERVIEW_CELL, titles=("A", "B", f"diff x{GAIN}")):
    """rows: [(case, a, b)] を縦に並べる(各行 A | B | diff x8)。先頭に列見出しの帯を付ける。"""
    w, h = cell
    sheet = Image.new("RGB", (w * 3, BAND_H + h * len(rows)), (0, 0, 0))
    draw = ImageDraw.Draw(sheet)
    for i, t in enumerate(titles):
        _band(draw, i * w, w, BAND_H, t)
    for r, (case, a, b) in enumerate(rows):
        y = BAND_H + r * h
        for i, img in enumerate(_cells(a, b, cell)):
            sheet.paste(img, (i * w, y))
        draw.rectangle([0, y, 130, y + 20], fill=(0, 0, 0))
        draw.text((4, y + 2), case, fill=(255, 255, 0), font=_font(14))
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    sheet.save(out, "JPEG", quality=JPEG_QUALITY)
    return sheet


def shot_path(run_dir, label, case, t):
    mode = "shot" if case in SHOT_ONLY_CASES else "measure"
    return os.path.join(run_dir, "raw", label, case, f"{mode}_r1", shot_name(t))


def _open(path):
    if not os.path.isfile(path):
        return None
    try:
        with Image.open(path) as im:
            return im.convert("RGB")
    except OSError:  # 壊れた画像は欠けとして扱う
        return None


def pairs():
    """[(pair_kind, a_label, b_label)]。版の比較 2 組、バックエンドの比較 2 組。"""
    return [("version", a, b) for _, a, b in VERSION_PAIRS] + [("backend", a, b) for a, b in BACKEND_PAIRS]


def main(argv):
    if len(argv) != 1:
        print("usage: python -m ledgi.imgdiff <run_dir>", file=sys.stderr)
        return 2
    rd = argv[0]
    rows, sheets = [], 0
    main_a, main_b = VERSION_PAIRS[0][1], VERSION_PAIRS[0][2]
    overview = []
    for case in ALL_CASES:
        for t in SHOT_TIMES:
            for kind, la, lb in pairs():
                a, b = _open(shot_path(rd, la, case, t)), _open(shot_path(rd, lb, case, t))
                row = {"case": case, "t": int(t), "pair_kind": kind, "a_label": la, "b_label": lb}
                if a is None or b is None:
                    row["status"] = "missing"
                else:
                    row.update(diff_stats(a, b))
                rows.append(row)
                if kind == "version" and la == main_a and a is not None and b is not None:
                    make_compare_sheet(a, b, f"{la} {case} t={int(t)}", f"{lb} {case} t={int(t)}",
                                       os.path.join(rd, "sheets", f"{case}_t{int(t):02d}.jpg"))
                    sheets += 1
                    if int(t) == 11:
                        overview.append((case, a, b))
    write_csv(os.path.join(rd, "ledgi_imgdiff.csv"), CSV_COLUMNS, rows)
    if overview:
        make_overview(overview, os.path.join(rd, "sheets", "overview_t11.jpg"),
                      titles=(main_a, main_b, f"diff x{GAIN}"))
    print(f"[imgdiff] rows={len(rows)} sheets={sheets}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
