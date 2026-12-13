#!/usr/bin/env python3
"""Generate what people say: the replies to the hero's interactions and more overheard talks.

Replies (content/<pack>/replies) are picked by the client after an interaction, from the interaction and its outcome,
the speaker's voice and temperament, how the speaker feels about the hero and the circumstances (war, season, mood,
the hero's purse and fame, kinship, culture). Overheard talks (content/<pack>/talks/v_*.json) add voice-, temperament-
and feeling-bound exchanges to the hand-written ones. Run:

    python3 tools/talk/content.py --content content
"""

import argparse
import glob
import json
import os

from replies import GENERIC, VOICED, SITUATIONS, TEMPERED, REMEMBERED, CULTURED, WAYS, FAITHS
from talks import TALKS
from topics import TOPICS, PERSONAL, COLD_SHOULDER, KEYS


def t(ko, en):
    return {"ko": ko, "en": en}


BANDS = {
    "hostile": (None, -30),
    "cold": (-29, 5),
    "warm": (6, 39),
    "close": (40, None),
    "any": (None, None),
}


MEMORY_KINDS = ["met", "befriended", "quarrelled", "won_duel", "lost_duel", "sworn_kin", "courted", "wed", "taken_in", "turned_away",
                "beat_in_battle", "beaten_in_battle", "saw_wonder", "came_home", "studied", "saw_new_land", "made_fortune", "gave_up",
                "met_hero", "left_court", "fought_beside", "rode_with", "mourned", "outlived_foe", "reputation_defended",
                "defended_reputation", "pilgrim_help_received", "pilgrim_help_given", "pilgrim_letter_sent",
                "pilgrim_letter_received", "pilgrim_thanked", "pilgrim_account_shared", "pilgrim_thanks_received", "childhood_heard", "childhood_trusted",
                "released_by", "captive_advice_given", "displaced_by_hardship", "returned_after_relief",
                "stayed_with_family_after_relief",
                "displaced_by_market_hunger", "returned_after_market_recovery", "received_road_food",
                "shared_market_shift", "personal_support_received", "personal_support_turned_down",
                "shown_market_home_road", "independent_lesson_given", "learned_at_independent_school",
                "married_under_house_peace", "faith_kept_by_written_accord", "road_directions_story_heard",
                "accepted_after_house_lesson", "house_match_remembered", "faith_kept_by_inherited_accord"]
RECALLS = {"type": "array", "items": {"type": "object", "required": ["kind"], "additionalProperties": False, "properties": {
    "kind": {"enum": MEMORY_KINDS}, "with": {"type": "boolean"},
    "value": {"type": "integer", "description": "Match the optional detail of this memory exactly."},
    "days": {"type": "integer", "minimum": 1, "maximum": 3650}}}}


def cues(recalls):
    return [{"kind": k, **({"with": True} if w else {}), "days": d} for k, w, d in recalls]


def reply(pack, name, lines, on=(), outcome="any", voices=(), facets=(), band="any", when=(), weight=1, recalls=(), cultures=(), ways=(), aims=(), prefer_recent_memory=False):
    data = {"id": f"{pack}:reply/{name}"}
    if on:
        data["on"] = list(on)
    if outcome != "any":
        data["outcome"] = outcome
    if voices:
        data["voices"] = list(voices)
    if facets:
        data["facets"] = [dict(f) for f in facets]
    lo, hi = BANDS[band]
    if lo is not None:
        data["minRelation"] = lo
    if hi is not None:
        data["maxRelation"] = hi
    if when:
        data["when"] = list(when)
    if recalls:
        data["recalls"] = cues(recalls)
    if prefer_recent_memory:
        data["preferRecentMemory"] = True
    if cultures:
        data["cultures"] = list(cultures)
    if ways:
        data["lifestyles"] = list(ways)
    if aims:
        data["aims"] = list(aims)
    if weight != 1:
        data["weight"] = weight
    data["lines"] = [t(ko, en) for ko, en in lines]
    return data


