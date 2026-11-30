#!/usr/bin/env python3
"""Writes the aims people take up and the lines the talk of the roads is told in.

    python3 tools/souls/content.py --content content

Aims go to content/core/aims/, rumour lines to content/core/rumours/, conversations (tools/souls/talks.py) to
content/core/talks/. Rumour text takes {a} (the person it is
about), {b} (the other person), {region} and {faction}; a Korean particle after a name is written {a:이}, {a:을},
{a:와}, {a:은} or {a:으로} and the client picks the right form for the word.
"""

import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from talks import T  # noqa: E402

AIMS = [
    # id, kind, ko, en, ko description, en description, weight, traits, days, fame, stress, ability, gain
    ("seek_lord", "service", "명군을 찾아서", "In Search of a Worthy Lord",
     "이름난 군주의 도성으로 가서 스스로를 천거한다.", "Ride to the seat of a lord of renown and offer one's service.",
     3, {"ambitious": 3, "loyal": 2}, 80, 4, -10, None, 0),
    ("old_debt", "service", "옛 은혜를 갚으러", "To Repay an Old Kindness",
     "마음에 둔 사람이 섬기는 조정으로 가서 그 곁을 지킨다.", "Go to serve the court where someone dear to them already serves.",
     1, {"kind": 2, "pious": 1}, 70, 2, -8, None, 0),
    ("silver_road", "fortune", "은전의 길", "The Silver Road",
     "부유한 고을과 조정의 일감판을 돌며 돈을 번다.", "Work the rich towns and the courts' errand boards for silver.",
     2, {"greedy": 4}, 50, 1, -5, None, 0),
    ("merchant_luck", "fortune", "장삿길 한 번", "One Good Trading Run",
     "큰 장이 서는 고을까지 가서 한밑천 잡는다.", "Carry goods to a great market town and make a stake.",
     1, {"greedy": 2, "charming": 1}, 45, 1, -5, "governance", 1),
    ("make_a_name", "glory", "이름을 떨치러", "To Make a Name",
     "무예 대회가 열리는 곳, 도적이 들끓는 곳을 찾아 이름을 떨친다.", "Seek the lists and the outlaw country, wherever a name is made.",
     2, {"brave": 4, "ambitious": 1}, 60, 6, -5, "valour", 1),
    ("test_the_blade", "glory", "칼을 시험하러", "To Test the Blade",
     "소문난 고수가 있다는 곳으로 가서 실력을 겨룬다.", "Go where a famed blade is said to be and cross swords.",
     1, {"brave": 2, "cruel": 1}, 50, 4, 0, "valour", 2),
    ("holy_mountain", "pilgrimage", "영산 순례", "Pilgrimage to a Holy Height",
     "먼 곳의 이름난 성지나 기이한 땅에 한 번은 가 본다.", "See a famous holy place or wonder of the world once in one's life.",
     1, {"pious": 4, "cautious": 1}, 120, 5, -25, "wisdom", 1),
    ("star_shard", "pilgrimage", "별조각을 보러", "To See Where the Star Fell",
     "별조각이 떨어졌다는 땅을 제 눈으로 본다.", "Look with one's own eyes on the ground where a star shard fell.",
     1, {"wanderer": 2, "scholarly": 2}, 140, 8, -15, "wisdom", 2),
    ("blood_for_blood", "vengeance", "피는 피로", "Blood for Blood",
     "원수가 있다는 곳을 쫓아가 결판을 낸다.", "Hunt the foe down wherever they are heard of and settle it.",
     6, {"cruel": 3, "stubborn": 2, "brave": 1}, 90, 10, -30, "valour", 1),
    ("kindred_heart", "love", "인연을 찾아", "To Find a Kindred Heart",
     "길 위에서 마음 맞는 사람을 만나 함께 살림을 꾸린다.", "Meet someone of one's own mind on the road and set up house together.",
     2, {"charming": 3, "kind": 1}, 90, 2, -20, "charm", 1),
    ("going_home", "homecoming", "고향으로", "Going Home",
     "제 겨레의 땅으로 돌아가 뿌리를 내린다.", "Go back to the land of one's own people and put down roots.",
     1, {"stubborn": 1, "pious": 1}, 90, 1, -25, None, 0),
    ("learned_court", "learning", "스승을 찾아", "To Find a Teacher",
     "지혜로운 군주의 조정에 가서 글과 병법을 배운다.", "Sit at the feet of a wise court and learn letters and war.",
     1, {"scholarly": 4, "cautious": 1}, 70, 2, -10, "wisdom", 2),
    ("strategist", "learning", "병법을 익히러", "To Learn the Art of War",
     "이름난 장수가 있는 도성에 가서 진법을 익힌다.", "Go to a seat where a famed general serves and learn the formations.",
     1, {"ambitious": 1, "scholarly": 2}, 70, 2, -8, "command", 2),
    ("over_the_hills", "wander", "산 너머 세상", "What Lies Over the Hills",
     "가 보지 못한 먼 고을까지 발길 닿는 대로 간다.", "Go wherever the feet lead, to towns never seen.",
     2, {"wanderer": 5}, 60, 3, -15, "charm", 1),
    ("far_shores", "wander", "먼 바다 건너", "Beyond the Far Shore",
     "바다 건너 다른 대륙의 땅을 밟아 본다.", "Set foot on the land of another continent across the sea.",
     1, {"wanderer": 3, "brave": 1}, 120, 8, -10, None, 0),
    ("serve_well", "duty", "충심으로 섬긴다", "To Serve Faithfully",
     "섬기는 조정을 위해 맡은 일을 다한다.", "Do one's part for the court one is sworn to.",
     3, {"loyal": 4, "pious": 2}, 180, 2, -10, None, 0),
    ("climb", "rank", "입신양명", "To Rise in the World",
     "조정에서 품계를 올려 이름을 남긴다.", "Rise in rank at court and leave a name.",
     2, {"ambitious": 5, "greedy": 1}, 150, 5, -15, None, 0),
]

