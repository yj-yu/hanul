#!/usr/bin/env python3
"""Writes the city economy content (고을 살림) of the core pack: commodities, classes, districts, workshops,
offices, policies, guilds, taxes and city tiers. Edit the tables here and re-run; the JSON is generated.

    python3 tools/city/content.py --content content
"""
import argparse
import json
import os
import shutil

NS = "core"


def loc(ko, en):
    return {"ko": ko, "en": en}


# id, ko, en, kind, tier, price (pun per unit; 100 pun = 1 silver), spoil (per mille a day), good, desc ko, desc en
COMMODITIES = [
    ("rice", "쌀", "Rice", "staple", 1, 5, 2, None, "논에서 거둔 쌀. 모든 백성의 끼니.", "Rice from the paddies; everyone's meal."),
    ("barley", "보리", "Barley", "staple", 1, 4, 2, None, "메마른 밭에서도 자라는 보리.", "Barley that grows even in dry fields."),
    ("fish", "생선", "Fish", "food", 1, 7, 30, None, "포구와 강에서 잡은 생선. 빨리 상한다.", "Fish from the harbour and the river; it spoils fast."),
    ("meat", "고기", "Meat", "food", 2, 12, 25, None, "목장과 사냥막에서 나온 고기.", "Meat from pastures and hunting lodges."),
    ("salt", "소금", "Salt", "food", 1, 8, 0, "salt", "염전과 소금 우물의 소금. 없으면 밥상이 비어 보인다.", "Salt from pans and brine wells; a table without it looks bare."),
    ("wine", "술", "Rice wine", "drink", 2, 10, 3, None, "쌀로 빚은 술.", "Wine brewed from rice."),
    ("tea", "차", "Tea", "drink", 3, 30, 2, "tea", "차밭에서 딴 찻잎.", "Leaves from the tea gardens."),
    ("hemp", "삼베", "Hemp cloth", "cloth", 1, 10, 1, None, "거친 삼베. 서민의 옷감.", "Rough hemp; the common people's cloth."),
    ("cotton_raw", "목화", "Raw cotton", "raw", 1, 4, 1, None, "목화밭에서 딴 솜.", "Bolls picked in the cotton fields."),
    ("cotton", "무명", "Cotton cloth", "cloth", 2, 16, 1, None, "베틀방에서 짠 무명.", "Cotton woven at the looms."),
    ("cocoons", "고치", "Cocoons", "raw", 2, 20, 2, "silk", "뽕밭에서 친 누에고치.", "Silkworm cocoons from the mulberry groves."),
    ("silk", "비단", "Silk", "luxury", 4, 80, 0, None, "비단방에서 짠 비단.", "Silk woven at the silk looms."),
    ("timber", "목재", "Timber", "material", 1, 6, 0, None, "벌목장과 땔나무 숲의 나무.", "Wood from the lumber camps and woodlots."),
    ("stone", "석재", "Stone", "material", 1, 5, 0, None, "채석장에서 뜬 돌.", "Stone cut at the quarries."),
    ("ore", "쇳돌", "Iron ore", "raw", 1, 6, 0, None, "철광에서 캔 쇳돌.", "Ore dug at the iron mines."),
    ("iron", "무쇠", "Iron", "material", 2, 20, 0, None, "제련소에서 녹인 무쇠.", "Iron smelted from ore."),
    ("tools", "연장", "Tools", "tool", 2, 30, 1, None, "대장간에서 두드린 낫과 괭이.", "Sickles and hoes hammered at the smithy."),
    ("pottery", "옹기", "Earthenware", "tool", 1, 8, 0, None, "장독과 그릇.", "Jars and bowls."),
    ("porcelain", "자기", "Porcelain", "luxury", 4, 90, 0, None, "가마에서 구운 맑은 자기.", "Clear porcelain fired in the high kilns."),
    ("paper", "종이", "Paper", "learning", 2, 15, 1, None, "닥나무로 뜬 종이.", "Paper made from mulberry bark."),
    ("books", "서책", "Books", "learning", 4, 70, 0, None, "책방에서 찍어 묶은 책.", "Books printed and bound at the press."),
    ("incense", "향", "Incense", "faith", 2, 18, 0, None, "사당과 절에 피우는 향.", "Incense for shrines and temples."),
    ("herbs", "약초", "Herbs", "raw", 1, 6, 6, None, "약초밭에서 캔 풀뿌리.", "Roots from the herb gardens."),
    ("medicine", "탕약", "Medicine", "remedy", 2, 25, 2, None, "약방에서 달인 약.", "Remedies brewed at the apothecary."),
    ("spice", "향신료", "Spices", "luxury", 3, 60, 1, "spice", "먼 남쪽에서 온 향신료.", "Spices from the far south."),
    ("furs", "모피", "Furs", "luxury", 3, 50, 1, "furs", "사냥막에서 벗긴 털가죽.", "Pelts from the hunting lodges."),
    ("jewels", "패물", "Jewellery", "luxury", 5, 150, 0, None, "세공방에서 다듬은 패물.", "Jewellery worked at the goldsmith's."),
    ("horses", "말", "Horses", "arms", 3, 120, 1, "horses", "마장에서 기른 말.", "Horses raised at the stud."),
    ("arms", "병장기", "Arms", "arms", 3, 50, 0, None, "병기창에서 만든 창과 칼.", "Spears and blades from the arsenal."),
]

# Market shocks (장터 파동): now and then a town's market is struck. id, ko, en, commodity or kind:<k>, percent of the stock
# lost (negative) or found (positive) at once, percent added to what the town wants while it lasts, days, weight, port only.
SHOCKS = [
    ("granary_fire", "곳간 불", "Granary fire", "kind:staple", -40, 0, 1, 3, False,
     "고을 곳간에 불이 나 쌓아 둔 곡식이 탔다.", "Fire in the town granary: the stored grain burned."),
    ("plague_rumour", "역병 소문", "Plague rumours", "medicine", 0, 300, 30, 3, False,
     "역병이 돈다는 소문에 사람들이 약을 사재기한다.", "Word of plague sends everyone buying medicine."),
    ("salt_road_cut", "소금길 막힘", "Salt road cut", "salt", -50, 0, 1, 2, False,
     "소금 짐바리가 산적에게 털려 장에 소금이 바닥났다.", "Bandits took the salt train; the market's salt ran out."),
    ("great_fair", "큰 장", "Great fair", "kind:luxury", 0, 150, 15, 3, False,
     "먼 곳 장사치까지 모이는 큰 장이 서서 귀한 물건을 찾는 이가 몰린다.", "A great fair draws traders from afar, and buyers of fine goods with them."),
    ("silk_craze", "비단 바람", "Silk craze", "silk", 0, 200, 40, 2, False,
     "비단옷 바람이 불어 너도나도 비단을 찾는다.", "A craze for silk: everyone wants it."),
    ("timber_blight", "솔잎혹파리", "Timber blight", "timber", -35, 0, 1, 2, False,
     "벌레가 숲을 갉아 목재가 모자라다.", "A blight eats the woods; timber runs short."),
    ("muster_call", "징발령 소문", "Rumours of a levy", "kind:arms", 0, 200, 20, 2, False,
     "곧 징발이 있다는 소문에 병장기와 말 값이 뛴다.", "Word of a coming levy sends the price of arms and horses up."),
    ("shipwreck_salvage", "난파선 건짐", "Shipwreck salvage", "kind:luxury", 30, 0, 1, 2, True,
     "포구 앞바다에 난파한 배의 짐이 떠밀려 와 장에 풀렸다.", "Cargo from a wreck washed up off the harbour and came to market."),
    ("bumper_catch", "고기떼", "Shoals in the bay", "fish", 80, 0, 1, 3, True,
     "고기떼가 몰려와 생선이 넘친다.", "Shoals came into the bay; fish everywhere."),
    ("wedding_season", "혼례철", "Wedding season", "kind:cloth", 0, 120, 20, 3, False,
     "혼례가 몰려 옷감과 술을 찾는 이가 많다.", "Many weddings at once: cloth and wine are wanted."),
]

