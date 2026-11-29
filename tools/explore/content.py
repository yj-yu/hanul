#!/usr/bin/env python3
"""Writes the wide world's content: site kinds, landmarks, feats, customs, landscapes, charts, legendary treasures and
travel encounters, from the tables in this folder, into content/core/.

    python3 tools/explore/content.py --content content
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from journeys import JOURNEYS  # noqa: E402
from kinds import CHARTS, FEATS, KINDS, LEGENDS, L  # noqa: E402
from landmarks import LANDMARKS  # noqa: E402
from lore import CUSTOMS, LANDSCAPES  # noqa: E402


def write(root, folder, entry):
    name = entry["id"].split("/")[-1]
    path = os.path.join(root, "core", folder, f"{name}.json")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(entry, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    for k in KINDS:
        write(args.content, "sitekinds", k)
    for m in LANDMARKS:
        write(args.content, "landmarks", m)
    for f in FEATS:
        write(args.content, "feats", f)
    for item in CHARTS + LEGENDS:
        write(args.content, "items", item)
    for e in JOURNEYS:
        write(args.content, "encounters", e)
    for culture, (dishes, customs, greetings) in CUSTOMS.items():
        write(args.content, "customs", {
            "id": f"core:customs/{culture}",
            "culture": f"core:culture/{culture}",
            "dishes": [L(a, b) for a, b in dishes],
            "customs": [L(a, b) for a, b in customs],
            "greetings": [L(a, b) for a, b in greetings],
        })
    for terrain, (lines, seasons) in LANDSCAPES.items():
        write(args.content, "landscapes", {
            "id": f"core:landscape/{terrain}",
            "terrain": terrain,
            "lines": [L(a, b) for a, b in lines],
            "seasons": {s: [L(a, b) for a, b in v] for s, v in seasons.items()},
        })
    print(f"explore content: {len(KINDS)} kinds, {len(LANDMARKS)} landmarks, {len(FEATS)} feats, {len(CHARTS)} charts, "
          f"{len(LEGENDS)} legends, {len(JOURNEYS)} journeys, {len(CUSTOMS)} customs, {len(LANDSCAPES)} landscapes")


if __name__ == "__main__":
    main()
