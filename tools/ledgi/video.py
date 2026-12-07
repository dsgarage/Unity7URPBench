"""撮影の走行の capture.mp4 から、左右に並べた動画と GIF を作る。

使い方: python -m ledgi.video <run_dir> --ffmpeg <ffmpeg のパス> [--labels <left> <right>] [--cases a b c]
入力: raw/<label>/<case>/capture_r1/{capture.mp4, capture_start.txt, events.csv}
出力:
  compare_<case>.mp4  1920x540、60fps、H.264。左が left、右が right。長さ 20 秒
  compare_set-shadow-fog.gif  10,000,000 B を超えたら compare_set-shadow-fog_small.gif(fps=20, width=720, 10 秒)も作る
入力が欠けたケースは飛ばして stderr に書く。
"""
import argparse
import os
import subprocess
import sys

from wavemesh.video import build_gif_cmd, build_hero_cmd, segment_offset

from . import CAPTURE_CASES, CAPTURE_LABELS
from . import runs as rn

CAPTURE_DIR = "capture_r1"
LEAD_MS = 5000
DURATION = 20
GIF_CASE = "set-shadow-fog"
GIF_MAX_BYTES = 10000000
LEFT_TITLE = "L: 6000.3.28f1 Mono"
RIGHT_TITLE = "R: 7000.0.0a23 CoreCLR"


def build_compare_cmd(ffmpeg, left, right, case, out, duration=DURATION):
    """left / right: (path, offset_sec)。wavemesh.video.build_hero_cmd を使う。純関数。"""
    title = f"{case}  {LEFT_TITLE}  {RIGHT_TITLE}"
    return build_hero_cmd(ffmpeg, left, right, title, out, duration=duration)


def load_capture(run_dir, label, case):
    """(mp4, offset_sec)。ファイルが欠けている・開始より前になるときは None。"""
    d = os.path.join(run_dir, "raw", label, case, CAPTURE_DIR)
    mp4 = os.path.join(d, "capture.mp4")
    start = os.path.join(d, "capture_start.txt")
    ev = os.path.join(d, "events.csv")
    if not (os.path.isfile(mp4) and os.path.isfile(start) and os.path.isfile(ev)):
        return None
    with open(start, encoding="utf-8-sig") as f:
        start_ms = int(f.read().strip())
    off = segment_offset(rn.read_events(ev), start_ms, LEAD_MS)
    if off is None or off < 0:
        return None
    return mp4, off


def capture_pairs(run_dir, cases, left_label, right_label):
    """[(case, (mp4, off), (mp4, off))]。左右どちらかが欠けたケースは出力から外す。"""
    out = []
    for case in cases:
        l = load_capture(run_dir, left_label, case)
        r = load_capture(run_dir, right_label, case)
        if l is not None and r is not None:
            out.append((case, l, r))
    return out


def _run(cmd):
    subprocess.run(cmd, check=True)


def main(argv):
    ap = argparse.ArgumentParser(prog="ledgi.video")
    ap.add_argument("run_dir")
    ap.add_argument("--ffmpeg", default="ffmpeg")
    ap.add_argument("--labels", nargs=2, default=None, metavar=("LEFT", "RIGHT"))
    ap.add_argument("--cases", nargs="+", default=None)
    a = ap.parse_args(argv)
    left, right = a.labels or CAPTURE_LABELS
    cases = [x for s in (a.cases or CAPTURE_CASES) for x in s.split(",") if x]
    rd = a.run_dir
    pairs = capture_pairs(rd, cases, left, right)
    for case in cases:
        if case not in [p[0] for p in pairs]:
            print(f"[video] skip {case}: need captures for {left} and {right}", file=sys.stderr)
    made = 0
    for case, l, r in pairs:
        mp4 = os.path.join(rd, f"compare_{case}.mp4")
        _run(build_compare_cmd(a.ffmpeg, l, r, case, mp4))
        made += 1
        if case == GIF_CASE:
            gif = os.path.join(rd, f"compare_{case}.gif")
            _run(build_gif_cmd(a.ffmpeg, mp4, gif))
            made += 1
            if os.path.getsize(gif) > GIF_MAX_BYTES:
                _run(build_gif_cmd(a.ffmpeg, mp4, os.path.join(rd, f"compare_{case}_small.gif"),
                                   fps=20, width=720, duration=10))
                made += 1
    print(f"[video] {made} outputs")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