# What a thousand soldiers quartered in a town buy at its market a day, on top of the grain the region's larder
# feeds them: salt, wine, cloth to mend, arms worn out, medicine, remounts. The army's court pays for it.
ARMY = {"salt": 2, "wine": 2, "hemp": 2, "arms": 1, "medicine": 1, "horses": 1}

# Which manor wares are the same thing as a town commodity: what a manor sells comes onto the town's market,
# what it buys comes off it, and the town's price sets what it fetches.
WARES = {"rice": ["grain"], "fish": ["fish"], "meat": ["meat"], "wine": ["wine"], "timber": ["wood"], "stone": ["stone"],
         "ore": ["ore"], "iron": ["iron"], "arms": ["spears", "blades", "bows", "armour"]}

# How the year moves a market: percent more (or less) a town wants of a good in a season. Firewood, furs and
# warm cloth in winter, salt and jars in autumn for the pickling, grain dear in the lean spring before the
# harvest, tea and wine at the winter fires, ice-cold summer leaving furs on the shelf.
SEASONS = {"timber": {"winter": 40}, "furs": {"winter": 80, "summer": -40}, "cotton": {"winter": 30}, "hemp": {"summer": 20},
           "salt": {"autumn": 50}, "pottery": {"autumn": 30}, "rice": {"spring": 20}, "barley": {"spring": 20},
           "tea": {"winter": 25}, "wine": {"autumn": 20, "winter": 20}, "medicine": {"winter": 30}, "fish": {"summer": 15},
           "incense": {"winter": 20}, "herbs": {"spring": 20}}

# How war moves a market: percent more (or less) a town wants with an enemy at its gates (half with one in a
# neighbouring region). Townsfolk lay in grain, salt and arms; nobody buys finery with the walls manned.
WAR = {"rice": 40, "barley": 40, "salt": 30, "arms": 80, "horses": 50, "medicine": 60, "iron": 30, "timber": 20,
       "jewels": -40, "silk": -30, "porcelain": -40, "spice": -20, "books": -30, "incense": 20}

# How hard times move a market: percent more (or less) a town wants while its land suffers a drought, famine or
# plague. Folk hoard grain and salt, seek medicine, herbs and prayers, and put off finery and feasts.
HARD = {"rice": 30, "barley": 30, "salt": 20, "medicine": 100, "herbs": 60, "incense": 40,
        "wine": -30, "meat": -20, "jewels": -40, "silk": -30, "porcelain": -30, "spice": -20, "tea": -20}

# How faith moves a market: percent more a town at a holy site wants (twice that with pilgrims on the road to
# it). Pilgrims burn incense, buy scripture and charms, eat and drink at the inns.
HOLY = {"incense": 80, "books": 40, "paper": 30, "wine": 20, "tea": 20, "medicine": 20, "pottery": 15, "rice": 10}

# id, ko, en, rank, start share (per mille), idle, rises to, needs [(commodity or kind:<k>, per 1000 a day, level)], desc
CLASSES = [
    ("labourer", "품팔이", "Labourers", 0, 150, False, "farmer",
     [("kind:staple", 100, "basic"), ("salt", 2, "basic"), ("kind:cloth", 3, "comfort"), ("kind:food", 8, "comfort"), ("wine", 3, "luxury")],
     "땅 없이 품을 팔아 사는 사람들.", "People without land who live by hiring out their hands."),
    ("farmer", "농민", "Farmers", 1, 560, False, "artisan",
     [("kind:staple", 100, "basic"), ("salt", 3, "basic"), ("kind:cloth", 5, "comfort"), ("tools", 1, "comfort"), ("pottery", 2, "comfort"), ("kind:food", 10, "comfort"), ("wine", 4, "luxury"), ("incense", 1, "luxury"), ("medicine", 1, "luxury")],
     "논밭을 가는 백성. 고을의 바탕.", "The folk who till the fields; the ground the town stands on."),
    ("artisan", "장인", "Artisans", 2, 120, False, "merchant",
     [("kind:staple", 100, "basic"), ("salt", 3, "basic"), ("kind:cloth", 6, "basic"), ("tools", 3, "comfort"), ("kind:food", 15, "comfort"), ("pottery", 3, "comfort"), ("wine", 6, "luxury"), ("medicine", 2, "luxury"), ("tea", 2, "luxury")],
     "공방에서 물건을 만드는 사람들.", "Makers who work the town's workshops."),
    ("merchant", "상인", "Merchants", 3, 70, False, "gentry",
     [("kind:staple", 100, "basic"), ("salt", 4, "basic"), ("kind:cloth", 8, "basic"), ("kind:food", 20, "basic"), ("wine", 8, "comfort"), ("pottery", 4, "comfort"), ("paper", 2, "comfort"), ("medicine", 2, "comfort"), ("silk", 2, "luxury"), ("tea", 4, "luxury"), ("spice", 2, "luxury"), ("jewels", 1, "luxury")],
     "장터를 꾸리고 물건을 나르는 사람들. 교역의 손발.", "They keep the market and carry the goods; the hands and feet of trade."),
    ("clergy", "승려", "Clergy", 3, 30, False, None,
     [("kind:staple", 90, "basic"), ("kind:cloth", 5, "basic"), ("incense", 6, "comfort"), ("paper", 2, "comfort"), ("medicine", 2, "comfort"), ("books", 1, "luxury"), ("tea", 3, "luxury")],
     "절과 사당을 지키는 사람들.", "Keepers of the temples and shrines."),
    ("scholar", "선비", "Scholars", 4, 40, False, "gentry",
     [("kind:staple", 100, "basic"), ("salt", 4, "basic"), ("kind:cloth", 8, "basic"), ("kind:food", 15, "basic"), ("paper", 6, "comfort"), ("wine", 6, "comfort"), ("books", 2, "comfort"), ("tea", 5, "luxury"), ("porcelain", 1, "luxury"), ("silk", 1, "luxury")],
     "글을 읽고 가르치며 관아 일을 맡는 사람들.", "They read, teach and keep the office's papers."),
    ("gentry", "양반", "Gentry", 5, 30, True, None,
     [("kind:staple", 110, "basic"), ("kind:food", 30, "basic"), ("kind:cloth", 10, "basic"), ("salt", 5, "basic"), ("silk", 4, "comfort"), ("tea", 6, "comfort"), ("wine", 10, "comfort"), ("porcelain", 2, "comfort"), ("jewels", 2, "luxury"), ("spice", 3, "luxury"), ("furs", 2, "luxury"), ("horses", 1, "luxury")],
     "땅과 이름을 가진 집안. 일하지 않고 거느린다.", "Houses of land and name; they do not work, they keep others."),
]

