"""撮影の走行の capture.mp4 から、シナリオごとの紹介の段を切り出して 2x2 の比較動画にする。

使い方: python -m csbench.video <run_dir> --ffmpeg <ffmpeg のパス>
入力: raw/<label>/capture_r1/{capture.mp4, capture_start.txt, events.csv}
出力: compare_2x2_present.mp4(1920x1080、30fps)
並び: 左上 u6000_3-mono、右上 u6000_3-il2cpp、左下 u7000_0-coreclr、右下 u7000_0-il2cpp
"""
import argparse
import csv
import os
import subprocess
import sys

from . import LABELS, SCENARIOS

CAPTURE_DIR = "capture_r1"
SEGMENT_SEC = 6
LEAD_MS = 1000  # 紹介の開始(present)から 1 秒後(スクリーンショットを撮る頃)から切り出す
FONT = "C\\:/Windows/Fonts/arial.ttf"


def segment_offset(events, capture_start_ms, scenario, lead_ms=LEAD_MS):
    """events の phase == present の utc_ms + lead_ms - capture_start_ms を秒で返す。無ければ None。"""
    for e in events:
        if e.get("phase") == "present" and e.get("scenario") == scenario and e.get("utc_ms") is not None:
            return (e["utc_ms"] + lead_ms - capture_start_ms) / 1000.0
    return None


def _drawtext_escape(text):
    return text.replace("\\", "\\\\").replace(":", "\\:").replace("'", "")


def build_stage_cmd(ffmpeg, inputs, duration, title, out):
    """inputs: [(path, offset_sec)] x 4。純関数(ffmpeg は実行しない)。"""
    if len(inputs) != 4:
        raise ValueError("inputs must have 4 items")
    cmd = [ffmpeg, "-hide_banner", "-y"]
    for path, off in inputs:
        cmd += ["-ss", f"{off:.3f}", "-t", f"{duration:g}", "-i", path]
    scaled = "".join(f"[{i}:v]scale=960:540,setsar=1,fps=30[v{i}];" for i in range(4))
    stack = "[v0][v1][v2][v3]xstack=inputs=4:layout=0_0|w0_0|0_h0|w0_h0[s];"
    text = f"drawtext=fontfile='{FONT}':text='{_drawtext_escape(title)}':x=(w-text_w)/2:y=10:fontsize=36:fontcolor=white:box=1:boxcolor=black@0.6:boxborderw=8"
    cmd += ["-filter_complex", scaled + stack + f"[s]{text}[o]", "-map", "[o]",
            "-an", "-c:v", "libx264", "-crf", "18", "-pix_fmt", "yuv420p", "-r", "30", out]
    return cmd


def build_concat_cmd(ffmpeg, list_file, out):
    return [ffmpeg, "-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", list_file, "-c", "copy", out]


def _load_capture(run_dir, label):
    d = os.path.join(run_dir, "raw", label, CAPTURE_DIR)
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
    return mp4, start_ms, events


def main(argv):
    ap = argparse.ArgumentParser(prog="csbench.video")
    ap.add_argument("run_dir")
    ap.add_argument("--ffmpeg", default="ffmpeg")
    a = ap.parse_args(argv)

    caps = {l: _load_capture(a.run_dir, l) for l in LABELS}
    tmp = os.path.join(a.run_dir, "raw", "_video_tmp")
    os.makedirs(tmp, exist_ok=True)
    segs = []
    for sc, name in SCENARIOS.items():
        inputs = []
        for l in LABELS:
            c = caps[l]
            off = segment_offset(c[2], c[1], sc) if c else None
            if off is None or off < 0:
                break
            inputs.append((c[0], off))
        if len(inputs) != 4:
            print(f"[video] skip {sc}: need 4 captures with a present event", file=sys.stderr)
            continue
        seg = os.path.join(tmp, f"seg_{sc}.mp4")
        subprocess.run(build_stage_cmd(a.ffmpeg, inputs, SEGMENT_SEC, f"{sc} {name}", seg), check=True)
        segs.append(seg)
    if not segs:
        print("[video] no segments", file=sys.stderr)
        return 1
    list_file = os.path.join(tmp, "list.txt")
    with open(list_file, "w", encoding="utf-8", newline="") as f:
        for s in segs:
            # concat はリストのファイルの場所を基準に相対パスを解くので、絶対パスで書く
            f.write("file '" + os.path.abspath(s).replace("\\", "/") + "'\n")
    subprocess.run(build_concat_cmd(a.ffmpeg, list_file, os.path.join(a.run_dir, "compare_2x2_present.mp4")), check=True)
    print(f"[video] {len(segs)} segments")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
