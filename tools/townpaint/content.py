#!/usr/bin/env python3
"""Writes the town content: the structures that stand on a town plan (content/core/structures) and each culture's
town style (content/core/townstyles). Edit the tables here and re-run, or edit the JSON directly.

    python3 tools/townpaint/content.py --content content
"""
import argparse
import json
import pathlib

# id, ko, en, shape, district, width, depth, extra
STRUCTURES = [
    ("cottage", "오두막", "Cottage", "house", "residential", 2, 2, dict(cost=20, weight=6)),
    ("house", "살림집", "House", "house", "residential", 3, 2, dict(cost=35, weight=9)),
    ("house_large", "큰 집", "Large house", "house", "residential", 4, 3, dict(cost=60, weight=3, development=3)),
    ("townhouse", "이층 집", "Townhouse", "townhouse", "residential", 3, 2, dict(cost=70, weight=4, development=4, storeys=2, workshops=["tiled_house"])),
    ("mansion", "대갓집", "Mansion", "mansion", "noble", 5, 4, dict(cost=160, weight=1, development=5, storeys=2)),
    ("shop", "가게", "Shop", "shop", "market", 3, 2, dict(cost=50, weight=4, development=2, workshops=["shops"])),
    ("stall", "노점", "Stall", "stall", "market", 2, 1, dict(cost=10, weight=3)),
    ("tea_house", "찻집", "Tea house", "shop", "market", 3, 2, dict(cost=60, development=3, buildings=["tea_house"], workshops=["teahouse"])),
    ("tavern", "주막", "Tavern", "tavern", "market", 4, 3, dict(venue="tavern", unique=True, cost=120, storeys=2, workshops=["inn", "brewery"])),
    ("market", "장터", "Market", "market", "market", 5, 3, dict(venue="market", unique=True, cost=110, buildings=["market", "spice_market", "guild_hall"], workshops=["market_day"])),
    ("alley", "뒷골목 노름방", "Back-alley den", "den", "market", 3, 2, dict(venue="alley", unique=True, cost=60)),
    ("smithy", "대장간", "Smithy", "workshop", "craft", 3, 3, dict(venue="smithy", unique=True, cost=140, buildings=["smithy"], workshops=["smithy", "smelter", "arsenal"])),
    ("workshop", "공방", "Workshop", "workshop", "craft", 3, 2, dict(cost=80, weight=2, development=2,
        buildings=["silk_house", "gem_cutters", "ivory_carvers", "sawmill", "print_house", "fur_lodge", "salt_works"],
        workshops=["weaving_mill", "silk_loom", "pottery_kiln", "porcelain_kiln", "paper_mill", "press", "goldsmith", "incense_house", "apothecary", "mint"])),
    ("warehouse", "창고", "Warehouse", "warehouse", "market", 4, 2, dict(cost=60, weight=1, development=3, buildings=["caravanserai"], workshops=["warehouse"])),
    ("granary", "곳간", "Granary", "granary", "farm", 3, 3, dict(cost=90, buildings=["granary"], workshops=["granary"])),
    ("temple", "큰 절", "Temple", "temple", "sacred", 5, 4, dict(venue="temple", unique=True, cost=240, buildings=["temple"], workshops=["great_temple"])),
    ("shrine", "사당", "Shrine", "shrine", "sacred", 2, 2, dict(cost=40, weight=1, buildings=["shrine"], workshops=["shrine"])),
    ("school", "서당", "School", "school", "civic", 4, 3, dict(venue="school", unique=True, cost=120, development=2, buildings=["academy", "exam_hall"], workshops=["village_school", "academy"])),
    ("library", "장서각", "Library", "library", "civic", 4, 3, dict(unique=True, cost=200, development=5, buildings=["great_library"])),
    ("office", "관아", "Magistrate's office", "hall", "civic", 6, 4, dict(venue="office", unique=True, cost=0, storeys=1)),
    ("palace", "궁궐", "Palace", "palace", "civic", 8, 5, dict(venue="office", unique=True, seat=True, cost=0, storeys=2)),
    ("barracks", "병영", "Barracks", "barracks", "military", 5, 3, dict(venue="barracks", unique=True, cost=140, buildings=["barracks", "chapterhouse", "dojo"])),
    ("yard", "연무장", "Training yard", "yard", "military", 5, 4, dict(venue="yard", unique=True, cost=80, buildings=["drill_field"])),
    ("stable", "마구간", "Stable", "stable", "military", 4, 2, dict(cost=70, development=2, buildings=["stud_farm", "great_pasture", "post_station"], workshops=["stud"])),
    ("watchtower", "망루", "Watchtower", "tower", "military", 2, 2, dict(cost=60, development=3, storeys=3)),
    ("harbour", "포구", "Harbour", "dock", "harbour", 5, 3, dict(venue="harbour", unique=True, port=True, cost=160, buildings=["harbour_market", "pearl_divers"], workshops=["wharf", "fishery", "shipyard"])),
    ("lighthouse", "등대", "Lighthouse", "tower", "harbour", 2, 2, dict(port=True, unique=True, cost=120, development=4, storeys=4, workshops=["lighthouse"])),
    ("lookout", "누각", "Pavilion tower", "lookout", "civic", 4, 4, dict(unique=True, cost=180, development=3, storeys=3)),
    ("landmark", "신물", "Wonder", "landmark", "civic", 6, 5, dict(unique=True, wonder=True, cost=0)),
    ("infirmary", "약방", "Apothecary", "shop", "civic", 3, 2, dict(cost=70, development=3, workshops=["infirmary"])),
    ("well", "우물", "Well", "well", "green", 1, 1, dict(decor=True, cost=15, buildings=["stepwell"], workshops=["well", "brine_well"])),
    ("tree", "나무", "Tree", "tree", "green", 1, 1, dict(decor=True, cost=5)),
    ("garden", "정원", "Garden", "garden", "green", 3, 3, dict(decor=True, cost=40, development=3, workshops=["garden", "herb_garden"])),
    ("pond", "연못", "Pond", "pond", "green", 3, 2, dict(decor=True, cost=50, development=4)),
    ("pavilion", "정자", "Pavilion", "pavilion", "green", 3, 3, dict(decor=True, cost=60, development=3)),
    ("statue", "석상", "Statue", "statue", "green", 1, 1, dict(decor=True, cost=30)),
    ("field", "밭", "Field", "field", "farm", 4, 3, dict(decor=True, outside=True, cost=10,
        buildings=["irrigation", "hill_village"],
        workshops=["paddy", "barley_field", "hemp_field", "cotton_field", "mulberry", "tea_garden", "pasture", "woodlot"])),
]

