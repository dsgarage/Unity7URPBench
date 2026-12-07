"""集計のグラフ(PNG)を作る。matplotlib が要る。文字は ASCII だけ。

使い方: python -m ledgi.plot <run_dir>
入力: ledgi_aggregate.csv、raw/<label>/<case>/measure_r1/ftm.csv
出力:
  charts/gpu_ms_p50.png、charts/cpu_main_ms_p50.png、charts/fps_avg.png
      x がケース、ケースごとに 4 構成の棒、誤差棒は周の min..max
  charts/timeline_<case>.png  計測 r1 の gpu_ms を 30 サンプルの移動中央値にした線を 4 本
"""
import csv
import os
import statistics
import sys

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

from . import COLORS, LABELS, MEASURE_CASES  # noqa: E402
from . import runs as rn  # noqa: E402

FIG_W, FIG_H, DPI = 16, 9, 100
MEDIAN_WINDOW = 30
BAR_CHARTS = [
    ("gpu_ms_p50", "GPU ms p50 (median of runs, bars = min..max)"),
    ("cpu_main_ms_p50", "CPU main thread ms p50 (median of runs, bars = min..max)"),
    ("fps_avg", "fps average (median of runs, bars = min..max)"),
]


def _save(fig, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    fig.tight_layout()
    fig.savefig(path, dpi=DPI)
    plt.close(fig)


def moving_median(values, window=MEDIAN_WINDOW):
    """各点について、その点を末尾とする直近 window 個の中央値(先頭付近は足りない分だけ)。純関数。"""
    return [statistics.median(values[max(0, i - window + 1):i + 1]) for i in range(len(values))]


def read_aggregate(path):
    rows = []
    with open(path, newline="", encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            out = {}
            for k, v in r.items():
                if k in ("label", "version", "backend", "case"):
                    out[k] = v
                elif k in ("runs", "runs_invalid"):
                    out[k] = int(v)
                else:
                    out[k] = float(v) if v not in (None, "") else None
            rows.append(out)
    return rows


def plot_bars(agg, metric, title, path):
    cases = [c for c in MEASURE_CASES if any(r["case"] == c for r in agg)]
    labels = [l for l in LABELS if any(r["label"] == l for r in agg)]
    if not cases or not labels:
        return False
    fig, ax = plt.subplots(figsize=(FIG_W, FIG_H), dpi=DPI)
    width = 0.8 / len(labels)
    for j, label in enumerate(labels):
        xs, vals, lo, hi = [], [], [], []
        for i, case in enumerate(cases):
            r = next((r for r in agg if r["label"] == label and r["case"] == case), None)
            med = r.get(f"{metric}_median") if r else None
            xs.append(i + (j - (len(labels) - 1) / 2) * width)
            vals.append(med if med is not None else 0.0)
            mn = r.get(f"{metric}_min") if r else None
            mx = r.get(f"{metric}_max") if r else None
            lo.append(max(0.0, med - mn) if med is not None and mn is not None else 0.0)
            hi.append(max(0.0, mx - med) if med is not None and mx is not None else 0.0)
        ax.bar(xs, vals, width, yerr=[lo, hi], capsize=3, color=COLORS.get(label), label=label)
    ax.set_xticks(range(len(cases)))
    ax.set_xticklabels(cases, rotation=20, ha="right")
    ax.set_title(title)
    ax.grid(True, axis="y", alpha=0.3)
    ax.legend(loc="best")
    _save(fig, path)
    return True


def _timeline_series(run_dir):
    """{case: {label: [gpu_ms の移動中央値]}}。measure_r1 の ftm の run 区間、gpu_ms > 0 だけ。"""
    out = {}
    for label, case, mode, k, path in rn.run_dirs(run_dir):
        if mode != "measure" or k != 1 or not os.path.isfile(os.path.join(path, "ftm.csv")):
            continue
        gpu = [r["gpu_ms"] for r in rn.read_ftm(path)
               if r.get("phase") == "run" and (r.get("gpu_ms") or 0) > 0]
        if gpu:
            out.setdefault(case, {})[label] = moving_median(gpu)
    return out


def plot_timeline(case, series, path):
    fig, ax = plt.subplots(figsize=(FIG_W, FIG_H), dpi=DPI)
    for label in LABELS:
        ys = series.get(label)
        if ys:
            ax.plot(range(len(ys)), ys, color=COLORS.get(label), linewidth=1.2, label=label)
    ax.set_title(f"{case}: GPU ms (moving median, {MEDIAN_WINDOW} samples), run 1")
    ax.set_xlabel("sample")
    ax.set_ylabel("ms")
    ax.grid(True, alpha=0.3)
    ax.legend(loc="upper right")
    _save(fig, path)


def main(argv):
    if len(argv) != 1:
        print("usage: python -m ledgi.plot <run_dir>", file=sys.stderr)
        return 2
    rd = argv[0]
    charts = os.path.join(rd, "charts")
    agg_path = os.path.join(rd, "ledgi_aggregate.csv")
    bars = 0
    if os.path.isfile(agg_path):
        agg = read_aggregate(agg_path)
        for metric, title in BAR_CHARTS:
            if plot_bars(agg, metric, title, os.path.join(charts, f"{metric}.png")):
                bars += 1
    tl = _timeline_series(rd)
    for case in MEASURE_CASES:
        if case in tl:
            plot_timeline(case, tl[case], os.path.join(charts, f"timeline_{case}.png"))
    print(f"[plot] bars={bars} timelines={len(tl)}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
