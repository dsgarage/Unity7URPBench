"""C# の書き方と GC の計測(Issue #2)の集計・グラフ・動画ツール。"""

LABELS = ["u6000_3-mono", "u6000_3-il2cpp", "u7000_0-coreclr", "u7000_0-il2cpp"]

# 書き方の種類(Tier)。並びは凡例と表の順
TIERS = ["legacy", "legacy_interp", "improved9", "modern"]

# matplotlib と画面(uGUI)で共通の色
COLORS = {
    "legacy": "#E4572E",
    "legacy_interp": "#F3A712",
    "improved9": "#2E86AB",
    "modern": "#3BB273",
    "ref": "#9AA0A6",
}

# 構成ごとの色(構成を比べるグラフ用)
LABEL_COLORS = {
    "u6000_3-mono": "#E4572E",
    "u6000_3-il2cpp": "#F3A712",
    "u7000_0-coreclr": "#2E86AB",
    "u7000_0-il2cpp": "#3BB273",
}

# シナリオ ID -> 英語の短い名前(drawtext 用に ASCII だけ)
SCENARIOS = {
    "S1": "params",
    "S2": "LINQ",
    "S3": "string building",
    "S4": "split and parse",
    "S5": "boxing",
    "S6": "temp collection",
    "S7": "closure",
    "S8": "lock",
}