# id, ko, en, slots, housing {class: people}, tier, cost, days, start, port, terrain, effects, desc
DISTRICTS = [
    ("fields", "들녘", "Fields", 4, {"farmer": 1400, "labourer": 200}, 0, 80, 20, True, False, None, [], "논밭과 목장이 펼쳐진 고을 바깥.", "Paddies and pastures around the town."),
    ("village", "마을터", "Homesteads", 2, {"farmer": 900, "labourer": 500, "artisan": 200}, 0, 60, 15, True, False, None, [], "초가가 모인 마을. 우물과 장터가 선다.", "Thatched houses around a well and a market day."),
    ("crafts", "장인방", "Crafts quarter", 4, {"artisan": 900, "labourer": 300}, 1, 150, 30, False, False, None, [], "공방과 가마가 늘어선 거리.", "A street of workshops and kilns."),
    ("market", "시전", "Market street", 3, {"merchant": 600, "labourer": 200}, 2, 200, 30, False, False, None, [("trade", 40)], "점포가 처마를 맞댄 큰 거리.", "A long street of shops under joined eaves."),
    ("harbour", "포구", "Harbour", 3, {"labourer": 500, "merchant": 200}, 1, 220, 35, False, True, None, [("trade", 60)], "배가 드나드는 나루와 부두.", "Quays where ships come and go."),
    ("mines", "광산골", "Mining camp", 3, {"labourer": 700}, 1, 160, 25, False, False, ["hills", "mountain"], [], "산비탈의 광산과 채석장.", "Mines and quarries on the slopes."),
    ("temple", "절골", "Temple quarter", 2, {"clergy": 400, "labourer": 100}, 1, 120, 25, False, False, None, [("approval", 2)], "절과 사당이 모인 조용한 골짜기.", "A quiet valley of temples and shrines."),
    ("academy", "서원골", "Academy quarter", 2, {"scholar": 450}, 3, 250, 35, False, False, None, [], "서원과 서당이 있는 글 읽는 동네.", "A neighbourhood of schools and academies."),
    ("noble", "반가", "Noble quarter", 2, {"gentry": 300, "scholar": 100, "labourer": 150}, 3, 300, 40, False, False, None, [("approval", 2, "gentry")], "기와집이 늘어선 양반 동네.", "Tiled houses of the gentry."),
]

# id, ko, en, district, class, workers, inputs, outputs, cost, days, maxLevel, tier, extra, effects, desc
W = []


def ws(id, ko, en, district, cls, workers, inputs, outputs, cost, days, tier=0, max_level=0, seed=False, goods=None,
       terrain=None, port=False, effects=None, upkeep=10, ko_desc="", en_desc=""):
    W.append(dict(id=id, ko=ko, en=en, district=district, cls=cls, workers=workers, inputs=inputs, outputs=outputs,
                  cost=cost, days=days, tier=tier, max_level=max_level, seed=seed, goods=goods, terrain=terrain,
                  port=port, effects=effects or [], upkeep=upkeep, ko_desc=ko_desc, en_desc=en_desc))


# fields
ws("paddy", "논", "Paddies", "fields", "farmer", 100, [], [("rice", 40)], 40, 15, seed=True,
   terrain=["plain", "river", "coast", "hills", "forest", "jungle"], ko_desc="물을 댄 논. 쌀이 난다.", en_desc="Flooded paddies; they yield rice.")
ws("barley_field", "보리밭", "Barley fields", "fields", "farmer", 100, [], [("barley", 44)], 35, 12, seed=True,
   ko_desc="어디서나 갈 수 있는 보리밭.", en_desc="Barley fields that can be ploughed anywhere.")
ws("fishery", "어장", "Fishery", "fields", "labourer", 60, [], [("fish", 24)], 45, 15, port=True, seed=True,
   ko_desc="그물을 치는 바닷가 어장.", en_desc="Nets cast along the shore.")
ws("river_weirs", "어살", "River weirs", "fields", "labourer", 40, [], [("fish", 12)], 30, 12, terrain=["river"], seed=True,
   ko_desc="강물에 세운 어살.", en_desc="Fish weirs across the river.")
ws("pasture", "목장", "Pasture", "fields", "farmer", 60, [], [("meat", 12)], 45, 15, terrain=["plain", "steppe", "hills", "river", "coast", "forest"], seed=True,
   ko_desc="소와 양을 치는 들.", en_desc="Grazing for cattle and sheep.")
ws("hemp_field", "삼밭", "Hemp field", "fields", "farmer", 50, [], [("hemp", 10)], 30, 12, seed=True,
   ko_desc="삼을 길러 베를 짠다.", en_desc="Hemp grown and woven at home.")
ws("cotton_field", "목화밭", "Cotton field", "fields", "farmer", 60, [], [("cotton_raw", 16)], 40, 15, tier=1,
   terrain=["plain", "river", "coast", "steppe", "desert", "jungle"], seed=True, ko_desc="목화를 기르는 밭.", en_desc="Fields of cotton.")
ws("mulberry", "뽕밭", "Mulberry grove", "fields", "farmer", 60, [], [("cocoons", 5)], 60, 20, tier=1, goods=["silk"],
   seed=True, ko_desc="누에를 치는 뽕밭.", en_desc="Mulberry trees for silkworms.")
ws("tea_garden", "차밭", "Tea garden", "fields", "farmer", 60, [], [("tea", 6)], 60, 20, tier=1, goods=["tea"],
   seed=True, ko_desc="비탈의 차밭.", en_desc="Tea bushes on the slopes.")
ws("spice_garden", "향신료밭", "Spice garden", "fields", "farmer", 50, [], [("spice", 3)], 80, 20, tier=2, goods=["spice"],
   seed=True, ko_desc="후추와 계피를 기르는 더운 땅의 밭.", en_desc="Pepper and cinnamon grown in hot country.")
