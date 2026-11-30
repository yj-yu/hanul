#!/usr/bin/env python3
"""Writes the kinds of open country that lie between neighbouring towns (들길, 사냥터, 늪지, 사막길 ...): which ground
of the two towns calls for each, how fast it is crossed, the beasts that live there, what can be gathered, and the
dangers of the crossing; plus content/schema/wild.schema.json.

    python3 tools/wilds/content.py --content content
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import passers  # noqa: E402


def L(ko, en):
    return {"ko": ko, "en": en}


def beast(key, ko, en, commodity, units, difficulty, temper="shy", danger=0, hours=2, extra=None, seasons=None, night=False, spirit=False):
    entry = {
        "key": key,
        "names": L(ko, en),
        "commodity": f"core:commodity/{commodity}",
        "units": units,
        "difficulty": difficulty,
        "danger": danger,
        "hours": hours,
        "temper": temper,
    }
    if extra:
        entry["extra"] = f"core:commodity/{extra[0]}"
        entry["extraUnits"] = extra[1]
    if seasons:
        entry["seasons"] = seasons
    if night:
        entry["night"] = True
    if spirit:
        entry["spirit"] = True
    return entry


def gather(key, ko, en, commodity, units, hours=2, look="herb", seasons=None, rare=False, tide=None):
    entry = {"key": key, "names": L(ko, en), "commodity": f"core:commodity/{commodity}", "units": units, "hours": hours, "look": look}
    if tide:
        entry["tide"] = tide
    if seasons:
        entry["seasons"] = seasons
    if rare:
        entry["rare"] = True
    return entry


def hazard(key, ko, en, text_ko, text_en, odds, delay=0, fatigue=0, hunger=0, stress=0, seasons=None, night=False, day=False, resist="wisdom", tide=None):
    entry = {"key": key, "names": L(ko, en), "text": L(text_ko, text_en), "odds": odds, "delay": delay, "fatigue": fatigue,
             "hunger": hunger, "stress": stress, "resist": resist}
    if tide:
        entry["tide"] = tide
    if seasons:
        entry["seasons"] = seasons
    if night:
        entry["night"] = True
    if day:
        entry["day"] = True
    return entry


KINDS = [
    {
        "id": "core:wild/meadow_road", "names": L("들길", "Meadow Road"),
        "description": L("논밭 사이로 난 너른 길. 산토끼가 뛰고 꿩이 우는, 사람 손이 닿은 들판이다.",
                         "A broad way between fields and paddies, where hares run and pheasants call; country people have tamed it."),
        "fits": {"plain": 3, "river": 1, "hills": 1, "coast": 1}, "ground": "plain", "speed": 1000, "game": 500, "bounty": 600,
        "creatures": [
            beast("hare", "산토끼", "Hare", "meat", 2, 25),
            beast("pheasant", "장끼", "Cock Pheasant", "meat", 1, 30),
            beast("fox", "붉은여우", "Red Fox", "furs", 1, 45, night=True),
            beast("white_hare", "달빛 흰토끼", "Moonlit White Hare", "jewels", 1, 70, night=True, spirit=True),
        ],
        "gathers": [
            gather("greens", "쑥과 들나물", "Mugwort and Wild Greens", "herbs", 2, 2, "herb", ["spring", "summer"]),
            gather("barley", "이삭줍기", "Gleaning", "barley", 2, 2, "sheaf", ["autumn"]),
        ],
        "hazards": [
            hazard("mud", "봄 진창", "Spring Mud", "길이 진창이 되어 발이 푹푹 빠진다.", "The road turns to mud and every step sinks.", 250, delay=2, fatigue=6, seasons=["spring"]),
            hazard("dogs", "들개 떼", "Feral Dogs", "들개 떼가 밤새 뒤를 밟았다.", "A pack of feral dogs dogged your steps all night.", 120, stress=4, night=True, resist="valour"),
        ],
    },
    {
        "id": "core:wild/hunting_ground", "names": L("사냥터", "Hunting Grounds"),
        "description": L("참나무와 소나무가 우거진 숲. 노루와 멧돼지가 다니고, 깊은 곳엔 반달곰이 산다.",
                         "Oak and pine grow thick here; roe deer and boar walk its trails and black bears keep its depths."),
        "fits": {"forest": 4, "hills": 1, "jungle": 1}, "ground": "forest", "speed": 1150, "game": 800, "bounty": 700,
        "creatures": [
            beast("roe_deer", "노루", "Roe Deer", "meat", 4, 40, extra=("furs", 1), hours=3),
            beast("boar", "멧돼지", "Wild Boar", "meat", 6, 55, temper="fierce", danger=2, hours=3),
            beast("bear", "반달곰", "Moon Bear", "furs", 3, 75, temper="fierce", danger=3, hours=4, extra=("meat", 6)),
            beast("pheasant", "장끼", "Cock Pheasant", "meat", 1, 30),
            beast("white_stag", "흰 사슴", "White Stag", "jewels", 1, 90, hours=5, spirit=True),
        ],
        "gathers": [
            gather("mushrooms", "송이버섯", "Pine Mushrooms", "herbs", 3, 2, "mushroom", ["summer", "autumn"]),
            gather("deadwood", "마른 장작", "Deadwood", "timber", 2, 2, "log"),
            gather("wild_honey", "석청", "Cliff Honey", "medicine", 1, 4, "hive", rare=True),
        ],
        "hazards": [
            hazard("lost", "길 잃음", "Lost in the Trees", "나무가 다 똑같아 보여 한참을 헤맸다.", "Every tree looked the same and you wandered for hours.", 180, delay=3, fatigue=6),
            hazard("wolves", "늑대 울음", "Wolf Song", "밤새 늑대가 울어 한숨도 못 잤다.", "Wolves howled all night and you never slept.", 150, fatigue=10, stress=4, night=True, resist="valour"),
        ],
    },
    {
        "id": "core:wild/marsh", "names": L("늪지", "Marshland"),
        "description": L("갈대가 사람 키보다 높이 자란 물길과 수렁. 고라니가 숨고 도깨비불이 떠다닌다.",
                         "Channels and mires under reeds taller than a man; water deer hide here and goblin-fire drifts at night."),
        "fits": {"river": 3, "coast": 2, "jungle": 2}, "ground": "river", "speed": 1350, "game": 650, "bounty": 800, "wet": True,
        "creatures": [
            beast("water_deer", "고라니", "Water Deer", "meat", 3, 35),
            beast("heron", "왜가리", "Grey Heron", "meat", 1, 45),
            beast("turtle", "자라", "Soft-shell Turtle", "medicine", 1, 30, hours=2),
            beast("imugi", "늪 이무기", "Marsh Imugi", "jewels", 2, 95, temper="fierce", danger=3, hours=5, night=True, spirit=True),
        ],
        "gathers": [
            gather("reeds", "갈대 베기", "Cutting Reeds", "hemp", 2, 2, "reeds"),
            gather("calamus", "창포 뿌리", "Calamus Root", "herbs", 3, 2, "herb", ["spring", "summer"]),
            gather("eels", "뱀장어 통발", "Eel Traps", "fish", 3, 3, "trap"),
        ],
        "hazards": [
            hazard("bog", "수렁", "Bog", "수렁에 허리까지 빠져 겨우 기어 나왔다.", "You sank to the waist in a bog and crawled out at last.", 260, delay=3, fatigue=12),
            hazard("fever", "늪 열병", "Marsh Fever", "모기에 뜯겨 열이 오른다.", "Mosquitoes feast on you and a fever rises.", 200, fatigue=10, stress=8, seasons=["summer"], resist="none"),
            hazard("wisp", "도깨비불", "Goblin-fire", "도깨비불을 따라가다 길을 잃었다.", "You followed goblin-fire and lost the road.", 160, delay=2, stress=4, night=True),
        ],
    },
    {
        "id": "core:wild/desert_track", "names": L("사막길", "Desert Track"),
        "description": L("낙타 발자국만 이어지는 모래 언덕 길. 낮엔 불볕, 밤엔 별이 쏟아진다.",
                         "A track of camel prints over the dunes: fire by day, a sky spilling stars by night."),
        "fits": {"desert": 4, "steppe": 1}, "ground": "desert", "speed": 1250, "game": 350, "bounty": 450,
        "creatures": [
            beast("gazelle", "영양", "Gazelle", "meat", 3, 55, extra=("furs", 1), hours=3),
            beast("lizard", "모래도마뱀", "Sand Lizard", "meat", 1, 30),
            beast("fennec", "사막여우", "Fennec Fox", "furs", 1, 50, night=True),
            beast("sand_wyrm", "모래 용", "Sand Wyrm", "jewels", 2, 95, temper="fierce", danger=3, hours=5, spirit=True),
        ],
        "gathers": [
            gather("salt", "소금 껍질", "Salt Crust", "salt", 4, 2, "salt"),
            gather("frankincense", "유향 진", "Frankincense Tears", "incense", 1, 3, "resin"),
            gather("old_coins", "모래 속 옛 패물", "Old Trinkets in the Sand", "jewels", 1, 4, "relic", rare=True),
        ],
        "hazards": [
            hazard("heat", "한낮 불볕", "Noon Heat", "불볕에 목이 타들어 간다.", "The noon sun burns your throat dry.", 300, fatigue=15, hunger=8, day=True, seasons=["spring", "summer", "autumn"], resist="none"),
            hazard("sandstorm", "모래바람", "Sandstorm", "모래바람이 불어 바위 뒤에 웅크려 기다렸다.", "A sandstorm came and you crouched behind a rock until it passed.", 180, delay=4, stress=4),
            hazard("mirage", "신기루", "Mirage", "신기루 속 오아시스를 쫓다 헛걸음을 했다.", "You chased an oasis in a mirage for nothing.", 150, delay=2, fatigue=6, day=True),
        ],
    },
    {
        "id": "core:wild/steppe_trail", "names": L("초원길", "Steppe Trail"),
        "description": L("하늘과 풀밖에 없는 길. 야생마 떼가 달리고 초원 늑대가 그 뒤를 쫓는다.",
                         "Nothing but sky and grass: wild horses run in herds and steppe wolves run after them."),
        "fits": {"steppe": 4, "plain": 1}, "ground": "steppe", "speed": 900, "game": 700, "bounty": 400,
        "creatures": [
            beast("wild_horse", "야생마", "Wild Horse", "horses", 1, 70, danger=1, hours=4),
            beast("marmot", "마멋", "Marmot", "furs", 1, 30, extra=("meat", 1)),
            beast("saiga", "사이가", "Saiga", "meat", 3, 50, hours=3),
            beast("steppe_wolf", "초원 늑대", "Steppe Wolf", "furs", 2, 60, temper="fierce", danger=2, hours=3),
            beast("sky_horse", "천마", "Sky Steed", "horses", 2, 95, hours=6, spirit=True),
        ],
        "gathers": [
            gather("wormwood", "초원 쑥", "Steppe Wormwood", "herbs", 2, 2, "herb"),
            gather("felt_wool", "떨어진 털 뭉치", "Shed Wool", "hemp", 1, 2, "wool", ["spring"]),
        ],
        "hazards": [
            hazard("hail", "우박", "Hailstorm", "주먹만 한 우박이 쏟아졌다.", "Hail the size of fists came down.", 140, delay=2, stress=3, seasons=["spring", "summer"], resist="none"),
            hazard("wolves", "늑대 떼", "Wolf Pack", "늑대 떼에 둘러싸여 밤새 불을 지폈다.", "A wolf pack ringed you and you fed the fire all night.", 170, fatigue=10, stress=6, night=True, resist="valour"),
        ],
    },
    {
        "id": "core:wild/mountain_pass", "names": L("고갯길", "Mountain Pass"),
        "description": L("구름을 밟고 넘는 높은 고개. 산양이 벼랑을 타고, 범이 길목을 지킨다.",
                         "A high pass walked above the clouds: goats climb the cliffs and a tiger keeps the narrows."),
        "fits": {"mountain": 4, "hills": 2}, "ground": "mountain", "speed": 1400, "game": 450, "bounty": 650,
        "creatures": [
            beast("goat", "산양", "Mountain Goat", "meat", 3, 60, extra=("furs", 1), hours=3),
            beast("musk_deer", "사향노루", "Musk Deer", "incense", 1, 65, extra=("meat", 2), hours=3),
            beast("tiger", "범", "Tiger", "furs", 3, 85, temper="fierce", danger=3, hours=4),
            beast("mountain_lord", "산군 백호", "White Tiger, Lord of the Mountain", "jewels", 3, 99, temper="fierce", danger=3, hours=6, spirit=True),
        ],
        "gathers": [
            gather("ore", "쇳돌 노두", "Ore Outcrop", "ore", 3, 4, "ore"),
            gather("stone", "다듬을 돌", "Dressed Stone", "stone", 3, 3, "stone"),
            gather("ginseng", "산삼", "Wild Ginseng", "medicine", 2, 5, "ginseng", rare=True),
        ],
        "hazards": [
            hazard("rockfall", "낙석", "Rockfall", "머리 위로 돌이 쏟아져 겨우 피했다.", "Stones poured down and you barely dodged them.", 200, delay=1, stress=6, resist="valour"),
            hazard("cold", "고갯마루 추위", "Cold of the Pass", "칼바람에 손발이 얼어붙는다.", "Knife-edged wind freezes hands and feet.", 320, fatigue=15, hunger=6, seasons=["autumn", "winter"], resist="none"),
            hazard("cloud", "구름 안개", "Cloud Fog", "구름이 내려앉아 한 치 앞이 안 보였다.", "The clouds came down and you could not see a step ahead.", 180, delay=3),
        ],
    },
    {
        "id": "core:wild/hill_trail", "names": L("언덕길", "Hill Trail"),
        "description": L("밤나무와 차나무가 비탈을 덮은 오르막 내리막. 멧돼지가 밤을 주우러 내려온다.",
                         "Up and down slopes of chestnut and wild tea, where boar come down for the nuts."),
        "fits": {"hills": 4, "plain": 1, "forest": 1}, "ground": "hills", "speed": 1100, "game": 550, "bounty": 650,
        "creatures": [
            beast("boar", "멧돼지", "Wild Boar", "meat", 6, 55, temper="fierce", danger=2, hours=3),
            beast("pheasant", "장끼", "Cock Pheasant", "meat", 1, 30),
            beast("hare", "산토끼", "Hare", "meat", 2, 25),
            beast("badger", "오소리", "Badger", "furs", 1, 40, night=True),
        ],
        "gathers": [
            gather("wild_tea", "야생 찻잎", "Wild Tea Leaves", "tea", 1, 3, "tea", ["spring"]),
            gather("chestnut_wood", "밤나무 가지", "Chestnut Wood", "timber", 2, 2, "log"),
            gather("roots", "도라지 캐기", "Bellflower Roots", "herbs", 2, 2, "herb"),
        ],
        "hazards": [
            hazard("slope", "미끄러운 비탈", "Slick Slope", "빗물에 비탈이 미끄러워 굴러떨어졌다.", "The rain made the slope slick and you tumbled down.", 160, delay=1, fatigue=6, stress=2, seasons=["summer"], resist="valour"),
        ],
    },
    {
        "id": "core:wild/coast_path", "names": L("갯길", "Shore Path"),
        "description": L("물이 빠지면 열리고 차면 잠기는 바닷가 길. 게가 기고 물범이 바위에서 볕을 쬔다.",
                         "A seaside path that opens at the ebb and drowns at the flood; crabs crawl and seals bask on the rocks."),
        "fits": {"coast": 4, "river": 1}, "ground": "coast", "speed": 1050, "game": 550, "bounty": 750, "sea": True, "tidal": True,
        "creatures": [
            beast("crab", "꽃게", "Swimming Crab", "fish", 2, 20),
            beast("seal", "물범", "Seal", "furs", 2, 55, extra=("meat", 3), hours=3),
            beast("gull", "갈매기", "Gull", "meat", 1, 40),
            beast("sea_turtle", "용왕의 거북", "The Dragon King's Turtle", "jewels", 2, 90, hours=5, spirit=True),
        ],
        "gathers": [
            gather("shellfish", "조개 캐기", "Digging Clams", "fish", 3, 2, "shell", tide="low"),
            gather("sea_salt", "갯소금", "Sea Salt", "salt", 3, 3, "salt"),
            gather("driftwood", "떠밀린 나무", "Driftwood", "timber", 1, 1, "log"),
            gather("pearls", "진주조개", "Pearl Oysters", "jewels", 1, 5, "shell", rare=True, tide="spring"),
        ],
        "hazards": [
            hazard("tide", "밀물", "The Flood Tide", "건너는 사이 물이 차올라 바위 위에서 썰물을 기다렸다.", "The flood came in mid-crossing and you waited on a rock for the ebb.", 700, delay=3, fatigue=4, stress=4, resist="wisdom", tide="flood"),
            hazard("sea_fog", "해무", "Sea Fog", "짙은 해무에 갇혀 걸음을 멈췄다.", "A thick sea fog shut you in and you had to stop.", 150, delay=2),
        ],
    },
    {
        "id": "core:wild/jungle_track", "names": L("밀림길", "Jungle Track"),
        "description": L("덩굴을 칼로 끊으며 나아가는 축축한 길. 공작이 울고, 풀숲 어딘가에서 범이 지켜본다.",
                         "A wet way cut through vines with the blade; peacocks scream and somewhere in the green a tiger watches."),
        "fits": {"jungle": 4, "river": 1, "forest": 1}, "ground": "jungle", "speed": 1450, "game": 750, "bounty": 850, "wet": True,
        "creatures": [
            beast("peacock", "공작", "Peacock", "meat", 1, 45),
            beast("monkey", "원숭이", "Macaque", "meat", 1, 50),
            beast("python", "비단뱀", "Python", "meat", 3, 60, temper="fierce", danger=2, hours=3),
            beast("jungle_tiger", "밀림 범", "Jungle Tiger", "furs", 4, 88, temper="fierce", danger=3, hours=4),
            beast("golden_bird", "금시조", "Golden Garuda Bird", "jewels", 2, 95, hours=5, spirit=True),
        ],
        "gathers": [
            gather("pepper", "후추 덩굴", "Pepper Vines", "spice", 1, 3, "vine"),
            gather("resin", "향나무 진", "Aloeswood Resin", "incense", 2, 3, "resin"),
            gather("jungle_herbs", "밀림 약초", "Jungle Herbs", "herbs", 3, 2, "herb"),
            gather("hardwood", "단단한 나무", "Hardwood", "timber", 3, 3, "log"),
        ],
        "hazards": [
            hazard("fever", "밀림 열병", "Jungle Fever", "열병이 올라 사흘을 앓았다.", "A fever took you and you sweated it out.", 220, fatigue=12, stress=10, resist="none"),
            hazard("leeches", "거머리", "Leeches", "거머리가 다리에 잔뜩 붙었다.", "Your legs came out black with leeches.", 260, fatigue=6, stress=2, resist="none"),
            hazard("downpour", "장대비", "Downpour", "장대비가 길을 물길로 바꿨다.", "A downpour turned the track into a stream.", 200, delay=3),
        ],
    },
    {
        "id": "core:wild/river_ford", "names": L("나루길", "Ferry Road"),
        "description": L("강을 따라가다 나루에서 건너는 길. 수달이 물을 가르고 청둥오리가 갈대 사이에 앉는다.",
                         "A road along the river to a ferry crossing; otters cut the water and mallards sit in the reeds."),
        "fits": {"river": 4, "plain": 1}, "ground": "river", "speed": 1100, "game": 550, "bounty": 750, "wet": True,
        "creatures": [
            beast("otter", "수달", "Otter", "furs", 2, 50),
            beast("mallard", "청둥오리", "Mallard", "meat", 1, 30),
            beast("water_deer", "고라니", "Water Deer", "meat", 3, 35),
            beast("river_dragon", "강의 용녀", "Dragon Maiden of the River", "jewels", 2, 95, hours=5, night=True, spirit=True),
        ],
        "gathers": [
            gather("fishing", "물고기 낚기", "Fishing", "fish", 3, 2, "fish"),
            gather("reeds", "갈대 베기", "Cutting Reeds", "hemp", 2, 2, "reeds"),
        ],
        "hazards": [
            hazard("flood", "불어난 물", "High Water", "강물이 불어 나룻배가 뜨지 않았다.", "The river rose and the ferry would not go.", 220, delay=4, seasons=["summer"], resist="none"),
            hazard("current", "센 물살", "Strong Current", "물살에 휩쓸릴 뻔했다.", "The current nearly swept you away.", 150, fatigue=8, stress=4, resist="valour"),
        ],
    },
]

KIND_REQUIRED = ["id", "names", "fits", "ground", "speed", "game", "bounty", "creatures", "gathers", "hazards"]


def schema():
    localized = {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                 "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}
    commodity = {"type": "string", "pattern": "^[a-z][a-z0-9_]*:commodity/[a-z][a-z0-9_-]*$"}
    seasons = {"type": "array", "items": {"type": "string", "enum": ["spring", "summer", "autumn", "winter"]}, "uniqueItems": True}
    key = {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}
    return {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "$id": "https://hanul.game/schema/wild.schema.json",
        "title": "Wild country",
        "description": "A kind of open country lying between two neighbouring towns: which ground calls for it, how fast it is crossed, its beasts, what can be gathered there and the dangers of the crossing. Written by tools/wilds/content.py.",
        "type": "object",
        "required": KIND_REQUIRED,
        "additionalProperties": False,
        "$defs": {"localized": localized},
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:wild/[a-z][a-z0-9_-]*$"},
            "names": {"$ref": "#/$defs/localized"},
            "description": {"$ref": "#/$defs/localized"},
            "fits": {"type": "object", "minProperties": 1, "additionalProperties": False,
                     "properties": {t: {"type": "integer", "minimum": 1, "maximum": 9} for t in
                                    ["plain", "river", "coast", "forest", "hills", "mountain", "steppe", "desert", "jungle"]}},
            "ground": {"type": "string", "enum": ["plain", "river", "coast", "forest", "hills", "mountain", "steppe", "desert", "jungle"]},
            "speed": {"type": "integer", "minimum": 500, "maximum": 2000},
            "game": {"type": "integer", "minimum": 100, "maximum": 1000},
            "bounty": {"type": "integer", "minimum": 100, "maximum": 1000},
            "wet": {"type": "boolean"},
            "sea": {"type": "boolean"},
            "tidal": {"type": "boolean"},
            "creatures": {"type": "array", "minItems": 1, "items": {
                "type": "object", "additionalProperties": False,
                "required": ["key", "names", "commodity", "units", "difficulty", "danger", "hours", "temper"],
                "properties": {
                    "key": key, "names": {"$ref": "#/$defs/localized"}, "commodity": commodity,
                    "units": {"type": "integer", "minimum": 1, "maximum": 20},
                    "extra": commodity, "extraUnits": {"type": "integer", "minimum": 1, "maximum": 20},
                    "difficulty": {"type": "integer", "minimum": 1, "maximum": 100},
                    "danger": {"type": "integer", "minimum": 0, "maximum": 3},
                    "hours": {"type": "integer", "minimum": 1, "maximum": 12},
                    "temper": {"type": "string", "enum": ["shy", "fierce"]},
                    "seasons": seasons, "night": {"type": "boolean"}, "spirit": {"type": "boolean"},
                }}},
            "gathers": {"type": "array", "minItems": 1, "items": {
                "type": "object", "additionalProperties": False,
                "required": ["key", "names", "commodity", "units", "hours", "look"],
                "properties": {
                    "key": key, "names": {"$ref": "#/$defs/localized"}, "commodity": commodity,
                    "units": {"type": "integer", "minimum": 1, "maximum": 20},
                    "hours": {"type": "integer", "minimum": 1, "maximum": 12},
                    "look": key, "seasons": seasons, "rare": {"type": "boolean"},
                    "tide": {"type": "string", "enum": ["low", "spring"]},
                }}},
            "remains": {"type": "object", "additionalProperties": False, "required": ["names", "commodity", "units", "hours"],
                        "properties": {"names": {"$ref": "#/$defs/localized"}, "commodity": commodity,
                                       "units": {"type": "integer", "minimum": 1, "maximum": 20},
                                       "hours": {"type": "integer", "minimum": 1, "maximum": 12}}},
            "hazards": {"type": "array", "items": {
                "type": "object", "additionalProperties": False,
                "required": ["key", "names", "text", "odds", "resist"],
                "properties": {
                    "key": key, "names": {"$ref": "#/$defs/localized"}, "text": {"$ref": "#/$defs/localized"},
                    "odds": {"type": "integer", "minimum": 1, "maximum": 1000},
                    "delay": {"type": "integer", "minimum": 0, "maximum": 12},
                    "fatigue": {"type": "integer", "minimum": 0, "maximum": 40},
                    "hunger": {"type": "integer", "minimum": 0, "maximum": 40},
                    "stress": {"type": "integer", "minimum": 0, "maximum": 20},
                    "resist": {"type": "string", "enum": ["none", "valour", "wisdom"]},
                    "seasons": seasons, "night": {"type": "boolean"}, "day": {"type": "boolean"},
                    "tide": {"type": "string", "enum": ["flood"]},
                }}},
        },
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    folder = os.path.join(args.content, "core", "wilds")
    os.makedirs(folder, exist_ok=True)
    for kind in KINDS:
        kind.setdefault("remains", {"names": L("싸움터 뒤지기", "Picking Over the Battlefield"), "commodity": "core:commodity/arms", "units": 2, "hours": 3})
        with open(os.path.join(folder, kind["id"].split("/")[-1] + ".json"), "w", encoding="utf-8") as f:
            json.dump(kind, f, ensure_ascii=False, indent=2)
            f.write("\n")
    with open(os.path.join(args.content, "schema", "wild.schema.json"), "w", encoding="utf-8") as f:
        json.dump(schema(), f, ensure_ascii=False, indent=2)
        f.write("\n")
    passers.write(args.content)
    print(f"wrote {len(KINDS)} wild kinds and {len(passers.PASSERS)} kinds of folk on the road")


if __name__ == "__main__":
    main()