# Harmony (어울림): what a structure is glad or sorry to have within two tiles. "with" names a district, a feature of
# the plan (water, plaza, road, wall) or another structure (by its name). Each rule counts up to twice for lots and once
# for a feature; a town's harmony is the sum over its lots. Districts give the base, structures add their own.
DISTRICT_HARMONY = {
    "residential": [("green", 2), ("market", 1), ("sacred", 1), ("water", 1), ("craft", -2), ("military", -2), ("harbour", -1)],
    "market": [("plaza", 3), ("road", 1), ("market", 1), ("residential", 1), ("sacred", -1)],
    "craft": [("craft", 2), ("water", 2), ("market", 1), ("road", 1), ("noble", -2), ("sacred", -1)],
    "civic": [("plaza", 3), ("green", 2), ("noble", 1), ("civic", 1), ("craft", -2), ("harbour", -1)],
    "noble": [("green", 3), ("water", 2), ("civic", 1), ("noble", 1), ("craft", -3), ("market", -2), ("military", -1)],
    "sacred": [("green", 3), ("water", 2), ("sacred", 1), ("market", -2), ("craft", -2), ("military", -2)],
    "military": [("wall", 3), ("road", 1), ("military", 1), ("sacred", -1), ("noble", -1)],
    "harbour": [("water", 4), ("market", 1), ("craft", 1)],
    "farm": [("water", 2), ("green", 1), ("noble", -1)],
    "green": [("water", 2), ("green", 1), ("sacred", 1), ("plaza", 1), ("craft", -1)],
}

