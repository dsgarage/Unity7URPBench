import os
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from ledgi import logscan  # noqa: E402


class ScanTest(unittest.TestCase):
    def test_cs_error_and_warning(self):
        lines = [
            "Assets/Foo.cs(3,5): error CS1002: ; expected",
            "Assets/Foo.cs(9,1): warning CS0618: 'X' is obsolete",
            "normal line",
        ]
        r = logscan.scan(lines)
        self.assertEqual(len(r["errors"]), 1)
        self.assertEqual(r["errors"][0][0], 1)
        self.assertEqual(len(r["warnings"]), 1)

    def test_duplicates_are_counted(self):
        line = "Assets/Foo.cs(3,5): error CS1002: ; expected"
        r = logscan.scan([line, "x", line, line])
        self.assertEqual(r["errors"], [(3, line, [])])

    def test_shader_error_detail_max_three(self):
        lines = [
            "Shader error in 'Hidden/X': syntax error at line 5",
            "  compiling vertex program",
            "  Platform defines: UNITY",
            "\tkeywords: A B",
            "  fourth line is dropped",
            "next",
        ]
        r = logscan.scan(lines)
        count, text, detail = r["errors"][0]
        self.assertEqual(text, lines[0])
        self.assertEqual(detail, lines[1:4])
        self.assertEqual(r["warnings"], [])

    def test_shader_warning_detail(self):
        r = logscan.scan(["Shader warning in 'Y': foo", "  detail", "other"])
        self.assertEqual(r["warnings"][0][2], ["  detail"])

    def test_bench_mark(self):
        r = logscan.scan(["Assets/U7Bench/Runtime/A.cs(1,1): error CS0103: nope"])
        self.assertTrue(r["errors"][0][1].startswith("[bench] "))

    def test_error_patterns(self):
        lines = [
            "Scripts have compiler errors",
            "An error occurred while resolving packages",
            "[Package Manager] ERROR something",
            "NullReferenceException: boom",
            "Error building Player",
            "Compilation failed",
        ]
        self.assertEqual(len(logscan.scan(lines)["errors"]), 6)

    def test_warning_patterns(self):
        lines = ["this is Deprecated", "[Package Manager] Warning: x", "OBSOLETE api"]
        r = logscan.scan(lines)
        self.assertEqual(len(r["warnings"]), 3)
        self.assertEqual(r["errors"], [])

    def test_clean_log(self):
        self.assertEqual(logscan.scan(["hello", "world"]), {"errors": [], "warnings": []})

    def test_main_writes_report(self):
        with tempfile.TemporaryDirectory() as d:
            log = os.path.join(d, "a.log")
            out = os.path.join(d, "sub", "out.txt")
            with open(log, "w", encoding="utf-8") as f:
                f.write("error CS0001: x\nerror CS0001: x\nwarning CS0618: y\n")
            self.assertEqual(logscan.main([log, out, "--kind", "open"]), 0)
            with open(out, encoding="utf-8") as f:
                text = f.read().splitlines()
            self.assertEqual(text[0], "summary errors=2 warnings=1 source=a.log lines=3")
            self.assertIn("ERRORS", text)
            self.assertIn("WARNINGS", text)
            self.assertIn("[2] error CS0001: x", text)

    def test_main_missing_log(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(logscan.main([os.path.join(d, "none.log"), os.path.join(d, "o.txt")]), 2)


if __name__ == "__main__":
    unittest.main()