def build_replies(pack):
    out = []
    for (on, outcome, band), lines in GENERIC.items():
        ons = on.split("+")
        out.append(reply(pack, f"{ons[0]}_{outcome}_{band}", lines, on=ons, outcome=outcome, band=band))
    for voice, table in VOICED.items():
        for (on, outcome), lines in table.items():
            ons = on.split("+")
            out.append(reply(pack, f"v_{voice}_{ons[0]}_{outcome}", lines, on=ons, outcome=outcome, voices=[voice], weight=2))
    for key, (on, outcome, when, band, lines) in SITUATIONS.items():
        out.append(reply(pack, f"w_{key}", lines, on=on.split("+") if on else (), outcome=outcome, when=when, band=band, weight=3))
    for key, (on, outcome, facets, lines) in TEMPERED.items():
        out.append(reply(pack, f"f_{key}", lines, on=on.split("+") if on else (), outcome=outcome, facets=facets, weight=2))
    for key, (on, outcome, recalls, band, lines) in REMEMBERED.items():
        out.append(reply(pack, f"m_{key}", lines, on=on.split("+") if on else (), outcome=outcome, recalls=recalls, band=band, weight=4))
    for culture, rows in CULTURED.items():
        for on, outcome, lines in rows:
            ons = on.split("+")
            out.append(reply(pack, f"c_{culture}_{ons[0]}_{outcome}", lines, on=ons, outcome=outcome,
                             cultures=[f"{pack}:culture/{culture}"], weight=2))
    for way, rows in WAYS.items():
        for on, outcome, lines in rows:
            ons = on.split("+")
            out.append(reply(pack, f"l_{way}_{ons[0]}_{outcome}", lines, on=ons, outcome=outcome, ways=[way], weight=2))
    for key, (on, outcome, when, lines) in FAITHS.items():
        out.append(reply(pack, f"faith_{key}", lines, on=on.split("+"), outcome=outcome, when=when, weight=3))
    for topic, spec in TOPICS.items():
        for i, (cond, lines) in enumerate(spec["answers"]):
            out.append(reply(pack, f"t_{topic}_{i + 1}", lines, on=[topic], voices=cond.get("voices", ()), facets=cond.get("facets", ()),
                             band=cond.get("band", "any"), when=cond.get("when", ()), weight=cond.get("weight", 1),
                             recalls=cond.get("recalls", ()), ways=cond.get("ways", ()), aims=cond.get("aims", ()),
                             prefer_recent_memory=cond.get("prefer_recent_memory", False)))
    out.append(reply(pack, "t_cold_shoulder", COLD_SHOULDER, on=PERSONAL, band="hostile", weight=2))
    return out


