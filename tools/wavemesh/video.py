"""撮影の走行の capture.mp4 から、紹介用の動画と GIF を作る。

使い方: python -m wavemesh.video <run_dir> --ffmpeg <ffmpeg のパス> [--labels a b c d]
入力: raw/<label>/<variant>/capture_r1/{capture.mp4, capture_start.txt, events.csv}
出力:
  hero.mp4                  1920x540。pick_hero_label の構成の legacy(左)と improved9(右)
  hero.gif                  hero.mp4 から作る。10,000,000 B を超えたら hero_small.gif も作る
  wave_legacy_2x2.mp4       1920x1080。legacy を 4 構成で 2x2
  wave_improved9_2x2.mp4    同上(improved9)
  wave_2x4.mp4              3840x1080。行が書き方、列が LABELS
入力が欠けた出力は飛ばして stderr に書く。
"""
import argparse
import csv
import os
import subprocess
import sys

from csbench.video import FONT

from . import LABELS, VARIANT_TITLES, VARIANTS
from .aggregate import read_aggregate

CAPTURE_DIR = "capture_r1"
LEAD_MS = 10000          # run 開始から 10 秒後から切り出す
HERO_SEC = 12
GRID_SEC = 20
FPS = 60
CELL_W, CELL_H = 960, 540
GIF_MAX_BYTES = 10000000
DEFAULT_HERO_LABEL = "u6000_3-mono"


def segment_offset(events, capture_start_ms, lead_ms=LEAD_MS):
    """events の phase == run の utc_ms + lead_ms - capture_start_ms を秒で返す。無ければ None。"""
    for e in events:
        if e.get("phase") == "run" and e.get("utc_ms") is not None:
            return (e["utc_ms"] + lead_ms - capture_start_ms) / 1000.0
    return None


def _drawtext_escape(text):
    return text.replace("\\", "\\\\").replace(":", "\\:").replace("'", "")


def _drawtext(title, size=32):
    return (f"drawtext=fontfile='{FONT}':text='{_drawtext_escape(title)}':x=(w-text_w)/2:y=10:"
            f"fontsize={size}:fontcolor=white:box=1:boxcolor=black@0.6:boxborderw=8")


def _inputs(inputs, duration):
    cmd = []
    for path, off in inputs:
        cmd += ["-ss", f"{off:.3f}", "-t", f"{duration:g}", "-i", path]
    return cmd


def build_hero_cmd(ffmpeg, left, right, title, out, duration=HERO_SEC):
    """left / right: (path, offset_sec)。純関数(ffmpeg は実行しない)。"""
    cmd = [ffmpeg, "-hide_banner", "-y"] + _inputs([left, right], duration)
    fc = (f"[0:v]scale={CELL_W}:{CELL_H},setsar=1,fps={FPS}[l];"
          f"[1:v]scale={CELL_W}:{CELL_H},setsar=1,fps={FPS}[r];"
          f"[l][r]hstack=inputs=2[s];[s]{_drawtext(title)}[o]")
    cmd += ["-filter_complex", fc, "-map", "[o]", "-an", "-c:v", "libx264", "-crf", "20",
            "-pix_fmt", "yuv420p", "-r", str(FPS), out]
    return cmd


def build_gif_cmd(ffmpeg, src, out, fps=30, width=960, duration=None):
    """src(hero.mp4)から GIF を作る。duration があれば先頭からその秒数だけ。"""
    vf = (f"fps={fps},scale={width}:-1:flags=lanczos,split[a][b];"
          "[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=3")
    cmd = [ffmpeg, "-hide_banner", "-y"]
    if duration is not None:
        cmd += ["-t", f"{duration:g}"]
    cmd += ["-i", src, "-vf", vf, out]
    return cmd


def build_grid_cmd(ffmpeg, inputs, cols, rows, out, duration=GRID_SEC, title=None):
    """inputs: [(path, offset_sec)] を cols x rows に並べる(左から右、上から下)。純関数。"""
    n = cols * rows
    if len(inputs) != n:
        raise ValueError(f"inputs must have {n} items")
    cmd = [ffmpeg, "-hide_banner", "-y"] + _inputs(inputs, duration)
    scaled = "".join(f"[{i}:v]scale={CELL_W}:{CELL_H},setsar=1,fps={FPS}[v{i}];" for i in range(n))
    layout = "|".join(f"{(i % cols) * CELL_W}_{(i // cols) * CELL_H}" for i in range(n))
    stack = "".join(f"[v{i}]" for i in range(n)) + f"xstack=inputs={n}:layout={layout}"
    if title:
        fc = scaled + stack + "[s];[s]" + _drawtext(title) + "[o]"
    else:
        fc = scaled + stack + "[o]"
    cmd += ["-filter_complex", fc, "-map", "[o]", "-an", "-c:v", "libx264", "-crf", "18",
            "-pix_fmt", "yuv420p", "-r", str(FPS), out]
    return cmd


