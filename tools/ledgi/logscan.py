"""Unity のログ(エディタ・ビルド・プレイヤー)からエラーと警告の行を抜き出す。

使い方: python -m ledgi.logscan <log> <out> [--kind open|build|player]
出力: summary 行のあと、ERRORS と WARNINGS の節に `[回数] 全文` を並べる。
"""
import argparse
import os
import re
import sys

ERROR_PATTERNS = [
    re.compile(r"error CS\d{4}"),
    re.compile(r"^Shader error in"),
    re.compile(r"Scripts have compiler errors"),
    re.compile(r"Compilation failed"),
    re.compile(r"An error occurred while resolving packages"),
    re.compile(r"\[Package Manager\].*error", re.IGNORECASE),
    re.compile(r"^\w*Exception:"),
    re.compile(r"^Error"),
]
WARNING_PATTERNS = [
    re.compile(r"warning CS\d{4}"),
    re.compile(r"^Shader warning in"),
    re.compile(r"obsolete", re.IGNORECASE),
    re.compile(r"deprecated", re.IGNORECASE),
    re.compile(r"\[Package Manager\].*warning", re.IGNORECASE),
]
EXCEPTION_RE = re.compile(r"^\w*Exception:")
_SHADER_RE = re.compile(r"^Shader (error|warning) in")
BENCH_MARK = "Assets/U7Bench/"
MAX_DETAIL = 3


def _matches(patterns, line):
    return any(p.search(line) for p in patterns)


def _detail(lines, i):
    out = []
    j = i + 1
    while j < len(lines) and len(out) < MAX_DETAIL and lines[j][:1] in (" ", "\t"):
        out.append(lines[j])
        j += 1
    return out


def scan(lines):
    """lines(改行なしの文字列のリスト) -> {"errors": [(回数, 行, detail)], "warnings": [...]}。純関数。

    同じ行は 1 件にまとめて回数を数える(出てきた順)。Shader error / warning の行は
    直後の空白で始まる行を最大 3 行まで detail に付ける。Assets/U7Bench/ を含む行は先頭に [bench] を付ける。
    """
    lines = [l.rstrip("\r\n") for l in lines]
    found = {"errors": {}, "warnings": {}}
    skip_until = -1
    for i, line in enumerate(lines):
        if i <= skip_until:
            continue
        if _matches(ERROR_PATTERNS, line):
            kind = "errors"
        elif _matches(WARNING_PATTERNS, line):
            kind = "warnings"
        else:
            continue
        detail = []
        if _SHADER_RE.match(line):
            detail = _detail(lines, i)
            skip_until = i + len(detail)
        text = f"[bench] {line}" if BENCH_MARK in line else line
        slot = found[kind].get(text)
        if slot is None:
            found[kind][text] = [1, detail]
        else:
            slot[0] += 1
    return {k: [(c, t, d) for t, (c, d) in v.items()] for k, v in found.items()}


def format_report(result, source, n_lines):
    errors, warnings = result["errors"], result["warnings"]
    out = [f"summary errors={sum(c for c, _, _ in errors)} warnings={sum(c for c, _, _ in warnings)} "
           f"source={source} lines={n_lines}", "", "ERRORS"]
    for title, items in (("ERRORS", errors), ("WARNINGS", warnings)):
        if title == "WARNINGS":
            out += ["", "WARNINGS"]
        for c, t, d in items:
            out.append(f"[{c}] {t}")
            out.extend(d)
    return out


def main(argv):
    ap = argparse.ArgumentParser(prog="ledgi.logscan")
    ap.add_argument("log")
    ap.add_argument("out")
    ap.add_argument("--kind", default="open")
    a = ap.parse_args(argv)
    if not os.path.isfile(a.log):
        print(f"[logscan] log not found: {a.log}", file=sys.stderr)
        return 2
    with open(a.log, encoding="utf-8", errors="replace") as f:
        lines = f.read().splitlines()
    result = scan(lines)
    report = format_report(result, os.path.basename(a.log), len(lines))
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with open(a.out, "w", encoding="utf-8", newline="") as f:
        f.write("\n".join(report) + "\n")
    print(f"[logscan] kind={a.kind} {report[0]}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
