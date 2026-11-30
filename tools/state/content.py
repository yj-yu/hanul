#!/usr/bin/env python3
"""Generate the court's state content (조정·국법·신분): council seats and their duties, law groups and laws, the
estates of the realm (blocs) and the affairs those blocs bring before a court; also patches the realm schemas so the
new modifier stats and the bloc fields of affairs validate.

    python3 tools/state/content.py --content content

Edit this file, not the JSON it writes. Every number is an integer; modifier stats are the snake_case names of
RealmStat in sim/Hanul.Sim/Content/RealmContent.cs.
"""

import argparse
import json
import os

NS = "core"

# New realm stats this layer brings (appended to every realm modifier enum).
NEW_STATS = ["authority", "council", "reform", "foreign_order", "sprawl", "commerce", "hoarding", "conversion", "piety", "tolerance", "acceptance"]
REALM_SCHEMAS = ["affair", "building", "doctrine", "edict", "focus", "seat", "law", "bloc"]
TRAITS = ["brave", "cautious", "loyal", "ambitious", "greedy", "scholarly", "charming", "cruel", "pious", "wanderer", "stubborn", "kind"]


def m(stat, value, **extra):
    d = {"stat": stat, "value": value}
    d.update(extra)
    return d


def t(ko, en):
    return {"ko": ko, "en": en}


# ---------------------------------------------------------------- council seats
# Effects are worth their full value with a minister of 50 in the seat's ability, twice that at 100.
SEATS = [
    ("chancellor", 1, t("재상", "Chancellor"), t("조정을 이끌고 왕의 뜻을 신하들에게 세운다.", "Leads the council and makes the crown's will stand among the courtiers."), "charm", [
        ("discipline", t("조정 기강", "Court discipline"), t("신하들의 기강을 잡아 왕권을 세운다.", "Holds the court to account and builds the crown's authority."), [m("authority", 1), m("order", 1)]),
        ("talent", t("인재 천거", "Seek out talent"), t("쓸 만한 사람을 찾아 다른 대신들의 일을 돕는다.", "Finds able hands to help the other ministers' work."), [m("council", 15)]),
        ("calm", t("민심 수습", "Calm the realm"), t("고을마다 사람을 보내 원성을 듣는다.", "Sends envoys to every town to hear its grievances."), [m("order", 3)]),
    ]),
    ("treasurer", 2, t("탁지대신", "Treasurer"), t("나라의 곳간과 세금을 맡는다.", "Keeps the realm's treasury and its taxes."), "governance", [
        ("revenue", t("세수 감독", "Oversee revenue"), t("새는 세금을 막고 장부를 바로잡는다.", "Stops leaking dues and sets the ledgers right."), [m("income", 8)]),
        ("thrift", t("국고 절약", "Thrift"), t("공사와 궁의 씀씀이를 깎는다.", "Cuts what works and the palace spend."), [m("build_cost", 8), m("silver", 2)]),
        ("granary", t("곡창 관리", "Granaries"), t("흉년을 대비해 곡식을 쌓는다.", "Lays grain by against lean years."), [m("food", 12), m("order", 1)]),
    ]),
    ("marshal", 3, t("병마대신", "Marshal"), t("군적과 군사, 변경의 방비를 맡는다.", "Keeps the muster rolls, the soldiers and the frontier."), "command", [
        ("levy", t("군적 정비", "Muster rolls"), t("빠진 장정을 군적에 올린다.", "Puts the missing able-bodied on the rolls."), [m("recruits", 12)]),
        ("drill", t("군사 조련", "Drill"), t("쉬는 군사를 조련하고 사기를 북돋운다.", "Drills resting soldiers and lifts their spirits."), [m("rest", 2)]),
        ("frontier", t("변경 축성", "Frontier works"), t("성을 고치고 봉수를 늘린다.", "Mends walls and adds beacon towers."), [m("walls", 1)]),
    ]),
    ("scholar", 4, t("대학사", "Grand Scholar"), t("학문과 제도를 연구하고 왕에게 경전을 강론한다.", "Studies learning and institutions and lectures the crown on the classics."), "wisdom", [
        ("study", t("경전 강론", "Lectures"), t("학자들을 모아 교리를 연구한다.", "Gathers scholars to study doctrine."), [m("learning", 2)]),
        ("institutions", t("제도 연구", "Study institutions"), t("새 법의 허점을 미리 살펴 개혁을 앞당긴다.", "Finds the flaws of new laws early and speeds reform."), [m("reform", 25)]),
        ("schools", t("향교 진흥", "Village schools"), t("고을마다 글방을 열어 풍속을 바로잡는다.", "Opens schools in every town and mends its ways."), [m("growth", 1), m("order", 1)]),
    ]),
    ("watch", 5, t("금오대장", "Captain of the Watch"), t("도적과 반란을 다스리고 법을 집행한다.", "Puts down brigands and rebels and enforces the law."), "valour", [
        ("patrol", t("순라 강화", "Patrols"), t("밤길을 지키고 도적을 잡는다.", "Guards the night roads and catches thieves."), [m("order", 3)]),
        ("pacify", t("이속 회유", "Win the newcomers"), t("다른 풍속의 고을을 달래고 지킨다.", "Soothes and guards towns of other customs."), [m("foreign_order", 6)]),
        ("graft", t("탐관 적발", "Root out graft"), t("뇌물을 받은 관리를 잡아들인다.", "Arrests officials who take bribes."), [m("income", 4), m("authority", 1)]),
    ]),
    ("works", 6, t("공조대신", "Minister of Works"), t("성과 길, 둑과 관청 짓는 일을 맡는다.", "Builds walls and roads, dykes and halls."), "governance", [
        ("build", t("토목 감독", "Oversee building"), t("장인과 인부를 부려 공사비를 깎는다.", "Drives craftsmen and labourers to cut building costs."), [m("build_cost", 12)]),
        ("irrigate", t("수리 개간", "Irrigation"), t("둑을 쌓고 새 땅을 일군다.", "Raises dykes and breaks new ground."), [m("growth", 1), m("food", 8)]),
        ("roads", t("역로 정비", "Post roads"), t("길을 닦아 상인과 관리가 오가게 한다.", "Mends roads so merchants and officials travel."), [m("income", 4), m("order", 1)]),
    ]),
    ("chaplain", 7, t("대제관", "Keeper of Rites"), t("나라의 제사와 사원을 맡고 왕의 믿음을 지킨다.", "Keeps the realm's rites and temples, and the crown's conscience."), "wisdom", [
        ("proselytize", t("포교", "Spread the faith"), t("믿음이 다른 고을에 사제를 보내 하나씩 돌려세운다.", "Sends priests into towns of other faiths and wins them over, one at a time."), [m("conversion", 10)]),
        ("rites", t("제례 봉행", "Keep the rites"), t("철마다 제사를 올려 왕의 신앙심을 쌓는다.", "Holds the rites of every season and builds up the crown's piety."), [m("piety", 2), m("order", 1)]),
        ("forbearance", t("화해의 설법", "Preach forbearance"), t("다른 믿음을 가진 백성과 사제를 달랜다.", "Calms the townsfolk and priests of other faiths."), [m("tolerance", 25)]),
    ]),
]