def pick_hero_label(agg, candidates=None):
    """legacy.frame_ms_p99 - improved9.frame_ms_p99 が最大の label。データが無ければ既定。"""
    best, best_diff = None, None
    for label in (candidates or LABELS):
        lg = imp = None
        for r in agg:
            if r.get("label") != label:
                continue
            if r.get("variant") == "legacy":
                lg = r.get("frame_ms_p99_median")
            elif r.get("variant") == "improved9":
                imp = r.get("frame_ms_p99_median")
        if lg is None or imp is None:
            continue
        diff = lg - imp
        if best_diff is None or diff > best_diff:
            best, best_diff = label, diff
    return best or DEFAULT_HERO_LABEL


def _load_capture(run_dir, label, variant):
    d = os.path.join(run_dir, "raw", label, variant, CAPTURE_DIR)
    mp4 = os.path.join(d, "capture.mp4")
    start = os.path.join(d, "capture_start.txt")
    ev = os.path.join(d, "events.csv")
    if not (os.path.isfile(mp4) and os.path.isfile(start) and os.path.isfile(ev)):
        return None
    with open(start, encoding="utf-8-sig") as f:
        start_ms = int(f.read().strip())
    with open(ev, newline="", encoding="utf-8-sig") as f:
        events = []
        for r in csv.DictReader(f):
            r["utc_ms"] = int(r["utc_ms"]) if r.get("utc_ms") else None
            events.append(r)
    off = segment_offset(events, start_ms)
    if off is None or off < 0:
        return None
    return mp4, off


def _collect(run_dir, pairs):
    """[(label, variant)] の入力。1 つでも欠けたら None。"""
    items = []
    for label, variant in pairs:
        c = _load_capture(run_dir, label, variant)
        if c is None:
            return None
        items.append(c)
    return items


def _run(cmd):
    subprocess.run(cmd, check=True)


def main(argv):
    ap = argparse.ArgumentParser(prog="wavemesh.video")
    ap.add_argument("run_dir")
    ap.add_argument("--ffmpeg", default="ffmpeg")
    ap.add_argument("--labels", nargs="+", default=None)
    a = ap.parse_args(argv)
    labels = LABELS
    if a.labels:
        labels = [x for s in a.labels for x in s.split(",") if x]
    rd = a.run_dir
    made = 0

    # hero.mp4 と GIF
    agg_path = os.path.join(rd, "wave_aggregate.csv")
    agg = read_aggregate(agg_path) if os.path.isfile(agg_path) else []
    hero_label = pick_hero_label(agg, labels)
    items = _collect(rd, [(hero_label, v) for v in VARIANTS])
    if items is None:
        print(f"[video] skip hero: need captures for {hero_label}", file=sys.stderr)
    else:
        title = f"{hero_label}   left: {VARIANT_TITLES['legacy']}   right: {VARIANT_TITLES['improved9']}"
        hero = os.path.join(rd, "hero.mp4")
        _run(build_hero_cmd(a.ffmpeg, items[0], items[1], title, hero))
        made += 1
        gif = os.path.join(rd, "hero.gif")
        _run(build_gif_cmd(a.ffmpeg, hero, gif))
        made += 1
        if os.path.getsize(gif) > GIF_MAX_BYTES:
            _run(build_gif_cmd(a.ffmpeg, hero, os.path.join(rd, "hero_small.gif"),
                               fps=20, width=720, duration=10))
            made += 1

    # 2x2(書き方ごと)
    for variant in VARIANTS:
        if len(labels) != 4:
            print(f"[video] skip wave_{variant}_2x2: need 4 labels", file=sys.stderr)
            continue
        items = _collect(rd, [(l, variant) for l in labels])
        if items is None:
            print(f"[video] skip wave_{variant}_2x2: need captures for {variant}", file=sys.stderr)
            continue
        _run(build_grid_cmd(a.ffmpeg, items, 2, 2, os.path.join(rd, f"wave_{variant}_2x2.mp4"),
                            title=VARIANT_TITLES[variant]))
        made += 1

    # 2x4(行が書き方、列が label)
    items = _collect(rd, [(l, v) for v in VARIANTS for l in labels])
    if items is None:
        print("[video] skip wave_2x4: need captures for all labels and variants", file=sys.stderr)
    else:
        _run(build_grid_cmd(a.ffmpeg, items, len(labels), len(VARIANTS), os.path.join(rd, "wave_2x4.mp4")))
        made += 1

    print(f"[video] {made} outputs")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
