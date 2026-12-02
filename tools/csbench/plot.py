"""aggregate.csv からグラフ(PNG)を作る。matplotlib が要る。

使い方: python -m csbench.plot <run_dir>
出力:
  charts/<label>/<S>.png    1 構成 x 1 シナリオ。左: 1 回あたりの割り当て、右: 1 要素あたりの時間
  charts/cross/<S>.png      構成をまたいだ legacy の比較 + u7000_0-coreclr の最良の改善(破線)
  charts/summary_variants_n10000.png, summary_runtimes_n10000.png, gc_per_10m.png
"""
import os
import sys

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

from . import COLORS, LABEL_COLORS, LABELS, SCENARIOS, TIERS, csvio  # noqa: E402
from .aggregate import scenario_num  # noqa: E402

SUMMARY_N = 10000
FIG_W, FIG_H, DPI = 16, 8, 100
# 要約グラフで 1 構成だけ選ぶときの優先順
_PREFER = ["u7000_0-coreclr", "u6000_3-mono", "u6000_3-il2cpp", "u7000_0-il2cpp"]
_BEST_LABEL = "u7000_0-coreclr"


def _variant_series(rows, label, scenario):
    """{variant: {"tier": t, "pts": [(n, alloc, ns, gc), ...]}}(n 昇順)"""
    out = {}
    for r in rows:
        if r["label"] != label or r["scenario"] != scenario:
            continue
        d = out.setdefault(r["variant"], {"tier": r["tier"], "pts": []})
        d["pts"].append((r["n"], r.get("alloc_bytes_per_op_median"),
                         r.get("ns_per_elem_median_median"), r.get("gc0_per_10m_elem_median")))
    for d in out.values():
        d["pts"].sort()
    return out


def _tier_order(t):
    return TIERS.index(t) if t in TIERS else len(TIERS)


def _plot_line(ax_alloc, ax_ns, pts, color, label, style="-"):
    xs = [p[0] for p in pts if p[1] is not None]
    ys = [max(p[1], 0.0) for p in pts if p[1] is not None]
    if xs:
        ax_alloc.plot(xs, ys, style, color=color, marker="s", markersize=5, linewidth=2, label=label)
    xs2 = [p[0] for p in pts if p[2] is not None and p[2] > 0]
    ys2 = [p[2] for p in pts if p[2] is not None and p[2] > 0]
    if xs2:
        ax_ns.plot(xs2, ys2, style, color=color, marker="s", markersize=5, linewidth=2, label=label)


def _setup_axes(ax_alloc, ax_ns, title):
    ax_alloc.set_xscale("log")
    ax_alloc.set_yscale("symlog", linthresh=1)
    ax_alloc.set_ylim(bottom=0)
    ax_alloc.set_xlabel("N (elements)")
    ax_alloc.set_ylabel("allocated bytes per run (symlog, 0 at the bottom)")
    ax_alloc.set_title("Allocation per run")
    ax_ns.set_xscale("log")
    ax_ns.set_yscale("log")
    ax_ns.set_xlabel("N (elements)")
    ax_ns.set_ylabel("ns per element")
    ax_ns.set_title("Time per element")
    for ax in (ax_alloc, ax_ns):
        ax.grid(True, which="major", alpha=0.3)
        ax.legend(loc="best", fontsize=9)
    ax_alloc.figure.suptitle(title, fontsize=14)