# How each estate reads the markets: "bread" is approval per ten points the realm's cheapest grain stands over a fair
# price (the landed houses like it dear, the poor and the soldiers hate it), "debt" approval per hundred silver the
# crown owes the merchant houses.
BLOC_MARKET = {"nobles": (1, 0), "literati": (0, 0), "merchants": (0, -3), "commoners": (-2, 0), "soldiers": (-1, 0), "clergy": (0, 0)}

# ---------------------------------------------------------------- estates of the realm
BLOCS = [
    ("nobles", 1, t("문벌", "Great houses"), t("땅과 벼슬을 대물림하는 오랜 가문들.", "Old houses that hand down land and office."),
     ["ambitious", "greedy", "stubborn"], 50, {"taxLow": 4, "taxHigh": -4, "war": 0},
     [m("recruits", 10), m("authority", 1)], [m("authority", -1), m("order", -3)]),
    ("literati", 2, t("사림", "Scholars"), t("서원과 향교의 선비들. 글과 예법으로 나라를 바로잡으려 한다.", "The learned of the academies, who would set the realm right by letters and rites."),
     ["scholarly"], 50, {"taxLow": 2, "taxHigh": -2, "war": -4},
     [m("learning", 2), m("order", 1)], [m("learning", -2), m("order", -2)]),
    ("merchants", 3, t("상단", "Merchants and guilds"), t("시전과 조합, 먼 길 오가는 상단.", "Market stalls, guilds and the long-road caravans."),
     ["greedy", "charming", "wanderer"], 50, {"taxLow": 6, "taxHigh": -8, "war": -6},
     [m("income", 8)], [m("income", -8)]),
    ("commoners", 4, t("백성", "Commoners"), t("밭 갈고 세 내는 고을의 사람들.", "The townsfolk who till the fields and pay the dues."),
     ["kind", "loyal"], 50, {"taxLow": 12, "taxHigh": -14, "war": -8},
     [m("growth", 1), m("order", 3)], [m("order", -6), m("recruits", -10)]),
    ("soldiers", 5, t("군문", "Military houses"), t("대대로 칼을 잡아 온 무반 가문과 장수들.", "Generals and houses who have borne arms for generations."),
     ["brave", "cruel"], 50, {"taxLow": 0, "taxHigh": 0, "war": 6},
     [m("rest", 1), m("recruits", 8)], [m("rest", -1), m("order", -2)]),
    ("clergy", 6, t("승단", "Clergy"), t("사원과 성소를 지키는 사제와 승려들. 왕의 믿음을 늘 지켜본다.", "Priests and monks of the temples and shrines, who watch the crown's faith closely."),
     ["pious"], 50, {"taxLow": 2, "taxHigh": -4, "war": 0},
     [m("piety", 2), m("order", 1), m("conversion", 4)], [m("piety", -2), m("order", -3), m("conversion", -6)]),
]

