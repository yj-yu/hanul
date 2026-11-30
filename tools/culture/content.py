#!/usr/bin/env python3
"""Generate the ways of the cultures (문화): the ages a realm grows through and the traditions a culture keeps; also writes
the schemas for the two.

    python3 tools/culture/content.py --content content

Edit this file, not the JSON it writes. A court starts with the traditions its culture starts with and adopts more with
renown as its age opens slots; an age opens once the court has learned enough doctrines. Tradition effects are realm
modifiers (the stats of RealmStat in sim/Hanul.Sim/Content/RealmContent.cs) for every court that keeps the tradition.
"""

import argparse
import glob
import json
import os

NS = "core"
TERRAINS = ["plain", "river", "coast", "forest", "hills", "mountain", "steppe", "desert", "jungle"]


def t(ko, en):
    return {"ko": ko, "en": en}


def m(stat, value, terrain=None):
    x = {"stat": stat, "value": value}
    if terrain:
        x["terrain"] = terrain
    return x


def cid(category, name):
    return f"{NS}:{category}/{name}"


# ---------------------------------------------------------------- ages
# (name, doctrines learned, tradition slots, names, description)
AGES = [
    ("hearth", 0, 3, t("화톳불 시대", "Age of the Hearthfire"),
     t("씨족과 고을이 화톳불가에 모여 옛 법도를 지키는 때.", "Clans and towns gather round the fire and keep the old ways.")),
    ("banner", 3, 4, t("깃발 시대", "Age of Banners"),
     t("흩어진 고을이 한 깃발 아래 모여 나라의 꼴을 갖추는 때.", "Scattered towns gather under one banner and a realm takes shape.")),
    ("bloom", 7, 5, t("융성 시대", "Age of Flourishing"),
     t("길이 닦이고 학문이 피어 문화가 멀리 뻗어 가는 때.", "Roads are laid, learning blooms, and the culture reaches far beyond its hills.")),
    ("zenith", 11, 6, t("만개 시대", "Age of the Zenith"),
     t("한 문화가 가장 높이 피어나 천추에 이름을 새기려는 때.", "A culture at its height, reaching to carve its name upon the Heavenspire.")),
]