STRUCTURE_HARMONY = {
    "tavern": [("market", 2), ("stall", 1), ("school", -2), ("temple", -2)],
    "alley": [("tavern", 2), ("office", -3), ("barracks", -2), ("temple", -1)],
    "smithy": [("well", 2), ("stable", 1), ("residential", -1)],
    "school": [("library", 3), ("tree", 1), ("tavern", -2), ("alley", -3)],
    "library": [("school", 2), ("garden", 2), ("pond", 1)],
    "well": [("residential", 2), ("plaza", 1)],
    "stall": [("market", 2), ("tavern", 1)],
    "stable": [("road", 2), ("barracks", 2), ("residential", -1)],
    "granary": [("field", 2), ("market", 1)],
    "pavilion": [("pond", 3), ("tree", 1), ("water", 2)],
    "pond": [("pavilion", 2), ("garden", 2)],
    "shrine": [("tree", 2), ("residential", 1)],
    "infirmary": [("residential", 2), ("well", 1)],
    "tea_house": [("garden", 2), ("pond", 2), ("water", 1)],
    "lookout": [("wall", 2), ("water", 2), ("green", 1)],
    "watchtower": [("wall", 3)],
    "palace": [("garden", 2), ("pond", 2)],
    "mansion": [("garden", 2), ("pond", 2)],
}

DESCRIPTIONS = {
    "cottage": ("한 칸짜리 작은 집.", "A one-room home."),
    "house": ("보통 백성이 사는 집.", "Where ordinary people live."),
    "palace": ("도읍에만 서는 통치자의 궁.", "The ruler's palace, raised only in a seat."),
    "landmark": ("이 고을이 세운 신물이 선다.", "Where the wonder of this town stands."),
    "field": ("성 밖의 밭과 목초지.", "Fields and pastures outside the walls."),
}

