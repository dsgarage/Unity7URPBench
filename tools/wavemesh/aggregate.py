"""frames.csv を走行ごとにまとめ、(label, variant) ごとに周の median / min / max を出す。

使い方: python -m wavemesh.aggregate <run_dir>
出力: wave_runs.csv、wave_aggregate.csv、checks.txt
"""
import json
import os
import statistics
import sys

from csbench.aggregate import percentile
from csbench.csvio import write_csv

from . import frames as fr

DEFAULT_REFRESH_HZ = 60.0

RUN_METRICS = [
    "n_frames", "run_sec", "fps_avg",
    "frame_ms_mean", "frame_ms_p50", "frame_ms_p99", "frame_ms_max",
    "script_ms_mean", "script_ms_p99", "script_ms_max",
    "get_ms_mean", "calc_ms_mean", "set_ms_mean", "hud_ms_mean",
    "gc_count", "gc_per_min", "gc_frames", "gc_frame_ratio", "gc2_count",
    "hitch_frames", "hitch_with_gc",
    "gc_frame_ms_mean", "nogc_frame_ms_mean",
    "alloc_script_median", "alloc_valid_ratio",
    "nonhitch_mean_ms", "int_ms_ratio",
]

# 表示の同期が外れた走行の判定(vsync 1 のときだけ)。しきい値は設計の取り決め
PACING_MEAN_TOL_MS = 0.3
PACING_INT_RATIO_MAX = 0.3
INT_MS_TOL = 0.05

RUN_COLUMNS = ["label", "variant", "run_index", "refresh_hz", "resident_mb", "vsync"] + RUN_METRICS + ["pacing_invalid"]
_STATS = ["median", "min", "max"]
AGG_COLUMNS = ["label", "variant", "runs", "runs_invalid", "resident_mb", "vsync"] + [f"{m}_{s}" for m in RUN_METRICS for s in _STATS]


def _mean(values):
    vs = [v for v in values if v is not None]
    return sum(vs) / len(vs) if vs else None


def run_metrics(frames, refresh_hz, vsync=1):
    """1 走行分のフレームの行(型付き)から指標の辞書を返す。純関数。

    phase == run の行だけを使う。無ければ None。
    """
    rows = [r for r in frames if r.get("phase") == "run"]
    n = len(rows)
    if n == 0:
        return None
    fms = [r["frame_ms"] for r in rows]
    sms = [r["script_ms"] for r in rows if r.get("script_ms") is not None]
    run_sec = sum(fms) / 1000.0
    m = {
        "n_frames": n,
        "run_sec": run_sec,
        "fps_avg": n / run_sec if run_sec > 0 else None,
        "frame_ms_mean": sum(fms) / n,
        "frame_ms_p50": percentile(fms, 50),
        "frame_ms_p99": percentile(fms, 99),
        "frame_ms_max": max(fms),
        "script_ms_mean": _mean(sms),
        "script_ms_p99": percentile(sms, 99) if sms else None,
        "script_ms_max": max(sms) if sms else None,
        "get_ms_mean": _mean([r.get("get_ms") for r in rows]),
        "calc_ms_mean": _mean([r.get("calc_ms") for r in rows]),
        "set_ms_mean": _mean([r.get("set_ms") for r in rows]),
        "hud_ms_mean": _mean([r.get("hud_ms") for r in rows]),
    }
    gc_rows = [r for r in rows if (r.get("gc0_delta") or 0) > 0]
    nogc_rows = [r for r in rows if not (r.get("gc0_delta") or 0) > 0]
    m["gc_count"] = sum(r.get("gc0_delta") or 0 for r in rows)
    m["gc_per_min"] = m["gc_count"] / (run_sec / 60.0) if run_sec > 0 else None
    m["gc_frames"] = len(gc_rows)
    m["gc_frame_ratio"] = len(gc_rows) / n
    m["gc2_count"] = sum(r.get("gc2_delta") or 0 for r in rows)
    threshold = 1.5 * 1000.0 / refresh_hz
    hitch = [r for r in rows if r["frame_ms"] > threshold]
    m["hitch_frames"] = len(hitch)
    m["hitch_with_gc"] = sum(1 for r in hitch if (r.get("gc0_delta") or 0) > 0)
    m["gc_frame_ms_mean"] = _mean([r["frame_ms"] for r in gc_rows])
    m["nogc_frame_ms_mean"] = _mean([r["frame_ms"] for r in nogc_rows])
    allocs = [r["alloc_script_est"] for r in rows
              if r.get("alloc_script_est") is not None and r["alloc_script_est"] >= 0]
    m["alloc_script_median"] = statistics.median(allocs) if allocs else None
    m["alloc_valid_ratio"] = len(allocs) / n
    nonhitch = [f for f in fms if f <= threshold]
    m["nonhitch_mean_ms"] = sum(nonhitch) / len(nonhitch) if nonhitch else None
    m["int_ms_ratio"] = sum(1 for f in fms if abs(f - round(f)) <= INT_MS_TOL) / n
    invalid = 0
    if vsync:
        period = 1000.0 / refresh_hz
        if (m["nonhitch_mean_ms"] is not None and abs(m["nonhitch_mean_ms"] - period) > PACING_MEAN_TOL_MS) \
                or m["int_ms_ratio"] > PACING_INT_RATIO_MAX:
            invalid = 1
    m["pacing_invalid"] = invalid
    return m


