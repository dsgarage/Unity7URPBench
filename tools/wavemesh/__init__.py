"""波打つ Mesh のデモ(Issue #5)の集計・グラフ・並べ画像・動画ツール。"""

LABELS = ["u6000_3-mono", "u6000_3-il2cpp", "u7000_0-coreclr", "u7000_0-il2cpp"]

# インクリメンタル GC を切った追加構成(既定の計画には入れない)
EXTRA_LABELS = ["u6000_3-mono-noinc", "u6000_3-il2cpp-noinc", "u7000_0-il2cpp-noinc"]

# 書き方の種類。並びは凡例と表の順
VARIANTS = ["legacy", "improved9"]

# matplotlib と画面(uGUI)で共通の色
COLORS = {
    "legacy": "#E4572E",
    "improved9": "#2E86AB",
    "gc": "#E4572E",
}

# drawtext 用に ASCII だけ
VARIANT_TITLES = {
    "legacy": "legacy (mesh.vertices)",
    "improved9": "improved (reuse + SetVertices)",
}
