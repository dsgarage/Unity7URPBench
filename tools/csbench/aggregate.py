"""cells.csv を (label, scenario, variant, n) でまとめる。

使い方: python -m csbench.aggregate <run_dir>
"""
import math
import os
import statistics
import sys

from . import csvio

METRICS = ["alloc_bytes_per_op", "ns_per_elem_median", "gc0_per_10m_elem"]
_STATS = ["median", "min", "max"]

AGG_COLUMNS = ["label", "scenario", "variant", "tier", "n", "runs"] + [
    f"{m}_{s}" for m in METRICS for s in _STATS
]


def percentile(values, p):
    """nearest-rank(昇順に並べ、idx = ceil(p/100 * n) - 1)。C# 側と同じ定義。"""
    vs = sorted(values)
    n = len(vs)
    if n == 0:
        raise ValueError("empty")
    idx = int(math.ceil(p / 100.0 * n)) - 1
    idx = min(max(idx, 0), n - 1)
    return vs[idx]


def scenario_num(s):
    digits = "".join(ch for ch in str(s) if ch.isdigit())
    return int(digits) if digits else 0


def aggregate(rows):
    """mode == measure かつ ok == 1 の行を (label, scenario, variant, n) でまとめる。

    周ごと(run_index ごと)の値から median / min / max を出し、runs に周の数を入れる。
    """
    groups = {}
    for r in rows:
        if r.get("mode") != "measure" or r.get("ok") != 1:
            continue
        key = (r["label"], r["scenario"], r["variant"], r["tier"], r["n"])
        groups.setdefault(key, []).append(r)

    out = []
    for key, rs in groups.items():
        label, scenario, variant, tier, n = key
        row = {"label": label, "scenario": scenario, "variant": variant,
               "tier": tier, "n": n, "runs": len({r["run_index"] for r in rs})}
        for m in METRICS:
            vals = [r[m] for r in rs if r.get(m) is not None]
            if vals:
                row[f"{m}_median"] = statistics.median(vals)
                row[f"{m}_min"] = min(vals)
                row[f"{m}_max"] = max(vals)
            else:
                for s in _STATS:
                    row[f"{m}_{s}"] = None
        out.append(row)

    out.sort(key=lambda r: (scenario_num(r["scenario"]), r["scenario"], r["label"], r["tier"], r["variant"], r["n"]))
    return out


def check_checksums(rows):
    """同じ scenario と n で、全構成・全書き方の checksum が一致するか確かめる。

    不一致の (scenario, n) ごとに 1 件の文字列を返す。空のリストなら一致。
    """
    seen = {}
    for r in rows:
        cs = r.get("checksum")
        if cs in (None, ""):
            continue
        seen.setdefault((r["scenario"], r["n"]), {}).setdefault(cs, set()).add(
            f'{r["label"]}/{r["variant"]}')
    problems = []
    for (sc, n), by_cs in sorted(seen.items(), key=lambda kv: (scenario_num(kv[0][0]), kv[0][1])):
        if len(by_cs) > 1:
            detail = "; ".join(f"{cs}: {','.join(sorted(who))}"
                               for cs, who in sorted(by_cs.items(), key=lambda kv: str(kv[0])))
            problems.append(f"checksum mismatch {sc} n={n}: {detail}")
    return problems


def main(argv):
    if not argv:
        print("usage: python -m csbench.aggregate <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    rows = csvio.read_cells(run_dir)
    csvio.write_csv(os.path.join(run_dir, "cells_all.csv"), csvio.CELL_COLUMNS, rows)
    agg = aggregate(rows)
    csvio.write_csv(os.path.join(run_dir, "aggregate.csv"), AGG_COLUMNS, agg)

    problems = check_checksums(rows)
    measured = [r for r in rows if r.get("mode") == "measure"]
    ok_count = sum(1 for r in measured if r.get("ok") == 1)
    lines = [
        f"cells_total={len(rows)}",
        f"measure_cells={len(measured)}",
        f"measure_ok={ok_count}",
        "measure_ok_ratio=%.3f" % (ok_count / len(measured) if measured else 0.0),
        f"checksum_mismatch={len(problems)}",
    ]
    lines += problems
    with open(os.path.join(run_dir, "checks.txt"), "w", encoding="utf-8", newline="") as f:
        f.write("\n".join(lines) + "\n")
    print(f"[aggregate] cells={len(rows)} aggregated={len(agg)} checksum_mismatch={len(problems)}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