ws("herb_garden", "약초밭", "Herb garden", "fields", "farmer", 40, [], [("herbs", 10)], 35, 12,
   seed=True, ko_desc="약초를 기르는 밭.", en_desc="Beds of healing herbs.")
ws("woodlot", "땔나무 숲", "Woodlot", "fields", "labourer", 40, [], [("timber", 8)], 25, 10, seed=True,
   ko_desc="땔감과 재목을 베는 숲.", en_desc="A wood cut for fuel and beams.")
ws("lumber_camp", "벌목장", "Lumber camp", "fields", "labourer", 60, [], [("timber", 20)], 50, 15, terrain=["forest", "hills", "mountain", "jungle"], seed=True,
   ko_desc="큰 나무를 베어 내는 벌목장.", en_desc="A camp felling great trees.")
ws("hunting_lodge", "사냥막", "Hunting lodge", "fields", "labourer", 30, [], [("furs", 4), ("meat", 4)], 50, 15, goods=["furs"], seed=True,
   ko_desc="털짐승을 쫓는 사냥꾼의 막.", en_desc="A lodge for trappers of fur.")
ws("stud", "마장", "Stud", "fields", "farmer", 40, [("barley", 6)], [("horses", 1)], 90, 25, tier=2, goods=["horses"],
   seed=True, ko_desc="좋은 말을 기르는 마장.", en_desc="A stud for fine horses.")
ws("salt_pan", "염전", "Salt pans", "fields", "labourer", 60, [], [("salt", 14)], 50, 15, port=True, seed=True,
   ko_desc="바닷물을 말려 소금을 얻는다.", en_desc="Seawater dried into salt.")
ws("brine_well", "소금 우물", "Brine well", "fields", "labourer", 40, [], [("salt", 10)], 50, 15, goods=["salt"], seed=True,
   ko_desc="땅속 짠물을 끓여 소금을 얻는다.", en_desc="Brine boiled into salt.")
# village
ws("well", "우물", "Well", "village", "labourer", 10, [], [], 20, 6, max_level=3, effects=[("growth", 3)], upkeep=2, seed=True,
   ko_desc="맑은 우물은 아이를 더 자라게 한다.", en_desc="Clean water raises more children.")
ws("market_day", "장터", "Market day", "village", "merchant", 20, [], [], 40, 10, effects=[("trade", 20)], seed=True,
   ko_desc="닷새마다 서는 장.", en_desc="A market every fifth day.")
ws("granary", "의창", "Granary", "village", "labourer", 20, [], [], 60, 15, effects=[("storage", 20, None, "staple"), ("spoil", -20, None, "staple")],
   ko_desc="흉년을 대비해 곡식을 쌓는다.", en_desc="Grain kept against lean years.")
# crafts
ws("brewery", "양조장", "Brewery", "crafts", "artisan", 30, [("rice", 10)], [("wine", 9)], 60, 15, seed=True,
   ko_desc="쌀로 술을 빚는다.", en_desc="Rice brewed into wine.")
ws("weaving_mill", "베틀방", "Weaving shed", "crafts", "artisan", 40, [("cotton_raw", 12)], [("cotton", 7)], 70, 20,
   seed=True, ko_desc="목화를 무명으로 짠다.", en_desc="Raw cotton woven into cloth.")
ws("silk_loom", "비단방", "Silk looms", "crafts", "artisan", 40, [("cocoons", 4)], [("silk", 2)], 120, 25, tier=2,
   seed=True, ko_desc="고치를 풀어 비단을 짠다.", en_desc="Cocoons reeled and woven into silk.")
ws("smelter", "제련소", "Smelter", "crafts", "artisan", 30, [("ore", 8), ("timber", 4)], [("iron", 4)], 90, 20, tier=1,
   seed=True, ko_desc="쇳돌을 녹여 무쇠를 얻는다.", en_desc="Ore smelted into iron.")
ws("smithy", "대장간", "Smithy", "crafts", "artisan", 30, [("iron", 3)], [("tools", 4)], 60, 15, seed=True,
   ko_desc="낫과 호미를 두드린다.", en_desc="Sickles and hoes on the anvil.")
ws("arsenal", "병기창", "Arsenal", "crafts", "artisan", 40, [("iron", 6), ("timber", 2)], [("arms", 3)], 140, 25, tier=2,
   seed=True, ko_desc="창과 칼과 활을 만든다.", en_desc="Spears, blades and bows.")
ws("pottery_kiln", "옹기가마", "Pottery kiln", "crafts", "artisan", 30, [("timber", 2)], [("pottery", 12)], 50, 12, seed=True,
   ko_desc="장독과 그릇을 굽는다.", en_desc="Jars and bowls fired in the kiln.")
ws("porcelain_kiln", "자기 가마", "Porcelain kiln", "crafts", "artisan", 40, [("timber", 4), ("stone", 2)], [("porcelain", 2)], 160, 30, tier=3,
   ko_desc="높은 불로 맑은 자기를 굽는다.", en_desc="High fires for clear porcelain.")
ws("paper_mill", "한지방", "Paper mill", "crafts", "artisan", 30, [("timber", 4)], [("paper", 6)], 70, 15, tier=1,
   seed=True, ko_desc="닥나무를 두드려 종이를 뜬다.", en_desc="Mulberry bark beaten into paper.")
ws("press", "책방", "Printing house", "crafts", "scholar", 20, [("paper", 6)], [("books", 2)], 150, 25, tier=3,
   ko_desc="목판으로 책을 찍는다.", en_desc="Books printed from woodblocks.")
ws("goldsmith", "세공방", "Goldsmith", "crafts", "artisan", 20, [("iron", 1)], [("jewels", 1)], 200, 30, tier=3, goods=["gems", "gold", "pearls", "ivory"],
   seed=True, ko_desc="보석과 금으로 패물을 다듬는다.", en_desc="Gems and gold worked into jewellery.")
ws("incense_house", "향방", "Incense house", "crafts", "artisan", 20, [("timber", 2)], [("incense", 5)], 50, 12, tier=1,
   seed=True, ko_desc="향나무를 빻아 향을 만든다.", en_desc="Fragrant wood ground into incense.")
ws("apothecary", "약방", "Apothecary", "crafts", "artisan", 20, [("herbs", 8)], [("medicine", 4)], 70, 15, tier=1,
   seed=True, ko_desc="약초를 달여 탕약을 짓는다.", en_desc="Herbs brewed into remedies.")
# mines
ws("iron_mine", "철광", "Iron mine", "mines", "labourer", 80, [("tools", 1)], [("ore", 14)], 90, 20, goods=["iron"], seed=True,
   ko_desc="쇳돌을 캐는 갱도.", en_desc="Shafts dug for iron ore.")
ws("bog_iron", "토철 캐기", "Bog iron", "mines", "labourer", 60, [], [("ore", 5)], 50, 15, seed=True,
   ko_desc="개울 바닥의 토철을 거른다.", en_desc="Ore sifted from stream beds.")