# ---------------------------------------------------------------- traditions
# pillar: martial (무예), land (땅), court (예법), sea (바다), craft (솜씨), spirit (정신), roam (떠돎)
# (name, pillar, cost, names, description, effects, needs)   needs: {"terrain": x, "count": n} | {"age": i}
TRADITIONS = [
    # martial
    ("shield_wall", "martial", 60, t("방패벽", "The Shield Wall"),
     t("어깨를 맞댄 방패가 무너지지 않는 한 고을도 무너지지 않는다.", "So long as the shields stand shoulder to shoulder, so does the town."),
     [m("walls", 1), m("rest", 1)], {}),
    ("horse_lords", "martial", 80, t("말 위의 군주", "Lords of the Saddle"),
     t("말 위에서 나고 말 위에서 다스린다. 초원의 고을은 기병을 끝없이 낸다.", "Born in the saddle, ruling from it; the grass towns send out riders without end."),
     [m("recruits", 10, "steppe"), m("rest", 1)], {"terrain": "steppe", "count": 2}),
    ("mountain_hunters", "martial", 60, t("산의 사냥꾼", "Hunters of the High Places"),
     t("벼랑을 타는 사냥꾼이 곧 활잡이다.", "The hunter who climbs the cliffs is already an archer."),
     [m("recruits", 10, "mountain"), m("recruits", 5, "hills")], {"terrain": "mountain", "count": 1}),
    ("warrior_oaths", "martial", 70, t("무사의 맹세", "Warriors' Oaths"),
     t("맹세한 무사는 녹이 밀려도 칼을 거두지 않는다.", "A warrior bound by oath does not sheathe the blade when the pay runs late."),
     [m("rest", 2), m("authority", 1)], {}),
    ("levy_of_all", "martial", 50, t("모두가 병사", "Every Hand a Spear"),
     t("농부도 대장장이도 부르면 창을 든다.", "Farmer and smith alike take up the spear when called."),
     [m("recruits", 15), m("growth", -1)], {}),
    ("siegecraft", "martial", 90, t("공성의 법도", "The Art of the Siege"),
     t("성을 짓는 손이 성을 허무는 법도 안다.", "The hands that raise walls know how to bring them down."),
     [m("walls", 2), m("build_cost", 5)], {"age": 1}),
    ("berserk_feasts", "martial", 60, t("광전사의 잔치", "Feasts of the Battle-Mad"),
     t("싸움 전날 밤의 잔치가 다음 날의 광기를 부른다.", "The feast the night before calls up the frenzy of the morning."),
     [m("rest", 3), m("order", -1)], {}),
    # land
    ("terraced_fields", "land", 60, t("다랑논", "Terraced Fields"),
     t("산비탈마다 계단을 깎아 논을 연다.", "Every slope is cut into steps and every step is sown."),
     [m("food", 10, "hills"), m("growth", 1, "mountain")], {"terrain": "hills", "count": 1}),
    ("river_lore", "land", 60, t("물길의 지혜", "River Lore"),
     t("강이 넘칠 때를 아는 자가 곳간을 채운다.", "Who knows when the river will rise keeps the granary full."),
     [m("food", 10, "river"), m("income", 5, "river")], {"terrain": "river", "count": 1}),
    ("forest_folk", "land", 50, t("숲의 사람들", "Children of the Wood"),
     t("숲은 적에게 미로이고 우리에게는 집이다.", "To a foe the forest is a maze; to us it is home."),
     [m("order", 2, "forest"), m("growth", 1, "forest")], {"terrain": "forest", "count": 1}),
    ("desert_wells", "land", 60, t("사막의 우물", "Keepers of the Wells"),
     t("우물 하나가 성 하나보다 귀하다.", "One well is worth more than one fortress."),
     [m("growth", 1, "desert"), m("order", 2, "desert")], {"terrain": "desert", "count": 1}),
    ("granary_law", "land", 50, t("곳간의 법", "The Granary Law"),
     t("풍년에 거두어 흉년에 푼다.", "Gather in the fat years, give out in the lean."),
     [m("food", 10), m("hoarding", -10)], {}),
    ("hundred_crops", "land", 70, t("백 가지 씨앗", "The Hundred Seeds"),
     t("어느 땅에도 맞는 씨앗이 하나는 있다.", "For every soil there is one seed that thrives."),
     [m("growth", 1)], {"age": 1}),
    ("jungle_paths", "land", 60, t("밀림의 길", "Paths Through the Green"),
     t("밀림의 숨은 길은 그 땅 사람만 안다.", "Only the people of the green know its hidden paths."),
     [m("order", 2, "jungle"), m("food", 10, "jungle")], {"terrain": "jungle", "count": 1}),
    # court
    ("examination_halls", "court", 80, t("과거의 전당", "Halls of Examination"),
     t("붓으로 재주를 겨뤄 벼슬을 얻는다.", "Office is won with the brush, not with birth."),
     [m("council", 10), m("learning", 1)], {}),
    ("ancestral_rites", "court", 50, t("조상의 예", "Rites of the Ancestors"),
     t("조상을 모시는 집안은 흔들리지 않는다.", "A house that honours its ancestors does not easily fall."),
     [m("authority", 1), m("piety", 1)], {}),
    ("court_poetry", "court", 60, t("궁정의 시", "Poetry at Court"),
     t("시 한 수가 칼보다 멀리 이름을 전한다.", "A single verse carries a name further than a blade."),
     [m("learning", 1), m("reform", 10)], {}),
    ("great_moot", "court", 60, t("큰 회합", "The Great Moot"),
     t("씨족장들이 둘러앉아 큰일을 함께 정한다.", "The clan chiefs sit in a ring and settle great matters together."),
     [m("reform", 15), m("authority", -1), m("order", 1)], {}),
    ("mandate_heralds", "court", 70, t("천명의 전령", "Heralds of the Mandate"),
     t("어명은 이레 안에 나라 끝까지 닿는다.", "A royal word reaches the farthest border within seven days."),
     [m("sprawl", 2), m("foreign_order", 1)], {"age": 1}),
    ("gift_giving", "court", 50, t("선물의 법도", "The Law of Gifts"),
     t("받은 만큼 돌려주는 것이 손님의 예다.", "What is received is returned; that is a guest's courtesy."),
     [m("acceptance", 25), m("silver", -1)], {}),
    # sea
    ("sea_raiders", "sea", 70, t("바다의 약탈자", "Raiders of the Sea Roads"),
     t("바람이 좋으면 바다 건너 남의 곳간이 우리 것이 된다.", "With a fair wind, the granaries across the sea are ours."),
     [m("recruits", 10, "coast"), m("silver", 1)], {"terrain": "coast", "count": 1}),
    ("tide_traders", "sea", 60, t("물때의 장사꾼", "Traders of the Tides"),
     t("물때를 읽는 배가 먼저 항구에 닿는다.", "The ship that reads the tide makes harbour first."),
     [m("income", 10, "coast"), m("commerce", 10)], {"terrain": "coast", "count": 1}),
    ("star_pilots", "sea", 80, t("별을 읽는 뱃사람", "Pilots of the Stars"),
     t("별을 아는 뱃사람에게 먼바다는 길이다.", "To a pilot who knows the stars, the open sea is a road."),
     [m("acceptance", 20), m("commerce", 10)], {"terrain": "coast", "count": 2}),
    ("salt_harbours", "sea", 50, t("소금 항구", "Salt Harbours"),
     t("소금이 나는 항구는 굶지 않는다.", "A harbour that makes salt never starves."),
     [m("food", 10, "coast"), m("growth", 1, "coast")], {"terrain": "coast", "count": 1}),
    # craft
    ("master_smiths", "craft", 70, t("명장의 풀무", "The Masters' Forge"),
     t("대를 이은 풀무가 나라의 칼을 벼린다.", "Forges handed down the generations temper the realm's steel."),
     [m("walls", 1), m("income", 5)], {}),
    ("stone_carvers", "craft", 60, t("돌을 깎는 손", "Hands That Carve Stone"),
     t("돌로 지은 것은 왕조보다 오래 간다.", "What is built in stone outlasts the dynasty."),
     [m("build_cost", 15), m("walls", 1)], {}),
    ("weavers_guilds", "craft", 60, t("베 짜는 길드", "Guilds of the Loom"),
     t("고운 비단 한 필이 먼 나라의 문을 연다.", "One bolt of fine silk opens the gates of a distant land."),
     [m("income", 5), m("commerce", 10)], {}),
    ("market_towns", "craft", 70, t("장날의 고을", "Market-Day Towns"),
     t("닷새마다 서는 장이 고을을 살찌운다.", "The market that meets every fifth day fattens the town."),
     [m("income", 10), m("order", -1)], {"age": 1}),
    ("bridge_builders", "craft", 70, t("다리를 놓는 사람들", "The Bridge-Builders"),
     t("강을 잇는 다리가 사람도 잇는다.", "A bridge that spans the river spans its people too."),
     [m("acceptance", 20), m("build_cost", 10)], {"age": 2}),
    # spirit
    ("spirit_wardens", "spirit", 60, t("정령의 파수꾼", "Wardens of the Spirits"),
     t("고을마다 지키는 정령이 있고, 그 정령을 모시는 이가 있다.", "Every town has its guardian spirit, and someone who tends it."),
     [m("order", 1), m("piety", 1)], {}),
    ("star_almanac", "spirit", 70, t("별의 책력", "The Star Almanac"),
     t("하늘의 때를 아는 나라는 씨 뿌릴 때를 놓치지 않는다.", "A realm that knows the hours of heaven never misses the sowing."),
     [m("learning", 1), m("food", 5)], {}),
    ("pilgrim_roads", "spirit", 60, t("순례의 길", "The Pilgrim Roads"),
     t("길 위의 순례자를 대접하면 복이 돌아온다.", "Shelter the pilgrim on the road and fortune returns to you."),
     [m("piety", 1), m("acceptance", 15)], {}),
    ("dream_readers", "spirit", 70, t("꿈을 읽는 이", "Readers of Dreams"),
     t("군주의 꿈은 나라의 앞날을 말한다.", "The ruler's dreams speak of the realm's road ahead."),
     [m("council", 10), m("tolerance", 15)], {"age": 1}),
    ("many_shrines", "spirit", 60, t("천 개의 사당", "A Thousand Shrines"),
     t("어느 신이 오든 앉을 자리는 있다.", "Whatever god comes, there is a seat for it."),
     [m("tolerance", 25), m("acceptance", 10)], {}),
    # roam
    ("caravan_kin", "roam", 60, t("대상의 피붙이", "Kin of the Caravans"),
     t("낙타 방울 소리가 이 문화의 자장가다.", "The bells of the camel train are this people's lullaby."),
     [m("commerce", 15), m("acceptance", 10)], {}),
    ("open_hearth", "roam", 50, t("열린 화덕", "The Open Hearth"),
     t("나그네에게 화덕을 내주는 집은 소문이 좋다.", "A house that gives the traveller its hearth is spoken of kindly."),
     [m("acceptance", 30)], {}),
    ("wandering_bards", "roam", 50, t("떠도는 소리꾼", "Wandering Singers"),
     t("소리꾼이 군주의 이름을 고개 너머로 실어 나른다.", "The singers carry the ruler's name over every pass."),
     [m("foreign_order", 2), m("order", 1)], {}),
    ("seasonal_camps", "roam", 50, t("철 따라 옮기는 막사", "Camps That Follow the Seasons"),
     t("풀이 마르면 떠나고 풀이 돋으면 돌아온다.", "When the grass dies we go; when it greens we return."),
     [m("growth", 1, "steppe"), m("rest", 1), m("sprawl", 1)], {"terrain": "steppe", "count": 1}),
    ("cave_holds", "roam", 60, t("굴 속의 요새", "Holds Beneath the Stone"),
     t("산 속 깊은 굴은 어떤 공성구도 닿지 않는다.", "No siege engine reaches the halls deep under the mountain."),
     [m("walls", 2, "mountain"), m("order", 2, "mountain")], {"terrain": "mountain", "count": 1}),
]

