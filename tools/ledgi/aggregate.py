"""frames.csv / ftm.csv を走行ごとにまとめ、(label, case) ごとに周の median / min / max を出す。

使い方: python -m ledgi.aggregate <run_dir> [--checks-only]
出力: ledgi_runs.csv、ledgi_aggregate.csv、ledgi_compare.csv、checks.txt
--checks-only は checks.txt だけ書き直す(imgdiff の結果を WARN に使うため、imgdiff のあとに呼ぶ)。
"""
import csv
import json
import os
import statistics
import sys

from csbench.aggregate import percentile
from csbench.csvio import write_csv

from . import CASE_SETTINGS, MEASURE_CASES, SHOT_TIMES, VERSION_PAIRS
from . import logscan
from . import runs as rn

GPU_VALID_MIN = 0.9
VSYNC_TOL_HZ = 1.0
BACKEND_DIFF_WARN = 0.5
IMGDIFF_CSV = "ledgi_imgdiff.csv"

RUN_COLUMNS = (
    "label,version,backend,case,scene,run_index,n_frames,run_sec,fps_avg,"
    "frame_ms_mean,frame_ms_p50,frame_ms_p95,frame_ms_p99,frame_ms_max,"
    "ftm_n,gpu_valid_ratio,gpu_ms_mean,gpu_ms_p50,gpu_ms_p95,gpu_ms_p99,"
    "cpu_frame_ms_mean,cpu_frame_ms_p50,cpu_main_ms_mean,cpu_main_ms_p50,cpu_main_ms_p99,"
    "cpu_render_ms_mean,cpu_render_ms_p50,cpu_render_ms_p99,present_wait_ms_mean,"
    "vsync_suspect,applied_ok,invalid"
).split(",")
RUN_METRICS = RUN_COLUMNS[RUN_COLUMNS.index("n_frames"):]

AGG_METRICS = [
    "fps_avg", "frame_ms_mean", "frame_ms_p50", "frame_ms_p99",
    "gpu_ms_mean", "gpu_ms_p50", "gpu_ms_p99",
    "cpu_frame_ms_p50", "cpu_main_ms_p50", "cpu_main_ms_p99", "cpu_render_ms_p50",
]
_STATS = ["median", "min", "max"]
AGG_COLUMNS = ["label", "version", "backend", "case", "runs", "runs_invalid"] + [
    f"{m}_{s}" for m in AGG_METRICS for s in _STATS]

COMPARE_METRICS = [
    "gpu_ms_p50_median", "cpu_main_ms_p50_median", "cpu_render_ms_p50_median",
    "frame_ms_mean_median", "fps_avg_median",
]
COMPARE_COLUMNS = "case,pair,base_label,new_label,metric,base,new,ratio,delta".split(",")


def split_label(label):
    """'u6000_3-mono' -> ('u6000_3', 'mono')"""
    version, _, backend = label.partition("-")
    return version, backend


def _mean(values):
    vs = [v for v in values if v is not None]
    return sum(vs) / len(vs) if vs else None


def _pct(values, p):
    vs = [v for v in values if v is not None]
    return percentile(vs, p) if vs else None


def applied_mismatches(case, meta):
    """meta の applied_* とケース表の違いを文字列のリストで返す。空なら一致。"""
    exp = CASE_SETTINGS.get(case)
    if exp is None:
        return [f"unknown case {case}"]
    if meta is None:
        return ["no meta"]
    bad = []
    for key, mkey in (("debug_mode", "applied_debug_mode"), ("shadowed", "applied_shadowed"),
                      ("fog", "applied_fog")):
        want = exp[key]
        if want is None:
            continue
        got = meta.get(mkey)
        if got is None or (bool(got) != want if isinstance(want, bool) else got != want):
            bad.append(f"{mkey}={got!r} want {want!r}")
    return bad