ws("quarry", "채석장", "Quarry", "mines", "labourer", 60, [], [("stone", 14)], 50, 15, seed=True,
   ko_desc="바위를 쪼개 돌을 뜬다.", en_desc="Rock split into building stone.")
ws("gem_pit", "보석굴", "Gem pit", "mines", "labourer", 40, [("tools", 1)], [("jewels", 1)], 180, 30, tier=2, goods=["gems", "gold"],
   seed=True, ko_desc="광맥에서 보석과 금을 찾는다.", en_desc="Veins searched for gems and gold.")
# market
ws("shops", "점포", "Shops", "market", "merchant", 50, [], [], 80, 15, effects=[("trade", 30), ("tax", 3)],
   ko_desc="물건을 벌여 놓은 점포.", en_desc="Shops with goods laid out.")
ws("inn", "객주집", "Brokers' inn", "market", "merchant", 30, [("wine", 2)], [], 100, 20, effects=[("trade", 50)],
   ko_desc="먼 길 온 상인이 묵고 물건을 맡기는 곳.", en_desc="Where travelling merchants lodge and leave their goods.")
ws("warehouse", "창고", "Warehouse", "market", "labourer", 30, [], [], 90, 20, effects=[("storage", 25), ("spoil", -30)],
   ko_desc="물건을 오래 쌓아 둔다.", en_desc="Goods kept long and dry.")
ws("teahouse", "찻집", "Teahouse", "market", "merchant", 20, [("tea", 2)], [], 80, 15, tier=3, effects=[("approval", 4, "merchant"), ("approval", 3, "scholar")],
   ko_desc="차를 마시며 소식을 나눈다.", en_desc="News traded over tea.")
ws("mint", "전환국", "Money changer", "market", "merchant", 30, [], [], 200, 30, tier=4, max_level=3, effects=[("tax", 8), ("trade", 40)],
   ko_desc="돈을 바꾸고 빌려준다.", en_desc="Coin changed and lent.")
# harbour
ws("wharf", "부두", "Wharf", "harbour", "labourer", 80, [], [], 90, 20, effects=[("trade", 80)],
   ko_desc="큰 배가 대는 부두.", en_desc="Quays for great ships.")
ws("shipyard", "조선소", "Shipyard", "harbour", "artisan", 40, [("timber", 8)], [], 150, 30, tier=2, effects=[("trade", 50)],
   ko_desc="배를 짓고 고친다.", en_desc="Ships built and mended.")
ws("lighthouse", "봉수대", "Beacon tower", "harbour", "labourer", 10, [("timber", 1)], [], 120, 25, tier=3, max_level=1, effects=[("trade", 60), ("order", 2)],
   ko_desc="밤바다를 비추는 봉화.", en_desc="A fire to guide ships by night.")
# temple
ws("shrine", "사당", "Shrine", "temple", "clergy", 30, [("incense", 2)], [], 60, 15, effects=[("approval", 3)],
   seed=True, ko_desc="조상과 신령을 모신다.", en_desc="Ancestors and spirits honoured.")
ws("great_temple", "큰절", "Great temple", "temple", "clergy", 60, [("incense", 4)], [], 200, 40, tier=3, effects=[("approval", 4), ("order", 2), ("growth", 2)],
   ko_desc="큰 법당과 탑이 선 절.", en_desc="A temple with a great hall and a pagoda.")
ws("infirmary", "활인서", "Infirmary", "temple", "clergy", 20, [("medicine", 2)], [], 90, 20, tier=2, effects=[("growth", 4), ("approval", 2, "labourer")],
   ko_desc="아픈 이를 거두어 돌본다.", en_desc="The sick taken in and nursed.")
# academy
ws("village_school", "서당", "Village school", "academy", "scholar", 20, [("paper", 2)], [], 60, 15, effects=[("promotion", 20), ("approval", 4, "scholar")],
   seed=True, ko_desc="아이들이 글을 배운다.", en_desc="Children learn their letters.")
ws("academy", "서원", "Academy", "academy", "scholar", 40, [("books", 1), ("paper", 2)], [], 220, 40, tier=4, effects=[("promotion", 40), ("approval", 6, "scholar"), ("order", 1)],
   ko_desc="이름난 선생을 모신 서원.", en_desc="An academy around a famous master.")
# noble
ws("tiled_house", "기와집", "Tiled houses", "noble", "labourer", 10, [], [], 120, 25, effects=[("housing", 120, "gentry"), ("approval", 2, "gentry")],
   ko_desc="양반이 사는 기와집.", en_desc="Tiled houses for the gentry.")
ws("garden", "정원", "Garden", "noble", "labourer", 20, [], [], 100, 20, tier=4, effects=[("approval", 6, "gentry")],
   ko_desc="연못과 정자가 있는 정원.", en_desc="A garden with a pond and a pavilion.")

# id, ko, en, ability, tier, salary (pun a day), effects at ability 100, desc
OFFICES = [
    ("ibang", "이방", "Chief clerk", "governance", 0, 20, [("tax", 20), ("corruption", -10)], "아전의 우두머리. 세금 장부를 맡는다.", "Head of the clerks; keeps the tax rolls."),
    ("hobang", "호방", "Census clerk", "governance", 1, 20, [("growth", 6), ("storage", 20)], "호적과 곳간을 맡는다.", "Keeps the census and the storehouses."),
    ("yebang", "예방", "Rites clerk", "charm", 1, 20, [("approval", 8), ("promotion", 30)], "제사와 잔치, 선비의 일을 맡는다.", "Rites, feasts and the scholars' affairs."),
    ("byeongbang", "병방", "Watch clerk", "command", 1, 20, [("order", 6), ("approval", 2)], "포졸과 성문을 맡는다.", "The watch and the gates."),
    ("hyeongbang", "형방", "Justice clerk", "wisdom", 2, 20, [("corruption", -15), ("order", 4)], "송사와 옥을 맡는다.", "Lawsuits and the jail."),
    ("gongbang", "공방", "Works clerk", "wisdom", 1, 20, [("build", 30), ("output", 8)], "공사와 공방을 맡는다.", "Works and workshops."),
    ("pyeongsi", "평시서", "Market inspector", "charm", 2, 25, [("trade", 80), ("spoil", -20)], "장터의 됫박과 값을 살핀다.", "Measures and prices at the market."),
]

