#!/usr/bin/env python3
"""Split the sim test classes into CI shards by their measured run time.

Prints the `dotnet test --filter` expression for one shard. Shards 1..N-1 list their classes; the last shard runs
every class the others do not list, so a new test class is never skipped (it lands in the last shard until the
timings are refreshed with --update).

    python3 tools/ci/shard.py --shards 4 --index 1          # filter for shard 1
    python3 tools/ci/shard.py --update TestResults/*.trx     # refresh tools/ci/test-times.json from test results
"""
import argparse
import collections
import json
import pathlib
import re
import sys
from xml.etree import ElementTree

ROOT = pathlib.Path(__file__).resolve().parents[2]
TESTS = ROOT / "sim" / "Hanul.Sim.Tests"
TIMES = ROOT / "tools" / "ci" / "test-times.json"
NAMESPACE = "Hanul.Sim.Tests"
UNKNOWN_SECONDS = 5.0


def test_classes():
    names = set()
    for path in TESTS.glob("*.cs"):
        text = path.read_text(encoding="utf-8")
        if "[Fact" not in text and "[Theory" not in text:
            continue
        names.update(re.findall(r"^public (?:sealed |static |abstract )*(?:partial )?class (\w+)", text, re.M))
    return sorted(names)


def plan(shards):
    times = json.loads(TIMES.read_text(encoding="utf-8")) if TIMES.exists() else {}
    classes = test_classes()
    # Longest first onto the lightest shard; the last shard is kept for unlisted (new) classes, so it starts with
    # their expected weight.
    loads = [0.0] * shards
    members = [[] for _ in range(shards)]
    known = sorted((c for c in classes if c in times), key=lambda c: (-times[c], c))
    loads[-1] = UNKNOWN_SECONDS * sum(1 for c in classes if c not in times)
    for c in known:
        i = min(range(shards), key=lambda k: (loads[k], k))
        loads[i] += times[c]
        members[i].append(c)
    return members, loads


def filter_for(shards, index):
    members, _ = plan(shards)
    if index < shards:
        return "|".join(f"FullyQualifiedName~{NAMESPACE}.{c}." for c in members[index - 1])
    others = [c for i in range(shards - 1) for c in members[i]]
    return "&".join(f"FullyQualifiedName!~{NAMESPACE}.{c}." for c in others) or f"FullyQualifiedName~{NAMESPACE}."


def update(paths):
    ns = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"
    totals = collections.Counter()
    for path in paths:
        for result in ElementTree.parse(path).getroot().iter(ns + "UnitTestResult"):
            h, m, s = result.get("duration", "0:0:0").split(":")
            name = result.get("testName").split("(")[0].rsplit(".", 1)[0].split(".")[-1]
            totals[name] += int(h) * 3600 + int(m) * 60 + float(s)
    TIMES.write_text(json.dumps({k: round(v, 1) for k, v in sorted(totals.items())}, indent=1) + "\n", encoding="utf-8")
    print(f"wrote {len(totals)} classes to {TIMES}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--shards", type=int, default=4)
    parser.add_argument("--index", type=int)
    parser.add_argument("--update", nargs="*")
    parser.add_argument("--show", action="store_true")
    args = parser.parse_args()
    if args.update:
        update(args.update)
    elif args.show:
        members, loads = plan(args.shards)
        for i, (m, load) in enumerate(zip(members, loads), 1):
            print(f"shard {i}: {load:7.0f} s, {len(m)} classes" + (" + unlisted" if i == args.shards else ""))
    elif args.index:
        if not 1 <= args.index <= args.shards:
            sys.exit("index out of range")
        print(filter_for(args.shards, args.index))
    else:
        parser.print_help()


if __name__ == "__main__":
    main()