def _save(fig, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    fig.tight_layout(rect=(0, 0, 1, 0.95))
    fig.savefig(path, dpi=DPI)
    plt.close(fig)


def plot_label_scenario(rows, label, scenario, out_path):
    series = _variant_series(rows, label, scenario)
    if not series:
        return False
    fig, (a, b) = plt.subplots(1, 2, figsize=(FIG_W, FIG_H), dpi=DPI)
    for var, d in sorted(series.items(), key=lambda kv: (_tier_order(kv[1]["tier"]), kv[0])):
        _plot_line(a, b, d["pts"], COLORS.get(d["tier"], "#000000"), f'{var} ({d["tier"]})')
    _setup_axes(a, b, f"{scenario} {SCENARIOS.get(scenario, '')} / {label}")
    _save(fig, out_path)
    return True


def _best_improvement(rows, label, scenario):
    """label の非 legacy の書き方のうち、最大 N の ns/要素が最小のもの。(variant, pts) か None"""
    series = _variant_series(rows, label, scenario)
    best = None
    for var, d in series.items():
        if d["tier"] == "legacy" or not d["pts"]:
            continue
        last = d["pts"][-1][2]
        if last is None:
            continue
        if best is None or last < best[0]:
            best = (last, var, d["pts"])
    return (best[1], best[2]) if best else None


def plot_cross(rows, scenario, out_path):
    fig, (a, b) = plt.subplots(1, 2, figsize=(FIG_W, FIG_H), dpi=DPI)
    drawn = 0
    for label in LABELS:
        for var, d in _variant_series(rows, label, scenario).items():
            if d["tier"] == "legacy":
                _plot_line(a, b, d["pts"], LABEL_COLORS[label], f"{label} legacy")
                drawn += 1
    best = _best_improvement(rows, _BEST_LABEL, scenario)
    if best:
        _plot_line(a, b, best[1], COLORS["improved9"], f"{_BEST_LABEL} best: {best[0]}", style="--")
        drawn += 1
    if not drawn:
        plt.close(fig)
        return False
    _setup_axes(a, b, f"{scenario} {SCENARIOS.get(scenario, '')} / legacy across runtimes")
    _save(fig, out_path)
    return True


def _scenarios(rows):
    return sorted({r["scenario"] for r in rows}, key=lambda s: (scenario_num(s), s))


def _pick_label(rows):
    have = {r["label"] for r in rows}
    for l in _PREFER:
        if l in have:
            return l
    return None


def _value_at(rows, label, scenario, tier, n, col):
    for r in rows:
        if (r["label"], r["scenario"], r["tier"], r["n"]) == (label, scenario, tier, n):
            return r.get(col)
    return None


def _grouped_bars(ax, groups, series_names, colors, values, ylabel, yscale):
    """groups: x 軸の並び。values[(group, series)] -> 値 or None"""
    k = max(len(series_names), 1)
    width = 0.8 / k
    for j, s in enumerate(series_names):
        xs, ys = [], []
        for i, g in enumerate(groups):
            v = values.get((g, s))
            if v is None:
                continue
            xs.append(i - 0.4 + width * (j + 0.5))
            ys.append(max(v, 0.0))
        if xs:
            ax.bar(xs, ys, width=width, color=colors[s], label=s)
    ax.set_xticks(range(len(groups)))
    ax.set_xticklabels(groups)
    if yscale == "symlog":
        ax.set_yscale("symlog", linthresh=1)
        ax.set_ylim(bottom=0)
    else:
        ax.set_yscale("log")
    ax.set_ylabel(ylabel)
    ax.grid(True, axis="y", alpha=0.3)
    ax.legend(fontsize=9)


def plot_summary_variants(rows, out_path, n=SUMMARY_N):
    label = _pick_label(rows)
    if label is None:
        return False
    scs = _scenarios(rows)
    tiers = [t for t in TIERS if any(r["label"] == label and r["tier"] == t and r["n"] == n for r in rows)]
    if not tiers:
        return False
    fig, (a, b) = plt.subplots(1, 2, figsize=(FIG_W, FIG_H), dpi=DPI)
    va = {(s, t): _value_at(rows, label, s, t, n, "alloc_bytes_per_op_median") for s in scs for t in tiers}
    vb = {(s, t): _value_at(rows, label, s, t, n, "ns_per_elem_median_median") for s in scs for t in tiers}
    vb = {k: (v if v and v > 0 else None) for k, v in vb.items()}
    _grouped_bars(a, scs, tiers, COLORS, va, "allocated bytes per run (symlog)", "symlog")
    _grouped_bars(b, scs, tiers, COLORS, vb, "ns per element (log)", "log")
    a.set_title("Allocation per run")
    b.set_title("Time per element")
    fig.suptitle(f"Writing styles at N={n} / {label}", fontsize=14)
    _save(fig, out_path)
    return True


def plot_summary_runtimes(rows, out_path, n=SUMMARY_N):
    labels = [l for l in LABELS if any(r["label"] == l for r in rows)]
    if not labels:
        return False
    scs = _scenarios(rows)
    fig, (a, b) = plt.subplots(1, 2, figsize=(FIG_W, FIG_H), dpi=DPI)
    va = {(s, l): _value_at(rows, l, s, "legacy", n, "alloc_bytes_per_op_median") for s in scs for l in labels}
    vb = {(s, l): _value_at(rows, l, s, "legacy", n, "ns_per_elem_median_median") for s in scs for l in labels}
    vb = {k: (v if v and v > 0 else None) for k, v in vb.items()}
    _grouped_bars(a, scs, labels, LABEL_COLORS, va, "allocated bytes per run (symlog)", "symlog")
    _grouped_bars(b, scs, labels, LABEL_COLORS, vb, "ns per element (log)", "log")
    a.set_title("Allocation per run")
    b.set_title("Time per element")
    fig.suptitle(f"Legacy style across runtimes at N={n}", fontsize=14)
    _save(fig, out_path)
    return True


def plot_gc(rows, out_path, n=SUMMARY_N):
    labels = [l for l in LABELS if any(r["label"] == l for r in rows)]
    if not labels:
        return False
    scs = _scenarios(rows)
    fig, ax = plt.subplots(1, 1, figsize=(FIG_W, FIG_H), dpi=DPI)
    vals = {(s, l): _value_at(rows, l, s, "legacy", n, "gc0_per_10m_elem_median") for s in scs for l in labels}
    _grouped_bars(ax, scs, labels, LABEL_COLORS, vals, "gen0 GC count per 10M elements (symlog)", "symlog")
    fig.suptitle(f"GC count of the legacy style at N={n}", fontsize=14)
    _save(fig, out_path)
    return True


def make_all(rows, run_dir):
    """作ったファイルのパスのリストを返す。足りない構成・シナリオは飛ばす。"""
    charts = os.path.join(run_dir, "charts")
    made = []
    for label in LABELS:
        for sc in _scenarios(rows):
            p = os.path.join(charts, label, f"{sc}.png")
            if plot_label_scenario(rows, label, sc, p):
                made.append(p)
    for sc in _scenarios(rows):
        p = os.path.join(charts, "cross", f"{sc}.png")
        if plot_cross(rows, sc, p):
            made.append(p)
    for fn, name in ((plot_summary_variants, "summary_variants_n10000.png"),
                     (plot_summary_runtimes, "summary_runtimes_n10000.png"),
                     (plot_gc, "gc_per_10m.png")):
        p = os.path.join(charts, name)
        if fn(rows, p):
            made.append(p)
    return made


def main(argv):
    if not argv:
        print("usage: python -m csbench.plot <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    rows = csvio.read_aggregate(os.path.join(run_dir, "aggregate.csv"))
    made = make_all(rows, run_dir)
    print(f"[plot] {len(made)} charts")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