# culture, layout, wall, roof, dwelling, street, landmark, (wall, roof, trim, accent), trees, canals
STYLES = [
    ("amanagi", "organic", "plaster", "curved_tile", "house", "flagstone", "keep", ("#ece6d6", "#56657c", "#b8402e", "#f2a8c0"), ["cherry", "pine", "bamboo"], False),
    ("barga_clans", "ring", "snow", "hide", "tent", "snow", "fire_ring", ("#8a6e52", "#a88a66", "#e8eef4", "#7ad0e0"), ["fir", "birch"], False),
    ("black_sails", "organic", "wreck", "sail", "house", "plank", "mast", ("#5e4a38", "#d8ccb0", "#2a2228", "#c0302a"), ["palm"], False),
    ("byeotnuri", "ring", "mud", "thatch", "round_hut", "red_earth", "sun_statue", ("#b4583a", "#c8a050", "#d4a030", "#2e8a4a"), ["baobab", "acacia", "palm"], False),
    ("cheonwon", "grid", "brick", "curved_tile", "house", "flagstone", "pagoda", ("#e8dcc4", "#3e8a6e", "#b8302a", "#e0b040"), ["willow", "cherry", "pine"], True),
    ("dolme_deephold", "terraced", "rock", "flat", "house", "flagstone", "deep_hall", ("#8a8478", "#5e5a54", "#c08a3a", "#e0a040"), ["fir"], False),
    ("dueok_fireisles", "scattered", "lava", "palm", "round_hut", "sand", "volcano_ring", ("#4a4042", "#8a9a4a", "#c84a2a", "#f0a030"), ["palm", "fern"], False),
    ("eldmark", "organic", "stone", "slate", "timber", "cobble", "cathedral", ("#e6dcc4", "#4e5a6e", "#5a3e2a", "#b8302e"), ["oak", "maple", "birch"], False),
    ("garam_thrones", "canal", "reed", "reed", "stilt", "plank", "throne_rock", ("#a88a5a", "#c8b070", "#5a4630", "#4aa08a"), ["willow", "mangrove", "palm"], True),
    ("haein_tidecourt", "canal", "coral", "shell", "round_hut", "sand", "tide_palace", ("#e8a898", "#ece4d4", "#3ab0b0", "#f4e8c0"), ["coral", "palm"], True),
    ("hanmoe", "terraced", "stone", "curved_tile", "house", "flagstone", "pagoda", ("#ece4d0", "#3c3e48", "#8a5a3a", "#b6442c"), ["pine", "maple", "bamboo"], False),
    ("hornwind", "ring", "thorn", "thatch", "round_hut", "red_earth", "drum_rock", ("#a8784a", "#b89a58", "#6a4428", "#c83a2a"), ["acacia", "baobab"], False),
    ("jargai", "ring", "wagon", "felt", "tent", "dirt", "great_tent", ("#ece6d8", "#f4f0e4", "#2f6ab0", "#d84a3a"), ["birch"], False),
    ("karamsar", "ring", "mud", "dome", "house", "sand", "star_well", ("#e8d8b0", "#f2eee4", "#2a8a9a", "#2a4a8a"), ["palm", "cactus"], False),
    ("mahadipa", "grid", "brick", "flat", "house", "flagstone", "temple_tower", ("#c06a46", "#d89a40", "#2a9a8a", "#e0a020"), ["palm", "baobab"], True),
    ("misttower", "terraced", "stone", "reed", "house", "flagstone", "beacon", ("#bcb4c4", "#6a5a7a", "#4a4458", "#a080d0"), ["willow", "fir"], False),
    ("moraeiri_pack", "scattered", "mud", "hide", "mound", "sand", "bone_arch", ("#c8a070", "#b84a3a", "#6a4a30", "#4ab0d0"), ["cactus", "palm"], False),
    ("seorihol", "linear", "palisade", "turf", "longhouse", "plank", "oath_stone", ("#6a5038", "#6a8a4a", "#3a2a20", "#6af0a0"), ["fir", "birch"], False),
    ("solbaram_greatwood", "scattered", "hedge", "leaf", "round_hut", "moss", "great_tree", ("#8a6a46", "#5a9a4a", "#c8d890", "#f0e0a0"), ["giant", "fern", "oak"], False),
    ("untamed", "scattered", "palisade", "thatch", "cabin", "dirt", "spring", ("#8a6a48", "#7a6a50", "#4a3828", "#c0a060"), ["oak", "pine"], False),
    ("yeoubi_markets", "canal", "plaster", "curved_tile", "house", "cobble", "theatre", ("#d8c4a0", "#b8402e", "#3a2a3a", "#f0c050"), ["willow", "cherry", "maple"], True),
]


# The outline of each culture's town wall: a square curtain, a round ring, a star of bastions, an octagon or a wall that
# wanders with the ground. Cultures not listed keep the shape their layout gives.
WALL_SHAPES = {
    "cheonwon": "square", "mahadipa": "square", "seorihol": "square",
    "eldmark": "star", "karamsar": "star", "dolme_deephold": "star",
    "hanmoe": "octagon", "amanagi": "octagon", "misttower": "octagon",
    "haein_tidecourt": "round", "garam_thrones": "round", "barga_clans": "round", "jargai": "round",
    "byeotnuri": "round", "hornwind": "round",
    "yeoubi_markets": "irregular", "black_sails": "irregular", "untamed": "irregular",
}


