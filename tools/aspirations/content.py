#!/usr/bin/env python3
"""Writes the life's works (숙원, content/<pack>/aspirations) and their schema.

A life's work is a goal a person carries for the rest of their life, far longer than a ruler's vow or a wanderer's aim:
to become the merchant prince of the realms, a sword saint, the sage of the age, a living saint, to walk every land, to
raise a great house, to bring a long peace... Conquest is only one of them. Each climbs four stages; every stage asks
for a few things the world can measure (silver, ventures, duels won, landmarks found, piety, descendants, the realm's
order...) and rewards the climb, and the last stage gives the person a title and an epilogue told in the book of lives.

The player's hero and ruler choose theirs on the goals screen (Shift+G); everyone else of age takes the one their nature
draws them to, and the aims they pick on the road lean toward it.

    python3 tools/aspirations/content.py --content content
"""

import argparse
import glob
import json
import os

GAUGES = [
    "silver", "treasury", "ventures", "fame", "piety", "prestige", "descendants", "best_skill", "skilled", "perks",
    "relics", "visited", "continents", "feats", "repute", "regions", "doctrines", "prosperity", "order", "allies",
    "disciples", "sworn", "rank", "ability",
]
TALLIES = ["tournaments", "duels", "landmarks", "delves", "outlaws", "errands", "battles", "conquests", "schemes", "peace"]
RULER_ONLY = {"treasury", "regions", "doctrines", "prosperity", "order", "allies", "peace"}
FACETS = ["courage", "compassion", "ambition", "honor", "curiosity", "temperance", "sociability", "piety"]
ABILITIES = ["valour", "wisdom", "command", "governance", "charm"]
AIMS = ["service", "fortune", "glory", "pilgrimage", "learning", "wander"]


def t(ko, en):
    return {"ko": ko, "en": en}


def goals(**kw):
    out = []
    for key, amount in kw.items():
        if key in ABILITIES:
            out.append({"measure": "ability", "ability": key, "amount": amount})
        elif amount > 0:
            out.append({"measure": key, "amount": amount})
    return out


def stage(ko, en, need, fame=0, prestige=0, silver=0, piety=0, calm=0, authority=0, raise_=None):
    s = {"title": t(ko, en), "goals": need}
    for key, value in (("fame", fame), ("prestige", prestige), ("silver", silver), ("piety", piety), ("calm", calm), ("authority", authority)):
        if value:
            s[key] = value
    if raise_:
        s["raise"] = {"ability": raise_[0], "amount": raise_[1]}
    return s


