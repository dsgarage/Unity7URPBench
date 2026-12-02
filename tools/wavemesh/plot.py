"""フレーム時間と要約のグラフ(PNG)を作る。matplotlib が要る。

使い方: python -m wavemesh.plot <run_dir>
入力: raw/<label>/<variant>/measure_r1/frames.csv、wave_aggregate.csv
出力:
  charts/frametime_<label>.png  1600x900。上が legacy、下が improved9。
  charts/summary.png            1600x900。frame_ms_p99 / script_ms_mean / gc_per_min の 3 列
"""
import os
import sys

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

from . import COLORS, EXTRA_LABELS, LABELS, VARIANT_TITLES, VARIANTS  # noqa: E402
from . import frames as fr  # noqa: E402
from .aggregate import read_aggregate  # noqa: E402

FIG_W, FIG_H, DPI = 16, 9, 100
FRAME_GRAY = "#5B6B7A"
SUMMARY_METRICS = [
    ("frame_ms_p99_median", "frame_ms p99 (ms)"),
    ("script_ms_mean_median", "script_ms mean (ms)"),
    ("gc_per_min_median", "GC per minute"),
]


def _save(fig, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    fig.tight_layout()
    fig.savefig(path, dpi=DPI)
    plt.close(fig)


def _measure_r1(run_dir):
    """{(label, variant): run 区間のフレームの行}"""
    out = {}
    for label, variant, mode, k, path in fr.run_dirs(run_dir):
        if mode != "measure" or k != 1 or not os.path.isfile(os.path.join(path, "frames.csv")):
            continue
        rows = [r for r in fr.read_frames(path) if r.get("phase") == "run"]
        if rows:
            out[(label, variant)] = rows
    return out


def plot_frametime(label, series, path):
    """series: {variant: 行のリスト}。無い書き方の段は文字だけの空の枠にする。"""
    fig, axes = plt.subplots(2, 1, figsize=(FIG_W, FIG_H), dpi=DPI, sharex=False)
    for ax, variant in zip(axes, VARIANTS):
        rows = series.get(variant)
        ax.set_title(f"{label}: {VARIANT_TITLES[variant]}", fontsize=12)
        if not rows:
            ax.text(0.5, 0.5, "missing", ha="center", va="center", transform=ax.transAxes)
            continue
        xs = [r["t_ms"] / 1000.0 if r.get("t_ms") is not None else i for i, r in enumerate(rows)]
        ax.plot(xs, [r["frame_ms"] for r in rows], color=FRAME_GRAY, linewidth=0.8, label="frame_ms")
        ax.plot(xs, [r["script_ms"] or 0.0 for r in rows], color=COLORS["improved9"],
                linewidth=0.8, label="script_ms")
        gx = [x for x, r in zip(xs, rows) if (r.get("gc0_delta") or 0) > 0]
        gy = [r["frame_ms"] for r in rows if (r.get("gc0_delta") or 0) > 0]
        if gx:
            ax.scatter(gx, gy, s=14, color=COLORS["gc"], zorder=3, label="GC frame")
        ax.axhline(16.7, color="#9AA0A6", linestyle="--", linewidth=1)
        ax.set_ylabel("ms")
        ax.grid(True, alpha=0.3)
        ax.legend(loc="upper right", fontsize=9)
    axes[-1].set_xlabel("time (s)")
    _save(fig, path)


def plot_summary(agg, path):
    """agg: wave_aggregate の行。x は label、棒は書き方ごとに 2 本。"""
    labels = [l for l in LABELS + EXTRA_LABELS if any(r["label"] == l for r in agg)]
    if not labels:
        return False
    fig, axes = plt.subplots(1, 3, figsize=(FIG_W, FIG_H), dpi=DPI)
    width = 0.38
    for ax, (key, title) in zip(axes, SUMMARY_METRICS):
        for j, variant in enumerate(VARIANTS):
            vals = []
            for l in labels:
                v = next((r.get(key) for r in agg if r["label"] == l and r["variant"] == variant), None)
                vals.append(v if v is not None else 0.0)
            xs = [i + (j - 0.5) * width for i in range(len(labels))]
            ax.bar(xs, vals, width, color=COLORS[variant], label=VARIANT_TITLES[variant])
        ax.set_xticks(range(len(labels)))
        ax.set_xticklabels(labels, rotation=30, ha="right", fontsize=9)
        ax.set_title(title)
        ax.grid(True, axis="y", alpha=0.3)
        ax.legend(loc="best", fontsize=8)
    _save(fig, path)
    return True


def main(argv):
    if not argv:
        print("usage: python -m wavemesh.plot <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    charts = os.path.join(run_dir, "charts")
    data = _measure_r1(run_dir)
    made = 0
    for label in LABELS + EXTRA_LABELS:
        series = {v: data[(label, v)] for v in VARIANTS if (label, v) in data}
        if not series:
            continue
        plot_frametime(label, series, os.path.join(charts, f"frametime_{label}.png"))
        made += 1
    agg_path = os.path.join(run_dir, "wave_aggregate.csv")
    summary = False
    if os.path.isfile(agg_path):
        summary = plot_summary(read_aggregate(agg_path), os.path.join(charts, "summary.png"))
    print(f"[plot] frametime={made} summary={'yes' if summary else 'no'}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
