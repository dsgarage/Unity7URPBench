"""raw/<label>/<case>/<mode>_r<k>/ の列挙と、frames.csv / ftm.csv / events.csv / meta.json の読み込み。

wavemesh.frames の正規表現は shot を含まないので使わない。
"""
import csv
import json
import os
import re

_RUN_DIR_RE = re.compile(r"^(measure|capture|shot)_r(\d+)$")

_FRAME_INT = {"run_index", "frame"}
_FRAME_FLOAT = {"t_ms", "frame_ms", "scene_t"}
_FTM_INT = {"run_index", "frame_start_ts", "sync_interval"}
_FTM_FLOAT = {"cpu_frame_ms", "cpu_main_ms", "cpu_render_ms", "present_wait_ms", "gpu_ms"}
_EVENT_INT = {"run_index", "utc_ms"}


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
    """raw/<label>/<case>/<mode>_r<k>/ を列挙して (label, case, mode, k, path) を返す。"""
    out = []
    raw = os.path.join(run_dir, "raw")
    if not os.path.isdir(raw):
        return out
    for label in sorted(os.listdir(raw)):
        ld = os.path.join(raw, label)
        if not os.path.isdir(ld):
            continue
        for case in sorted(os.listdir(ld)):
            cd = os.path.join(ld, case)
            if not os.path.isdir(cd):
                continue
            for name in sorted(os.listdir(cd)):
                m = _RUN_DIR_RE.match(name)
                p = os.path.join(cd, name)
                if m and os.path.isdir(p):
                    out.append((label, case, m.group(1), int(m.group(2)), p))
    return out


def _read_csv(path):
    with open(path, newline="", encoding="utf-8-sig") as f:
        return list(csv.DictReader(f))


def _typed(rows, int_cols, float_cols):
    for r in rows:
        for c in int_cols:
            if c in r:
                r[c] = _to_int(r[c])
        for c in float_cols:
            if c in r:
                r[c] = _to_float(r[c])
    return rows


def read_frames(path):
    if os.path.isdir(path):
        path = os.path.join(path, "frames.csv")
    return _typed(_read_csv(path), _FRAME_INT, _FRAME_FLOAT)


def read_ftm(path):
    if os.path.isdir(path):
        path = os.path.join(path, "ftm.csv")
    return _typed(_read_csv(path), _FTM_INT, _FTM_FLOAT)


def read_events(path):
    if os.path.isdir(path):
        path = os.path.join(path, "events.csv")
    return _typed(_read_csv(path), _EVENT_INT, set())


def read_meta(path):
    if os.path.isdir(path):
        path = os.path.join(path, "meta.json")
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)