# How each facet of temperament leans a person toward an aim: weight per 50 points of the facet (negative facet
# values lean the other way), so a very bold soul (+100) adds twice the number to the aim's weight.
FACETS = {
    "seek_lord": {"ambition": 2, "honor": 1},
    "old_debt": {"honor": 2, "compassion": 1},
    "silver_road": {"ambition": 1, "temperance": -1},
    "merchant_luck": {"sociability": 1, "curiosity": 1},
    "make_a_name": {"courage": 2, "ambition": 1},
    "test_the_blade": {"courage": 2, "temperance": -1},
    "holy_mountain": {"piety": 3},
    "star_shard": {"curiosity": 2, "piety": 1},
    "blood_for_blood": {"compassion": -2, "honor": 1, "temperance": -1},
    "kindred_heart": {"sociability": 2, "compassion": 1},
    "going_home": {"curiosity": -2, "piety": 1},
    "learned_court": {"curiosity": 2, "temperance": 1},
    "strategist": {"curiosity": 1, "ambition": 1},
    "over_the_hills": {"curiosity": 3, "sociability": -1},
    "far_shores": {"curiosity": 2, "courage": 1},
    "serve_well": {"honor": 3},
    "climb": {"ambition": 3, "honor": -1},
}

EXTRA = {
    "far_shores": {"abroad": True},
    "star_shard": {"sites": ["shard"]},
    "holy_mountain": {"sites": ["shrine", "wonder", "spring"]},
    "old_debt": {"friend": True},
}