# The traditions each culture starts with (three, in its own spirit).
START = {
    "cheonwon": ["examination_halls", "mandate_heralds", "ancestral_rites"],
    "hanmoe": ["mountain_hunters", "terraced_fields", "ancestral_rites"],
    "amanagi": ["warrior_oaths", "salt_harbours", "spirit_wardens"],
    "karamsar": ["caravan_kin", "desert_wells", "weavers_guilds"],
    "eldmark": ["shield_wall", "stone_carvers", "pilgrim_roads"],
    "jargai": ["horse_lords", "seasonal_camps", "great_moot"],
    "mahadipa": ["river_lore", "many_shrines", "court_poetry"],
    "byeotnuri": ["star_almanac", "court_poetry", "granary_law"],
    "seorihol": ["open_hearth", "granary_law", "shield_wall"],
    "haein_tidecourt": ["tide_traders", "star_pilots", "salt_harbours"],
    "solbaram_greatwood": ["forest_folk", "spirit_wardens", "wandering_bards"],
    "yeoubi_markets": ["market_towns", "gift_giving", "dream_readers"],
    "dueok_fireisles": ["master_smiths", "berserk_feasts", "sea_raiders"],
    "garam_thrones": ["river_lore", "bridge_builders", "examination_halls"],
    "misttower": ["star_almanac", "dream_readers", "stone_carvers"],
    "dolme_deephold": ["cave_holds", "master_smiths", "stone_carvers"],
    "barga_clans": ["berserk_feasts", "great_moot", "levy_of_all"],
    "moraeiri_pack": ["desert_wells", "seasonal_camps", "levy_of_all"],
    "hornwind": ["horse_lords", "wandering_bards", "open_hearth"],
    "black_sails": ["sea_raiders", "tide_traders", "warrior_oaths"],
    "untamed": ["levy_of_all", "forest_folk", "spirit_wardens"],
}

