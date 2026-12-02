"""cells.csv / events.csv の読み込みと書き出し(標準ライブラリだけ)。"""
import csv
import glob
import os

CELL_COLUMNS = (
    "run_id,label,unity_version,runtime,backend,mode,run_index,scenario,variant,tier,n,"
    "alloc_method,alloc_k,alloc_bytes_per_op,ops_total,elements_total,samples,"
    "ns_per_op_median,ns_per_op_min,ns_per_op_max,ns_per_elem_median,elapsed_ms,"
    "gc0,gc1,gc2,gc0_per_10m_elem,capped,checksum,ok,note"
).split(",")

EVENT_COLUMNS = "run_id,label,mode,run_index,phase,scenario,variant,n,utc_ms".split(",")

_INT_COLS = {
    "run_index", "n", "alloc_k", "ops_total", "elements_total", "samples",
    "gc0", "gc1", "gc2", "capped", "ok",
}
_FLOAT_COLS = {
    "alloc_bytes_per_op", "ns_per_op_median", "ns_per_op_min", "ns_per_op_max",
    "ns_per_elem_median", "elapsed_ms", "gc0_per_10m_elem",
}
_EVENT_INT_COLS = {"run_index", "n", "utc_ms"}


def _to_int(v):
    if v is None or v == "":
        return None
    try:
        return int(v)
    except ValueError:
        return int(float(v))


def _to_float(v):
    if v is None or v == "":
        return None
    return float(v)


def convert_row(row):
    """CSV の 1 行(文字列の辞書)を型付きの辞書にする。checksum は整数にする(読めなければ文字列のまま)。"""
    out = dict(row)
    for c in _INT_COLS:
        if c in out:
            out[c] = _to_int(out[c])
    for c in _FLOAT_COLS:
        if c in out:
            out[c] = _to_float(out[c])
    if out.get("checksum") not in (None, ""):
        try:
            out["checksum"] = int(out["checksum"])
        except ValueError:
            pass
    return out


def _read_csv(path):
    with open(path, newline="", encoding="utf-8-sig") as f:
        return list(csv.DictReader(f))


def read_cells(run_dir):
    """run_dir/raw/*/*/cells.csv をすべて読んで、型付きの行のリストを返す。"""
    rows = []
    for p in sorted(glob.glob(os.path.join(run_dir, "raw", "*", "*", "cells.csv"))):
        for r in _read_csv(p):
            rows.append(convert_row(r))
    return rows


def read_events(run_dir):
    """run_dir/raw/*/*/events.csv をすべて読む。"""
    rows = []
    for p in sorted(glob.glob(os.path.join(run_dir, "raw", "*", "*", "events.csv"))):
        for r in _read_csv(p):
            for c in _EVENT_INT_COLS:
                if c in r:
                    r[c] = _to_int(r[c])
            rows.append(r)
    return rows


def _fmt(v):
    if isinstance(v, float):
        return repr(v)
    return str(v)


def write_csv(path, columns, rows):
    """UTF-8(BOM なし)、改行 \\n、列固定で書く。None は空欄。"""
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f, lineterminator="\n")
        w.writerow(columns)
        for r in rows:
            w.writerow(["" if r.get(c) is None else _fmt(r.get(c)) for c in columns])


def read_aggregate(path):
    """aggregate.csv を読む。数値の列は float / int に戻す。"""
    rows = []
    for r in _read_csv(path):
        out = {}
        for k, v in r.items():
            if k in ("label", "scenario", "variant", "tier"):
                out[k] = v
            elif k in ("n", "runs"):
                out[k] = _to_int(v)
            else:
                out[k] = _to_float(v)
        rows.append(out)
    return rows