R = {
    "victory": [
        ("{region}에서 {a:이} {b:을} 크게 깨뜨렸다더군.", "They say {a} broke {b} at {region}."),
        ("{a}의 깃발이 {region} 들판을 휩쓸었다지.", "{a}'s banners swept the field at {region}, they say."),
        ("{region} 싸움 얘기 들었나? {a:이} 이겼다네.", "Heard about {region}? {a} won the day."),
    ],
    "fell": [
        ("{a:이} {region}에서 전사했다는구먼.", "{a} fell in battle at {region}."),
        ("{region}에서 {a}의 시신을 거두었다더라.", "They carried {a}'s body off the field at {region}."),
    ],
    "captured": [
        ("{a:이} {faction}에 사로잡혔다는 소문이야.", "Word is {a} was taken by {faction}."),
        ("{region}에서 {a:이} 포로가 되었대.", "{a} was made prisoner at {region}."),
    ],
    "wed": [
        ("{a:와} {b:이} 혼례를 올렸다네. 잔치가 사흘이었대.", "{a} and {b} were wed; the feast ran three days."),
        ("{region}에서 {a:와} {b}의 혼인 소식이 들려왔어.", "News of the wedding of {a} and {b} came from {region}."),
        ("{a:이} {b:와} 백년가약을 맺었다지.", "{a} has pledged a hundred years to {b}."),
    ],
    "tournament": [
        ("{region} 무예 대회에서 {a:이} 우승했다더군!", "{a} took the prize at the {region} tournament!"),
        ("{a:이} 결승에서 {b:을} 쓰러뜨렸대.", "{a} threw {b} down in the final bout."),
        ("천하의 고수들이 모였는데 마지막에 웃은 건 {a}, 그 사람이라네.", "All the best blades came, and it was {a} in the end."),
    ],
    "outlaws": [
        ("{region}에 도적 떼가 일어났대. 길 조심하게.", "Outlaws have risen in {region}. Mind the roads."),
        ("도적 두목 {a:이} {region} 일대를 휘젓는다지.", "An outlaw chief called {a} rides through {region}."),
        ("{region} 고개를 넘던 상단이 털렸다는구먼.", "A caravan was robbed crossing the pass in {region}."),
    ],
    "legend": [
        ("{a:이} 전설의 과업을 이루고 보물을 받았다더라.", "{a} finished a quest of legend and was given a treasure."),
        ("옛 노래에만 나오던 일을 {a:이} 해냈다지.", "{a} did what only the old songs told of."),
    ],
    "conquest": [
        ("{region:이} {faction}의 손에 떨어졌다네.", "{region} has fallen to {faction}."),
        ("{faction}의 군대가 {region} 성문을 열었다지.", "{faction}'s army opened the gates of {region}."),
    ],
    "left": [
        ("{a:이} {faction}의 조정을 박차고 나왔대.", "{a} walked out of the court of {faction}."),
        ("{a:이} 벼슬을 버리고 길을 떠났다더군.", "{a} gave up office and took to the road."),
    ],
    "joined": [
        ("{a:이} {faction}에 출사했다는구먼.", "{a} has entered the service of {faction}."),
        ("{faction}의 군주가 {a:을} 맞아들였다지.", "The lord of {faction} took {a} in."),
        ("{a:이} 스스로 {faction} 도성을 찾아가 뜻을 밝혔대.", "{a} went to the seat of {faction} and spoke their mind."),
    ],
    "avenged": [
        ("{a:이} 마침내 숙적 {b:을} 꺾었다네.", "{a} has at last beaten their nemesis {b}."),
        ("오랜 원한이 풀렸대. {a:이} {b:을} 이겼다지.", "An old grudge is settled: {a} beat {b}."),
    ],
    "cleared": [
        ("{a:이} {region}의 옛 터 깊은 곳까지 들어갔다 나왔대.", "{a} went to the heart of the old place in {region} and came out."),
        ("{region} 동굴 속 괴물을 {a:이} 처치했다더라.", "{a} put down the thing in the cave in {region}."),
    ],
    "landfall": [
        ("{a:이} 바다 건너 새 땅에 닿았다네.", "{a} has made landfall on a new shore."),
        ("{a}의 배가 {region}에 닻을 내렸대.", "{a}'s ship dropped anchor at {region}."),
    ],
    "pilgrimage": [
        ("{a:이} 먼 길을 걸어 {region} 성지에 다녀왔대.", "{a} walked the long road to the holy place in {region}."),
        ("{region}에서 {a:을} 봤다는 사람이 있어. 순례 중이라더군.", "Someone saw {a} at {region}, on pilgrimage."),
        ("{a:이} {region}의 기이한 땅을 보고 사람이 달라졌대.", "{a} saw the wonder in {region} and came back changed."),
    ],
    "homecoming": [
        ("{a:이} 오랜 떠돌이 끝에 고향 {region:으로} 돌아왔대.", "{a} has come home to {region} after long years away."),
        ("{region} 사람들이 {a:을} 반겼다는구먼.", "The folk of {region} welcomed {a} home."),
    ],
    "learned": [
        ("{a:이} {region}에서 큰 스승 밑에 글을 익혔대.", "{a} studied under a great teacher in {region}."),
        ("{a:이} 병법서를 끼고 {region}에서 밤을 새운다더군.", "{a} sits up nights in {region} over the books of war."),
    ],
    "wandered": [
        ("{a:이} {region}까지 발길이 닿았다지. 참 멀리도 다녀.", "{a}'s feet have carried them to {region}. They do get about."),
        ("세상 구경 다닌다는 {a:이} {region}에 들렀대.", "{a}, who goes about seeing the world, stopped at {region}."),
        ("{a:이} {region}의 풍물을 노래로 지어 불렀다더라.", "{a} made a song of the sights of {region}."),
    ],
    "duel": [
        ("{region} 장터에서 {a:와} {b:이} 칼을 맞댔는데 {a:이} 이겼대.", "{a} and {b} crossed swords in the {region} market; {a} won."),
        ("{a:이} {b}에게 결투를 청해 이겼다지.", "{a} called {b} out and won the duel."),
        ("{b:이} {a}에게 지고 얼굴에 흉터가 남았대.", "{b} lost to {a} and carries the scar."),
    ],
    "sworn": [
        ("{a:와} {b:이} {region}에서 의형제를 맺었다네.", "{a} and {b} swore brotherhood at {region}."),
        ("{a:와} {b}, 한날한시에 죽기로 맹세했다지.", "{a} and {b} swore to die on the same day."),
    ],
    "spurned": [
        ("{a:이} {faction} 도성에 찾아갔다가 문전박대를 당했대.", "{a} went to the seat of {faction} and was turned away at the gate."),
        ("{faction}의 군주가 {a:을} 받아 주지 않았다더군.", "The lord of {faction} would not take {a} in."),
    ],
    "fortune": [
        ("{a:이} {region}에서 한밑천 잡았다지.", "{a} made a pile in {region}."),
        ("{region} 장에서 {a:이} 큰 거래를 했대.", "{a} struck a big deal at the {region} market."),
    ],
    "glory": [
        ("{a}의 무명이 {region}까지 자자하다네.", "{a}'s name is on every tongue as far as {region}."),
        ("{region}에서 {a:이} 도적 떼를 혼자 막아섰대.", "{a} stood alone against a robber band in {region}."),
    ],
    "death": [
        ("{a:이} 세상을 떠났다네. 명복을 비세.", "{a} has passed away. May they rest."),
        ("{region}에서 {a}의 부고가 왔어.", "Word of {a}'s death came from {region}."),
    ],
    "stranger": [
        ("{region}에 처음 보는 얼굴이 하나 나타났다더군.", "A face nobody knows has turned up in {region}."),
        ("젊은 떠돌이 {a:이} {region} 고갯길을 넘어왔대.", "A youngster called {a} came over the pass into {region}."),
    ],
    "slander": [
        ("{a:이} 뒤로 뇌물을 받아 챙긴다더라.", "They say {a} takes bribes on the quiet."),
        ("{a:은} 싸움터에서 제일 먼저 등을 보였다지.", "They say {a} was the first to turn and run on the field."),
        ("{a}의 집안 꼴이 말이 아니래. 술독에 빠져 산다던걸.", "{a}'s house is a shambles, I hear. Drinks from dawn to dusk."),
        ("{a:이} 제 부하의 공을 가로챘다는 말이 돌아.", "Word is {a} took the credit for their own soldiers' deeds."),
    ],
    "praise": [
        ("{a:이} 혼자서 도적 백 명을 물리쳤다지 뭔가.", "They say {a} drove off a hundred bandits single-handed."),
        ("{a:은} 굶는 마을에 곳간을 열어 줬대. 그런 사람 드물지.", "{a} opened their own granary to a starving village. Rare sort, that."),
        ("{region} 사람들은 {a} 이야기만 나오면 눈을 반짝인다네.", "Mention {a} in {region} and watch their eyes light up."),
        ("{a}의 칼 솜씨는 하늘이 내린 거라더라.", "They say {a}'s swordsmanship is a gift from heaven."),
    ],
    "provoke": [
        ("{faction}의 {a:이} 잔치 자리에서 {b:을} 두고 촌뜨기라 비웃었대.", "At a feast, {a} of {faction} laughed {b} off as a country bumpkin."),
        ("{a:이} {b}에게 보낸 사신을 문전에서 쫓아냈다더군.", "{a} had {b}'s envoy thrown out at the gate."),
        ("{faction} 사람들이 {b}의 선왕 무덤에 침을 뱉었다지 뭐야.", "They say folk of {faction} spat on the grave of {b}'s forebears."),
        ("{a:이} {b}의 땅을 곧 제 것으로 만들겠다고 큰소리쳤대.", "{a} boasted that {b}'s lands would soon be theirs."),
    ],
    "unrest": [
        ("{faction}에서 세금을 두 배로 올린다는구먼.", "They say {faction} is doubling the taxes."),
        ("{faction}의 곳간이 텅 비었대. 겨울을 못 넘길 거라던데.", "The granaries of {faction} are empty, they say. They won't last the winter."),
        ("{a:이} 백성은 안중에도 없고 궁궐만 짓는다더라.", "{a} cares nothing for the people and builds palaces instead."),
        ("{faction} 관리들이 집집마다 쌀을 거둬 간다지.", "They say the officials of {faction} are taking rice from every house."),
    ],
    "discord": [
        ("{a:와} {b} 사이가 예전 같지 않대. 술자리에서 크게 다퉜다나.", "{a} and {b} are not what they were. They had words over the wine, I hear."),
        ("{b:이} {a:을} 의심한다는 말이 돌아.", "Word is {b} has stopped trusting {a}."),
    ],
    "defected": [
        ("{a:이} 밤사이 {faction:으로} 넘어갔대.", "{a} went over to {faction} in the night."),
        ("{a:이} 옛 주군을 버리고 {faction}의 깃발 아래 섰다더군.", "{a} left their old lord and now stands under the banner of {faction}."),
    ],
    "burned": [
        ("{region}에서 {a}의 군량 수레가 불길에 휩싸였대.", "{a}'s supply wagons went up in flames at {region}."),
        ("{a}의 군사들이 굶주린다더라. 누가 군량에 불을 놨다지.", "{a}'s soldiers are going hungry. Someone fired their supplies."),
    ],
    "misled": [
        ("{a:이} 가짜 명령서에 속아 {region}에서 꼼짝도 못 한대.", "Fooled by forged orders, {a} sits stuck at {region}."),
        ("{a}의 군대가 오지도 않을 명령을 기다리고 있다더군.", "{a}'s army is waiting on orders that will never come."),
    ],
    "ambushed": [
        ("{a:이} {region} 길목에서 {b}의 복병에 걸렸대.", "{a} ran into {b}'s ambush on the road at {region}."),
        ("{region} 숲에서 함성이 터지더니 {a}의 군대가 무너졌다지.", "A war cry burst from the woods at {region}, and {a}'s army broke."),
    ],
    "feud": [
        ("{a:와} {b}, 둘이 만나면 피를 본다던데.", "When {a} and {b} meet, blood will flow."),
        ("{a:이} {b:을} 원수로 여긴대. {region}에서 크게 다퉜다지.", "{a} counts {b} a foe; they fought bitterly at {region}."),
    ],
}


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    core = os.path.join(args.content, "core")
    for folder in ("aims", "rumours", "talks"):
        target = os.path.join(core, folder)
        if os.path.isdir(target):
            for name in os.listdir(target):
                if name.endswith(".json"):
                    os.remove(os.path.join(target, name))

    for (aid, kind, ko, en, dko, den, weight, traits, days, fame, stress, ability, gain) in AIMS:
        aim = {
            "id": f"core:aim/{aid}",
            "names": {"ko": ko, "en": en},
            "description": {"ko": dko, "en": den},
            "kind": kind,
            "weight": weight,
            "traits": [{"trait": t, "weight": w} for t, w in traits.items()],
            "days": days,
            "fame": fame,
            "stress": stress,
        }
        if aid in FACETS:
            aim["facets"] = [{"facet": f, "weight": w} for f, w in FACETS[aid].items()]
        if ability:
            aim["ability"] = ability
            aim["gain"] = gain
        aim.update(EXTRA.get(aid, {}))
        write(os.path.join(core, "aims", f"{aid}.json"), aim)

    count = 0
    for kind, lines in R.items():
        for i, (ko, en) in enumerate(lines):
            rid = f"{kind}_{i + 1}"
            write(os.path.join(core, "rumours", f"{rid}.json"), {
                "id": f"core:rumour/{rid}",
                "kind": kind,
                "weight": 1,
                "text": {"ko": ko, "en": en},
            })
            count += 1

    for (tid, tone, aim, traits, lines) in T:
        data = {"id": f"core:talk/{tid}", "tone": tone}
        if aim:
            data["aim"] = aim
        if traits:
            data["traits"] = traits
        data["lines"] = [{"speaker": who, "text": {"ko": ko, "en": en}} for (who, ko, en) in lines]
        write(os.path.join(core, "talks", f"{tid}.json"), data)

    print(f"souls content: {len(AIMS)} aims, {count} rumour lines, {len(T)} talks")


if __name__ == "__main__":
    main()
