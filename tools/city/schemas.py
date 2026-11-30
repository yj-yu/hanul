#!/usr/bin/env python3
"""Writes the JSON schemas of the town economy content into content/schema (run after changing a content shape)."""
import json
import os
import sys

root = sys.argv[1] if len(sys.argv) > 1 else "content"
KINDS = ["staple", "food", "drink", "cloth", "raw", "material", "tool", "luxury", "learning", "faith", "remedy", "arms"]
STATS = ["output", "approval", "growth", "housing", "trade", "storage", "spoil", "tax", "upkeep", "order", "promotion", "corruption", "build", "speculation", "piracy"]
TERRAIN = ["plain", "river", "coast", "forest", "hills", "mountain", "steppe", "desert", "jungle"]


def ref(cat):
    return {"type": "string", "pattern": f"^[a-z][a-z0-9_]*:{cat}/[a-z][a-z0-9_-]*$"}


DEFS = {
    "localized": {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                  "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}},
    "modifier": {"type": "object", "required": ["stat", "value"], "additionalProperties": False,
                 "properties": {"stat": {"enum": STATS}, "value": {"type": "integer"}, "class": ref("class"), "kind": {"enum": KINDS}}},
    "amount": {"type": "object", "required": ["commodity", "amount"], "additionalProperties": False,
               "properties": {"commodity": ref("commodity"), "amount": {"type": "integer", "minimum": 1}}},
    "terrain": {"type": "array", "items": {"enum": TERRAIN}},
    "modifiers": {"type": "array", "items": {"$ref": "#/$defs/modifier"}},
}


def schema(title, desc, cat, required, props):
    base = {"id": ref(cat), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}}
    base.update(props)
    return {"$schema": "https://json-schema.org/draft/2020-12/schema", "title": title, "description": desc, "type": "object",
            "required": ["id", "names"] + required, "additionalProperties": False, "properties": base, "$defs": DEFS}