# id, ko, en, group, tier, upkeep (pun a day), port, effects, approvals [(class or None, value)], desc
POLICIES = [
    ("relief", "진휼", "Famine relief", "relief", 0, 300, False, [("storage", 15, None, "staple")], [("labourer", 8), ("farmer", 6)], "굶는 이에게 곡식을 푼다.", "Grain handed out to the hungry."),
    ("ever_normal", "상평창", "Ever-normal granary", "relief", 2, 200, False, [("storage", 40, None, "staple"), ("spoil", -15, None, "staple"), ("speculation", -50)], [("farmer", 3)], "싸게 사들이고 비싸게 풀어 쌀값을 고르게 한다.", "Grain bought cheap and sold dear to keep its price level."),
    ("free_market", "통공", "Open trade", "market", 2, 0, False, [("trade", 60)], [("merchant", 6), ("artisan", -3)], "누구나 장사를 하게 한다.", "Anyone may sell."),
    ("monopoly", "금난전권", "Market charter", "market", 2, 0, False, [("tax", 15), ("trade", -30)], [("merchant", 8), ("labourer", -6)], "시전 상인에게 장사를 몰아준다.", "Trade reserved for the chartered shops."),
    ("village_compact", "향약", "Village compact", "local", 1, 100, False, [("order", 5), ("corruption", -5)], [("farmer", 4)], "이웃끼리 서로 돕고 다스리는 약속.", "Neighbours pledge to help and police one another."),
    ("corvee", "부역", "Corvée", "labour", 0, 0, False, [("build", 40)], [("labourer", -8), ("farmer", -6)], "백성을 공사에 부린다.", "Commoners drafted for the works."),
    ("encourage_farming", "권농", "Encourage farming", "focus", 0, 200, False, [("output", 15, None, "staple")], [("farmer", 3)], "씨앗과 소를 빌려준다.", "Seed and oxen lent out."),
    ("encourage_crafts", "공장 장려", "Encourage crafts", "focus", 1, 200, False, [("output", 15, "artisan")], [("artisan", 4)], "공방에 숯과 쇠를 대어 준다.", "Charcoal and iron supplied to the workshops."),
    ("learning", "흥학", "Promote learning", "focus", 2, 300, False, [("promotion", 40)], [("scholar", 6)], "서당과 서원을 돕는다.", "Schools and academies endowed."),
    ("frugality", "검약령", "Frugality", "spending", 0, 0, False, [("upkeep", -25)], [("gentry", -8), ("merchant", -4)], "사치를 금하고 씀씀이를 줄인다.", "Luxury forbidden and spending cut."),
    ("festivals", "고을 잔치", "Town festivals", "spending", 1, 600, False, [], [(None, 6)], "철마다 고을 잔치를 연다.", "A feast for the town every season."),
    ("forbid_hoarding", "매점 금지", "Ban on hoarding", "grain", 1, 100, False, [("speculation", -100), ("trade", -10)], [("labourer", 4), ("farmer", 2), ("merchant", -6)], "곡식을 사 쌓아 두고 값을 올리는 짓을 금한다.", "Buying up grain to hold back for a higher price is forbidden."),
    ("grain_exchange", "미곡 객주 허가", "Licensed grain brokers", "grain", 2, 0, False, [("speculation", 50), ("trade", 30), ("tax", 5)], [("merchant", 6), ("labourer", -4)], "곡식 거간을 허가하고 세를 받는다.", "Grain brokers licensed and taxed."),
    ("open_ports", "개항", "Open ports", "port", 3, 0, True, [("trade", 100)], [("merchant", 5)], "먼 나라 배를 받아들인다.", "Foreign ships made welcome."),
    ("closed_ports", "해금", "Closed seas", "port", 1, 0, True, [("trade", -50), ("order", 3), ("piracy", -40)], [("merchant", -6)], "바다를 막아 바깥 배를 들이지 않는다.", "The sea shut to foreign ships."),
    ("sea_patrol", "수군 순라", "Sea patrols", "navy", 2, 80, True, [("piracy", -70)], [("merchant", 4)], "수군 배가 뱃길을 돌며 해적을 쫓는다.", "Navy boats ride the sea roads and drive off pirates."),
    ("letters_of_marque", "사략 허가", "Letters of marque", "navy", 2, 0, True, [("piracy", 60), ("tax", 8)], [("merchant", -8), ("labourer", 2)], "뱃사람에게 남의 배를 털 허가장을 팔고 몫을 받는다.", "Sells sailors leave to rob others' ships, for a share."),
]

# id, ko, en, class, workshops, min people, min levels, effects, charter effects, wants policy, desc
GUILDS = [
    ("gaekju", "객주", "Brokers", "merchant", ["inn", "shops"], 250, 3, [("trade", 40)], [("trade", 60), ("tax", 5)], "monopoly", "물건을 맡아 팔고 돈을 빌려주는 큰 상인들.", "Great merchants who broker goods and lend coin."),
    ("bobusang", "보부상", "Pedlars", "merchant", ["market_day"], 120, 2, [("trade", 25)], [("trade", 40), ("order", 2)], "free_market", "장터를 도는 등짐장수와 봇짐장수.", "Pedlars who walk from market to market."),
    ("smiths", "야장계", "Smiths' fellowship", "artisan", ["smithy", "arsenal", "smelter"], 150, 3, [("output", 10, "artisan")], [("output", 15, "artisan")], "encourage_crafts", "대장장이와 제련공의 계.", "A fellowship of smiths and smelters."),
    ("weavers", "직조계", "Weavers' fellowship", "artisan", ["weaving_mill", "silk_loom"], 150, 2, [("output", 10, None, "cloth")], [("output", 20, None, "luxury")], "encourage_crafts", "베 짜는 사람들의 계.", "A fellowship of weavers."),
    ("temple_circle", "사찰계", "Temple circle", "clergy", ["shrine", "great_temple"], 60, 2, [("approval", 3)], [("approval", 3), ("growth", 2)], "festivals", "절을 돕는 신도의 모임.", "Lay believers who keep the temples."),
    ("boatmen", "선주계", "Shipmasters", "labourer", ["wharf", "shipyard", "fishery"], 300, 3, [("trade", 40)], [("trade", 60)], "open_ports", "배를 가진 사람들의 계.", "A fellowship of ship owners."),
    ("dure", "두레", "Dure", "farmer", ["paddy", "barley_field"], 1200, 6, [("output", 5, None, "staple")], [("output", 10, None, "staple"), ("approval", 2, "farmer")], "relief", "모내기와 김매기를 함께하는 농민의 모임.", "Farmers who plant and weed together."),
]

