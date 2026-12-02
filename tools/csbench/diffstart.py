"""差がいつから出るかを出す。

diffstart.csv:       label x scenario x 非 legacy の書き方ごとに、同じ label の legacy との差の開始 N
diffstart_cross.csv: 各 label の legacy 系を u6000_3-mono の同じ書き方と比べたもの(同じ定義)

time_from_n:  その N 以上のすべての N で「基準 / 比べる側」の ns/要素 が 1.10 以上になる最小の N(無ければ none)
alloc_from_n: 「基準 − 比べる側」の bytes/op が 1024 以上になる最小の N(無ければ none)
"""
import os
import sys

from . import csvio
from .aggregate import scenario_num

TIME_RATIO = 1.10
ALLOC_DIFF = 1024.0
BASE_LABEL = "u6000_3-mono"
COLUMNS = ["label", "scenario", "variant", "tier", "base", "time_from_n", "alloc_from_n"]


def time_from_n(base_by_n, cand_by_n, ratio=TIME_RATIO):
    """base_by_n / cand_by_n: {n: ns_per_elem}。両方にある N だけを見る。"""
    start = None
    for n in sorted(set(base_by_n) & set(cand_by_n), reverse=True):
        b, c = base_by_n[n], cand_by_n[n]
        if b is None or c is None or c <= 0 or b / c < ratio:
            break
        start = n
    return start if start is not None else "none"


def alloc_from_n(base_by_n, cand_by_n, diff=ALLOC_DIFF):
    """base_by_n / cand_by_n: {n: bytes_per_op}。負の値(計測不能)は比べない。"""
    for n in sorted(set(base_by_n) & set(cand_by_n)):
        b, c = base_by_n[n], cand_by_n[n]
        if b is None or c is None or b < 0 or c < 0:
            continue
        if b - c >= diff:
            return n
    return "none"


def _series(agg_rows):
    """(label, scenario, variant) -> {"tier":..., "ns": {n: v}, "alloc": {n: v}}"""
    out = {}
    for r in agg_rows:
        k = (r["label"], r["scenario"], r["variant"])
        d = out.setdefault(k, {"tier": r["tier"], "ns": {}, "alloc": {}})
        d["ns"][r["n"]] = r.get("ns_per_elem_median_median")
        d["alloc"][r["n"]] = r.get("alloc_bytes_per_op_median")
    return out


def _sorted_items(ser):
    return sorted(ser.items(), key=lambda kv: (kv[0][0], scenario_num(kv[0][1]), kv[0][1], kv[0][2]))


def compute_diffstart(agg_rows):
    """基準は同じ label・scenario の tier == legacy の書き方。"""
    ser = _series(agg_rows)
    out = []
    for (label, sc, var), d in _sorted_items(ser):
        if d["tier"] == "legacy":
            continue
        base = next((b for (bl, bs, _), b in ser.items()
                     if bl == label and bs == sc and b["tier"] == "legacy"), None)
        if base is None:
            continue
        out.append({
            "label": label, "scenario": sc, "variant": var, "tier": d["tier"], "base": "legacy",
            "time_from_n": time_from_n(base["ns"], d["ns"]),
            "alloc_from_n": alloc_from_n(base["alloc"], d["alloc"]),
        })
    return out


def compute_cross(agg_rows, base_label=BASE_LABEL):
    """各 label の legacy / legacy_interp を base_label の同じ書き方と比べる。"""
    ser = _series(agg_rows)
    out = []
    for (label, sc, var), d in _sorted_items(ser):
        if label == base_label or d["tier"] not in ("legacy", "legacy_interp"):
            continue
        base = ser.get((base_label, sc, var))
        if base is None:
            continue
        out.append({
            "label": label, "scenario": sc, "variant": var, "tier": d["tier"], "base": base_label,
            "time_from_n": time_from_n(base["ns"], d["ns"]),
            "alloc_from_n": alloc_from_n(base["alloc"], d["alloc"]),
        })
    return out


def main(argv):
    if not argv:
        print("usage: python -m csbench.diffstart <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    agg = csvio.read_aggregate(os.path.join(run_dir, "aggregate.csv"))
    csvio.write_csv(os.path.join(run_dir, "diffstart.csv"), COLUMNS, compute_diffstart(agg))
    csvio.write_csv(os.path.join(run_dir, "diffstart_cross.csv"), COLUMNS, compute_cross(agg))
    print("[diffstart] wrote diffstart.csv, diffstart_cross.csv")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