def aggregate(run_rows):
    """wave_runs の行を (label, variant) でまとめる。各指標の周ごとの median / min / max と runs。

    pacing_invalid=1 の走行は集計に入れず、除外した数を runs_invalid に出す。
    """
    groups = {}
    for r in run_rows:
        groups.setdefault((r["label"], r["variant"]), []).append(r)
    out = []
    for (label, variant), all_rs in sorted(groups.items()):
        rs = [r for r in all_rs if not r.get("pacing_invalid")]
        row = {"label": label, "variant": variant, "runs": len({r["run_index"] for r in rs}),
               "runs_invalid": len(all_rs) - len(rs),
               "resident_mb": all_rs[0].get("resident_mb"), "vsync": all_rs[0].get("vsync")}
        for m in RUN_METRICS:
            vals = [r[m] for r in rs if r.get(m) is not None]
            if vals:
                row[f"{m}_median"] = statistics.median(vals)
                row[f"{m}_min"] = min(vals)
                row[f"{m}_max"] = max(vals)
            else:
                for s in _STATS:
                    row[f"{m}_{s}"] = None
        out.append(row)
    return out


def read_aggregate(path):
    """wave_aggregate.csv を読む。label と variant 以外は数値に戻す。"""
    import csv
    rows = []
    with open(path, newline="", encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            out = {}
            for k, v in r.items():
                if k in ("label", "variant"):
                    out[k] = v
                elif k in ("runs", "runs_invalid"):
                    out[k] = int(v)
                else:
                    out[k] = float(v) if v not in (None, "") else None
            rows.append(out)
    return rows


def _planned_items(run_dir):
    """plan.json の項目 [(label, variant, mode, run)]。形は {"items":[…]} か [...]。無ければ空。"""
    p = os.path.join(run_dir, "plan.json")
    if not os.path.isfile(p):
        return []
    try:
        with open(p, encoding="utf-8-sig") as f:
            data = json.load(f)
    except (OSError, ValueError):
        return []
    if isinstance(data, dict):
        data = data.get("items") or data.get("plan") or []
    out = []
    for it in data:
        if isinstance(it, dict) and it.get("label") and it.get("variant"):
            out.append((it["label"], it["variant"], it.get("mode", "measure"), it.get("run", 1)))
    return out


def build_checks(run_dir, metas, run_rows=()):
    """checks.txt の行を作る。metas は [(label, variant, mode, k, meta辞書)]。"""
    lines = []
    by_label = {}
    for label, variant, mode, k, meta in metas:
        by_label.setdefault(label, []).append((variant, mode, k, meta))

    ng = 0
    for label in sorted(by_label):
        vals = {bool(m.get("getter_new_array")) for _, _, _, m in by_label[label]
                if m.get("getter_new_array") is not None}
        if not vals:
            lines.append(f"getter_new_array {label}: NG (no data)")
            ng += 1
        elif len(vals) > 1:
            lines.append(f"getter_new_array {label}: NG (mixed)")
            ng += 1
        else:
            lines.append(f"getter_new_array {label}: OK value={str(vals.pop()).lower()}")
    for label in sorted(by_label):
        bad = []
        seen = 0
        for variant, mode, k, m in by_label[label]:
            a, b = m.get("probe_sum_y_legacy"), m.get("probe_sum_y_improved9")
            if a is None or b is None:
                continue
            seen += 1
            if a != b:
                bad.append(f"{variant}/{mode}_r{k}: {a!r} != {b!r}")
        if seen == 0:
            lines.append(f"probe_sum_y {label}: NG (no data)")
            ng += 1
        elif bad:
            lines.append(f"probe_sum_y {label}: NG " + "; ".join(bad))
            ng += 1
        else:
            lines.append(f"probe_sum_y {label}: OK")
    for label in sorted(by_label):
        bad = [f"{variant}/{mode}_r{k}={m.get('frames_overflow')}"
               for variant, mode, k, m in by_label[label] if m.get("frames_overflow") not in (0, None)]
        if bad:
            lines.append(f"frames_overflow {label}: NG " + ", ".join(bad))
            ng += 1
        else:
            lines.append(f"frames_overflow {label}: OK")
    for label in sorted(by_label):
        methods = sorted({str(m.get("alloc_method")) for _, _, _, m in by_label[label]})
        lines.append(f"alloc_method {label}: {','.join(methods)}")

    invalid_runs = [r for r in run_rows if r.get("pacing_invalid")]
    for r in sorted(invalid_runs, key=lambda x: (x["label"], x["variant"], x["run_index"])):
        lines.append(f"pacing_invalid {r['label']}/{r['variant']}/r{r['run_index']}: NG")
    lines.append(f"pacing_invalid_total={len(invalid_runs)}")
    ng += len(invalid_runs)

    done = {(l, v, mo, k) for l, v, mo, k, p in fr.run_dirs(run_dir)
            if os.path.isfile(os.path.join(p, "done.flag"))}
    missing = [it for it in _planned_items(run_dir) if it not in done]
    if missing:
        lines.append(f"missing_done_flag: NG count={len(missing)}")
        for l, v, mo, k in missing:
            lines.append(f"  {l}/{v}/{mo}_r{k}")
        ng += 1
    else:
        lines.append("missing_done_flag: OK")
    lines.append(f"ng_total={ng}")
    return lines


def main(argv):
    if not argv:
        print("usage: python -m wavemesh.aggregate <run_dir>", file=sys.stderr)
        return 2
    run_dir = argv[0]
    run_rows = []
    metas = []
    for label, variant, mode, k, path in fr.run_dirs(run_dir):
        meta = None
        mp = os.path.join(path, "meta.json")
        if os.path.isfile(mp):
            meta = fr.read_meta(mp)
            metas.append((label, variant, mode, k, meta))
        if mode != "measure" or not os.path.isfile(os.path.join(path, "frames.csv")):
            continue
        hz = float((meta or {}).get("refresh_hz") or DEFAULT_REFRESH_HZ)
        if hz <= 0:
            hz = DEFAULT_REFRESH_HZ
        vsync = (meta or {}).get("vsync", 1)
        m = run_metrics(fr.read_frames(path), hz, vsync)
        if m is None:
            continue
        row = {"label": label, "variant": variant, "run_index": k, "refresh_hz": hz,
               "resident_mb": (meta or {}).get("resident_mb", 0), "vsync": vsync}
        row.update(m)
        run_rows.append(row)

    write_csv(os.path.join(run_dir, "wave_runs.csv"), RUN_COLUMNS, run_rows)
    agg = aggregate(run_rows)
    write_csv(os.path.join(run_dir, "wave_aggregate.csv"), AGG_COLUMNS, agg)
    lines = build_checks(run_dir, metas, run_rows)
    with open(os.path.join(run_dir, "checks.txt"), "w", encoding="utf-8", newline="") as f:
        f.write("\n".join(lines) + "\n")
    print(f"[aggregate] runs={len(run_rows)} groups={len(agg)} metas={len(metas)}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