def write_replies(content, pack):
    folder = os.path.join(content, pack, "replies")
    os.makedirs(folder, exist_ok=True)
    for old in glob.glob(os.path.join(folder, "*.json")):
        os.remove(old)
    replies = build_replies(pack)
    seen = set()
    lines = 0
    for data in replies:
        name = data["id"].split("/")[1]
        assert name not in seen, name
        seen.add(name)
        lines += len(data["lines"])
        with open(os.path.join(folder, f"{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")

    localized = {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                 "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}
    facet = {"enum": ["courage", "compassion", "ambition", "honor", "curiosity", "temperance", "sociability", "piety"]}
    schema = {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "Hanul reply",
        "description": "What a person says back when the hero does something with them. The client picks among the replies that fit the interaction (on), its outcome, the speaker's voice and facets, the speaker's opinion of the hero and the circumstances (when). Lines take {hero}, {me}, {region}, {court}, for a reply that recalls a memory {them} and {where}, for free talk {aim}, {target}, {spouse}, {liege}, {faith} and {way}, and Korean particle forms such as {hero:이}. On names interactions or free-talk topics (content/<pack>/topics). Generated by tools/talk/content.py.",
        "type": "object", "required": ["id", "lines"], "additionalProperties": False,
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:reply/[a-z][a-z0-9_-]*$"},
            "on": {"type": "array", "items": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}},
            "outcome": {"enum": ["any", "success", "failure"]},
            "voices": {"type": "array", "items": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}},
            "facets": {"type": "array", "items": {"type": "object", "required": ["facet"], "additionalProperties": False,
                                                  "properties": {"facet": facet, "min": {"type": "integer"}, "max": {"type": "integer"}}}},
            "minRelation": {"type": "integer"}, "maxRelation": {"type": "integer"},
            "when": {"type": "array", "items": {"enum": [
                "at_war", "at_peace", "spring", "summer", "autumn", "winter", "stressed", "calm", "hero_rich", "hero_poor",
                "hero_famous", "hero_unknown", "same_culture", "foreign", "elder", "young", "spouse", "kin", "ruler", "general", "wounded", "same_faith", "other_faith", "hostile_faith",
                "married", "unmarried", "parent", "childless", "has_aim", "no_aim", "serving", "masterless",
                "house_wedding_in_peace", "house_wedding_in_feud", "house_match_reopened"]}},
            "cultures": {"type": "array", "items": {"type": "string"}},
            "recalls": RECALLS,
            "preferRecentMemory": {"type": "boolean"},
            "lifestyles": {"type": "array", "items": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}},
            "aims": {"type": "array", "items": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}},
            "weight": {"type": "integer", "minimum": 1, "maximum": 20},
            "lines": {"type": "array", "minItems": 1, "items": localized},
        },
        "allOf": [{
            "if": {"required": ["preferRecentMemory"], "properties": {"preferRecentMemory": {"const": True}}},
            "then": {"required": ["on", "recalls"], "properties": {"on": {"minItems": 1}, "recalls": {"minItems": 1}}},
        }],
    }
    with open(os.path.join(content, "schema", "reply.schema.json"), "w", encoding="utf-8") as fh:
        json.dump(schema, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    return len(replies), lines


def write_talks(content, pack):
    folder = os.path.join(content, pack, "talks")
    for old in glob.glob(os.path.join(folder, "v_*.json")):
        os.remove(old)
    for name, spec in TALKS.items():
        data = {"id": f"{pack}:talk/v_{name}", "tone": spec["tone"]}
        if spec.get("weight", 1) != 1:
            data["weight"] = spec["weight"]
        if spec.get("voices"):
            data["voices"] = spec["voices"]
        if spec.get("facets"):
            data["facets"] = spec["facets"]
        if spec.get("recalls"):
            data["recalls"] = cues(spec["recalls"])
        if spec.get("lifestyles"):
            data["lifestyles"] = spec["lifestyles"]
        if spec.get("cultures"):
            data["cultures"] = [f"{pack}:culture/{c}" for c in spec["cultures"]]
        lo, hi = BANDS[spec.get("band", "any")]
        if lo is not None:
            data["minRelation"] = lo
        if hi is not None:
            data["maxRelation"] = hi
        data["lines"] = [{"speaker": who, "text": t(ko, en)} for who, ko, en in spec["lines"]]
        with open(os.path.join(folder, f"v_{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")
    return len(TALKS)


def write_topics(content, pack):
    folder = os.path.join(content, pack, "topics")
    os.makedirs(folder, exist_ok=True)
    for old in glob.glob(os.path.join(folder, "*.json")):
        os.remove(old)
    examples = 0
    for name, spec in TOPICS.items():
        data = {"id": f"{pack}:topic/{name}", "names": t(*spec["names"]), "examples": {"ko": spec["ko"], "en": spec["en"]}}
        if name in KEYS:
            data["keys"] = {"ko": KEYS[name][0], "en": KEYS[name][1]}
        if spec.get("interaction"):
            data["interaction"] = spec["interaction"]
        examples += len(spec["ko"]) + len(spec["en"])
        with open(os.path.join(folder, f"{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")
    strings = {"type": "array", "items": {"type": "string", "minLength": 1}}
    schema = {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "Hanul free-talk topic",
        "description": "Something the hero may say to a person in their own words: many ways of saying it (Korean and English) for the offline sentence matcher, and the interaction it leads to, if any. The answers are the replies whose on names the topic. Generated by tools/talk/content.py.",
        "type": "object", "required": ["id", "names", "examples"], "additionalProperties": False,
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:topic/[a-z][a-z0-9_]*$"},
            "names": {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                      "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}},
            "examples": {"type": "object", "required": ["ko", "en"], "additionalProperties": False, "properties": {"ko": strings, "en": strings}},
            "keys": {"type": "object", "required": ["ko", "en"], "additionalProperties": False, "properties": {"ko": strings, "en": strings}},
            "interaction": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"},
        },
    }
    with open(os.path.join(content, "schema", "topic.schema.json"), "w", encoding="utf-8") as fh:
        json.dump(schema, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    return len(TOPICS), examples


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    parser.add_argument("--pack", default="core")
    args = parser.parse_args()
    files, lines = write_replies(args.content, args.pack)
    talks = write_talks(args.content, args.pack)
    topics, examples = write_topics(args.content, args.pack)
    print(f"talk: {files} reply sets ({lines} lines), {talks} voiced talks, {topics} free-talk topics ({examples} ways of saying them)")


if __name__ == "__main__":
    main()