# The air of each culture's towns (presentation): a colour grade over the streets ("grade", strength in percent), what
# drifts on the wind (petals, leaves, snow, spray, dust, sand, embers, ash, mist, fireflies, spores, pollen), and the
# street props of the Higgsfield streets sheet (client/assets/town/hf/streets.png) that stand about its squares and doors.
AMBIENCE = {
    "amanagi": ("#ffd8e6", 10, "petals", ["st_lantern_stone", "st_spout", "st_incense"]),
    "barga_clans": ("#cfe4ff", 14, "snow", ["st_sled", "st_crystal", "st_campfire", "st_hide_frame"]),
    "black_sails": ("#ffd0a0", 8, "spray", ["st_nets", "st_anchor", "st_barrels"]),
    "byeotnuri": ("#ffc070", 12, "dust", ["st_obelisk", "st_drum", "st_fruit_stall"]),
    "cheonwon": ("#ffe0b0", 8, "leaves", ["st_lantern_red", "st_incense", "st_fruit_stall"]),
    "dolme_deephold": ("#ffb070", 10, "embers", ["st_forge", "st_crystal", "st_cairn", "st_barrels"]),
    "dueok_fireisles": ("#ff8050", 12, "ash", ["st_lava_rocks", "st_campfire", "st_drum"]),
    "eldmark": ("#d8e4ff", 6, "leaves", ["st_iron_lamp", "st_barrels", "st_roofed_well"]),
    "garam_thrones": ("#c0ffd8", 10, "mist", ["st_lotus_tub", "st_nets", "st_garland_post"]),
    "haein_tidecourt": ("#a0f0ff", 12, "spray", ["st_coral", "st_nets", "st_star_fountain"]),
    "hanmoe": ("#fff0d0", 6, "leaves", ["st_jars", "st_lantern_stone", "st_cairn"]),
    "hornwind": ("#ffb060", 12, "dust", ["st_drum", "st_horse_banner", "st_bone_arch", "st_campfire"]),
    "jargai": ("#fff4d8", 8, "pollen", ["st_horse_banner", "st_felt_wagon", "st_campfire"]),
    "karamsar": ("#ffd890", 14, "sand", ["st_carpets", "st_spices", "st_brass_lamp", "st_star_fountain"]),
    "mahadipa": ("#ffc080", 12, "pollen", ["st_garland_post", "st_brass_lamp", "st_lotus_tub", "st_dye_rack", "st_spices"]),
    "misttower": ("#c8b8ff", 14, "mist", ["st_mist_lamp", "st_rune_stone", "st_cairn"]),
    "moraeiri_pack": ("#ffc890", 12, "sand", ["st_bone_arch", "st_hide_frame", "st_campfire"]),
    "seorihol": ("#c0ffe0", 10, "fireflies", ["st_rune_stone", "st_totem", "st_campfire"]),
    "solbaram_greatwood": ("#d0ffb0", 12, "spores", ["st_mushrooms", "st_hollow_log", "st_rune_stone"]),
    "untamed": ("#e8f0c0", 6, "leaves", ["st_campfire", "st_hollow_log", "st_hide_frame"]),
    "yeoubi_markets": ("#ffc8a0", 10, "petals", ["st_fox_statue", "st_masks", "st_puppets", "st_lantern_red", "st_fruit_stall"]),
}


# The colour of each culture's night light (windows, lanterns, street lamps), from what it burns: tallow and paper
# lanterns glow amber to red, brass lamps gold, crystal and sea-glass cold blue, spirit lamps violet, spores and
# fireflies green.
LIGHT = {
    "amanagi": "#ffa070",
    "barga_clans": "#a8d8ff",
    "black_sails": "#ffb060",
    "byeotnuri": "#ffc060",
    "cheonwon": "#ff8a50",
    "dolme_deephold": "#ff9440",
    "dueok_fireisles": "#ff6a38",
    "eldmark": "#ffc880",
    "garam_thrones": "#b0ffc8",
    "haein_tidecourt": "#80e8ff",
    "hanmoe": "#ffb868",
    "hornwind": "#ffa050",
    "jargai": "#ffc070",
    "karamsar": "#ffd060",
    "mahadipa": "#ffb050",
    "misttower": "#c0a0ff",
    "moraeiri_pack": "#ffa860",
    "seorihol": "#c8ff80",
    "solbaram_greatwood": "#a0ffa0",
    "untamed": "#ffb070",
    "yeoubi_markets": "#ff9a70",
}