PILLARS = ["martial", "land", "court", "sea", "craft", "spirit", "roam"]


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def clear(folder):
    for p in glob.glob(os.path.join(folder, "*.json")):
        os.remove(p)


def generate(content):
    core = os.path.join(content, NS)
    cultures = {os.path.splitext(os.path.basename(p))[0] for p in glob.glob(os.path.join(core, "cultures", "*.json"))}
    missing = sorted(cultures - set(START))
    if missing:
        raise SystemExit(f"cultures without start traditions: {missing}")
    for folder in ("ages", "traditions"):
        clear(os.path.join(core, folder))
    for order, (name, doctrines, slots, names, desc) in enumerate(AGES, 1):
        write(os.path.join(core, "ages", f"{name}.json"),
              {"id": cid("age", name), "names": names, "description": desc, "order": order, "doctrines": doctrines, "slots": slots})
    names = {x[0] for x in TRADITIONS}
    for culture, picks in START.items():
        for p in picks:
            if p not in names:
                raise SystemExit(f"{culture}: unknown tradition {p}")
    for order, (name, pillar, cost, names_, desc, effects, needs) in enumerate(TRADITIONS, 1):
        entry = {"id": cid("tradition", name), "names": names_, "description": desc, "order": order, "pillar": pillar,
                 "cost": cost, "effects": effects}
        if "terrain" in needs:
            entry["needsTerrain"] = needs["terrain"]
            entry["needsCount"] = needs["count"]
        if "age" in needs:
            entry["needsAge"] = needs["age"]
        starts = sorted(cid("culture", c) for c, picks in START.items() if name in picks and c in cultures)
        if starts:
            entry["startCultures"] = starts
        write(os.path.join(core, "traditions", f"{name}.json"), entry)


