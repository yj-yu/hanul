#!/usr/bin/env python3
"""Keeps client/assets/i18n/ui.csv in step with the client code.

Every Korean string literal in client/src is a translation key (the client wraps them in Loc.T / Loc.F), so this
scans the C# sources, adds rows for new keys with an empty English cell, drops rows nobody uses any more and
keeps the English already written. With --check it changes nothing and fails when a key has no English, which
is what CI runs.

    python3 tools/i18n/extract.py            # update the table
    python3 tools/i18n/extract.py --check    # fail on missing or stale rows
"""
import csv
import io
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
SOURCES = ROOT / "client" / "src"
TABLE = ROOT / "client" / "assets" / "i18n" / "ui.csv"
HANGUL = re.compile("[가-힣]")
# Literals that are not player text: Korean particles picked by code, and language names shown in their own script.
IGNORED = {"을", "를", "이", "가", "과", "와", "은", "는", "으로", "로", "한국어"}
# Files whose Korean literals are data for the code, not text to translate.
SKIP_FILES = {"NameRoman.cs", "HotkeyMeanings.cs"}
ESCAPES = {"n": "\n", "t": "\t", '"': '"', "\\": "\\", "'": "'", "0": "\0"}


def literals(code: str):
    """Yields the value of every regular and interpolated string literal outside comments, in order."""
    i, n = 0, len(code)
    while i < n:
        if code.startswith("//", i):
            j = code.find("\n", i)
            i = n if j < 0 else j
        elif code.startswith("/*", i):
            i = code.find("*/", i) + 2
        elif code.startswith('@"', i):
            j = i + 2
            while not (code[j] == '"' and code[j + 1] != '"'):
                j += 2 if code[j] == '"' else 1
            yield code[i + 2 : j].replace('""', '"')
            i = j + 1
        elif code.startswith('$"', i):
            # Interpolated text itself is not a key (Korean ones become Loc.F templates), but the holes are code
            # and may hold Loc.T calls of their own.
            depth, j, hole = 0, i + 2, []
            while True:
                c = code[j]
                if depth == 0 and (c == "\\" or code[j : j + 2] in ("{{", "}}")):
                    j += 2
                    continue
                if depth > 0 and c == '"':
                    k = j + 1
                    while code[k] != '"':
                        k += 2 if code[k] == "\\" else 1
                    hole.append(code[j : k + 1])
                    j = k + 1
                    continue
                if c == "{":
                    depth += 1
                    if depth == 1:
                        j += 1
                        continue
                elif c == "}":
                    depth -= 1
                    if depth == 0:
                        yield from literals("".join(hole))
                        hole = []
                        j += 1
                        continue
                elif c == '"' and depth == 0:
                    break
                if depth > 0:
                    hole.append(c)
                j += 1
            i = j + 1
        elif code[i] == '"':
            j, out = i + 1, []
            while code[j] != '"':
                if code[j] == "\\":
                    nxt = code[j + 1]
                    if nxt == "u":
                        out.append(chr(int(code[j + 2 : j + 6], 16)))
                        j += 6
                        continue
                    out.append(ESCAPES.get(nxt, nxt))
                    j += 2
                else:
                    out.append(code[j])
                    j += 1
            yield "".join(out)
            i = j + 1
        elif code[i] == "'":
            j = i + 1
            while code[j] != "'":
                j += 2 if code[j] == "\\" else 1
            i = j + 1
        else:
            i += 1


# Loc.C("context", "한국어") reads the row "[context] 한국어" first, so such calls add that row too.
CONTEXT_CALL = re.compile(r'Loc\.C\("(\w+)",\s*"([^"\\]*)"\)')


def keys():
    found = {}
    for path in sorted(SOURCES.rglob("*.cs")):
        if path.name in SKIP_FILES:
            continue
        code = path.read_text(encoding="utf-8")
        for context, value in CONTEXT_CALL.findall(code):
            found.setdefault(f"[{context}] {value}", path.relative_to(ROOT).as_posix())
        for value in literals(code):
            if HANGUL.search(value) and value not in IGNORED:
                found.setdefault(value, path.relative_to(ROOT).as_posix())
    return found


def encode(text: str) -> str:
    return text.replace("\n", "\\n")


def decode(text: str) -> str:
    return text.replace("\\n", "\n")


WATCH = TABLE.with_name("watch.csv")


def read_table(path=TABLE):
    rows = {}
    if path.exists():
        reader = csv.reader(io.StringIO(path.read_text(encoding="utf-8")))
        for row in reader:
            if not row or row[0] == "ko":
                continue
            rows[decode(row[0])] = decode(row[1]) if len(row) > 1 else ""
    return rows


def check_display_punctuation():
    files = [
        TABLE, WATCH,
        *(ROOT / "client" / "src").rglob("*.cs"),
        *(ROOT / "content" / "core").rglob("*.json"),
    ]
    offenders = []
    for path in files:
        text = path.read_text(encoding="utf-8")
        if "\u00b7" in text or "\u22c5" in text or r"\cdot" in text:
            offenders.append(path.relative_to(ROOT))
    for path in sorted(offenders):
        print(f"display text contains a middle-dot separator: {path}")
    return len(offenders)


def main():
    check = "--check" in sys.argv
    used = keys()
    table = read_table()
    watch = read_table(WATCH)
    collisions = table.keys() & watch.keys()
    if collisions:
        sys.exit(f"duplicate base/watch phrases: {sorted(collisions)}")
    table.update(watch)
    missing = [k for k in used if not table.get(k)]
    stale = [k for k in table if k not in used]
    if check:
        for k in missing:
            print(f"missing English: {encode(k)!r} ({used[k]})")
        for k in stale:
            print(f"unused row: {encode(k)!r}")
        punctuation = check_display_punctuation()
        print(f"i18n: {len(used)} keys, {len(missing)} missing, {len(stale)} unused, {punctuation} punctuation violations")
        sys.exit(1 if missing or stale or punctuation else 0)

    out = io.StringIO()
    writer = csv.writer(out, lineterminator="\n")
    writer.writerow(["ko", "en"])
    for k in sorted(used.keys() - watch.keys()):
        writer.writerow([encode(k), encode(table.get(k, ""))])
    TABLE.parent.mkdir(parents=True, exist_ok=True)
    TABLE.write_text(out.getvalue(), encoding="utf-8")
    print(f"i18n: wrote {len(used)} keys ({len(missing)} without English, {len(stale)} dropped) to {TABLE.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