def run_metrics(frames, ftm, refresh_hz, applied_ok):
    """1 走行分の frames と ftm(型付きの行)から指標の辞書を返す。純関数。

    frames / ftm とも phase == run の行だけを使う。GPU の値は gpu_ms > 0 の行だけ。
    gpu_valid_ratio = gpu_ms > 0 の行数 / ftm の run の行数。
    vsync_suspect = refresh_hz があり |fps_avg - refresh_hz| < 1.0 なら 1。
    invalid = n_frames == 0、gpu_valid_ratio < 0.9、applied_ok == 0 のどれかなら 1。
    """
    rows = [r for r in frames if r.get("phase") == "run"]
    frows = [r for r in ftm if r.get("phase") == "run"]
    n = len(rows)
    fms = [r["frame_ms"] for r in rows if r.get("frame_ms") is not None]
    run_sec = sum(fms) / 1000.0
    fps = n / run_sec if n and run_sec > 0 else None
    gpu = [r["gpu_ms"] for r in frows if (r.get("gpu_ms") or 0) > 0]
    ratio = len(gpu) / len(frows) if frows else 0.0

    def col(name):
        return [r.get(name) for r in frows if r.get(name) is not None]

    cf, cm, cr = col("cpu_frame_ms"), col("cpu_main_ms"), col("cpu_render_ms")
    m = {
        "n_frames": n,
        "run_sec": run_sec,
        "fps_avg": fps,
        "frame_ms_mean": _mean(fms),
        "frame_ms_p50": _pct(fms, 50),
        "frame_ms_p95": _pct(fms, 95),
        "frame_ms_p99": _pct(fms, 99),
        "frame_ms_max": max(fms) if fms else None,
        "ftm_n": len(frows),
        "gpu_valid_ratio": ratio,
        "gpu_ms_mean": _mean(gpu),
        "gpu_ms_p50": _pct(gpu, 50),
        "gpu_ms_p95": _pct(gpu, 95),
        "gpu_ms_p99": _pct(gpu, 99),
        "cpu_frame_ms_mean": _mean(cf),
        "cpu_frame_ms_p50": _pct(cf, 50),
        "cpu_main_ms_mean": _mean(cm),
        "cpu_main_ms_p50": _pct(cm, 50),
        "cpu_main_ms_p99": _pct(cm, 99),
        "cpu_render_ms_mean": _mean(cr),
        "cpu_render_ms_p50": _pct(cr, 50),
        "cpu_render_ms_p99": _pct(cr, 99),
        "present_wait_ms_mean": _mean(col("present_wait_ms")),
    }
    m["vsync_suspect"] = 1 if (refresh_hz and fps is not None and abs(fps - refresh_hz) < VSYNC_TOL_HZ) else 0
    m["applied_ok"] = 1 if applied_ok else 0
    m["invalid"] = 1 if (n == 0 or ratio < GPU_VALID_MIN or not applied_ok) else 0
    return m


def aggregate(run_rows):
    """ledgi_runs の行を (label, case) でまとめる。invalid=1 の走行は集計に入れず runs_invalid に数える。"""
    groups = {}
    for r in run_rows:
        groups.setdefault((r["label"], r["case"]), []).append(r)
    order = {c: i for i, c in enumerate(MEASURE_CASES)}
    out = []
    for (label, case), all_rs in sorted(groups.items(), key=lambda kv: (order.get(kv[0][1], 99), kv[0][1], kv[0][0])):
        rs = [r for r in all_rs if not r.get("invalid")]
        version, backend = split_label(label)
        row = {"label": label, "version": version, "backend": backend, "case": case,
               "runs": len({r["run_index"] for r in rs}), "runs_invalid": len(all_rs) - len(rs)}
        for m in AGG_METRICS:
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


def compare_rows(agg):
    """版の比較(VERSION_PAIRS)。ratio = new / base、delta = new - base。"""
    by = {(r["label"], r["case"]): r for r in agg}
    cases = []
    for r in agg:
        if r["case"] not in cases:
            cases.append(r["case"])
    out = []
    for case in cases:
        for pair, base_label, new_label in VERSION_PAIRS:
            b, n = by.get((base_label, case)), by.get((new_label, case))
            if b is None or n is None:
                continue
            for metric in COMPARE_METRICS:
                bv, nv = b.get(metric), n.get(metric)
                out.append({
                    "case": case, "pair": pair, "base_label": base_label, "new_label": new_label,
                    "metric": metric, "base": bv, "new": nv,
                    "ratio": nv / bv if bv not in (None, 0) and nv is not None else None,
                    "delta": nv - bv if bv is not None and nv is not None else None,
                })
    return out