# How far the ruler's standing moves each estate: approval per level of piety and of renown above the first.
BLOC_STANDING = {"nobles": (0, 3), "literati": (1, 1), "merchants": (0, 1), "commoners": (1, 0), "soldiers": (0, 3), "clergy": (4, 0)}
# What each estate likes in a ruler's nature (CK3's "personality opinion"): approval moves by weight per 50 points of
# the ruler's facet, so a new ruler of another temper shifts the court's politics by up to ten points either way.
BLOC_FACETS = {
    "nobles": {"honor": 3, "temperance": 2, "ambition": -2},
    "literati": {"curiosity": 3, "piety": 2, "temperance": 1},
    "merchants": {"sociability": 3, "ambition": 2, "piety": -1},
    "commoners": {"compassion": 4, "temperance": 1, "ambition": -1},
    "soldiers": {"courage": 4, "ambition": 1, "compassion": -1},
    "clergy": {"piety": 2, "temperance": 1, "ambition": -1},
}

# ---------------------------------------------------------------- law groups and their ladders
# Each group is a ladder; a court moves one rung at a time. Rungs: (name, level, ko/en, description, cost (authority),
# days, effects, bloc approvals, favoured traits, opposed traits, doctrine, default, start cultures).
GROUPS = [
    ("land", 1, t("토지 제도", "Land tenure"), t("땅을 누가 갖고 누가 세를 내는가.", "Who holds the land and who pays for it."), [
        ("private_estates", t("사전 허용", "Private estates"), t("귀족이 땅을 사고팔고 장원을 넓힌다.", "Nobles buy and sell land and widen their estates."), 80, 30,
         [m("income", -5), m("growth", 1)], {"nobles": 15, "commoners": -10}, ["greedy", "ambitious"], ["kind"], None, False, ["eldmark"]),
        ("office_fields", t("직전제", "Office fields"), t("벼슬에 따라 거둘 땅을 나눠 준다.", "Land to tax is handed out by office."), 80, 30,
         [], {}, [], [], None, True, []),
        ("equal_fields", t("균전제", "Equal fields"), t("백성마다 같은 몫의 밭을 나눠 준다.", "Every household is given an equal share of fields."), 120, 45,
         [m("growth", 1), m("recruits", 8), m("order", 2)], {"nobles": -12, "commoners": 14}, ["kind", "scholarly"], ["greedy"], "land_reform", False, []),
        ("crown_lands", t("공전 환수", "Crown reclaims the land"), t("모든 땅을 왕실로 거두고 세를 직접 받는다.", "All land returns to the crown, which takes the dues itself."), 160, 60,
         [m("income", 12), m("order", -3)], {"nobles": -22, "commoners": 4}, ["ambitious"], ["greedy", "stubborn"], "centralisation", False, []),
    ]),
    ("service", 2, t("군역", "Military service"), t("누가 언제 칼을 드는가.", "Who takes up arms, and when."), [
        ("clan_muster", t("부족 소집", "Clan muster"), t("씨족마다 장정을 내어 말을 달린다.", "Every clan sends its riders when called."), 80, 30,
         [m("recruits", 22), m("growth", -1)], {"soldiers": 6, "commoners": -8}, ["brave"], ["kind"], None, False, ["jargai", "hornwind", "barga_clans"]),
        ("duty_levy", t("번상 징병", "Duty levy"), t("장정이 돌아가며 군역을 진다.", "Able-bodied men serve their turns."), 80, 30,
         [], {}, [], [], None, True, []),
        ("soldier_farmers", t("둔전병", "Soldier-farmers"), t("군사가 변경의 밭을 갈며 스스로 먹는다.", "Soldiers till frontier fields and feed themselves."), 100, 40,
         [m("food", 12), m("recruits", -8), m("growth", 1)], {"commoners": 6, "soldiers": -4}, ["cautious"], ["brave"], None, False, ["hanmoe"]),
        ("standing_army", t("상비군", "Standing army"), t("녹을 받는 군사를 늘 둔다.", "Paid soldiers are kept under arms year round."), 140, 50,
         [m("rest", 2), m("recruits", 14), m("silver", -6)], {"soldiers": 16, "commoners": 4, "merchants": -4}, ["brave", "cruel"], ["greedy"], "conscription", False, []),
    ]),
    ("selection", 3, t("인재 등용", "Selection of officials"), t("벼슬을 어떻게 나눠 주는가.", "How offices are given out."), [
        ("hereditary", t("음서", "Hereditary office"), t("이름난 가문의 자손이 벼슬을 잇는다.", "Sons and daughters of great houses inherit office."), 80, 30,
         [m("council", -10)], {"nobles": 12, "literati": -6}, ["ambitious"], ["scholarly"], None, False, ["eldmark", "garam_thrones"]),
        ("recommendation", t("천거", "Recommendation"), t("대신이 쓸 만한 사람을 천거한다.", "Ministers recommend those fit to serve."), 80, 30,
         [], {}, [], [], None, True, []),
        ("examinations", t("과거", "Examinations"), t("시험으로 관리를 뽑는다.", "Officials are chosen by examination."), 130, 50,
         [m("council", 20), m("learning", 1)], {"nobles": -10, "literati": 14}, ["scholarly"], ["ambitious", "stubborn"], "state_schools", False, ["cheonwon"]),
        ("merit", t("능력 본위", "Merit alone"), t("출신을 묻지 않고 공과 재주로 쓴다.", "Birth counts for nothing; deeds and skill for all."), 170, 60,
         [m("council", 30), m("authority", 1)], {"nobles": -18, "literati": 4, "commoners": 6, "soldiers": 4}, ["brave", "wanderer"], ["stubborn", "greedy"], "bureaucracy", False, []),
    ]),
    ("trade", 4, t("상업", "Trade"), t("장사를 얼마나 풀어 주는가.", "How free trade may run."), [
        ("restrain_trade", t("억상", "Restrain trade"), t("상인을 낮추고 농사를 높인다.", "Merchants are held low and farming high."), 80, 30,
         [m("income", -8), m("order", 2), m("commerce", -30), m("hoarding", -60)], {"merchants": -16, "commoners": 4, "nobles": 4}, ["pious", "stubborn"], ["greedy"], None, False, []),
        ("licensed_trade", t("관허 상업", "Licensed trade"), t("관이 허가한 시전만 장사한다.", "Only licensed stalls may trade."), 80, 30,
         [], {}, [], [], None, True, []),
        ("chartered_markets", t("시전 특권", "Chartered markets"), t("큰 시전에 독점의 특권을 준다.", "The great stalls are granted monopolies."), 110, 40,
         [m("income", 8), m("commerce", 10), m("hoarding", 30)], {"merchants": 10, "commoners": -4}, ["greedy"], ["kind"], None, False, ["karamsar", "yeoubi_markets"]),
        ("free_trade", t("자유 교역", "Free trade"), t("누구나 사고팔고 관문을 연다.", "Anyone may buy and sell, and the tollgates open."), 150, 50,
         [m("income", 15), m("order", -2), m("commerce", 40), m("hoarding", 20)], {"merchants": 20, "nobles": -6, "commoners": -4}, ["charming", "wanderer"], ["pious", "stubborn"], "commerce", False, ["black_sails"]),
    ]),
    ("penal", 5, t("형률", "Penal law"), t("죄를 얼마나 무겁게 다스리는가.", "How heavily crimes are punished."), [
        ("lenient", t("관형", "Lenient law"), t("가벼운 죄는 용서하고 매를 아낀다.", "Small crimes are forgiven and the rod is spared."), 80, 30,
         [m("order", -3), m("growth", 1)], {"commoners": 8, "literati": 4}, ["kind", "pious"], ["cruel"], None, False, []),
        ("codified", t("율령", "Codified law"), t("법전에 적힌 대로 다스린다.", "Crimes are judged by the written code."), 80, 30,
         [], {}, [], [], None, True, []),
        ("harsh", t("엄형", "Harsh law"), t("작은 죄에도 큰 벌을 내린다.", "Even small crimes are punished hard."), 110, 40,
         [m("order", 5), m("foreign_order", 3)], {"commoners": -10, "literati": -4, "soldiers": 4}, ["cruel", "stubborn"], ["kind"], "codified_law", False, []),
        ("collective", t("연좌제", "Collective punishment"), t("한 사람의 죄를 집안과 이웃이 함께 진다.", "Family and neighbours share one man's guilt."), 150, 50,
         [m("order", 8), m("growth", -1)], {"commoners": -18, "nobles": -8, "literati": -8}, ["cruel"], ["kind", "pious", "scholarly"], "codified_law", False, []),
    ]),
    ("faith", 6, t("신앙", "Faith and rites"), t("나라가 어떤 믿음과 예를 받드는가.", "Which beliefs and rites the realm upholds."), [
        ("state_faith", t("국교 독존", "One state faith"), t("나라의 믿음 하나만 받든다.", "Only the realm's own faith is honoured."), 100, 40,
         [m("order", 2), m("conversion", 6), m("tolerance", -30)], {"clergy": 16, "literati": 4, "merchants": -4}, ["pious", "stubborn"], ["wanderer", "charming"], None, False, ["mahadipa"]),
        ("honoured_rites", t("예속 존중", "Honoured rites"), t("옛 예법을 지키되 다른 믿음을 막지 않는다.", "Old rites are kept and other faiths are not barred."), 80, 30,
         [m("tolerance", 10)], {}, [], [], None, True, []),
        ("many_faiths", t("만교 공존", "Many faiths abide"), t("모든 믿음이 나란히 사원을 연다.", "Every faith may open its temples side by side."), 120, 45,
         [m("tolerance", 50), m("conversion", -4)], {"clergy": -12, "merchants": 6, "commoners": 2}, ["charming", "wanderer", "kind"], ["pious"], "natural_philosophy", False, ["misttower"]),
    ]),
    ("crown", 7, t("왕권", "Crown and lords"), t("왕과 제후가 힘을 어떻게 나누는가.", "How power is shared between the crown and its lords."), [
        ("league_of_lords", t("제후 연합", "League of lords"), t("제후들이 제 땅을 다스리고 왕은 맹주일 뿐이다.", "Lords rule their own land; the crown only leads them."), 90, 40,
         [m("sprawl", 5), m("authority", -1)], {"nobles": 16, "soldiers": 4}, ["ambitious", "stubborn"], ["loyal"], None, False, ["barga_clans", "solbaram_greatwood"]),
        ("feudal_bonds", t("봉건", "Feudal bonds"), t("제후가 충성을 맹세하고 땅을 받는다.", "Lords swear fealty and are granted land."), 80, 30,
         [m("sprawl", 2)], {"nobles": 4}, [], [], None, True, []),
        ("centralised", t("중앙 집권", "Centralised crown"), t("수령을 왕이 직접 보내 다스린다.", "The crown sends its own magistrates to rule."), 140, 50,
         [m("authority", 1), m("edict_slots", 1)], {"nobles": -12}, ["loyal", "ambitious"], ["stubborn"], "centralisation", False, ["cheonwon"]),
        ("absolute_crown", t("전제 왕권", "Absolute crown"), t("왕의 말이 곧 법이다.", "The crown's word is law."), 200, 60,
         [m("authority", 2), m("edict_slots", 1), m("sprawl", -2)], {"nobles": -24, "soldiers": 6, "literati": -6}, ["loyal", "cruel"], ["stubborn", "ambitious"], "bureaucracy", False, []),
    ]),
]

