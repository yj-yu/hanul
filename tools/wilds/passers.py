"""Folk of the road (길손) for tools/wilds/content.py: the peddlers, pilgrims, hunters, caravans, couriers and refugees who
walk the wild ways between towns, and the bandits who camp on the busy ones; plus content/schema/passer.schema.json."""

import json
import os


def L(ko, en):
    return {"ko": ko, "en": en}


def passer(name, ko, en, role, look, speed, weight, lines, offers, needs=None, units=0, guards=0, silver=0, gangs=None):
    entry = {"id": f"core:passer/{name}", "names": L(ko, en), "role": role, "look": look, "speed": speed, "weight": weight,
             "units": units, "guards": guards, "silver": silver, "offers": offers, "lines": [L(a, b) for a, b in lines]}
    if needs:
        entry["needs"] = needs
    if gangs:
        entry["gangs"] = [L(a, b) for a, b in gangs]
    return entry


PASSERS = [
    passer("peddler", "봇짐장수", "Peddler", "peddler", "peddler", 1100, 30, [
        ("이 고개 너머 장이 서는 날이라 서두르는 중이오. 구경이나 하고 가시오.", "Market day over the pass, so I'm hurrying. Have a look while you're here."),
        ("등짐이 무거워도 길이 닦여서 견딜 만하오.", "The pack is heavy, but the path is beaten now and I can bear it."),
        ("요새 저 아래 고을에선 이게 금값이라오.", "Down in the next town this is worth its weight in gold these days."),
        ("사냥한 거 있으면 나한테 넘기시오. 장터까지 지고 갈 수고는 덜어 드리지.", "Got any catch? Sell it to me and save yourself hauling it to market."),
    ], ["trade", "news"], units=3, silver=20),
    passer("caravan", "상단", "Caravan", "caravan", "merchant", 1500, 12, [
        ("수레 바퀴가 진창에 빠져 한나절을 버렸소. 호위가 더 있으면 좋겠는데.", "A wheel sank in the mud and we lost half a day. We could use another sword."),
        ("다음 고을까지 함께 가 주면 섭섭지 않게 쳐 드리리다.", "Walk with us to the next town and you won't find us ungrateful."),
        ("산적 소문이 돌아서 다들 몸을 사리오.", "There's talk of bandits, so everyone is keeping their head down."),
    ], ["trade", "escort", "news"], needs=["road"], units=8, guards=3, silver=60),
    passer("pilgrim", "순례자", "Pilgrim", "pilgrim", "monk", 1300, 14, [
        ("성지까지 아직 멀었소. 발이 부르터도 마음은 가볍다오.", "The holy place is still far. My feet are blistered but my heart is light."),
        ("길에서 만난 것도 인연이니 복을 빌어 드리리다.", "Meeting on the road is fate, so let me pray for your fortune."),
        ("저 숲에 신령한 짐승이 산다는 말을 들었소.", "I heard a sacred beast lives in those woods."),
    ], ["news", "alms"], silver=4),
    passer("hunter", "사냥꾼", "Hunter", "hunter", "hunter", 1000, 16, [
        ("이 길은 요새 사람이 너무 다녀서 짐승이 다 떠났소.", "Too many feet on this road lately; the game has all gone."),
        ("짐승 발자국을 보니 저 옆 길로 몰려간 모양이오.", "From the tracks, the herd has moved to the next way over."),
        ("곰 잡을 생각이면 바람을 등지지 마시오.", "If you mean to take a bear, never keep the wind at your back."),
    ], ["trade", "news"], needs=["wild"], units=2, silver=8),
    passer("courier", "파발꾼", "Courier", "courier", "rider", 500, 8, [
        ("비키시오! 급한 파발이오!", "Make way! Urgent dispatch!"),
        ("북쪽에서 싸움이 났다는 소식을 나르는 중이오. 더는 말 못 하오.", "I carry word of fighting in the north. I can say no more."),
    ], ["news"], needs=["road"], silver=10),
    passer("refugee", "피란민", "Refugees", "refugee", "refugee", 1600, 20, [
        ("싸움에 집이 다 타 버렸소. 먹을 것 좀 나눠 주시오.", "The fighting burned our homes. Could you spare something to eat?"),
        ("아이가 사흘째 아무것도 못 먹었소.", "The child hasn't eaten in three days."),
        ("어디로 가야 할지도 모르겠소. 그저 싸움에서 멀리.", "We don't know where we're going. Just away from the war."),
    ], ["alms", "news"], needs=["war"]),
    passer("bandits", "산적", "Bandits", "bandit", "bandit", 1000, 1, [
        ("거기 서라! 이 길을 지나려면 길세를 내야지.", "Stop there! Pay the toll if you want to use this road."),
        ("짐 내려놓고 가면 목숨은 살려 주마.", "Drop your pack and walk away, and you keep your life."),
        ("이 길은 우리 두령님 땅이다.", "This road belongs to our chief."),
    ], ["toll"], gangs=[
        ("검은 두건패", "the Black Hoods"), ("외눈 도적떼", "the One-Eyed Gang"), ("고갯마루 패거리", "the Ridge Crew"),
        ("갈대숲 무리", "the Reed Men"), ("붉은 띠 산적", "the Red Sashes"), ("늑대 이빨패", "the Wolf Teeth"),
        ("모래바람 떼", "the Sand Wind"), ("까마귀 무리", "the Crows"), ("빈 자루패", "the Empty Sacks"),
        ("달 없는 밤 무리", "the Moonless"), ("소금도둑떼", "the Salt Thieves"), ("돌무더기패", "the Cairn Gang"),
    ]),
    passer("zz_relief_wagon", "식량 구호 수레", "Relief wagon", "relief", "merchant", 1500, 1, [
        ("장터에 먹을 것을 내려놓으러 가오. 자루는 받은 수대로 넘길 거요.", "We're taking food to the market. Every sack goes to the town."),
    ], ["news"], units=12, guards=2),
]


