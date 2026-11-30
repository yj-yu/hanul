#!/usr/bin/env python3
"""Generate the faiths of the world (신앙): faith families, faiths with their doctrines and holy sites, and the tenets
they hold; also writes the schemas for the three.

    python3 tools/faith/content.py --content content

Edit this file, not the JSON it writes. Holy sites are drawn from the regions of a faith's own cultures (sorted by id
and spread evenly), so a new region can move them; heresies keep the holy sites of the faith they broke from.
Tenet effects are realm modifiers (the stats of RealmStat in sim/Hanul.Sim/Content/RealmContent.cs) that apply to every
court whose ruler keeps the faith.
"""

import argparse
import glob
import json
import os

NS = "core"
TRAITS = ["brave", "cautious", "loyal", "ambitious", "greedy", "scholarly", "charming", "cruel", "pious", "wanderer", "stubborn", "kind"]
SITES = 4


def t(ko, en):
    return {"ko": ko, "en": en}


def m(stat, value):
    return {"stat": stat, "value": value}


def cid(category, name):
    return f"{NS}:{category}/{name}"


# ---------------------------------------------------------------- families
# Each family's own telling of the creation myth (core:lore/myth_parting_<suffix>, written by tools/story).
# Each family's own record of the night Heavenspire broke (core:lore/breaking_<suffix>), where it keeps one.
FAMILY_BREAKINGS = {"skyvein": "annals", "firstfire": "sermon", "spiritways": "tide", "wheel": "wheel"}

FAMILY_MYTHS = {"skyvein": "sky", "firstfire": "fire", "spiritways": "spirit", "wheel": "wheel", "oldroots": "roots", "unlit": "unlit"}

# (name, order, colour, names, description)
FAMILIES = [
    ("skyvein", 1, "#5b8fd6", t("천맥 계통", "Faiths of the Sky-Vein"),
     t("하늘과 땅을 잇는 맥을 섬기는 믿음들. 천명을 받든 자가 그 맥을 바르게 흐르게 한다고 믿는다.",
       "Faiths that honour the vein between heaven and earth, and hold that whoever bears the Mandate keeps it flowing true.")),
    ("firstfire", 2, "#e0913a", t("첫불 계통", "Faiths of the First Fire"),
     t("세상이 처음 밝혀진 불꽃을 섬기는 믿음들. 같은 뿌리에서 나왔기에 서로를 가장 깊이 미워한다.",
       "Faiths sworn to the spark that first lit the world. Sprung from one root, they hate each other most of all.")),
    ("spiritways", 3, "#4fb39a", t("정령 계통", "The Spirit Ways"),
     t("칼과 돛과 나무와 물결마다 깃든 정령과 함께 사는 믿음들.",
       "Faiths that live alongside the spirits dwelling in every blade and sail, every tree and wave.")),
    ("wheel", 4, "#b07ad6", t("바퀴 계통", "Faiths of the Wheel"),
     t("시대와 목숨이 수레바퀴처럼 돈다고 가르치는 믿음들. 천추가 깨진 것도 한 번의 회전일 뿐이라 한다.",
       "Faiths that teach that lives and ages turn like a wheel; even the breaking of the Heavenspire was only one more turn.")),
    ("oldroots", 5, "#8f7a55", t("옛길 계통", "The Old Roots"),
     t("돌과 눈과 달빛 아래 조상이 걸어간 옛길을 지키는 믿음들.",
       "Faiths that keep to the old paths the ancestors walked, under stone, snow and moonlight.")),
    ("unlit", 6, "#5a3f6e", t("그늘", "The Unlit"),
     t("하늘이 다시는 하나로 묶여선 안 된다고 믿는 자들. 어느 믿음도 이들을 받아들이지 않는다.",
       "Those who believe heaven must never again be made whole. No faith will suffer them.")),
]

