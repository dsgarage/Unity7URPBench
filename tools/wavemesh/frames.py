"""frames.csv / events.csv / meta.json の読み込み(標準ライブラリだけ)。"""
import csv
import json
import os
import re

FRAME_COLUMNS = (
    "run_id,label,variant,mode,run_index,frame,phase,t_ms,frame_ms,script_ms,get_ms,calc_ms,"
    "set_ms,hud_ms,gc0_delta,gc1_delta,gc2_delta,alloc_script_est,alloc_frame_bytes"
).split(",")

EVENT_COLUMNS = "run_id,label,mode,run_index,phase,scenario,variant,n,utc_ms".split(",")

_INT_COLS = {
    "run_index", "frame", "gc0_delta", "gc1_delta", "gc2_delta",
    "alloc_script_est", "alloc_frame_bytes",
}
_FLOAT_COLS = {"t_ms", "frame_ms", "script_ms", "get_ms", "calc_ms", "set_ms", "hud_ms"}
_EVENT_INT_COLS = {"run_index", "n", "utc_ms"}

_RUN_DIR_RE = re.compile(r"^(measure|capture)_r(\d+)$")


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


def run_dirs(run_dir):
    """raw/<label>/<variant>/<mode>_r<k>/ を列挙して (label, variant, mode, k, path) を返す。

    途中で止まった走行の `_incomplete_` フォルダは名前が合わないので含まれない。
    """
    out = []
    raw = os.path.join(run_dir, "raw")
    if not os.path.isdir(raw):
        return out
    for label in sorted(os.listdir(raw)):
        ld = os.path.join(raw, label)
        if not os.path.isdir(ld):
            continue
        for variant in sorted(os.listdir(ld)):
            vd = os.path.join(ld, variant)
            if not os.path.isdir(vd):
                continue
            for name in sorted(os.listdir(vd)):
                m = _RUN_DIR_RE.match(name)
                p = os.path.join(vd, name)
                if m and os.path.isdir(p):
                    out.append((label, variant, m.group(1), int(m.group(2)), p))
    return out


def _read_csv(path):
    with open(path, newline="", encoding="utf-8-sig") as f:
        return list(csv.DictReader(f))


def read_frames(path):
    """path(走行フォルダ、または frames.csv)の frames.csv を型付きの行のリストで返す。"""
    if os.path.isdir(path):
        path = os.path.join(path, "frames.csv")
    rows = []
    for r in _read_csv(path):
        for c in _INT_COLS:
            if c in r:
                r[c] = _to_int(r[c])
        for c in _FLOAT_COLS:
            if c in r:
                r[c] = _to_float(r[c])
        rows.append(r)
    return rows


def read_meta(path):
    if os.path.isdir(path):
        path = os.path.join(path, "meta.json")
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)


def read_events(path):
    if os.path.isdir(path):
        path = os.path.join(path, "events.csv")
    rows = _read_csv(path)
    for r in rows:
        for c in _EVENT_INT_COLS:
            if c in r:
                r[c] = _to_int(r[c])
    return rows