# ---------------------------------------------------------------- affairs the estates bring
# (name, bloc, below/above, threshold, chance, ko/en name, ko/en description, options[(ko,en,effect,ai)])
BLOC_AFFAIRS = [
    ("nobles_petition", "nobles", "below", 30, 8, t("문벌의 탄원", "The great houses petition"),
     t("오랜 가문의 어른들이 궁에 모여 빼앗긴 특권을 돌려 달라 한다.", "Elders of the old houses gather at the palace to ask back the privileges they lost."), [
        (t("물리친다", "Turn them away"), {"blocs": [{"bloc": "nobles", "value": -8}], "authority": 10}, 0),
        (t("관직을 나눠 준다", "Hand out offices"), {"blocs": [{"bloc": "nobles", "value": 14}], "authority": -25}, 2),
        (t("은으로 달랜다", "Soothe them with silver"), {"silver": -120, "blocs": [{"bloc": "nobles", "value": 10}]}, 1),
    ]),
    ("nobles_gift", "nobles", "above", 70, 6, t("문벌의 헌납", "Gift of the great houses"),
     t("흡족한 가문들이 왕실에 재물을 바친다.", "Contented houses offer the crown their wealth."), [
        (t("받는다", "Accept"), {"silver": 150, "blocs": [{"bloc": "nobles", "value": -4}]}, 2),
        (t("사양하고 덕을 보인다", "Decline graciously"), {"authority": 15, "prestige": 3}, 1),
    ]),
    ("literati_memorial", "literati", "below", 30, 8, t("사림의 상소", "Memorial of the literati"),
     t("선비들이 도끼를 메고 궐문 앞에 엎드려 상소를 올린다.", "Scholars kneel at the palace gate with axes on their backs, presenting a memorial."), [
        (t("상소를 물리친다", "Reject the memorial"), {"blocs": [{"bloc": "literati", "value": -10}], "authority": 8, "learning": -20}, 0),
        (t("경연을 열어 듣는다", "Hold a royal lecture"), {"blocs": [{"bloc": "literati", "value": 12}], "authority": -15, "learning": 30}, 2),
        (t("서원에 땅을 내린다", "Grant the academies land"), {"silver": -80, "blocs": [{"bloc": "literati", "value": 16}, {"bloc": "nobles", "value": -4}]}, 1),
    ]),
    ("merchant_charter", "merchants", "below", 30, 8, t("상단의 요구", "Demands of the merchants"),
     t("상인들이 문을 닫고 시전을 비운 채 세를 낮추라 한다.", "Merchants shutter their stalls and demand lower dues."), [
        (t("시전을 억지로 연다", "Force the stalls open"), {"blocs": [{"bloc": "merchants", "value": -8}], "order": -4, "authority": 6}, 0),
        (t("세를 덜어준다", "Lighten their dues"), {"blocs": [{"bloc": "merchants", "value": 14}], "modifiers": [m("income", -10)], "days": 60}, 2),
        (t("상단 행수를 대신에 부른다", "Seat a guild master at court"), {"blocs": [{"bloc": "merchants", "value": 10}, {"bloc": "nobles", "value": -6}], "authority": -10}, 1),
    ]),
    ("merchant_loan", "merchants", "above", 70, 6, t("상단의 대출", "A merchant loan"),
     t("부유한 상단이 나라에 은을 빌려주겠다고 한다.", "A rich merchant house offers the realm a loan of silver."), [
        (t("빌린다", "Borrow"), {"silver": 300, "modifiers": [m("silver", -6)], "days": 60}, 1),
        (t("사양한다", "Decline"), {"blocs": [{"bloc": "merchants", "value": -2}]}, 0),
    ]),
    ("commoners_outcry", "commoners", "below", 30, 9, t("백성의 원성", "The commoners cry out"),
     t("고을마다 백성이 모여 관아를 에워싸고 굶주림을 호소한다.", "In every town the commoners surround the magistrates' halls and cry hunger."), [
        (t("군사로 흩는다", "Disperse them by force"), {"blocs": [{"bloc": "commoners", "value": -10}, {"bloc": "soldiers", "value": 4}], "realmOrder": -4}, 0),
        (t("곳간을 연다", "Open the granaries"), {"silver": -100, "food": -20, "blocs": [{"bloc": "commoners", "value": 16}], "realmOrder": 4}, 2),
        (t("탐관을 벌한다", "Punish greedy officials"), {"blocs": [{"bloc": "commoners", "value": 10}, {"bloc": "nobles", "value": -8}], "authority": 5}, 1),
    ]),
    ("commoners_praise", "commoners", "above", 72, 5, t("태평가", "Songs of peace"),
     t("저잣거리에서 아이들이 임금의 덕을 노래한다.", "Children in the markets sing of the crown's virtue."), [
        (t("기뻐한다", "Rejoice"), {"authority": 20, "prestige": 4}, 2),
        (t("잔치를 연다", "Hold a feast"), {"silver": -60, "blocs": [{"bloc": "commoners", "value": 6}], "realmOrder": 3}, 1),
    ]),
    ("soldiers_grumble", "soldiers", "below", 30, 8, t("군문의 불만", "The military houses grumble"),
     t("장수들이 녹봉과 공훈이 없다며 술자리에서 칼을 두드린다.", "Generals bang their swords over drink, saying they go unpaid and unrewarded."), [
        (t("엄히 꾸짖는다", "Rebuke them"), {"blocs": [{"bloc": "soldiers", "value": -8}], "authority": 8}, 0),
        (t("상을 내린다", "Hand out rewards"), {"silver": -140, "blocs": [{"bloc": "soldiers", "value": 14}]}, 2),
        (t("무과를 연다", "Hold military examinations"), {"blocs": [{"bloc": "soldiers", "value": 10}, {"bloc": "literati", "value": -4}], "recruits": 40}, 1),
    ]),
    ("crown_challenged", None, None, None, 4, t("왕권에 도전", "The crown is challenged"),
     t("한 원로 대신이 어전에서 왕의 뜻을 정면으로 거스른다.", "An elder minister openly defies the crown before the whole court."), [
        (t("귀양을 보낸다", "Send them into exile"), {"authority": 20, "blocs": [{"bloc": "nobles", "value": -8}]}, 1),
        (t("말을 듣는다", "Hear them out"), {"authority": -20, "blocs": [{"bloc": "nobles", "value": 6}, {"bloc": "literati", "value": 6}]}, 1),
    ]),
    ("clergy_sermons", "clergy", "below", 30, 8, t("승단의 설교", "Sermons against the Throne"),
     t("사원마다 사제들이 왕의 불경을 꾸짖는 설교를 한다.", "From every shrine and temple steps, the priests thunder against the crown's impiety."), [
        (t("설교를 금한다", "Silence them"), {"blocs": [{"bloc": "clergy", "value": -10}], "authority": 6, "piety": -40}, 0),
        (t("큰 제사를 올린다", "Hold a great rite"), {"silver": -120, "blocs": [{"bloc": "clergy", "value": 12}], "piety": 30}, 2),
        (t("사원에 땅을 내린다", "Endow the temples"), {"silver": -60, "blocs": [{"bloc": "clergy", "value": 16}, {"bloc": "nobles", "value": -6}]}, 1),
    ]),
    ("clergy_blessing", "clergy", "above", 70, 6, t("승단의 축복", "The Clergy's Blessing"),
     t("흡족한 사제들이 왕을 위해 기도하고 백성에게 왕의 덕을 전한다.", "Contented priests pray for the crown and preach its virtues in every market square."), [
        (t("감사히 받는다", "Accept with thanks"), {"piety": 50, "realmOrder": 3}, 2),
        (t("은으로 보답한다", "Repay them in silver"), {"silver": -80, "piety": 30, "authority": 6, "blocs": [{"bloc": "clergy", "value": 6}]}, 1),
    ]),
]


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def clear(folder, keep_prefix=None):
    if not os.path.isdir(folder):
        return
    for name in os.listdir(folder):
        if name.endswith(".json") and (keep_prefix is None or name.startswith(keep_prefix)):
            os.remove(os.path.join(folder, name))