def _planned_items(run_dir):
    """plan.json の項目 [(label, case, mode, run)]。形は {"items":[...]} か [...]。無ければ空。"""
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
        if isinstance(it, dict) and it.get("label") and it.get("case"):
            out.append((it["label"], it["case"], it.get("mode", "measure"), it.get("run", 1)))
    return out


def shot_name(t):
    return f"shot_t{int(t):02d}.png"


def _count_exceptions(path):
    if not os.path.isfile(path):
        return None
    with open(path, encoding="utf-8", errors="replace") as f:
        res = logscan.scan(f.read().splitlines())
    return sum(c for c, t, _ in res["errors"] if logscan.EXCEPTION_RE.match(t.replace("[bench] ", "", 1)))


def _read_backend_diffs(run_dir):
    p = os.path.join(run_dir, IMGDIFF_CSV)
    if not os.path.isfile(p):
        return []
    out = []
    with open(p, newline="", encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            if r.get("pair_kind") == "backend" and r.get("status") == "ok":
                try:
                    if float(r["mean_abs"]) >= BACKEND_DIFF_WARN:
                        out.append(f"{r['case']}/t{r['t']} {r['a_label']} vs {r['b_label']} mean_abs={r['mean_abs']}")
                except (KeyError, ValueError):
                    pass
    return out


def build_checks(run_dir, metas, run_rows=()):
    """checks.txt の行を作る。metas は [(label, case, mode, k, meta辞書)]。最後の行は ng_total=<n>。"""
    lines = []
    ng = 0

    def tag(label, case, mode, k):
        return f"{label}/{case}/{mode}_r{k}"

    def report(name, offenders):
        nonlocal ng
        if offenders:
            lines.append(f"{name}: NG " + "; ".join(offenders))
            ng += 1
        else:
            lines.append(f"{name}: OK")

    # missing_done_flag
    done = {(l, c, mo, k) for l, c, mo, k, p in rn.run_dirs(run_dir)
            if os.path.isfile(os.path.join(p, "done.flag"))}
    missing = [tag(l, c, mo, k) for l, c, mo, k in _planned_items(run_dir) if (l, c, mo, k) not in done]
    if missing:
        lines.append(f"missing_done_flag: NG count={len(missing)}")
        lines += [f"  {x}" for x in missing]
        ng += 1
    else:
        lines.append("missing_done_flag: OK")

    for name in ("frames_overflow", "ftm_overflow"):
        report(name, [f"{tag(l, c, mo, k)}={m.get(name)}" for l, c, mo, k, m in metas
                      if m.get(name) not in (0, None)])
    report("ftm_supported", [tag(l, c, mo, k) for l, c, mo, k, m in metas
                             if mo == "measure" and not m.get("ftm_supported")])
    report("gpu_valid", [f"{tag(r['label'], r['case'], 'measure', r['run_index'])}={r['gpu_valid_ratio']:.3f}"
                         for r in run_rows if r.get("gpu_valid_ratio") is not None
                         and r["gpu_valid_ratio"] < GPU_VALID_MIN])
    report("screen", [f"{tag(l, c, mo, k)}={m.get('screen_w')}x{m.get('screen_h')}"
                      for l, c, mo, k, m in metas
                      if (m.get("screen_w"), m.get("screen_h")) != (1920, 1080)])
    report("graphics_device", [f"{tag(l, c, mo, k)}={m.get('graphics_device')}"
                               for l, c, mo, k, m in metas if str(m.get("graphics_device")) != "Direct3D11"])
    applied = []
    for l, c, mo, k, m in metas:
        bad = applied_mismatches(c, m)
        if bad:
            applied.append(f"{tag(l, c, mo, k)} " + ",".join(bad))
    report("applied", applied)
    report("stage", [tag(l, c, mo, k) for l, c, mo, k, m in metas
                     if c.startswith(("set-", "arena-")) and not m.get("stage_found")])
    report("motion_driven", [tag(l, c, mo, k) for l, c, mo, k, m in metas
                             if c.startswith("set-") and not m.get("motion_driven")])
    report("volume", [tag(l, c, mo, k) for l, c, mo, k, m in metas
                      if c == "min-volume" and not m.get("volume_found")])
    report("shaders", [tag(l, c, mo, k) for l, c, mo, k, m in metas
                       if not (m.get("fog_shader_found") and m.get("depth_shader_found"))])

    miss_shots = []
    for l, c, mo, k, m in metas:
        if (mo == "measure" and k == 1) or mo == "shot":
            d = os.path.join(run_dir, "raw", l, c, f"{mo}_r{k}")
            gone = [shot_name(t) for t in SHOT_TIMES if not os.path.isfile(os.path.join(d, shot_name(t)))]
            if gone:
                miss_shots.append(f"{tag(l, c, mo, k)} {','.join(gone)}")
    report("shots", miss_shots)

    bad_logs = []
    for l, c, mo, k, p in rn.run_dirs(run_dir):
        n = _count_exceptions(os.path.join(p, "player.log"))
        if n:
            bad_logs.append(f"{tag(l, c, mo, k)} exceptions={n}")
    report("player_log", bad_logs)

    for r in sorted((r for r in run_rows if r.get("vsync_suspect")),
                    key=lambda x: (x["label"], x["case"], x["run_index"])):
        lines.append(f"vsync_suspect {tag(r['label'], r['case'], 'measure', r['run_index'])}: WARN "
                     f"fps_avg={r['fps_avg']:.2f}")
    for d in _read_backend_diffs(run_dir):
        lines.append(f"backend_pair_diff {d}: WARN")

    lines.append(f"ng_total={ng}")
    return lines


def gather(run_dir):
    """走行フォルダを読んで (run_rows, metas) を返す。"""
    run_rows, metas = [], []
    for label, case, mode, k, path in rn.run_dirs(run_dir):
        meta = None
        mp = os.path.join(path, "meta.json")
        if os.path.isfile(mp):
            meta = rn.read_meta(mp)
            metas.append((label, case, mode, k, meta))
        if mode != "measure" or not os.path.isfile(os.path.join(path, "frames.csv")):
            continue
        hz = float((meta or {}).get("refresh_hz") or 0) or None
        ftm = rn.read_ftm(path) if os.path.isfile(os.path.join(path, "ftm.csv")) else []
        m = run_metrics(rn.read_frames(path), ftm, hz, not applied_mismatches(case, meta))
        version, backend = split_label(label)
        row = {"label": label, "version": version, "backend": backend, "case": case,
               "scene": (meta or {}).get("scene", CASE_SETTINGS.get(case, {}).get("scene")),
               "run_index": k}
        row.update(m)
        run_rows.append(row)
    return run_rows, metas


def write_checks(run_dir, metas, run_rows):
    lines = build_checks(run_dir, metas, run_rows)
    with open(os.path.join(run_dir, "checks.txt"), "w", encoding="utf-8", newline="") as f:
        f.write("\n".join(lines) + "\n")
    return lines


def main(argv):
    args = [a for a in argv if a != "--checks-only"]
    checks_only = len(args) != len(argv)
    if len(args) != 1:
        print("usage: python -m ledgi.aggregate <run_dir> [--checks-only]", file=sys.stderr)
        return 2
    run_dir = args[0]
    run_rows, metas = gather(run_dir)
    if not checks_only:
        write_csv(os.path.join(run_dir, "ledgi_runs.csv"), RUN_COLUMNS, run_rows)
        agg = aggregate(run_rows)
        write_csv(os.path.join(run_dir, "ledgi_aggregate.csv"), AGG_COLUMNS, agg)
        write_csv(os.path.join(run_dir, "ledgi_compare.csv"), COMPARE_COLUMNS, compare_rows(agg))
    lines = write_checks(run_dir, metas, run_rows)
    print(f"[aggregate] runs={len(run_rows)} metas={len(metas)} {lines[-1]}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