ASPIRATIONS = [
    {
        "key": "merchant_prince",
        "names": t("천하의 거상", "Merchant Prince of the Realms"),
        "summary": t("봇짐 하나로 시작해 바다 건너까지 상단의 깃발을 꽂는다. 은과 가게와 먼 길이 쌓여야 한다.",
                     "Start with one pack and end with caravans flying your banner across the sea. It takes silver, shops and long roads."),
        "oath": t("{who:은} 언젠가 천하의 거상이 되겠다고 마음먹었다.", "{who} has set their heart on becoming a merchant prince."),
        "for": "anyone", "weight": 4, "ability": "charm", "aims": ["fortune"], "war": -1,
        "leans": {"ambition": 2, "sociability": 1, "temperance": 1},
        "stages": [
            stage("봇짐장수", "Pack Trader", goals(silver=150, ventures=1), fame=5, calm=5),
            stage("객주", "Inn Factor", goals(silver=600, ventures=2), fame=10, prestige=10),
            stage("대상인", "Great Merchant", goals(silver=1800, ventures=3, visited=12), fame=20, prestige=25),
            stage("천하의 거상", "Merchant Prince", goals(silver=5000, ventures=4, continents=2), fame=40, prestige=60, calm=30, raise_=("charm", 3)),
        ],
        "epilogue": t("{who}의 이름을 단 상단 깃발은 바다 건너 항구마다 나부꼈다. 장꾼들은 값을 흥정할 때마다 그 이름을 들먹였고, {who:이} 남긴 장부는 자손들에게 가훈처럼 읽혔다.",
                      "Banners bearing {who}'s name flew in harbours across the sea. Traders swore by it whenever they haggled, and the ledgers {who} left behind were read by their heirs like a family creed."),
    },
    {
        "key": "sword_saint",
        "names": t("검성", "Sword Saint"),
        "summary": t("결투와 무예 대회에서 이기며 칼끝을 갈고닦는다. 끝에 이르면 칼을 뽑지 않고도 이긴다고들 한다.",
                     "Hone the blade through duels and tournaments. They say that at the end of the road you win without drawing."),
        "oath": t("{who:은} 칼 한 자루로 천하제일이 되겠다고 맹세했다.", "{who} has sworn to become the finest blade under heaven."),
        "for": "anyone", "weight": 3, "ability": "valour", "aims": ["glory"], "war": 0,
        "leans": {"courage": 3, "honor": 1, "temperance": 1},
        "stages": [
            stage("칼잡이", "Swordhand", goals(duels=1, valour=50), fame=8, calm=5),
            stage("검객", "Swordsman", goals(duels=2, tournaments=1, valour=60), fame=15, prestige=10),
            stage("고수", "Master of the Blade", goals(duels=4, tournaments=2, valour=72), fame=30, prestige=20, raise_=("valour", 2)),
            stage("검성", "Sword Saint", goals(duels=6, tournaments=3, valour=82), fame=60, prestige=50, calm=40, raise_=("valour", 3)),
        ],
        "epilogue": t("말년의 {who:은} 칼을 걸어 두고 마당을 쓸며 지냈다. 도전하러 온 젊은 검객들은 그 비질 소리만 듣고도 돌아갔다고 한다.",
                      "In their last years {who} hung up the sword and swept the courtyard. Young swordsmen who came to challenge them, it is said, turned back at the sound of the broom alone."),
    },
    {
        "key": "sage_of_the_age",
        "names": t("일대의 학자", "Sage of the Age"),
        "summary": t("배움을 쌓고 재주를 익혀 제자를 길러 낸다. 이름보다 가르침이 오래 남는 길이다.",
                     "Gather learning, master the arts of a life and raise students. On this road the teaching outlives the name."),
        "oath": t("{who:은} 평생 배우고 가르치는 길을 걷기로 했다.", "{who} has chosen a life of learning and teaching."),
        "for": "anyone", "weight": 3, "ability": "wisdom", "aims": ["learning"], "war": -1,
        "leans": {"curiosity": 3, "temperance": 1, "piety": 1},
        "stages": [
            stage("서생", "Student", goals(wisdom=50, perks=1), fame=5, calm=10),
            stage("선비", "Scholar", goals(wisdom=60, perks=2, skilled=1), fame=12, prestige=10),
            stage("스승", "Teacher", goals(wisdom=70, perks=3, disciples=1), fame=25, prestige=20, raise_=("wisdom", 2)),
            stage("일대종사", "Sage of the Age", goals(wisdom=80, perks=5, disciples=2), fame=50, prestige=50, calm=40, raise_=("wisdom", 3)),
        ],
        "epilogue": t("{who}의 문하에서 난 제자들이 저마다 고을에 서당을 열었다. 백 년이 지나도 아이들은 첫 장을 펼 때 {who}의 이름부터 외웠다.",
                      "{who}'s students opened schools in town after town. A hundred years on, children still recited {who}'s name before they turned the first page."),
    },
    {
        "key": "living_saint",
        "names": t("살아 있는 성인", "Living Saint"),
        "summary": t("믿음을 깊이 하고 사람들을 돌보아, 살아서 성인이라 불린다.",
                     "Deepen your faith and care for others until people call you a saint while you still live."),
        "oath": t("{who:은} 하늘과 사람을 섬기며 살겠다고 서원했다.", "{who} has vowed to live in service of heaven and of others."),
        "for": "anyone", "weight": 3, "ability": "wisdom", "aims": ["pilgrimage"], "war": -1,
        "leans": {"piety": 3, "compassion": 2, "ambition": -1},
        "stages": [
            stage("구도자", "Seeker", goals(piety=50), fame=5, calm=10),
            stage("수행자", "Devotee", goals(piety=150, repute=20), fame=12, calm=10),
            stage("큰 스승", "Holy Teacher", goals(piety=350, repute=35, disciples=1), fame=25, prestige=20, calm=20),
            stage("살아 있는 성인", "Living Saint", goals(piety=700, repute=50, fame=100), fame=40, prestige=40, calm=60, raise_=("wisdom", 2)),
        ],
        "epilogue": t("{who:이} 떠난 뒤 {who:이} 머물던 자리에 작은 사당이 섰다. 순례자들은 그 문턱에 신발을 벗어 두고 소원을 빌었다.",
                      "After {who} passed, a small shrine rose where they had lived. Pilgrims left their shoes at its threshold and made their wishes."),
    },
    {
        "key": "world_walker",
        "names": t("천하를 걷는 자", "Walker of All Lands"),
        "summary": t("모든 고을과 모든 땅을 제 발로 밟는다. 지도의 빈 곳이 줄어들수록 이름이 커진다.",
                     "Set foot in every town and every land. The fewer blank places on your map, the greater your name."),
        "oath": t("{who:은} 세상 끝까지 걸어 보겠다며 길을 나섰다.", "{who} has set out to walk to the ends of the world."),
        "for": "anyone", "weight": 3, "ability": "valour", "aims": ["wander"], "war": 0,
        "leans": {"curiosity": 3, "courage": 1, "sociability": -1},
        "stages": [
            stage("나그네", "Wayfarer", goals(visited=8), fame=5, calm=10),
            stage("유랑객", "Roamer", goals(visited=20, landmarks=1), fame=12),
            stage("탐험가", "Explorer", goals(visited=40, continents=2, landmarks=3), fame=25, prestige=20),
            stage("천하를 걷는 자", "Walker of All Lands", goals(visited=70, continents=4, landmarks=6), fame=50, prestige=40, calm=40, raise_=("wisdom", 2)),
        ],
        "epilogue": t("{who:이} 그린 지도는 뱃사람과 상인과 장수들이 앞다투어 베껴 갔다. 지도 귀퉁이마다 '여기까지 {who:이} 걸었다'는 글귀가 남았다.",
                      "Sailors, traders and generals fought to copy the maps {who} drew. In every corner was the same note: '{who} walked this far.'"),
    },
    {
        "key": "great_house",
        "names": t("명문가를 일으키다", "Founder of a Great House"),
        "summary": t("자손을 많이 두고 가문의 위세를 쌓는다. 이름은 혼자 남기는 것이 아니라 핏줄로 잇는 것이다.",
                     "Raise many descendants and build your house's prestige. A name is not left alone; it is carried by blood."),
        "oath": t("{who:은} 가문을 천하의 명문으로 세우겠다고 다짐했다.", "{who} is resolved to raise their house among the great."),
        "for": "anyone", "weight": 4, "ability": "charm", "aims": ["service"], "war": 0,
        "leans": {"ambition": 2, "honor": 1, "sociability": 1},
        "stages": [
            stage("한 집안의 가장", "Head of a Household", goals(descendants=1, prestige=40), fame=5, calm=10),
            stage("이름난 집안", "A Known House", goals(descendants=3, prestige=120), fame=10, prestige=10),
            stage("세도가", "House of Standing", goals(descendants=6, prestige=300), fame=20, prestige=30),
            stage("천하의 명문", "Great House", goals(descendants=10, prestige=600), fame=40, prestige=80, calm=40, raise_=("charm", 2)),
        ],
        "epilogue": t("{who}의 핏줄은 여러 고을로 퍼져 저마다 일가를 이루었다. 제삿날이면 먼 친척까지 모여 {who}의 이야기로 밤을 새웠다.",
                      "{who}'s line spread to many towns, each branch a household of its own. On the memorial day even distant kin gathered and told {who}'s story until dawn."),
    },
    {
        "key": "champion_of_the_folk",
        "names": t("백성의 협객", "Champion of the Common Folk"),
        "summary": t("도적을 쫓고 백성의 부탁을 들어주며 고을에서 이름을 얻는다. 벼슬 없이 받는 존경이다.",
                     "Hunt outlaws, answer the people's pleas and win a name in the towns. Respect earned without any office."),
        "oath": t("{who:은} 힘없는 사람들의 편에 서겠다고 맹세했다.", "{who} has sworn to stand with those who have no one."),
        "for": "subject", "weight": 3, "ability": "valour", "aims": ["glory"], "war": 0,
        "leans": {"compassion": 3, "courage": 2, "honor": 1},
        "stages": [
            stage("의로운 나그네", "Wandering Righteous", goals(outlaws=1, repute=15), fame=6, calm=10),
            stage("협객", "Knight-errant", goals(outlaws=3, repute=30, errands=1), fame=15),
            stage("고을의 수호자", "Guardian of the Towns", goals(outlaws=6, repute=50, errands=2), fame=30, prestige=20),
            stage("백성의 협객", "Champion of the Common Folk", goals(outlaws=10, repute=70, errands=4), fame=60, prestige=40, calm=40, raise_=("valour", 2)),
        ],
        "epilogue": t("고을의 아이들은 막대기를 칼 삼아 {who} 놀이를 했다. 도적들은 그 이름만 들어도 길을 비켰고, 장터의 노래꾼들은 {who}의 이야기를 끝도 없이 늘였다.",
                      "Children played at being {who} with sticks for swords. Outlaws stepped off the road at the very name, and market singers stretched {who}'s tale longer every year."),
    },
    {
        "key": "undefeated_general",
        "names": t("불패의 명장", "Undefeated General"),
        "summary": t("싸움터에서 이기고 또 이겨 군을 이끄는 재주로 이름을 떨친다.",
                     "Win battle after battle and make your name by the art of leading armies."),
        "oath": t("{who:은} 지지 않는 장수가 되겠다고 칼을 들었다.", "{who} has taken up the sword to become a general who never loses."),
        "for": "anyone", "weight": 3, "ability": "command", "aims": ["glory"], "war": 1,
        "leans": {"courage": 2, "ambition": 2, "compassion": -1},
        "stages": [
            stage("선봉장", "Vanguard Captain", goals(battles=1, command=50), fame=8),
            stage("장수", "General", goals(battles=3, command=60), fame=15, prestige=15),
            stage("대장군", "Grand General", goals(battles=6, command=70), fame=30, prestige=30, raise_=("command", 2)),
            stage("불패의 명장", "Undefeated General", goals(battles=10, command=80), fame=60, prestige=60, calm=30, raise_=("command", 3)),
        ],
        "epilogue": t("{who}의 진법은 병서에 실려 대대로 장수들이 외웠다. 적들은 깃발에 그 이름이 보이면 싸우기도 전에 진을 물렸다.",
                      "{who}'s formations were written into the war manuals and learned by generals for generations. Enemies pulled back their lines at the mere sight of that name on a banner."),
    },
    {
        "key": "master_of_a_craft",
        "names": t("일가를 이룬 장인", "Master of a Craft"),
        "summary": t("한 가지 재주를 끝까지 파고들고, 여러 솜씨를 몸에 익힌다.",
                     "Follow one craft to its very end, and gather many skills along the way."),
        "oath": t("{who:은} 한 가지 솜씨로 일가를 이루겠다고 마음먹었다.", "{who} means to become a true master of their craft."),
        "for": "subject", "weight": 3, "ability": "governance", "aims": ["fortune", "learning"], "war": -1,
        "leans": {"temperance": 2, "curiosity": 1, "sociability": -1},
        "stages": [
            stage("견습", "Apprentice", goals(best_skill=3), fame=4, calm=10),
            stage("숙련공", "Journeyman", goals(best_skill=5, skilled=1), fame=10, silver=40),
            stage("명장", "Master", goals(best_skill=7, skilled=2, ventures=1), fame=20, prestige=15, silver=80),
            stage("일가를 이룬 장인", "Master of a Craft", goals(best_skill=9, skilled=3, disciples=1), fame=40, prestige=30, calm=40, raise_=("governance", 2)),
        ],
        "epilogue": t("{who:이} 만든 물건에는 작은 표식이 새겨져 있었다. 훗날 그 표식 하나로 값이 열 배가 되었고, 흉내 낸 가짜가 시장에 넘쳤다.",
                      "Everything {who} made carried a small maker's mark. In later years that mark alone multiplied the price tenfold, and the markets filled with forgeries."),
    },
    {
        "key": "keeper_of_treasures",
        "names": t("보물을 모으는 자", "Keeper of Treasures"),
        "summary": t("이름난 보물을 손에 넣고 폐허와 동굴을 뒤진다. 물건마다 이야기가 따라온다.",
                     "Win famous treasures and search ruins and caves. Every piece comes with a story."),
        "oath": t("{who:은} 세상의 이름난 보물을 모두 모아 보겠다고 했다.", "{who} intends to gather the world's famous treasures."),
        "for": "anyone", "weight": 2, "ability": "wisdom", "aims": ["wander", "fortune"], "war": 0,
        "leans": {"curiosity": 2, "ambition": 1, "temperance": -1},
        "stages": [
            stage("수집가", "Collector", goals(relics=1), fame=5),
            stage("도굴꾼 소리를 듣는 자", "Delver", goals(relics=2, delves=1), fame=10, silver=50),
            stage("보물 사냥꾼", "Treasure Hunter", goals(relics=4, delves=3, landmarks=1), fame=25, prestige=15),
            stage("보물을 모으는 자", "Keeper of Treasures", goals(relics=7, delves=5, landmarks=2), fame=50, prestige=40, calm=30, raise_=("wisdom", 2)),
        ],
        "epilogue": t("{who}의 보물 창고는 훗날 사람들이 줄을 서서 구경하는 곳이 되었다. 보물마다 붙은 쪽지에는 {who:이} 그것을 얻던 날의 이야기가 적혀 있었다.",
                      "{who}'s treasure hall later became a place people queued to see. A note beside every piece told the story of the day {who} won it."),
    },
    {
        "key": "sage_king",
        "names": t("성군", "The Sage King"),
        "summary": t("교리를 익히고 나라를 고요히 다스려 백성이 군주의 이름을 칭송하게 한다.",
                     "Learn the doctrines and rule in calm until the people praise their ruler's name."),
        "oath": t("{who:은} 칼보다 덕으로 다스리는 군주가 되겠다고 했다.", "{who} means to rule by virtue rather than by the sword."),
        "for": "ruler", "weight": 4, "ability": "governance", "aims": [], "war": -1,
        "leans": {"compassion": 2, "honor": 2, "temperance": 1},
        "stages": [
            stage("어진 군주", "Kindly Ruler", goals(doctrines=4, order=50), fame=8, authority=10),
            stage("현군", "Wise Ruler", goals(doctrines=8, order=55), fame=15, prestige=20, authority=15),
            stage("명군", "Renowned Ruler", goals(doctrines=12, order=62), fame=30, prestige=40, authority=20),
            stage("성군", "The Sage King", goals(doctrines=16, order=70), fame=60, prestige=80, calm=40, authority=30, raise_=("governance", 3)),
        ],
        "epilogue": t("{who}의 치세는 훗날 '그때가 좋았다'는 말과 함께 불렸다. 사관은 그 시절 옥이 비어 거미가 줄을 쳤다고 적었다.",
                      "{who}'s reign was later spoken of only with the words 'those were the good years.' The chroniclers wrote that the prisons stood so empty that spiders wove across the cells."),
    },
    {
        "key": "bringer_of_peace",
        "names": t("평화를 가져온 군주", "Bringer of Peace"),
        "summary": t("전쟁 없이 긴 세월을 지키고, 동맹을 맺어 나라를 지킨다. 싸우지 않고 이기는 길이다.",
                     "Keep long years without war and guard the realm with alliances. The way of winning without fighting."),
        "oath": t("{who:은} 자기 대에는 칼을 칼집에 넣어 두겠다고 했다.", "{who} has declared that in their reign the swords will stay sheathed."),
        "for": "ruler", "weight": 3, "ability": "charm", "aims": [], "war": -2,
        "leans": {"compassion": 3, "temperance": 1, "courage": -1},
        "stages": [
            stage("칼을 거둔 군주", "Ruler at Rest", goals(peace=120), fame=5, calm=15, authority=5),
            stage("화친의 군주", "Ruler of Accord", goals(peace=360, allies=1), fame=12, prestige=20, authority=10),
            stage("평화의 수호자", "Keeper of the Peace", goals(peace=720, allies=2, order=55), fame=25, prestige=40, authority=20),
            stage("평화를 가져온 군주", "Bringer of Peace", goals(peace=1440, allies=2, order=60), fame=50, prestige=80, calm=60, authority=30, raise_=("charm", 3)),
        ],
        "epilogue": t("{who}의 치세에 태어난 아이들은 전쟁을 노래로만 알았다. 성벽의 망루에는 병사 대신 제비가 둥지를 틀었다.",
                      "Children born in {who}'s reign knew war only from songs. Swallows, not sentries, nested in the watchtowers."),
    },
    {
        "key": "golden_age",
        "names": t("태평성대를 연 군주", "Maker of a Golden Age"),
        "summary": t("고을을 일으키고 길과 장을 넓혀 나라를 살찌운다. 백성이 배부르면 나라가 선다.",
                     "Build up the towns, widen roads and markets and make the realm rich. A fed people makes a strong realm."),
        "oath": t("{who:은} 온 나라를 배부르게 하겠다고 약속했다.", "{who} has promised a realm where no one goes hungry."),
        "for": "ruler", "weight": 4, "ability": "governance", "aims": [], "war": -1,
        "leans": {"ambition": 1, "temperance": 1, "curiosity": 1, "compassion": 1},
        "stages": [
            stage("살림꾼 군주", "Thrifty Ruler", goals(prosperity=20, order=45), fame=6, authority=5),
            stage("부국의 군주", "Ruler of Plenty", goals(prosperity=35, order=50), fame=12, prestige=20, authority=10),
            stage("번영의 군주", "Ruler of Prosperity", goals(prosperity=55, order=55, treasury=1500), fame=25, prestige=40, authority=20),
            stage("태평성대를 연 군주", "Maker of a Golden Age", goals(prosperity=80, order=60, treasury=3000), fame=50, prestige=80, calm=40, authority=30, raise_=("governance", 3)),
        ],
        "epilogue": t("{who}의 시대에 쌓은 창고는 세 번의 흉년을 견뎠다. 장터마다 풍년가가 울렸고 사람들은 그 노래에 {who}의 이름을 넣어 불렀다.",
                      "The granaries filled in {who}'s day lasted through three lean years. Harvest songs rang in every market, and people sang {who}'s name in them."),
    },
    {
        "key": "hegemon",
        "names": t("천하를 아우른 패자", "Hegemon of the Realms"),
        "summary": t("싸워 이기고 땅을 넓혀 천하를 한 깃발 아래 모은다. 여러 길 가운데 가장 피가 많이 흐르는 길이다.",
                     "Win battles, widen your lands and bring the world under one banner. Of all the roads, the bloodiest."),
        "oath": t("{who:은} 천하를 한 깃발 아래 두겠다고 선언했다.", "{who} has declared they will bring the world under one banner."),
        "for": "ruler", "weight": 3, "ability": "command", "aims": [], "war": 1,
        "leans": {"ambition": 3, "courage": 2, "compassion": -1},
        "stages": [
            stage("야심가", "Ambitious Lord", goals(regions=6, battles=1), fame=8, authority=10),
            stage("정복자", "Conqueror", goals(regions=10, battles=3), fame=15, prestige=20, authority=15),
            stage("대왕", "Great King", goals(regions=16, battles=6), fame=30, prestige=40, authority=20),
            stage("천하를 아우른 패자", "Hegemon of the Realms", goals(regions=24, battles=10), fame=60, prestige=80, calm=30, authority=30, raise_=("command", 3)),
        ],
        "epilogue": t("{who}의 깃발 아래 여러 나라의 말이 한 조정에서 오갔다. 무너뜨린 성의 수보다 세운 길의 수가 더 많았다고, 그 편에 선 사관은 적었다.",
                      "Under {who}'s banner the tongues of many realms were heard at one court. The chroniclers on their side wrote that more roads were built than walls broken."),
    },
    {
        "key": "power_behind_the_throne",
        "names": t("막후의 실력자", "The Hand Behind the Throne"),
        "summary": t("조정에서 품계를 올리고 남몰래 일을 꾸며 군주보다 힘이 센 사람이 된다.",
                     "Climb the court's ranks and work quietly in the shadows until you hold more power than the ruler."),
        "oath": t("{who:은} 아무도 모르게 조정을 움직이는 사람이 되기로 했다.", "{who} has decided to become the one who quietly moves the court."),
        "for": "subject", "weight": 2, "ability": "charm", "aims": ["service"], "war": 0,
        "leans": {"ambition": 3, "sociability": 1, "honor": -2},
        "stages": [
            stage("조정의 신참", "Court Newcomer", goals(rank=1), fame=4),
            stage("측근", "Confidant", goals(rank=2, schemes=1), fame=8, silver=60),
            stage("권신", "Power at Court", goals(rank=4, schemes=2), fame=15, prestige=20, silver=120),
            stage("막후의 실력자", "The Hand Behind the Throne", goals(rank=5, schemes=4), fame=30, prestige=40, calm=30, raise_=("charm", 3)),
        ],
        "epilogue": t("사람들은 군주의 이름은 잊어도 {who}의 이름은 기억했다. 그 시절의 칙령에는 하나같이 {who}의 필체가 숨어 있었다고 한다.",
                      "People forgot the ruler's name but remembered {who}'s. Every decree of that age, they say, hid {who}'s handwriting somewhere in it."),
    },
    {
        "key": "friend_to_all",
        "names": t("천하의 벗", "Friend to All Under Heaven"),
        "summary": t("의형제를 맺고 제자를 두며 어디를 가도 반겨 주는 사람이 있게 한다.",
                     "Swear brotherhood, take students and make sure someone welcomes you wherever you go."),
        "oath": t("{who:은} 천하에 벗을 두겠다며 술잔을 들었다.", "{who} has raised a cup to having friends in every land."),
        "for": "anyone", "weight": 3, "ability": "charm", "aims": ["wander", "service"], "war": -1,
        "leans": {"sociability": 3, "compassion": 1, "honor": 1},
        "stages": [
            stage("술친구가 많은 사람", "Good Company", goals(sworn=1), fame=5, calm=15),
            stage("의리 있는 사람", "True Friend", goals(sworn=2, fame=40), fame=10, calm=10),
            stage("강호의 어른", "Elder of the Roads", goals(sworn=3, disciples=1, fame=100), fame=20, prestige=20, calm=20),
            stage("천하의 벗", "Friend to All Under Heaven", goals(sworn=4, disciples=2, fame=200), fame=40, prestige=40, calm=60, raise_=("charm", 3)),
        ],
        "epilogue": t("{who:이} 세상을 떠나던 날, 길이 막힐 만큼 조문객이 몰렸다. 서로 모르는 사람들이 술잔을 나누며 저마다 {who:와} 나눈 이야기를 꺼냈다.",
                      "On the day {who} died, mourners crowded the roads. Strangers shared cups and each told their own story of {who}."),
    },
    {
        "key": "name_for_the_ages",
        "names": t("천추에 남을 이름", "A Name for a Thousand Autumns"),
        "summary": t("무엇을 하든 크게 해서 이름을 떨친다. 이름이 높을수록 이야기가 멀리 간다.",
                     "Whatever you do, do it grandly and make your name ring out. The higher the name, the further the story travels."),
        "oath": t("{who:은} 천 년 뒤에도 불릴 이름을 남기겠다고 했다.", "{who} intends to leave a name that will still be spoken in a thousand years."),
        "for": "anyone", "weight": 3, "ability": "valour", "aims": ["glory", "service"], "war": 0,
        "leans": {"ambition": 2, "courage": 1, "honor": 1},
        "stages": [
            stage("이름이 오르내리는 사람", "Talked About", goals(fame=40), calm=10),
            stage("이름난 사람", "Respected Name", goals(fame=100), prestige=15),
            stage("명성 높은 사람", "Renowned", goals(fame=200), prestige=30),
            stage("천추에 남을 이름", "A Name for a Thousand Autumns", goals(fame=400, prestige=200), prestige=80, calm=40, raise_=("charm", 2)),
        ],
        "epilogue": t("천 년이 지나 왕조가 몇 번 바뀌어도 사람들은 여전히 {who}의 이름으로 맹세하고, {who}의 이름으로 아이를 불렀다.",
                      "A thousand years and several dynasties later, people still swore oaths by {who}'s name and named their children after them."),
    },
]