# id, ko, en, base, class, kind/commodity, levels [(rate, approval)], default, approval class, desc
TAXES = [
    ("land", "전세", "Land tax", "output", "farmer", None, [(0, 6), (25, 2), (50, 0), (80, -6), (120, -14)], 2, "farmer", "농민이 거둔 것의 몫을 걷는다(천분율).", "A share of what the farmers reap (per mille)."),
    ("craft", "공장세", "Workshop tax", "output", "artisan", None, [(0, 5), (40, 1), (80, 0), (130, -6), (200, -14)], 2, "artisan", "공방이 만든 것의 몫을 걷는다(천분율).", "A share of what the workshops make (per mille)."),
    ("household", "호포", "Household levy", "head", None, None, [(0, 4), (30, 1), (60, 0), (100, -5), (150, -12)], 2, None, "집집마다 천 명당 푼을 걷는다.", "Pun per thousand people from every household."),
    ("toll", "상세", "Market toll", "trade", None, None, [(0, 5), (20, 2), (50, 0), (80, -5), (120, -12)], 2, "merchant", "드나드는 물건 값의 몫을 걷는다(천분율).", "A share of the worth of goods coming and going (per mille)."),
    ("salt", "염세", "Salt tax", "sales", None, "salt", [(0, 2), (100, 0), (250, -3), (400, -8)], 1, None, "팔리는 소금 값의 몫을 걷는다(천분율).", "A share of the worth of the salt sold (per mille)."),
]

# id, ko, en, rank, population, districts, desc
TIERS = [
    ("hamlet", "마을", "Hamlet", 0, 0, 8),
    ("village", "촌", "Village", 1, 1500, 15),
    ("town", "읍", "Town", 2, 4000, 18),
    ("county", "현", "County seat", 3, 9000, 26),
    ("prefecture", "군", "Prefecture", 4, 18000, 36),
    ("province", "주", "Provincial city", 5, 32000, 52),
    ("great_city", "부", "Great city", 6, 55000, 76),
    ("metropolis", "도읍", "Metropolis", 7, 90000, 112),
]


# id, ko, en, commodity, workshop, levels (of the workshop in the town), terrain, goods (any), output %, premium %, desc
SPECIALTIES = [
    ("highland_tea", "운무차", "Cloudmist tea", "tea", "tea_garden", 3, ["hills", "mountain"], [], 25, 60,
     "안개 낀 산비탈에서 딴 차. 먼 고을 사람들이 이름만 듣고 찾는다.", "Tea from misty slopes; far towns ask for it by name."),
    ("river_rice", "강변 햅쌀", "Riverbank rice", "rice", "paddy", 8, ["river", "plain"], [], 15, 25,
     "큰 강이 실어 온 흙에서 자란 쌀.", "Rice grown in the silt the great river brings."),
    ("sea_salt", "갯바람 소금", "Seawind salt", "salt", "salt_pan", 3, ["coast"], [], 20, 40,
     "갯바람에 말린 굵은 소금.", "Coarse salt dried in the sea wind."),
    ("rock_salt", "암염", "Rock salt", "salt", "brine_well", 3, ["desert", "steppe", "mountain"], ["salt"], 20, 40,
     "땅속 깊은 우물에서 끓인 붉은 소금.", "Red salt boiled from deep wells."),
    ("cloud_silk", "구름비단", "Cloud silk", "silk", "silk_loom", 2, [], ["silk"], 25, 80,
     "구름처럼 가볍다는 비단.", "Silk said to be light as cloud."),
    ("celadon", "비색 자기", "Kingfisher porcelain", "porcelain", "porcelain_kiln", 2, ["hills", "river", "mountain"], [], 20, 90,
     "물총새 빛이 도는 자기.", "Porcelain with a kingfisher sheen."),
    ("steppe_horses", "초원 준마", "Steppe chargers", "horses", "stud", 2, ["steppe", "plain"], ["horses"], 30, 70,
     "하루에 천 리를 간다는 초원의 말.", "Steppe horses said to run a thousand li a day."),
    ("northern_furs", "설원 모피", "Snowfield furs", "furs", "hunting_lodge", 3, ["forest", "mountain"], ["furs"], 25, 60,
     "눈 덮인 숲에서 잡은 두툼한 털가죽.", "Thick pelts from snowbound woods."),
    ("forge_blades", "명장 도검", "Mastersmith blades", "arms", "arsenal", 3, ["hills", "mountain"], ["iron"], 25, 50,
     "쇠 좋은 고을의 대장장이가 벼린 칼.", "Blades forged where the iron is good."),
    ("jungle_spice", "밀림 향신료", "Jungle spice", "spice", "spice_garden", 2, ["jungle"], ["spice"], 20, 60,
     "밀림 깊은 곳에서 거둔 향신료.", "Spices gathered deep in the jungle."),
    ("pearl_jewels", "진주 패물", "Pearl jewellery", "jewels", "goldsmith", 2, ["coast"], ["pearls"], 25, 80,
     "바다 진주를 꿰어 만든 패물.", "Jewellery strung with sea pearls."),
    ("mountain_herbs", "산삼 탕약", "Mountain ginseng remedy", "medicine", "apothecary", 2, ["mountain", "forest"], [], 20, 60,
     "깊은 산 약초로 달인 탕약.", "Remedies brewed from deep-mountain roots."),
    ("old_brew", "명주", "Famous brew", "wine", "brewery", 4, ["river", "plain", "hills"], [], 15, 40,
     "좋은 물과 쌀로 빚은 이름난 술.", "Wine famous for its water and rice."),
    ("scholar_books", "서원 판본", "Academy editions", "books", "press", 2, [], [], 20, 50,
     "이름난 서원에서 찍은 책.", "Books printed by a famous academy."),
]


def mod(effect):
    stat, value = effect[0], effect[1]
    out = {"stat": stat, "value": value}
    if len(effect) > 2 and effect[2]:
        out["class"] = f"{NS}:class/{effect[2]}"
    if len(effect) > 3 and effect[3]:
        out["kind"] = effect[3]
    return out


def amounts(items):
    return [{"commodity": f"{NS}:commodity/{c}", "amount": a} for c, a in items]