# What the farmland outside each culture's walls grows (pieces of the streets sheet's outskirts rows), and whether it
# keeps sheep; laid out in tidy blocks of plots with fences, haystacks, a mill and a wayside shrine.
FIELDS = {
    "amanagi": ["ok_rice", "ok_tea", "ok_veg"],
    "barga_clans": ["ok_millet", "ok_sheep"],
    "black_sails": ["ok_veg", "ok_millet"],
    "byeotnuri": ["ok_millet", "ok_veg", "ok_herbs"],
    "cheonwon": ["ok_rice", "ok_mulberry", "ok_veg"],
    "dolme_deephold": ["ok_millet", "ok_veg", "ok_sheep"],
    "dueok_fireisles": ["ok_veg", "ok_herbs"],
    "eldmark": ["ok_wheat", "ok_apples", "ok_vines"],
    "garam_thrones": ["ok_rice", "ok_herbs"],
    "haein_tidecourt": ["ok_veg", "ok_rice"],
    "hanmoe": ["ok_rice", "ok_veg", "ok_millet"],
    "hornwind": ["ok_millet", "ok_sheep"],
    "jargai": ["ok_sheep", "ok_millet"],
    "karamsar": ["ok_wheat", "ok_vines", "ok_herbs"],
    "mahadipa": ["ok_rice", "ok_herbs", "ok_mulberry"],
    "misttower": ["ok_herbs", "ok_veg", "ok_tea"],
    "moraeiri_pack": ["ok_millet", "ok_sheep"],
    "seorihol": ["ok_wheat", "ok_sheep", "ok_veg"],
    "solbaram_greatwood": ["ok_herbs", "ok_apples", "ok_veg"],
    "untamed": ["ok_wheat", "ok_veg", "ok_sheep"],
    "yeoubi_markets": ["ok_rice", "ok_veg", "ok_mulberry"],
}

FEATURES = ("water", "plaza", "road", "wall")


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    root = pathlib.Path(args.content) / "core"
    for old in (root / "structures").glob("*.json"):
        old.unlink()
    for old in (root / "townstyles").glob("*.json"):
        old.unlink()
    for sid, ko, en, shape, district, w, d, extra in STRUCTURES:
        data = {"id": f"core:structure/{sid}", "names": {"ko": ko, "en": en}}
        if sid in DESCRIPTIONS:
            data["description"] = {"ko": DESCRIPTIONS[sid][0], "en": DESCRIPTIONS[sid][1]}
        data.update({"shape": shape, "district": district, "width": w, "depth": d})
        for key, value in extra.items():
            if key == "buildings":
                value = [f"core:building/{b}" for b in value]
            elif key == "workshops":
                value = [f"core:workshop/{b}" for b in value]
            data[key] = value
        rules = {}
        for name, points in DISTRICT_HARMONY.get(district, []) + STRUCTURE_HARMONY.get(sid, []):
            if points == 0:
                continue
            target = name if name in DISTRICT_HARMONY or name in FEATURES else f"core:structure/{name}"
            rules[target] = rules.get(target, 0) + points
        if rules:
            data["harmony"] = [{"with": k, "points": v} for k, v in rules.items()]
        write(root / "structures" / f"{sid}.json", data)
    for culture, layout, wall, roof, dwelling, street, landmark, colors, trees, canals in STYLES:
        data = {
            "id": f"core:townstyle/{culture}",
            "culture": f"core:culture/{culture}",
            "layout": layout,
            "wall": wall,
            "roof": roof,
            "dwelling": dwelling,
            "street": street,
            "landmark": landmark,
            "colors": dict(zip(("wall", "roof", "trim", "accent"), colors)),
            "trees": trees,
        }
        if canals:
            data["canals"] = True
        if culture in WALL_SHAPES:
            data["wallShape"] = WALL_SHAPES[culture]
        grade, strength, drift, props = AMBIENCE[culture]
        data["ambience"] = {"grade": grade, "strength": strength, "drift": drift, "props": props, "fields": FIELDS[culture], "light": LIGHT[culture]}
        write(root / "townstyles" / f"{culture}.json", data)
    print(f"{len(STRUCTURES)} structures, {len(STYLES)} town styles")


if __name__ == "__main__":
    main()