# ---------------------------------------------------------------- tenets
# (name, names, description, effects, holyWar %, pilgrimage %, fervor)
TENETS = [
    ("ancestral_hall", t("조상의 사당", "The Ancestral Hall"),
     t("집집마다 조상의 위패를 모시고 제삿날을 잊지 않는다.", "Every household keeps its ancestors' tablets, and no feast day is forgotten."),
     [m("order", 1), m("piety", 1)], 0, 0, 0),
    ("written_vein", t("문기", "The Written Vein"),
     t("바르게 쓴 글이 맥을 묶는다. 서관의 붓이 칼보다 먼저 나라를 다스린다.", "Rightly written words bind the vein. The scribe's brush rules a realm before any sword does."),
     [m("learning", 2), m("reform", 10)], 0, 0, 0),
    ("heavens_order", t("하늘의 차례", "Heaven's Order"),
     t("왕좌에서 쟁기까지 모든 자리에 하늘이 정한 차례가 있다.", "From the throne to the plough, every place has its rank, and heaven set them all."),
     [m("authority", 1), m("council", 10)], 0, 0, 0),
    ("descending_spirit", t("신내림", "The Descending Spirit"),
     t("굿판에서 신명이 무당에게 내려와 사람의 말로 꾸짖고 달랜다.", "At the rites the spirits ride the dancers, and scold and comfort the living in their own tongue."),
     [m("rest", 1), m("order", 1)], 0, 0, 5),
    ("sacred_groves", t("당나무", "Sacred Groves"),
     t("마을 어귀의 큰 나무는 베지 않는다. 그 그늘이 마을을 지킨다.", "No one fells the great tree at the village gate. Its shade keeps the village safe."),
     [m("growth", 1), m("food", 8)], 0, 0, 0),
    ("skywatchers", t("하늘무당", "Skywatchers"),
     t("하늘무당이 바람과 구름을 읽고 늑대와 독수리의 정령과 이야기한다.", "Sky-shamans read the winds and clouds, and talk with the spirits of wolf and eagle."),
     [m("recruits", 10), m("rest", 1)], 0, 0, 0),
    ("sword_oath", t("칼의 서약", "The Sword Oath"),
     t("믿음을 지키는 싸움에서 쓰러진 자는 하늘 가장 가까운 곳에 눕는다.", "Whoever falls fighting for the faith is laid to rest nearest to heaven."),
     [m("recruits", 6)], -40, 0, 0),
    ("open_road", t("열린 길", "The Open Road"),
     t("길손을 박대하는 자는 하늘을 박대하는 것이다.", "To turn away a traveller is to turn away heaven itself."),
     [m("income", 4), m("tolerance", 20)], 0, 0, 0),
    ("saints_bones", t("성인의 유골", "Bones of the Saints"),
     t("성인의 유골이 맥을 품고 있어, 그 앞에서 올린 기도는 반드시 닿는다.", "The saints' bones still hold the vein; a prayer said before them never goes unheard."),
     [m("piety", 2)], 0, 25, 5),
    ("sworn_orders", t("맹약 기사단", "Sworn Orders"),
     t("믿음에 몸을 바친 기사들이 성채를 지키고 성전의 선봉에 선다.", "Knights who gave their lives to the faith hold its fortresses and ride first in its holy wars."),
     [m("walls", 1)], -25, 0, 0),
    ("bound_by_blazon", t("문장의 맹세", "Bound by Blazon"),
     t("깃발과 방패의 문장 아래 맺은 맹세는 피보다 진하다.", "An oath sworn beneath a blazon runs thicker than blood."),
     [m("authority", 1), m("recruits", 4)], 0, 0, 0),
    ("windseed", t("바람씨", "Windseed Callers"),
     t("바람씨를 부르는 사제들이 모래폭풍을 물리고 우물을 찾는다.", "Priests who call the windseeds turn aside sandstorms and find hidden wells."),
     [m("rest", 1), m("food", 6)], 0, 0, 0),
    ("star_script", t("성문", "Star-Script"),
     t("별의 기하학을 타일과 방패에 새기면 맥이 그 무늬를 따라 흐른다.", "Carve the geometry of the stars into tile and shield, and the vein will follow the pattern."),
     [m("learning", 2), m("walls", 1)], 0, 0, 0),
    ("refining_fire", t("정련의 불", "The Refining Fire"),
     t("불은 모든 것을 깨끗하게 한다. 쇠와 맥정과 사람의 마음까지.", "Fire purifies all things: iron, veinstone, and the human heart."),
     [m("income", 6)], 0, 0, 0),
    ("dawn_tithe", t("해의 십일조", "The Dawn Tithe"),
     t("첫 수확의 열에 하나는 해에게 바친다. 해는 그만큼 길게 머문다.", "A tenth of the first harvest goes to the sun, and the sun lingers that much longer."),
     [m("silver", 2), m("piety", 1)], 0, 0, 0),
    ("alms_bowl", t("자비의 그릇", "The Alms Bowl"),
     t("사원의 그릇은 늘 채워져 있어야 한다. 굶는 이가 있는 한 왕도 배부를 수 없다.", "The temple bowl must never stand empty; while anyone goes hungry, no king may eat his fill."),
     [m("order", 2), m("growth", 1), m("income", -3)], 0, 0, 0),
    ("spirit_bound_steel", t("정령 묶기", "Spirit-Bound Steel"),
     t("신관이 칼과 깃발에 정령을 묶는다. 묶인 칼은 주인을 버리지 않는다.", "Shrine-keepers bind spirits into blades and banners; a bound blade never abandons its bearer."),
     [m("recruits", 8), m("walls", 1)], 0, 0, 0),
    ("star_reading", t("별읽기", "Reading the Stars"),
     t("별읽는이가 길일을 고르고 흉한 밤을 미리 알린다.", "Star-readers choose the lucky days and warn of the evil nights before they fall."),
     [m("learning", 1), m("rest", 1)], 0, 0, 0),
    ("tide_blessing", t("물님의 축복", "Blessing of the Tides"),
     t("물님께 첫 고기를 돌려드리면 그물은 비지 않는다.", "Give the first catch back to the tide, and the nets will never come up empty."),
     [m("food", 10), m("income", 4)], 0, 0, 0),
    ("lantern_luck", t("등불 점복", "Lantern Luck"),
     t("장터의 등불이 흔들리는 모양으로 흥정의 길흉을 점친다.", "The way the market lanterns flicker tells a trader when to haggle and when to walk away."),
     [m("income", 8), m("tolerance", 15)], 0, 0, 0),
    ("mountain_offering", t("불산의 제물", "Offerings to the Mountain"),
     t("불산이 잠들어 있으려면 전리품을 바쳐야 한다.", "If the fire-mountain is to keep sleeping, it must be fed the spoils of war."),
     [m("recruits", 10), m("order", -1)], -20, 0, 5),
    ("turning_lives", t("환생", "The Turning of Lives"),
     t("죽음은 바퀴의 한 바퀴일 뿐이다. 이 생의 덕은 다음 생에서 돌아온다.", "Death is only one more turn of the wheel; the good done in this life returns in the next."),
     [m("order", 2), m("rest", 1)], 0, 0, 5),
    ("way_of_breath", t("숨의 길", "The Way of Breath"),
     t("수행자는 숨으로 몸 안의 맥을 다스려 사람을 넘는 힘을 낸다.", "Ascetics master the vein within through breath alone, and find strength beyond the human."),
     [m("rest", 2), m("learning", 1)], 0, 25, 0),
    ("wheel_sigils", t("바퀴 문양", "Wheel Sigils"),
     t("수레바퀴 문양이 맥을 모아 축복과 저주를 내린다.", "Wheel-shaped sigils gather the vein, to bless or to curse."),
     [m("walls", 1), m("piety", 1)], 0, 0, 0),
    ("rivers_share", t("강의 몫", "The River's Share"),
     t("강은 모든 것을 주지만 제 몫을 잊은 자에게는 홍수로 받아 간다.", "The river gives everything, but from those who forget its share it takes back in flood."),
     [m("food", 8), m("income", 4)], 0, 0, 0),
    ("free_inquiry", t("물음의 자유", "Free Inquiry"),
     t("어떤 물음도 불경하지 않다. 답을 두려워하는 믿음만이 불경하다.", "No question is impious; only a faith afraid of the answer is."),
     [m("learning", 3), m("tolerance", 25)], 0, 0, -5),
    ("oaths_in_stone", t("돌의 맹세", "Oaths in Stone"),
     t("돌에 새긴 맹세는 산이 무너질 때까지 간다.", "An oath carved in stone holds until the mountain falls."),
     [m("walls", 2), m("order", 1)], 0, 0, 0),
    ("barrow_wardens", t("무덤지기", "Barrow Wardens"),
     t("눈 덮인 무덤의 조상들이 깨어나지 않도록 무덤지기가 밤을 지킨다.", "Barrow-wardens keep watch through the night, so the ancestors beneath the snow stay sleeping."),
     [m("rest", 1), m("order", 1), m("recruits", 4)], 0, 0, 0),
    ("moonlit_hunt", t("달사냥", "The Moonlit Hunt"),
     t("보름달 아래 무리 지어 사냥하는 것이 가장 오래된 기도다.", "To hunt together under the full moon is the oldest prayer there is."),
     [m("recruits", 8), m("food", 6)], 0, 0, 0),
    ("heed_the_vein", t("맥의 뜻", "Heed the Vein"),
     t("땅의 맥이 원하지 않는 곳에는 집도 성도 짓지 않는다.", "Where the vein of the land is unwilling, raise neither house nor wall."),
     [m("growth", 1), m("tolerance", 20)], 0, 0, 0),
    ("missionary_zeal", t("포교의 열정", "Missionary Zeal"),
     t("아직 진리를 듣지 못한 이가 있는 한 사제는 쉬지 않는다.", "While anyone has yet to hear the truth, no priest may rest."),
     [m("conversion", 8), m("tolerance", -20)], 0, 0, 0),
    ("heaven_unmade", t("부서진 하늘", "Let Heaven Stay Broken"),
     t("천추는 다시 서서는 안 된다. 하나로 묶인 하늘은 땅의 맥을 말려 죽인다.", "The Heavenspire must never rise again. A heaven made whole bleeds the land of its vein."),
     [m("order", -2)], -30, 0, 10),
    ("whispered_rites", t("속삭이는 예식", "Whispered Rites"),
     t("예식은 지하실과 뱃전에서 속삭임으로만 치른다. 들킨 자는 혀를 잃는다.", "The rites are kept only in whispers, in cellars and below decks. Whoever is caught loses their tongue."),
     [m("income", 4), m("conversion", 6)], 0, 0, 0),
    ("people_are_heaven", t("백성이 하늘", "The People Are Heaven"),
     t("천명은 왕좌가 아니라 밭 가는 백성에게 내린다.", "The Mandate falls not upon the throne but upon the people at the plough."),
     [m("order", 2), m("growth", 1), m("authority", -1)], 0, 0, 0),
    ("hedgecraft", t("숲할미의 술", "Hedgecraft"),
     t("숲의 노파들이 약초와 옛 노래로 병을 고치고 아이를 받는다.", "The wise women of the woods heal the sick and birth the children with herbs and old songs."),
     [m("growth", 1), m("rest", 1)], 0, 0, 0),
    ("clear_flame", t("맑은 불", "The Clear Flame"),
     t("불은 누구의 것도 아니다. 사제의 손을 거치지 않아도 누구나 불을 볼 수 있다.", "The flame belongs to no one. Anyone may look upon it without a priest's hand between."),
     [m("tolerance", 30), m("learning", 1)], 0, 0, 0),
    ("shared_hearth", t("함께 쓰는 화로", "The Shared Hearth"),
     t("겨울밤 화로를 나누지 않는 자는 맹약에서 쫓겨난다.", "Whoever will not share their hearth on a winter's night is cast out of the Covenant."),
     [m("food", 8), m("order", 1)], 0, 0, 0),
]