INT = {"type": "integer"}
NAT = {"type": "integer", "minimum": 0}
BOOL = {"type": "boolean"}
S = {
    "commodity": schema("Hanul town commodity", "A good bought and sold at town markets; price in pun (1/100 silver) a unit.", "commodity",
                        ["kind", "price"], {"kind": {"enum": KINDS}, "tier": {"type": "integer", "minimum": 1}, "price": {"type": "integer", "minimum": 1},
                                            "spoil": {"type": "integer", "minimum": 0, "maximum": 1000}, "good": ref("good"),
                                            "army": NAT, "wares": {"type": "array", "items": ref("ware")},
                                            "seasons": {"type": "object", "additionalProperties": {"type": "integer", "minimum": -90}},
                                            "war": {"type": "integer", "minimum": -90},
                                            "hard": {"type": "integer", "minimum": -90},
                                            "holy": {"type": "integer", "minimum": -90}}),
    "class": schema("Hanul town class", "A stratum of townsfolk: its needs per thousand people a day, its share of a new town, who it rises into.", "class",
                    ["needs"], {"rank": NAT, "share": NAT, "idle": BOOL, "trades": BOOL, "builds": BOOL, "risesTo": ref("class"),
                                "needs": {"type": "array", "items": {"type": "object", "required": ["amount"], "additionalProperties": False,
                                                                     "properties": {"commodity": ref("commodity"), "kind": {"enum": KINDS},
                                                                                    "amount": {"type": "integer", "minimum": 1},
                                                                                    "level": {"enum": ["basic", "comfort", "luxury"]}}}}}),
    "district": schema("Hanul town district", "A quarter of a town: workshop places and homes.", "district",
                       ["slots", "cost", "days"], {"slots": NAT, "tier": NAT, "cost": NAT, "days": {"type": "integer", "minimum": 1}, "start": BOOL, "port": BOOL,
                                                   "materials": {"type": "array", "items": {"$ref": "#/$defs/amount"}}, "labour": NAT,
                                                   "terrain": {"$ref": "#/$defs/terrain"}, "effects": {"$ref": "#/$defs/modifiers"},
                                                   "housing": {"type": "array", "items": {"type": "object", "required": ["class", "people"], "additionalProperties": False,
                                                                                          "properties": {"class": ref("class"), "people": {"type": "integer", "minimum": 1}}}}}),
    "workshop": schema("Hanul town workshop", "A workshop or institution in a district; amounts per level a day at full work.", "workshop",
                       ["district", "class", "workers", "cost", "days"],
                       {"district": ref("district"), "class": ref("class"), "workers": NAT, "cost": NAT, "days": {"type": "integer", "minimum": 1}, "upkeep": NAT,
                        "maxLevel": NAT, "tier": NAT, "seed": BOOL, "port": BOOL, "terrain": {"$ref": "#/$defs/terrain"},
                        "materials": {"type": "array", "items": {"$ref": "#/$defs/amount"}}, "labour": NAT,
                        "goods": {"type": "array", "items": ref("good")}, "inputs": {"type": "array", "items": {"$ref": "#/$defs/amount"}},
                        "outputs": {"type": "array", "items": {"$ref": "#/$defs/amount"}}, "effects": {"$ref": "#/$defs/modifiers"}}),
    "office": schema("Hanul town office", "A seat at the town office; effects are what a holder of ability 100 brings.", "office",
                     ["ability"], {"ability": {"enum": ["valour", "wisdom", "command", "governance", "charm"]}, "tier": NAT, "salary": NAT,
                                   "effects": {"$ref": "#/$defs/modifiers"}}),
    "policy": schema("Hanul town policy", "A standing order for a town; one of each group at a time.", "policy",
                     ["group"], {"group": {"type": "string", "minLength": 1}, "tier": NAT, "upkeep": NAT, "port": BOOL, "effects": {"$ref": "#/$defs/modifiers"},
                                 "approval": {"type": "array", "items": {"type": "object", "required": ["value"], "additionalProperties": False,
                                                                         "properties": {"class": ref("class"), "value": INT}}}}),
    "guild": schema("Hanul town guild", "A guild that forms where its class is many and its workshops stand.", "guild",
                    ["class", "workshops", "people", "levels"], {"class": ref("class"), "workshops": {"type": "array", "minItems": 1, "items": ref("workshop")},
                                                                 "people": NAT, "levels": NAT, "effects": {"$ref": "#/$defs/modifiers"},
                                                                 "charter": {"$ref": "#/$defs/modifiers"}, "wants": ref("policy")}),
    "tax": schema("Hanul town tax", "A town tax and the scale of levels a governor picks from.", "tax",
                  ["base", "levels"], {"base": {"enum": ["output", "head", "trade", "sales"]}, "class": ref("class"), "commodity": ref("commodity"),
                                       "approvalClass": ref("class"), "default": NAT,
                                       "levels": {"type": "array", "minItems": 1, "items": {"type": "object", "required": ["rate"], "additionalProperties": False,
                                                                                            "properties": {"rate": NAT, "approval": INT}}}}),
    "tier": schema("Hanul town tier", "A town tier; tiers past the last listed go on by rule.", "tier",
                   ["rank", "population", "districts"], {"rank": NAT, "population": NAT, "districts": {"type": "integer", "minimum": 1}}),
    "specialty": schema("Hanul town specialty", "A famous make (명품): a town whose workshop reaches the levels, on the right land, makes more of the commodity and sells it dear abroad.", "specialty",
                        ["commodity", "workshop", "levels"], {"commodity": ref("commodity"), "workshop": ref("workshop"), "levels": {"type": "integer", "minimum": 1},
                                                              "terrain": {"$ref": "#/$defs/terrain"}, "goods": {"type": "array", "items": ref("good")},
                                                              "output": NAT, "premium": NAT}),
    "shock": schema("Hanul market shock", "A market shock (장터 파동) that may strike a town: stock lost or found at once, and a want that lasts some days.", "shock",
                    ["days", "weight"], {"commodity": ref("commodity"), "kind": {"enum": KINDS}, "stock": {"type": "integer", "minimum": -100, "maximum": 300},
                                         "demand": {"type": "integer", "minimum": 0, "maximum": 1000}, "days": {"type": "integer", "minimum": 1},
                                         "weight": {"type": "integer", "minimum": 1}, "port": BOOL}),
}
for name, sch in S.items():
    with open(os.path.join(root, "schema", f"{name}.schema.json"), "w", encoding="utf-8") as f:
        json.dump(sch, f, ensure_ascii=False, indent=2)
        f.write("\n")
print(f"{len(S)} schemas")