def write(content, pack):
    out = os.path.join(content, pack, "aspirations")
    os.makedirs(out, exist_ok=True)
    for old in glob.glob(os.path.join(out, "*.json")):
        os.remove(old)
    for a in ASPIRATIONS:
        for s in a["stages"]:
            for g in s["goals"]:
                assert g["measure"] in GAUGES + TALLIES, g
                if g["measure"] in RULER_ONLY:
                    assert a["for"] == "ruler", (a["key"], g)
        data = {
            "id": f"{pack}:aspiration/{a['key']}",
            "names": a["names"],
            "summary": a["summary"],
            "oath": a["oath"],
            "for": a["for"],
            "weight": a["weight"],
            "ability": a["ability"],
            "aims": a["aims"],
            "war": a["war"],
            "leans": [{"facet": k, "weight": v} for k, v in a["leans"].items()],
            "stages": a["stages"],
            "epilogue": a["epilogue"],
        }
        with open(os.path.join(out, a["key"] + ".json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")


def text_schema():
    return {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
            "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}


def write_schema(content):
    stage_schema = {
        "type": "object", "required": ["title", "goals"], "additionalProperties": False,
        "properties": {
            "title": text_schema(),
            "goals": {"type": "array", "minItems": 1, "maxItems": 4, "items": {
                "type": "object", "required": ["measure", "amount"], "additionalProperties": False,
                "properties": {
                    "measure": {"enum": GAUGES + TALLIES},
                    "ability": {"enum": ABILITIES},
                    "amount": {"type": "integer", "minimum": 1},
                }}},
            **{k: {"type": "integer"} for k in ("fame", "prestige", "silver", "piety", "calm", "authority")},
            "raise": {"type": "object", "required": ["ability", "amount"], "additionalProperties": False,
                      "properties": {"ability": {"enum": ABILITIES}, "amount": {"type": "integer", "minimum": 1, "maximum": 5}}},
        },
    }
    schema = {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "Hanul life's work",
        "description": "A lifelong goal in four stages (숙원): what each stage asks for, what it gives and the epilogue told when it is fulfilled. Generated by tools/aspirations/content.py.",
        "type": "object",
        "required": ["id", "names", "summary", "oath", "for", "stages", "epilogue"],
        "additionalProperties": False,
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:aspiration/[a-z][a-z0-9_-]*$"},
            "names": text_schema(),
            "summary": text_schema(),
            "oath": text_schema(),
            "epilogue": text_schema(),
            "for": {"enum": ["anyone", "ruler", "subject"]},
            "weight": {"type": "integer", "minimum": 0},
            "ability": {"enum": ABILITIES},
            "aims": {"type": "array", "items": {"enum": AIMS}},
            "war": {"type": "integer", "minimum": -2, "maximum": 2},
            "leans": {"type": "array", "items": {
                "type": "object", "required": ["facet", "weight"], "additionalProperties": False,
                "properties": {"facet": {"enum": FACETS}, "weight": {"type": "integer"}}}},
            "stages": {"type": "array", "minItems": 1, "maxItems": 6, "items": stage_schema},
        },
    }
    with open(os.path.join(content, "schema", "aspiration.schema.json"), "w", encoding="utf-8") as fh:
        json.dump(schema, fh, ensure_ascii=False, indent=2)
        fh.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    parser.add_argument("--pack", default="core")
    args = parser.parse_args()
    write(args.content, args.pack)
    write_schema(args.content)
    print(f"aspirations: {len(ASPIRATIONS)} life's works")


if __name__ == "__main__":
    main()
