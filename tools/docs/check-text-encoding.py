"""Fails when a tracked text file is not valid UTF-8 or holds mojibake (UTF-8 decoded as another code page).

The same check as Kaleido's build (no1ross/Kaleido, .github/workflows/build.yml, "Check text encoding"),
as a script so it runs locally too: U+FFFD, or the byte patterns of UTF-8 read as Windows-1252 or 437
(an em dash, U+2014, shown as the three characters U+00E2 U+20AC U+201D), which an editor or a tool can
silently write back.

Run from the repository root: python3 tools/docs/check-text-encoding.py
"""

import re
import subprocess
import sys

CORRUPTION = re.compile("\ufffd|\u00e2\u20ac|\u00c3[\u0080-\u00bf]|\u00c2[\u0080-\u00bf]|\u0393\u00c7")

EXTENSIONS = (".cs", ".md", ".txt", ".json", ".yml", ".yaml", ".xml", ".props", ".targets", ".csproj",
              ".slnx", ".slnf", ".editorconfig", ".http", ".ts", ".html", ".scss", ".css", ".razor", ".ps1",
              ".cmd", ".sh", ".py")


def main():
    files = subprocess.run(["git", "ls-files", "-z"], capture_output=True, check=True).stdout.decode("utf-8").split("\0")
    checked = findings = 0

    for path in (f for f in files if f.lower().endswith(EXTENSIONS)):
        checked += 1

        try:
            with open(path, encoding="utf-8") as handle:
                lines = handle.read().splitlines()
        except UnicodeDecodeError:
            print(f"::error file={path}::Not valid UTF-8.")
            findings += 1
            continue

        for number, line in enumerate(lines, 1):
            if CORRUPTION.search(line):
                print(f"::error file={path},line={number}::U+FFFD or mojibake (UTF-8 decoded as another code page).")
                findings += 1

    print(f"Text encoding: {checked} files checked, {findings} problem(s).")
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main())