def materials(cost, timber, stone, iron):
    """What a work uses up in all (a workshop's first level; later levels scale like the silver): timber and stone, iron from tier 2."""
    out = [{"commodity": f"{NS}:commodity/timber", "amount": max(1, cost // timber)},
           {"commodity": f"{NS}:commodity/stone", "amount": max(1, cost // stone)}]
    if iron:
        out.append({"commodity": f"{NS}:commodity/iron", "amount": max(1, cost // iron)})
    return out


def write(folder, name, data, root):
    path = os.path.join(root, NS, folder)
    os.makedirs(path, exist_ok=True)
    with open(os.path.join(path, name + ".json"), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    root = args.content
    for folder in ["commodities", "classes", "districts", "workshops", "offices", "policies", "guilds", "taxes", "tiers", "specialties", "shocks"]:
        shutil.rmtree(os.path.join(root, NS, folder), ignore_errors=True)

    for (id, ko, en, kind, tier, price, spoil, good, dko, den) in COMMODITIES:
        d = {"id": f"{NS}:commodity/{id}", "names": loc(ko, en), "description": loc(dko, den), "kind": kind, "tier": tier, "price": price}
        if spoil:
            d["spoil"] = spoil
        if good:
            d["good"] = f"{NS}:good/{good}"
        if id in ARMY:
            d["army"] = ARMY[id]
        if id in WARES:
            d["wares"] = [f"{NS}:ware/{w}" for w in WARES[id]]
        if id in SEASONS:
            d["seasons"] = SEASONS[id]
        if id in WAR:
            d["war"] = WAR[id]
        if id in HARD:
            d["hard"] = HARD[id]
        if id in HOLY:
            d["holy"] = HOLY[id]
        write("commodities", id, d, root)

    for (id, ko, en, rank, share, idle, rises, needs, dko, den) in CLASSES:
        n = []
        for what, per, level in needs:
            entry = {"amount": per, "level": level}
            if what.startswith("kind:"):
                entry["kind"] = what[5:]
            else:
                entry["commodity"] = f"{NS}:commodity/{what}"
            n.append(entry)
        d = {"id": f"{NS}:class/{id}", "names": loc(ko, en), "description": loc(dko, den), "rank": rank, "share": share, "needs": n}
        if idle:
            d["idle"] = True
        if id == "labourer":
            d["builds"] = True
        if id == "merchant":
            d["trades"] = True
        if rises:
            d["risesTo"] = f"{NS}:class/{rises}"
        write("classes", id, d, root)

    for (id, ko, en, slots, housing, tier, cost, days, start, port, terrain, effects, dko, den) in DISTRICTS:
        d = {"id": f"{NS}:district/{id}", "names": loc(ko, en), "description": loc(dko, den), "slots": slots,
             "housing": [{"class": f"{NS}:class/{c}", "people": p} for c, p in housing.items()], "tier": tier, "cost": cost, "days": days}
        if start:
            d["start"] = True
        if port:
            d["port"] = True
        if terrain:
            d["terrain"] = terrain
        if effects:
            d["effects"] = [mod(e) for e in effects]
        d["materials"] = materials(cost, 4, 3, 0)
        d["labour"] = cost * 2
        write("districts", id, d, root)

    for w in W:
        d = {"id": f"{NS}:workshop/{w['id']}", "names": loc(w["ko"], w["en"]), "description": loc(w["ko_desc"], w["en_desc"]),
             "district": f"{NS}:district/{w['district']}", "class": f"{NS}:class/{w['cls']}", "workers": w["workers"],
             "cost": w["cost"], "days": w["days"], "upkeep": w["upkeep"]}
        if w["inputs"]:
            d["inputs"] = amounts(w["inputs"])
        if w["outputs"]:
            d["outputs"] = amounts(w["outputs"])
        if w["tier"]:
            d["tier"] = w["tier"]
        if w["max_level"]:
            d["maxLevel"] = w["max_level"]
        if w["seed"]:
            d["seed"] = True
        if w["goods"]:
            d["goods"] = [f"{NS}:good/{g}" for g in w["goods"]]
        if w["terrain"]:
            d["terrain"] = w["terrain"]
        if w["port"]:
            d["port"] = True
        if w["effects"]:
            d["effects"] = [mod(e) for e in w["effects"]]
        d["materials"] = materials(w["cost"], 5, 8, 20 if w["tier"] >= 2 else 0)
        d["labour"] = w["cost"]
        write("workshops", w["id"], d, root)

    for (id, ko, en, ability, tier, salary, effects, dko, den) in OFFICES:
        d = {"id": f"{NS}:office/{id}", "names": loc(ko, en), "description": loc(dko, den), "ability": ability, "salary": salary,
             "effects": [mod(e) for e in effects]}
        if tier:
            d["tier"] = tier
        write("offices", id, d, root)

    for (id, ko, en, group, tier, upkeep, port, effects, approvals, dko, den) in POLICIES:
        d = {"id": f"{NS}:policy/{id}", "names": loc(ko, en), "description": loc(dko, den), "group": group}
        if tier:
            d["tier"] = tier
        if upkeep:
            d["upkeep"] = upkeep
        if port:
            d["port"] = True
        if effects:
            d["effects"] = [mod(e) for e in effects]
        d["approval"] = [({"class": f"{NS}:class/{c}"} if c else {}) | {"value": v} for c, v in approvals]
        write("policies", id, d, root)

    for (id, ko, en, cls, workshops, people, levels, effects, charter, wants, dko, den) in GUILDS:
        d = {"id": f"{NS}:guild/{id}", "names": loc(ko, en), "description": loc(dko, den), "class": f"{NS}:class/{cls}",
             "workshops": [f"{NS}:workshop/{w}" for w in workshops], "people": people, "levels": levels,
             "effects": [mod(e) for e in effects], "charter": [mod(e) for e in charter], "wants": f"{NS}:policy/{wants}"}
        write("guilds", id, d, root)

    for (id, ko, en, base, cls, target, levels, default, approval_class, dko, den) in TAXES:
        d = {"id": f"{NS}:tax/{id}", "names": loc(ko, en), "description": loc(dko, den), "base": base,
             "levels": [{"rate": r, "approval": a} for r, a in levels], "default": default}
        if cls:
            d["class"] = f"{NS}:class/{cls}"
        if target:
            d["commodity"] = f"{NS}:commodity/{target}"
        if approval_class:
            d["approvalClass"] = f"{NS}:class/{approval_class}"
        write("taxes", id, d, root)

    for (id, ko, en, rank, population, districts) in TIERS:
        d = {"id": f"{NS}:tier/{id}", "names": loc(ko, en), "rank": rank, "population": population, "districts": districts}
        write("tiers", id, d, root)

    for (id, ko, en, commodity, workshop, levels, terrain, goods, output, premium, dko, den) in SPECIALTIES:
        d = {"id": f"{NS}:specialty/{id}", "names": loc(ko, en), "description": loc(dko, den), "commodity": f"{NS}:commodity/{commodity}",
             "workshop": f"{NS}:workshop/{workshop}", "levels": levels, "output": output, "premium": premium}
        if terrain:
            d["terrain"] = terrain
        if goods:
            d["goods"] = [f"{NS}:good/{g}" for g in goods]
        write("specialties", id, d, root)

    for (id, ko, en, target, stock, demand, days, weight, port, dko, den) in SHOCKS:
        d = {"id": f"{NS}:shock/{id}", "names": loc(ko, en), "description": loc(dko, den), "days": days, "weight": weight}
        if target.startswith("kind:"):
            d["kind"] = target[5:]
        else:
            d["commodity"] = f"{NS}:commodity/{target}"
        if stock:
            d["stock"] = stock
        if demand:
            d["demand"] = demand
        if port:
            d["port"] = True
        write("shocks", id, d, root)

    print(f"{len(SHOCKS)} shocks, {len(SPECIALTIES)} specialties, {len(COMMODITIES)} commodities, {len(CLASSES)} classes, {len(DISTRICTS)} districts, {len(W)} workshops, "
          f"{len(OFFICES)} offices, {len(POLICIES)} policies, {len(GUILDS)} guilds, {len(TAXES)} taxes, {len(TIERS)} tiers")


if __name__ == "__main__":
    main()