# ---------------------------------------------------------------- schemas

def localized():
    return {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
            "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}


def ref(category):
    return {"type": "string", "pattern": f"^[a-z][a-z0-9_]*:{category}/[a-z][a-z0-9_-]*$"}


def schemas(content):
    schema_dir = os.path.join(content, "schema")
    with open(os.path.join(schema_dir, "edict.schema.json"), encoding="utf-8") as f:
        modifier = json.load(f)["$defs"]["modifier"]
    defs = {"localized": localized(), "modifier": modifier}

    def schema(title, desc, required, props):
        return {"$schema": "https://json-schema.org/draft/2020-12/schema", "title": title, "description": desc, "type": "object",
                "required": required, "additionalProperties": False, "properties": props, "$defs": defs}

    write(os.path.join(schema_dir, "age.schema.json"), schema(
        "Hanul age", "An age (문화 시대) a realm grows into once it has learned enough doctrines; each opens tradition slots.",
        ["id", "names", "doctrines", "slots"], {
            "id": ref("age"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"},
            "doctrines": {"type": "integer", "minimum": 0, "description": "Doctrines a court must know to reach the age."},
            "slots": {"type": "integer", "minimum": 1, "maximum": 10, "description": "Traditions a court of this age may keep."}}))
    write(os.path.join(schema_dir, "tradition.schema.json"), schema(
        "Hanul tradition", "A tradition (전통) a culture keeps: realm modifiers for every court that keeps it, adopted with renown.",
        ["id", "names", "pillar", "cost", "effects"], {
            "id": ref("tradition"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"},
            "pillar": {"enum": PILLARS}, "cost": {"type": "integer", "minimum": 0, "maximum": 400, "description": "Renown the ruler spends to adopt it."},
            "effects": {"type": "array", "items": {"$ref": "#/$defs/modifier"}},
            "needsTerrain": {"enum": TERRAINS, "description": "Held regions of this terrain the court needs."},
            "needsCount": {"type": "integer", "minimum": 1, "maximum": 20},
            "needsAge": {"type": "integer", "minimum": 0, "maximum": 3, "description": "The age (0 first) the court must have reached."},
            "startCultures": {"type": "array", "items": ref("culture")}}))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--content", default="content")
    a = p.parse_args()
    schemas(a.content)
    generate(a.content)


if __name__ == "__main__":
    main()