def cid(category, name):
    return f"{NS}:{category}/{name}"


def generate(content):
    core = os.path.join(content, NS)
    for folder in ("seats", "lawgroups", "laws", "blocs"):
        clear(os.path.join(core, folder))

    for name, order, names, desc, ability, duties in SEATS:
        write(os.path.join(core, "seats", f"{name}.json"), {
            "id": cid("seat", name), "names": names, "description": desc, "order": order, "ability": ability,
            "duties": [{"key": key, "names": n, "description": d, "effects": eff} for key, n, d, eff in duties],
        })

    for name, order, names, desc, traits, base, moods, pleased, angry in BLOCS:
        write(os.path.join(core, "blocs", f"{name}.json"), {
            "id": cid("bloc", name), "names": names, "description": desc, "order": order, "base": base,
            "traits": traits, "taxLow": moods["taxLow"], "taxHigh": moods["taxHigh"], "war": moods["war"],
            "pleased": pleased, "angry": angry, "piety": BLOC_STANDING[name][0], "renown": BLOC_STANDING[name][1],
            "facets": [{"facet": k, "value": v} for k, v in BLOC_FACETS[name].items()],
            "bread": BLOC_MARKET[name][0], "debt": BLOC_MARKET[name][1],
        })

    for name, order, names, desc, laws in GROUPS:
        write(os.path.join(core, "lawgroups", f"{name}.json"), {"id": cid("lawgroup", name), "names": names, "description": desc, "order": order})
        for level, (law, lnames, ldesc, cost, days, eff, blocs, fav, opp, doctrine, default, start) in enumerate(laws):
            entry = {"id": cid("law", law), "names": lnames, "description": ldesc, "group": cid("lawgroup", name), "level": level,
                     "cost": cost, "days": days, "effects": eff,
                     "blocs": [{"bloc": cid("bloc", b), "value": v} for b, v in blocs.items()],
                     "favoured": fav, "opposed": opp}
            if doctrine:
                entry["doctrine"] = cid("doctrine", doctrine)
            if default:
                entry["default"] = True
            if start:
                entry["startCultures"] = [cid("culture", c) for c in start]
            write(os.path.join(core, "laws", f"{law}.json"), entry)

    affairs = os.path.join(core, "affairs")
    clear(affairs, keep_prefix="bloc_")
    for name, bloc, side, threshold, chance, names, desc, options in BLOC_AFFAIRS:
        trigger = {"chance": chance, "minDay": 30, "cooldown": 150}
        if bloc:
            trigger["bloc"] = cid("bloc", bloc)
            trigger["blocBelow" if side == "below" else "blocAbove"] = threshold
        opts = []
        for oname, effect, ai in options:
            e = dict(effect)
            if "blocs" in e:
                e["blocs"] = [{"bloc": cid("bloc", b["bloc"]), "value": b["value"]} for b in e["blocs"]]
            o = {"names": oname, "effect": e}
            if ai:
                o["ai"] = ai
            opts.append(o)
        write(os.path.join(affairs, f"bloc_{name}.json"), {"id": cid("affair", f"bloc_{name}"), "names": names, "description": desc, "scope": "realm", "trigger": trigger, "options": opts})