def schema():
    localized = {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                 "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}
    return {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "$id": "https://hanul.game/schema/passer.schema.json",
        "title": "Folk of the road",
        "description": "A kind of traveller met on the wild ways between towns (peddler, caravan, pilgrim, hunter, courier, refugees) or the bandits who camp there. Written by tools/wilds/content.py.",
        "type": "object",
        "required": ["id", "names", "role", "look", "speed", "weight", "units", "guards", "silver", "offers", "lines"],
        "additionalProperties": False,
        "$defs": {"localized": localized},
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:passer/[a-z][a-z0-9_-]*$"},
            "names": {"$ref": "#/$defs/localized"},
            "role": {"type": "string", "enum": ["peddler", "caravan", "pilgrim", "hunter", "courier", "refugee", "bandit", "relief"]},
            "look": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"},
            "speed": {"type": "integer", "minimum": 300, "maximum": 3000},
            "weight": {"type": "integer", "minimum": 1, "maximum": 100},
            "units": {"type": "integer", "minimum": 0, "maximum": 20},
            "guards": {"type": "integer", "minimum": 0, "maximum": 10},
            "silver": {"type": "integer", "minimum": 0, "maximum": 500},
            "offers": {"type": "array", "minItems": 1, "uniqueItems": True,
                       "items": {"type": "string", "enum": ["trade", "news", "escort", "alms", "toll"]}},
            "needs": {"type": "array", "uniqueItems": True, "items": {"type": "string", "enum": ["road", "wild", "war"]}},
            "lines": {"type": "array", "minItems": 1, "items": {"$ref": "#/$defs/localized"}},
            "gangs": {"type": "array", "minItems": 1, "items": {"$ref": "#/$defs/localized"}},
        },
    }


def write(content):
    folder = os.path.join(content, "core", "passers")
    os.makedirs(folder, exist_ok=True)
    for p in PASSERS:
        with open(os.path.join(folder, p["id"].split("/")[-1] + ".json"), "w", encoding="utf-8") as f:
            json.dump(p, f, ensure_ascii=False, indent=2)
            f.write("\n")
    with open(os.path.join(content, "schema", "passer.schema.json"), "w", encoding="utf-8") as f:
        json.dump(schema(), f, ensure_ascii=False, indent=2)
        f.write("\n")
