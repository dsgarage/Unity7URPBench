"""LED パネルの GI(Issue #7)の集計・画像比較・グラフ・動画・ログ抽出ツール。"""

LABELS = ["u6000_3-mono", "u6000_3-il2cpp", "u7000_0-coreclr", "u7000_0-il2cpp"]

# label の先頭(版)。表示用
VERSIONS = ["u6000_3", "u7000_0"]

# 計測するケース(設計書 2.5 の表の順)
MEASURE_CASES = ["set-merged", "set-shadow", "set-mask", "set-shadow-fog", "arena-mask", "arena-mask-fog"]

# 撮影だけのケース
SHOT_ONLY_CASES = ["min-volume"]

# id -> シーンと設定。shadowed / fog が None のものは検査しない
CASE_SETTINGS = {
    "set-merged": {"scene": "LedGiSampleSet", "debug_mode": 0, "shadowed": False, "fog": False},
    "set-shadow": {"scene": "LedGiSampleSet", "debug_mode": 5, "shadowed": True, "fog": False},
    "set-mask": {"scene": "LedGiSampleSet", "debug_mode": 7, "shadowed": True, "fog": False},
    "set-shadow-fog": {"scene": "LedGiSampleSet", "debug_mode": 5, "shadowed": True, "fog": True},
    "arena-mask": {"scene": "LedGiSampleArena", "debug_mode": 7, "shadowed": True, "fog": False},
    "arena-mask-fog": {"scene": "LedGiSampleArena", "debug_mode": 7, "shadowed": True, "fog": True},
    "min-volume": {"scene": "LedGiSample", "debug_mode": 0, "shadowed": None, "fog": None},
}

# スクリーンショットを撮る時刻(秒)
SHOT_TIMES = [4.0, 11.0]

# (pair 名, 元の版の label, 新しい版の label)
VERSION_PAIRS = [
    ("default", "u6000_3-mono", "u7000_0-coreclr"),
    ("il2cpp", "u6000_3-il2cpp", "u7000_0-il2cpp"),
]

# 同じになるはずの確かめ(同じ版の中のバックエンド違い)
BACKEND_PAIRS = [
    ("u6000_3-mono", "u6000_3-il2cpp"),
    ("u7000_0-coreclr", "u7000_0-il2cpp"),
]

# 並べた動画に使う構成と、撮影するケース
CAPTURE_LABELS = ["u6000_3-mono", "u7000_0-coreclr"]
CAPTURE_CASES = ["set-shadow-fog", "arena-mask-fog", "set-shadow"]

# matplotlib の色(label ごと)
COLORS = {
    "u6000_3-mono": "#7A8B99",
    "u6000_3-il2cpp": "#3D4F5C",
    "u7000_0-coreclr": "#2E86AB",
    "u7000_0-il2cpp": "#E4572E",
}