# ---------------------------------------------------------------- faiths
# head: none | spiritual (the most pious of the faithful who rules nothing) | temporal (whoever holds the first holy site)
# stance: pluralist | orthodox | zealous — how hard the faith looks on others
# clergy: lay (the ruler leads the rites: more piety) | devoted (a priesthood of its own: faster conversion)
# pilgrimage: forbidden | welcome | duty
FAITHS = [
    dict(name="mandate", family="skyvein", cultures=["cheonwon"], colour="#c9a64b",
         names=t("천명도", "The Way of the Mandate"),
         desc=t("하늘은 덕 있는 자에게 천명을 내리고, 천명을 받든 이는 조상을 섬기고 차례를 바로 세운다. 천원의 오랜 믿음이다.",
                "Heaven grants the Mandate to the virtuous, and whoever bears it must honour the ancestors and keep every rank in its place. The ancient faith of Cheonwon."),
         head="temporal", head_title=t("천명지주", "Keeper of the Mandate"), stance="orthodox", clergy="lay", pilgrimage="welcome",
         tenets=["ancestral_hall", "written_vein", "heavens_order"], virtues=["scholarly", "loyal"], sins=["cruel", "wanderer"]),
    dict(name="peoples_mandate", family="skyvein", heresy="mandate", colour="#d8c27a",
         names=t("백성천명", "The People's Mandate"),
         desc=t("천명이 왕좌가 아니라 백성에게 있다고 가르치는 이단. 굶주린 해마다 고을 장터에서 퍼진다.",
                "A heresy that teaches the Mandate rests with the people, not the throne. It spreads through the market towns in every lean year."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="welcome",
         tenets=["people_are_heaven", "written_vein", "alms_bowl"], virtues=["kind", "scholarly"], sins=["greedy", "cruel"]),
    dict(name="hanul_rites", family="skyvein", cultures=["hanmoe"], colour="#6fae5f",
         names=t("한울굿", "The Hanul Rites"),
         desc=t("한울을 섬기고 산신과 당나무에 비는 한뫼의 믿음. 무당의 굿에 신명이 내린다.",
                "Hanmoe's faith of the Great Sky, the mountain gods and the village trees. When the shamans dance, the spirits come down."),
         head="none", stance="pluralist", clergy="devoted", pilgrimage="welcome",
         tenets=["descending_spirit", "sacred_groves", "ancestral_hall"], virtues=["kind", "brave"], sins=["greedy"]),
    dict(name="high_blue", family="skyvein", cultures=["jargai", "hornwind"], colour="#4aa0d8",
         names=t("푸른 한울", "The High Blue"),
         desc=t("하늘 자체가 맥이라 믿는 초원의 신앙. 신전은 없고, 머리 위의 하늘이 곧 신전이다.",
                "The steppe faith that heaven itself is the vein. It has no temples; the sky overhead is temple enough."),
         head="none", stance="orthodox", clergy="lay", pilgrimage="forbidden",
         tenets=["skywatchers", "sword_oath", "open_road"], virtues=["brave", "wanderer"], sins=["cautious"]),
    dict(name="first_light", family="firstfire", cultures=["eldmark"], colour="#f0d36a",
         names=t("첫빛 교단", "The Church of First Light"),
         desc=t("세상을 처음 밝힌 빛을 섬기는 엘드마르크의 교단. 땅과 기사단을 거느리고 왕과 공작 사이에서 힘을 쥔다.",
                "Eldmark's church of the light that first lit the world. It holds lands and knightly orders, and its power sits between king and dukes."),
         head="spiritual", head_title=t("대광명사", "High Luminary"), stance="zealous", clergy="devoted", pilgrimage="welcome",
         tenets=["saints_bones", "sworn_orders", "bound_by_blazon"], virtues=["pious", "loyal"], sins=["wanderer", "greedy"]),
    dict(name="hedgewise", family="firstfire", heresy="first_light", colour="#9cbf6a",
         names=t("숲할미 신앙", "The Hedgewise"),
         desc=t("교단이 금한 숲의 노파들의 옛 마법. 교단의 불빛이 흐려질 때마다 숲에서 다시 살아난다.",
                "The old craft of the wise women of the woods, forbidden by the Church. Whenever the Church's light gutters, it stirs again among the trees."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="welcome",
         tenets=["hedgecraft", "sacred_groves", "alms_bowl"], virtues=["kind", "wanderer"], sins=["cruel"]),
    dict(name="one_flame", family="firstfire", cultures=["karamsar"], colour="#e86a3a",
         names=t("하나의 불", "The One Flame"),
         desc=t("카람사르의 불 신앙. 첫빛 교단과 같은 뿌리에서 갈라져 '첫 불'의 정통을 두고 40년을 싸웠다.",
                "Karamsar's faith of fire. It split from the same root as the Church of First Light, and the two fought forty years over which was the true First Flame."),
         head="spiritual", head_title=t("불지기 장로", "Warden of the Flame"), stance="orthodox", clergy="devoted", pilgrimage="duty",
         tenets=["windseed", "star_script", "refining_fire"], virtues=["pious", "scholarly"], sins=["cruel", "stubborn"]),
    dict(name="clear_flame", family="firstfire", heresy="one_flame", colour="#f2a37a",
         names=t("맑은 불", "The Clear Flame"),
         desc=t("불은 사제의 것이 아니라는 개혁파. 장로들의 화당 밖에서 맨손으로 불을 피운다.",
                "Reformers who hold that the flame belongs to no priest. They kindle their fires bare-handed, outside the elders' fire-halls."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="welcome",
         tenets=["clear_flame", "star_script", "free_inquiry"], virtues=["scholarly", "kind"], sins=["stubborn"]),
    dict(name="dawnward", family="firstfire", cultures=["byeotnuri"], colour="#f5b947",
         names=t("해맞이 예배", "The Dawnward Rite"),
         desc=t("볕누리 왕국의 해 신앙. 왕은 해의 대리인으로서 매일 새벽 첫 햇살을 맞는다.",
                "The sun faith of the Byeotnuri kingdom. As the Regent of the Dawn, the king greets the first light every morning."),
         head="temporal", head_title=t("해의 대리인", "Regent of the Dawn"), stance="orthodox", clergy="lay", pilgrimage="welcome",
         tenets=["dawn_tithe", "alms_bowl", "missionary_zeal"], virtues=["charming", "kind"], sins=["ambitious"]),
    dict(name="hearthfire", family="firstfire", cultures=["seorihol"], colour="#d9704a",
         names=t("화로 맹약", "The Hearthfire Covenant"),
         desc=t("서리홀 사람들은 첫불의 불씨를 화로에 나누어 겨울을 난다. 화로를 지키는 맹약이 곧 그들의 믿음이다.",
                "The folk of Frosthall share embers of the First Fire from hearth to hearth to last the winter. The covenant of the hearth is their whole creed."),
         head="none", stance="orthodox", clergy="lay", pilgrimage="welcome",
         tenets=["shared_hearth", "sworn_orders", "ancestral_hall"], virtues=["loyal", "brave"], sins=["cautious"]),
    dict(name="myriad_shrines", family="spiritways", cultures=["amanagi"], colour="#e05a6d",
         names=t("만령 신앙", "The Myriad Shrines"),
         desc=t("모든 칼과 돛과 돌에 정령이 깃든다는 아마나기의 믿음. 사당의 신관이 정령을 칼과 깃발에 묶는다.",
                "The Amanagi belief that a spirit dwells in every blade, sail and stone. Shrine-keepers bind those spirits into swords and banners."),
         head="spiritual", head_title=t("대신관", "High Shrine-Keeper"), stance="orthodox", clergy="devoted", pilgrimage="welcome",
         tenets=["spirit_bound_steel", "star_reading", "ancestral_hall"], virtues=["brave", "loyal"], sins=["cautious"]),
    dict(name="tide_hymns", family="spiritways", cultures=["haein_tidecourt"], colour="#3f8fc0",
         names=t("물님 섬김", "The Tide Hymns"),
         desc=t("해인 물궁정의 바다 신앙. 밀물과 썰물마다 물님께 노래를 바친다.",
                "The sea faith of the Haein Tide Court. Every flood and every ebb, they sing to the tide."),
         head="none", stance="pluralist", clergy="devoted", pilgrimage="welcome",
         tenets=["tide_blessing", "open_road", "alms_bowl"], virtues=["kind", "charming"], sins=["cruel"]),
    dict(name="greenwood_song", family="spiritways", cultures=["solbaram_greatwood"], colour="#3e9a52",
         names=t("숲노래", "The Greenwood Song"),
         desc=t("솔바람 사람들은 노래로 나무와 말한다. 큰숲 전체가 하나의 긴 노래라 믿는다.",
                "The Solbaram speak to trees in song, and believe the whole Greatwood is one long, unending song."),
         head="none", stance="pluralist", clergy="devoted", pilgrimage="duty",
         tenets=["sacred_groves", "star_reading", "heed_the_vein"], virtues=["kind", "cautious"], sins=["cruel", "greedy"]),
    dict(name="lantern_spirits", family="spiritways", cultures=["yeoubi_markets"], colour="#f08a3a",
         names=t("등불 정령", "The Lantern Spirits"),
         desc=t("여우비 장터마다 걸린 등불에는 장난꾸러기 정령이 산다. 등불을 잘 모시면 흥정이 술술 풀린다.",
                "A mischievous spirit lives in every lantern of the Yeoubi markets. Treat the lanterns well and every bargain goes your way."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="welcome",
         tenets=["lantern_luck", "open_road", "star_reading"], virtues=["charming", "wanderer"], sins=["stubborn"]),
    dict(name="fire_mountain", family="spiritways", cultures=["dueok_fireisles"], colour="#c0392b",
         names=t("불산 신령", "The Fire-Mountain Gods"),
         desc=t("두억 불섬의 족장들은 화산 속 신령이 잠들도록 전리품을 바친다. 바칠 것이 떨어지면 바다로 나간다.",
                "The chieftains of the Fire Isles feed the gods inside the volcano to keep them sleeping. When the offerings run out, they take to the sea."),
         head="none", stance="zealous", clergy="lay", pilgrimage="forbidden",
         tenets=["mountain_offering", "sword_oath", "spirit_bound_steel"], virtues=["brave", "stubborn"], sins=["cautious"]),
    dict(name="thousand_faces", family="wheel", cultures=["mahadipa"], colour="#c46bd0",
         names=t("천의 얼굴", "The Thousand Faces"),
         desc=t("마하디파의 많은 신과 환생의 믿음. 시대가 돌아오는 것을 '바퀴가 한 번 돌았다'고 부른다.",
                "Mahadipa's faith of many gods and many lives. When an age comes round again, they say only that the wheel has turned once more."),
         head="spiritual", head_title=t("바퀴의 스승", "Master of the Wheel"), stance="pluralist", clergy="devoted", pilgrimage="duty",
         tenets=["turning_lives", "way_of_breath", "wheel_sigils"], virtues=["pious", "kind"], sins=["cruel", "greedy"]),
    dict(name="river_wheel", family="wheel", cultures=["garam_thrones"], colour="#5f9fb0",
         names=t("강바퀴", "The River Wheel"),
         desc=t("가람의 왕들은 큰 강이 바퀴처럼 돌아 다시 바다에서 하늘로 오른다고 믿는다. 강을 다스리는 자가 믿음도 다스린다.",
                "The Garam kings believe the great river turns like a wheel, climbing back from the sea into the sky. Whoever rules the river rules the faith."),
         head="temporal", head_title=t("물굽이의 왕", "Lord of the Bend"), stance="orthodox", clergy="lay", pilgrimage="welcome",
         tenets=["turning_lives", "rivers_share", "heavens_order"], virtues=["loyal", "pious"], sins=["wanderer"]),
    dict(name="star_wheel", family="wheel", cultures=["misttower"], colour="#8a8fd8",
         names=t("별바퀴", "The Star Wheel"),
         desc=t("안개탑의 학자들은 별의 궤도에서 바퀴를 본다. 기도보다 관측을, 계시보다 계산을 믿는다.",
                "The scholars of the Misttowers see the wheel in the orbits of the stars. They trust observation over prayer, and reckoning over revelation."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="forbidden",
         tenets=["star_script", "free_inquiry", "written_vein"], virtues=["scholarly", "cautious"], sins=["cruel"]),
    dict(name="deep_roots", family="oldroots", cultures=["dolme_deephold"], colour="#9a7b4f",
         names=t("깊은 뿌리", "The Deep Roots"),
         desc=t("돌메는 조상이 산의 뿌리가 되었다고 믿는다. 깊이 팔수록 조상에게 가까워진다.",
                "The Dolme believe their ancestors became the roots of the mountain. The deeper they dig, the nearer they come to their dead."),
         head="none", stance="zealous", clergy="lay", pilgrimage="welcome",
         tenets=["oaths_in_stone", "ancestral_hall", "refining_fire"], virtues=["stubborn", "loyal"], sins=["wanderer"]),
    dict(name="snow_barrows", family="oldroots", cultures=["barga_clans"], colour="#a9c4d6",
         names=t("눈무덤", "The Snow Barrows"),
         desc=t("바르가 눈부족은 죽은 이를 눈 덮인 무덤에 묻고, 그들이 깨어나 부족을 지킨다고 믿는다.",
                "The Barga bury their dead in barrows of snow, and believe the dead will rise again to guard the clan."),
         head="none", stance="orthodox", clergy="lay", pilgrimage="welcome",
         tenets=["barrow_wardens", "sword_oath", "shared_hearth"], virtues=["brave", "loyal"], sins=["cautious"]),
    dict(name="moon_howl", family="oldroots", cultures=["moraeiri_pack"], colour="#c8b98a",
         names=t("달울음", "The Moon-Howl"),
         desc=t("모래이리 큰무리는 보름달에 함께 울어 흩어진 무리를 부른다. 달이 그들의 어머니다.",
                "When the moon is full, the Great Pack of the Moraeiri howl together to call the scattered back home. The moon is their mother."),
         head="none", stance="orthodox", clergy="lay", pilgrimage="forbidden",
         tenets=["moonlit_hunt", "skywatchers", "open_road"], virtues=["brave", "wanderer"], sins=["cautious"]),
    dict(name="old_vein", family="oldroots", cultures=["untamed"], colour="#7f9a6a",
         names=t("옛 맥", "The Old Vein"),
         desc=t("어느 나라에도 속하지 않은 땅의 사람들은 이름 없는 맥에 그냥 고개를 숙인다.",
                "The folk of the lands no crown has claimed simply bow their heads to the nameless vein beneath their feet."),
         head="none", stance="pluralist", clergy="lay", pilgrimage="forbidden",
         tenets=["heed_the_vein", "sacred_groves", "descending_spirit"], virtues=["wanderer", "kind"], sins=["greedy"]),
    dict(name="black_moon", family="unlit", cultures=["black_sails"], colour="#3b2a52", secret=True,
         names=t("검은 달 교단", "The Black Moon"),
         desc=t("천추가 다시 세워져선 안 된다고 믿는 비밀 교단. 검은 달이 뜬 밤에 거리에 있었다는 소문만 남는다.",
                "A secret order sworn that the Heavenspire must never rise again. All anyone knows is a rumour: they walk abroad on the nights of the black moon."),
         head="spiritual", head_title=t("달그림자", "The Moonshadow"), stance="zealous", clergy="devoted", pilgrimage="forbidden",
         tenets=["heaven_unmade", "whispered_rites", "missionary_zeal"], virtues=["cruel", "ambitious"], sins=["loyal", "pious"]),
]

# The words a court uses for how far another faith stands from its own (index = hostility).
HOSTILITY = [t("한 믿음", "Of the Faith"), t("갈라진 형제", "Astray"), t("이교", "Heathen"), t("사교", "Abhorrent")]


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def clear(folder):
    if os.path.isdir(folder):
        for f in os.listdir(folder):
            if f.endswith(".json"):
                os.remove(os.path.join(folder, f))


def regions_by_culture(core):
    found = {}
    for path in sorted(glob.glob(os.path.join(core, "regions", "*.json"))):
        with open(path, encoding="utf-8") as f:
            r = json.load(f)
        found.setdefault(r["culture"], []).append(r["id"])
    for ids in found.values():
        ids.sort()
    return found


def spread(ids, n):
    if len(ids) <= n:
        return list(ids)
    step = len(ids) / n
    return [ids[int(i * step)] for i in range(n)]


def generate(content):
    core = os.path.join(content, NS)
    for folder in ("faithfamilies", "faiths", "tenets"):
        clear(os.path.join(core, folder))
    by_culture = regions_by_culture(core)

    for name, order, colour, names, desc in FAMILIES:
        write(os.path.join(core, "faithfamilies", f"{name}.json"),
              {"id": cid("faithfamily", name), "names": names, "description": desc, "order": order, "colour": colour,
               "myth": cid("lore", "myth_parting_" + FAMILY_MYTHS[name]),
               **({"breaking": cid("lore", "breaking_" + FAMILY_BREAKINGS[name])} if name in FAMILY_BREAKINGS else {})})

    for order, (name, names, desc, effects, holy_war, pilgrimage, fervor) in enumerate(TENETS, 1):
        entry = {"id": cid("tenet", name), "names": names, "description": desc, "order": order, "effects": effects}
        if holy_war:
            entry["holyWar"] = holy_war
        if pilgrimage:
            entry["pilgrimage"] = pilgrimage
        if fervor:
            entry["fervor"] = fervor
        write(os.path.join(core, "tenets", f"{name}.json"), entry)

    sites = {}
    for f in FAITHS:
        if "cultures" in f:
            pool = []
            for c in f["cultures"]:
                pool += by_culture.get(cid("culture", c), [])
            sites[f["name"]] = spread(sorted(pool), SITES)
    for order, f in enumerate(FAITHS, 1):
        entry = {"id": cid("faith", f["name"]), "names": f["names"], "description": f["desc"], "order": order,
                 "family": cid("faithfamily", f["family"]), "colour": f["colour"],
                 "head": f["head"], "stance": f["stance"], "clergy": f["clergy"], "pilgrimage": f["pilgrimage"],
                 "tenets": [cid("tenet", x) for x in f["tenets"]], "virtues": f["virtues"], "sins": f["sins"],
                 "holySites": sites[f.get("heresy", f["name"])]}
        if f["head"] != "none":
            entry["headTitle"] = f["head_title"]
        if "cultures" in f:
            entry["startCultures"] = [cid("culture", c) for c in f["cultures"]]
        if "heresy" in f:
            entry["heresyOf"] = cid("faith", f["heresy"])
        if f.get("secret"):
            entry["secret"] = True
        write(os.path.join(core, "faiths", f"{f['name']}.json"), entry)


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
    colour = {"type": "string", "pattern": "^#[0-9a-f]{6}$"}
    traits = {"type": "array", "maxItems": 3, "items": {"enum": TRAITS}}

    def schema(title, desc, required, props):
        return {"$schema": "https://json-schema.org/draft/2020-12/schema", "title": title, "description": desc, "type": "object",
                "required": required, "additionalProperties": False, "properties": props, "$defs": defs}

    write(os.path.join(schema_dir, "faithfamily.schema.json"), schema(
        "Hanul faith family", "A family of related faiths (신앙 계통); faiths of one family look on each other as astray, not heathen.",
        ["id", "names"], {"id": ref("faithfamily"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"},
                          "order": {"type": "integer"}, "colour": colour,
                          "myth": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:lore/[a-z][a-z0-9_-]*$",
                                   "description": "The family's own telling of the creation (a lore entry); its faithful know it, pilgrims learn others'."},
                          "breaking": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:lore/[a-z][a-z0-9_-]*$",
                                       "description": "The family's own record of the night Heavenspire broke (a lore entry), if it keeps one."}}))
    write(os.path.join(schema_dir, "tenet.schema.json"), schema(
        "Hanul tenet", "A tenet (교의) a faith holds: realm modifiers for every court that keeps it, and how it bends holy wars, pilgrimages and fervour.",
        ["id", "names", "effects"], {
            "id": ref("tenet"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"},
            "effects": {"type": "array", "items": {"$ref": "#/$defs/modifier"}},
            "holyWar": {"type": "integer", "minimum": -90, "maximum": 100, "description": "Percent change to the piety a holy war costs."},
            "pilgrimage": {"type": "integer", "minimum": 0, "maximum": 200, "description": "Percent more piety from a pilgrimage."},
            "fervor": {"type": "integer", "minimum": -20, "maximum": 20, "description": "Points added to the fervour the faith drifts toward."}}))
    write(os.path.join(schema_dir, "faith.schema.json"), schema(
        "Hanul faith", "A faith (신앙): its family, doctrines, tenets, virtues and sins, holy sites and the cultures that start in it.",
        ["id", "names", "family", "head", "stance", "clergy", "pilgrimage", "tenets", "holySites"], {
            "id": ref("faith"), "names": {"$ref": "#/$defs/localized"}, "description": {"$ref": "#/$defs/localized"}, "order": {"type": "integer"},
            "family": ref("faithfamily"), "colour": colour,
            "head": {"enum": ["none", "spiritual", "temporal"]}, "headTitle": {"$ref": "#/$defs/localized"},
            "stance": {"enum": ["pluralist", "orthodox", "zealous"]}, "clergy": {"enum": ["lay", "devoted"]},
            "pilgrimage": {"enum": ["forbidden", "welcome", "duty"]},
            "tenets": {"type": "array", "minItems": 1, "maxItems": 3, "items": ref("tenet")},
            "virtues": traits, "sins": traits,
            "holySites": {"type": "array", "minItems": 1, "maxItems": 7, "items": ref("region")},
            "startCultures": {"type": "array", "items": ref("culture")},
            "heresyOf": ref("faith"), "secret": {"type": "boolean"}}))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--content", default="content")
    a = p.parse_args()
    schemas(a.content)
    generate(a.content)


if __name__ == "__main__":
    main()