# ---------------------------------------------------------------- schemas

def localized():
    return {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
            "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}


def ref(category):
    return {"type": "string", "pattern": f"^[a-z][a-z0-9_]*:{category}/[a-z][a-z0-9_-]*$"}


def modifier_def(schema_dir):
    with open(os.path.join(schema_dir, "edict.schema.json"), encoding="utf-8") as f:
        return json.load(f)["$defs"]["modifier"]


def patch_stats(modifier):
    stats = modifier["properties"]["stat"]["enum"]
    for s in NEW_STATS:
        if s not in stats:
            stats.append(s)
    modifier["properties"]["stat"]["description"] = (
        "income/recruits/food/build_cost/council/reform are percents; authority is points a day; sprawl is regions held before sprawl"
        " costs order; foreign_order is order in regions of another culture; commerce and hoarding are percents on a region's town"
        " trade and its merchant houses' grain buying; conversion is conversion progress a day; piety is piety every ten days"
        " for the ruler; tolerance is a percent off the unrest of regions of other faiths; acceptance is percent faster cultural acceptance; the rest are flat numbers a day or levels.")


def schemas(content):
    schema_dir = os.path.join(content, "schema")
    modifier = modifier_def(schema_dir)
    patch_stats(modifier)
    mods = {"type": "array", "items": {"$ref": "#/$defs/modifier"}}
    defs = {"localized": localized(), "modifier": modifier}

    def schema(title, desc, required, props):
        return {"$schema": "https://json-schema.org/draft/2020-12/schema", "title": title, "description": desc, "type": "object",
                "required": required, "additionalProperties": False, "properties": props, "$defs": defs}

    trait_enum = {"type": "array", "items": {"enum": TRAITS}}
    write(os.path.join(schema_dir, "seat.schema.json"), schema("Hanul council seat", "A seat of a court's council (조정) with the duties its minister may take up.", ["id", "names", "ability", "duties"], {
        "id": ref("seat"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"},
        "order": {"type": "integer"}, "ability": {"enum": ["valour", "wisdom", "command", "governance", "charm"]},
        "duties": {"type": "array", "minItems": 1, "items": {"type": "object", "required": ["key", "names", "effects"], "additionalProperties": False, "properties": {
            "key": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}, "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "effects": mods}}}
    }))
    write(os.path.join(schema_dir, "lawgroup.schema.json"), schema("Hanul law group", "A ladder of laws of which a court keeps one in force.", ["id", "names"], {
        "id": ref("lawgroup"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"}}))
    write(os.path.join(schema_dir, "law.schema.json"), schema("Hanul law", "One rung of a law group's ladder: what it does, what reforming to it costs and who likes it.", ["id", "names", "group", "level", "cost", "days"], {
        "id": ref("law"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"},
        "group": ref("lawgroup"), "level": {"type": "integer", "minimum": 0}, "cost": {"type": "integer", "minimum": 0}, "days": {"type": "integer", "minimum": 1},
        "effects": mods, "doctrine": ref("doctrine"), "default": {"type": "boolean"},
        "startCultures": {"type": "array", "items": ref("culture")},
        "blocs": {"type": "array", "items": {"type": "object", "required": ["bloc", "value"], "additionalProperties": False, "properties": {"bloc": ref("bloc"), "value": {"type": "integer"}}}},
        "favoured": trait_enum, "opposed": trait_enum}))
    write(os.path.join(schema_dir, "bloc.schema.json"), schema("Hanul bloc", "An estate of the realm (신분 세력) whose approval the court's laws, taxes and council move.", ["id", "names"], {
        "id": ref("bloc"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"},
        "base": {"type": "integer", "minimum": 0, "maximum": 100}, "traits": trait_enum,
        "taxLow": {"type": "integer"}, "taxHigh": {"type": "integer"}, "war": {"type": "integer"}, "bread": {"type": "integer"}, "debt": {"type": "integer"}, "pleased": mods, "angry": mods,
        "piety": {"type": "integer", "minimum": 0, "description": "Approval per piety level of the ruler above the first."},
        "renown": {"type": "integer", "minimum": 0, "description": "Approval per renown level of the ruler above the first."},
        "facets": {"type": "array", "description": "Approval per 50 points of the ruler's facet (CK3-style personality opinion).",
                   "items": {"type": "object", "required": ["facet", "value"], "additionalProperties": False, "properties": {
                       "facet": {"enum": ["courage", "compassion", "ambition", "honor", "curiosity", "temperance", "sociability", "piety"]},
                       "value": {"type": "integer", "minimum": -5, "maximum": 5}}}}}))

    for name in ("affair", "building", "doctrine", "edict", "focus"):
        path = os.path.join(schema_dir, f"{name}.schema.json")
        with open(path, encoding="utf-8") as f:
            s = json.load(f)
        patch_stats(s["$defs"]["modifier"])
        if name == "affair":
            trig = s["properties"]["trigger"]["properties"]
            trig["bloc"] = ref("bloc")
            trig["blocBelow"] = {"type": "integer", "description": "The bloc's approval is below this."}
            trig["blocAbove"] = {"type": "integer", "description": "The bloc's approval is above this."}
            eff = s["$defs"]["effect"]["properties"]
            eff["authority"] = {"type": "integer"}
            eff["piety"] = {"type": "integer", "description": "Piety for the ruler."}
            eff["blocs"] = {"type": "array", "items": {"type": "object", "required": ["bloc", "value"], "additionalProperties": False, "properties": {"bloc": ref("bloc"), "value": {"type": "integer"}}}}
        write(path, s)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--content", default="content")
    a = p.parse_args()
    schemas(a.content)
    generate(a.content)


if __name__ == "__main__":
    main()
