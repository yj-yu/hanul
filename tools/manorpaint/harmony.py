#!/usr/bin/env python3
"""Writes the harmony (어울림) of the manor's estate buildings into content/core/estates/*.json: what each building is
glad or sorry to stand near (within two tiles). "with" names a category (hall, housing, storage, food, industry,
military, civic, defense) or another estate. Categories give the base, buildings add their own. Re-run after editing.

    python3 tools/manorpaint/harmony.py --content content
"""
import argparse
import json
import pathlib

CATEGORY = {
    "hall": [("civic", 2), ("housing", 1), ("garden", 2), ("industry", -2)],
    "housing": [("civic", 2), ("well", 2), ("garden", 2), ("food", 1), ("storage", 1), ("industry", -2), ("military", -1)],
    "storage": [("food", 2), ("industry", 1), ("storage", 1)],
    "food": [("storage", 2), ("food", 1), ("well", 1), ("industry", -1), ("military", -1)],
    "industry": [("storage", 2), ("industry", 1), ("housing", -1), ("civic", -1)],
    "military": [("defense", 2), ("military", 1), ("civic", -1), ("housing", -1)],
    "civic": [("housing", 2), ("civic", 1), ("garden", 2), ("industry", -2)],
    "defense": [],
}

ESTATE = {
    "mill": [("grain_farm", 3)],
    "bakery": [("mill", 3), ("housing", 1)],
    "brewery": [("grain_farm", 2), ("tavern", 2)],
    "smithy": [("smelter", 3), ("mine", 2), ("well", 1)],
    "smelter": [("mine", 3), ("woodcutter", 1)],
    "armourer": [("smithy", 3), ("armoury", 2)],
    "spear_shop": [("woodcutter", 2), ("smithy", 1), ("armoury", 2)],
    "bowyer": [("woodcutter", 3), ("armoury", 2)],
    "armoury": [("barracks", 2)],
    "barracks": [("armoury", 2), ("tower", 1)],
    "tavern": [("housing", 2), ("brewery", 2), ("market", 1), ("temple", -2), ("school", -2)],
    "temple": [("garden", 2), ("shrine", 1), ("tavern", -2), ("market", -1)],
    "shrine": [("garden", 2), ("orchard", 1)],
    "herbalist": [("garden", 3), ("housing", 1)],
    "market": [("housing", 2), ("storage", 1), ("tavern", 1)],
    "school": [("temple", 1), ("garden", 1), ("tavern", -2)],
    "pasture": [("grain_farm", 1), ("well", 1), ("housing", -1)],
    "orchard": [("garden", 1), ("well", 1)],
    "garden": [("housing", 1), ("hall", 2), ("well", 1)],
    "well": [("housing", 2), ("garden", 1)],
    "fishery": [("storage", 1), ("market", 1)],
    "woodcutter": [("stockpile", 2)],
    "quarry": [("stockpile", 2), ("housing", -1)],
    "mine": [("stockpile", 1), ("housing", -2)],
    "stockpile": [("industry", 1)],
}

CATEGORIES = set(CATEGORY)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    folder = pathlib.Path(args.content) / "core" / "estates"
    names = {p.stem for p in folder.glob("*.json")}
    written = 0
    for path in sorted(folder.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        rules = {}
        for name, points in CATEGORY[data["category"]] + ESTATE.get(path.stem, []):
            if name in CATEGORIES:
                target = name
            elif name in names:
                target = f"core:estate/{name}"
            else:
                raise SystemExit(f"{path.stem}: unknown harmony target {name}")
            rules[target] = rules.get(target, 0) + points
        rules = {k: v for k, v in rules.items() if v != 0}
        data.pop("harmony", None)
        if rules:
            data["harmony"] = [{"with": k, "points": v} for k, v in rules.items()]
            written += 1
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"harmony: {written} estate buildings")


if __name__ == "__main__":
    main()
