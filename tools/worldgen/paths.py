"""Culture paths for the cultures beyond Hanul: three doctrines on tiers 2-4 (the last one the apex) and the wonder
that the apex unlocks, in the shape of the realm layer's content/core/doctrines and content/core/buildings.

Each doctrine is (name, branch, ko, en, description ko, description en, effects); an effect is (stat, value) or
(stat, value, terrain). Tier 2 builds on the branch's tier-1 doctrine, tier 3 on the culture's tier 2 and the branch's
common tier-2 doctrine, the apex on the culture's tier 3 and the branch's common tier-3 doctrine.
"""
from __future__ import annotations

TIER1 = {"war": "fortification", "statecraft": "codified_law", "economy": "land_reform", "learning": "scholarship"}
TIER2 = {"war": "conscription", "statecraft": "bureaucracy", "economy": "commerce", "learning": "state_schools"}
TIER3 = {"war": "logistics", "statecraft": "centralisation", "economy": "coinage_reform", "learning": "natural_philosophy"}
COST = {2: 130, 3: 220, 4: 360}

PATHS = {
    "seorihol": dict(
        doctrines=[
            ("longship_levy", "war", "긴배 징집", "Longship Levy", "노 젓는 자리마다 창 한 자루.", "A spear for every oar bench.", [("recruits", 20, "coast"), ("rest", 2)]),
            ("ice_oaths", "statecraft", "얼음 맹세", "Ice Oaths", "오로라 아래 맹세는 녹지 않는다.", "An oath sworn under the aurora does not thaw.", [("order", 5)]),
            ("aurora_compact", "statecraft", "오로라 대맹약", "The Aurora Compact", "모든 홀이 한 맹세 아래 선다. 오로라 맹세탑을 세울 수 있다.", "Every hall stands under one oath; the Aurora Oath-Spire may be raised.", [("order", 4), ("walls", 1, "coast")]),
        ],
        wonder=("aurora_spire", "오로라 맹세탑", "Aurora Oath-Spire", "피오르 끝 얼음벼랑 위에 모든 맹세를 새긴 탑을 올린다.", "Atop the ice cliff at the fjord's end rises a spire carved with every oath.", [("order", 8), ("recruits", 15)]),
    ),
    "dolme_deephold": dict(
        doctrines=[
            ("deep_vaults", "war", "깊은 굴방", "Deep Vaults", "산 속 굴방은 포위를 모른다.", "A vault inside the mountain knows no siege.", [("walls", 1, "mountain"), ("walls", 1, "hills")]),
            ("vein_forges", "economy", "맥의 대장간", "Vein Forges", "바위의 맥을 따라 쇠가 흐른다.", "Iron runs along the veins of the rock.", [("income", 15, "mountain"), ("income", 5)]),
            ("stone_memory", "learning", "돌의 기억", "Memory of Stone", "돌은 모든 것을 기억한다. 만대의 굴전을 세울 수 있다.", "Stone remembers everything; the Hall of Ten Thousand Ages may be raised.", [("learning", 3), ("order", 3)]),
        ],
        wonder=("ageless_hall", "만대의 굴전", "Hall of Ten Thousand Ages", "산뿌리까지 파 내려간 굴전에 조상의 이름을 모두 새긴다.", "A hall dug to the mountain's root holds every ancestor's name.", [("walls", 2), ("order", 8)]),
    ),
    "barga_clans": dict(
        doctrines=[
            ("snow_raiders", "war", "눈보라 약탈", "Blizzard Raiders", "눈보라는 바르가의 망토다.", "The blizzard is the Barga's cloak.", [("rest", 3)]),
            ("giant_moot", "statecraft", "거인 회합", "Moot of Giants", "가장 큰 자가 아니라 가장 오래 버틴 자가 말한다.", "Not the tallest but the longest-standing speaks.", [("edict_slots", 1), ("order", 3)]),
            ("frost_sagas", "war", "서리 서사", "The Frost Sagas", "모든 부족이 한 노래를 부른다. 서리거인의 왕좌를 세울 수 있다.", "Every clan sings one song; the Frost Giant Throne may be raised.", [("recruits", 25), ("rest", 2)]),
        ],
        wonder=("frost_throne", "서리거인의 왕좌", "Frost Giant Throne", "빙하를 깎아 만든 왕좌. 그 앞에서 모든 부족이 무릎을 꿇는다.", "A throne hewn from the glacier, before which every clan kneels.", [("recruits", 20), ("order", 8)]),
    ),
    "moraeiri_pack": dict(
        doctrines=[
            ("dune_runners", "war", "모래 달음", "Dune Runners", "무리는 모래 위에서 지치지 않는다.", "The pack does not tire on the sand.", [("rest", 3), ("recruits", 10, "desert")]),
            ("howl_council", "statecraft", "울음 회의", "Council of Howls", "달밤의 울음이 무리의 뜻을 모은다.", "The moonlit howl gathers the will of the pack.", [("order", 5)]),
            ("moon_pact", "statecraft", "달의 계약", "The Moon Pact", "모든 무리가 한 달 아래 짖는다. 달울음 바위를 세울 수 있다.", "Every pack howls under one moon; the Moonhowl Rock may be raised.", [("order", 4), ("food", 10)]),
        ],
        wonder=("moonhowl_rock", "달울음 바위", "Moonhowl Rock", "사막 한가운데 붉은 바위에 무리의 발자국을 새긴다.", "On a red rock amid the desert the packs press their pawprints.", [("order", 8), ("recruits", 15)]),
    ),
    "byeotnuri": dict(
        doctrines=[
            ("sun_granaries", "economy", "햇볕 곳간", "Sun Granaries", "볕이 드는 곳에 곳간이 선다.", "Where the sun falls, a granary rises.", [("food", 20), ("growth", 1)]),
            ("gilded_roads", "economy", "금빛 길", "Gilded Roads", "금을 실은 수레가 왕국을 잇는다.", "Gold-laden carts bind the kingdom together.", [("income", 15), ("silver", 3)]),
            ("noon_mandate", "statecraft", "정오의 위임", "The Noon Mandate", "해가 가장 높을 때 왕이 말한다. 정오의 금탑을 세울 수 있다.", "The king speaks when the sun stands highest; the Noon Gold Tower may be raised.", [("order", 4), ("income", 5)]),
        ],
        wonder=("noon_tower", "정오의 금탑", "Noon Gold Tower", "그림자가 지지 않는 금빛 탑. 볕누리의 모든 길이 이곳에서 시작한다.", "A golden tower that casts no shadow at noon; every road of Byeotnuri begins here.", [("income", 15), ("order", 8)]),
    ),
    "garam_thrones": dict(
        doctrines=[
            ("river_levees", "economy", "강둑 쌓기", "River Levees", "강을 다스리는 자가 땅을 다스린다.", "Who rules the river rules the land.", [("food", 15, "river"), ("growth", 1)]),
            ("twin_thrones", "statecraft", "두 왕좌", "The Twin Thrones", "위의 강과 아래의 강에 왕좌가 하나씩.", "A throne for the upper river and one for the lower.", [("order", 5), ("edict_slots", 1)]),
            ("flood_rites", "learning", "범람의 의례", "Rites of the Flood", "물이 차오르는 날을 셈하는 자가 왕이다. 범람의 신전을 세울 수 있다.", "Who reckons the day of the flood is king; the Flood Temple may be raised.", [("learning", 3), ("food", 10)]),
        ],
        wonder=("flood_temple", "범람의 신전", "Flood Temple", "강물이 해마다 닿는 선 위에 세운 거대한 신전.", "A vast temple raised exactly on the line the yearly flood reaches.", [("food", 20), ("order", 8)]),
    ),
    "hornwind": dict(
        doctrines=[
            ("horn_relays", "war", "뿔나팔 전령", "Horn Relays", "뿔나팔 소리가 말보다 빠르다.", "The horn's call outruns the horse.", [("rest", 3)]),
            ("wind_herds", "economy", "바람 떼", "Wind Herds", "떼는 바람을 따라 풀을 찾는다.", "The herds follow the wind to the grass.", [("food", 15), ("recruits", 15, "steppe")]),
            ("great_gallop", "war", "큰 달음", "The Great Gallop", "모든 부족이 한 방향으로 달린다. 바람뿔 제단을 세울 수 있다.", "Every tribe rides one way; the Windhorn Altar may be raised.", [("rest", 2), ("recruits", 15)]),
        ],
        wonder=("windhorn_altar", "바람뿔 제단", "Windhorn Altar", "초원 언덕 위 거대한 뿔. 바람이 불면 온 초원이 운다.", "A giant horn on a steppe hill; when the wind blows the whole steppe sings.", [("recruits", 20), ("order", 8)]),
    ),
    "solbaram_greatwood": dict(
        doctrines=[
            ("root_paths", "war", "뿌리 길", "Root Paths", "숲은 제 사람에게만 길을 연다.", "The forest opens its paths only to its own.", [("walls", 1, "forest"), ("rest", 2)]),
            ("green_council", "statecraft", "푸른 회의", "The Green Council", "가장 오래된 나무 아래에서 회의가 열린다.", "The council meets under the oldest tree.", [("order", 5)]),
            ("song_of_the_wood", "learning", "숲의 노래", "Song of the Wood", "모든 잎이 한 노래를 부른다. 천년 고목을 세울 수 있다.", "Every leaf sings one song; the Thousand-Year Tree may be raised.", [("learning", 3), ("growth", 1)]),
        ],
        wonder=("elder_tree", "천년 고목", "Thousand-Year Tree", "큰숲 한가운데 천 년을 자란 나무를 가꾸어 신단으로 삼는다.", "A tree grown for a thousand years at the heart of the Greatwood becomes the shrine.", [("growth", 1), ("order", 8)]),
    ),
    "misttower": dict(
        doctrines=[
            ("tower_guilds", "economy", "탑 길드", "Tower Guilds", "탑마다 길드, 길드마다 금고.", "A guild in every tower, a vault in every guild.", [("income", 10), ("silver", 3)]),
            ("mist_scholars", "learning", "안개 학자", "Mist Scholars", "안개 속에서 별을 읽는 법.", "The art of reading stars through the mist.", [("learning", 3), ("income", 5)]),
            ("league_charter", "statecraft", "연맹 헌장", "The League Charter", "모든 탑이 한 헌장 아래 선다. 안개 대등대를 세울 수 있다.", "Every tower stands under one charter; the Great Mist Beacon may be raised.", [("order", 4), ("income", 5)]),
        ],
        wonder=("mist_beacon", "안개 대등대", "Great Mist Beacon", "안개를 꿰뚫는 불빛이 바다의 모든 배를 연맹의 항구로 이끈다.", "A light that pierces the mist guides every ship at sea to the League's harbours.", [("income", 15, "coast"), ("order", 8)]),
    ),
    "yeoubi_markets": dict(
        doctrines=[
            ("lantern_fairs", "economy", "등불 장", "Lantern Fairs", "밤에도 장이 선다.", "The market opens even at night.", [("income", 15), ("growth", 1)]),
            ("fox_bargains", "statecraft", "여우 흥정", "Fox Bargains", "웃으며 흥정하고 웃으며 이긴다.", "Bargain smiling, win smiling.", [("order", 3), ("silver", 4)]),
            ("thousand_lanterns", "economy", "천 개의 등불", "A Thousand Lanterns", "모든 장터가 한 밤에 불을 켠다. 천등 장터를 세울 수 있다.", "Every market lights up on one night; the Market of a Thousand Lanterns may be raised.", [("income", 10), ("order", 4)]),
        ],
        wonder=("lantern_bazaar", "천등 장터", "Market of a Thousand Lanterns", "꺼지지 않는 등불 천 개가 걸린 장터. 대륙의 상인이 모두 모인다.", "A market hung with a thousand undying lanterns, where every merchant of the continent gathers.", [("income", 20), ("order", 6)]),
    ),
    "haein_tidecourt": dict(
        doctrines=[
            ("tide_reckoning", "learning", "물때 셈", "Tide Reckoning", "물때를 아는 자가 바다를 안다.", "Who knows the tides knows the sea.", [("learning", 3)]),
            ("pearl_tribute", "economy", "진주 공물", "Pearl Tribute", "섬마다 진주가 궁정으로 온다.", "Pearls come to court from every isle.", [("income", 15, "coast"), ("silver", 3)]),
            ("deep_court", "statecraft", "깊은 궁정", "The Deep Court", "바다 밑의 왕이 물 위의 왕을 정한다. 물빛 궁전을 세울 수 있다.", "The king beneath the sea chooses the king above it; the Palace of Sea-Light may be raised.", [("order", 4), ("income", 5)]),
        ],
        wonder=("sealight_palace", "물빛 궁전", "Palace of Sea-Light", "썰물에만 드러나는 바위 위에 세운 궁전. 밀물이면 바다 위에 뜬다.", "A palace on rocks bared only at ebb tide; at flood it floats upon the sea.", [("order", 8), ("income", 10, "coast")]),
    ),
    "black_sails": dict(
        doctrines=[
            ("boarding_crews", "war", "배붙이 패", "Boarding Crews", "갈고리 하나에 열 명.", "Ten men to every grapple.", [("recruits", 20, "coast"), ("rest", 2)]),
            ("prize_law", "economy", "노획법", "Prize Law", "빼앗은 것은 나누되 선장이 먼저다.", "Plunder is shared, but the captain chooses first.", [("silver", 5), ("income", 5)]),
            ("brotherhood_of_the_sail", "statecraft", "돛의 형제단", "Brotherhood of the Sail", "모든 선장이 한 깃발 아래 모인다. 검은 돛 요새를 세울 수 있다.", "Every captain gathers under one flag; the Black Sail Haven may be raised.", [("order", 4), ("recruits", 15)]),
        ],
        wonder=("black_haven", "검은 돛 요새", "Black Sail Haven", "암초 사이 숨은 만에 세운 요새. 어떤 함대도 그 물길을 모른다.", "A fortress in a cove hidden among the reefs; no fleet knows the way in.", [("walls", 2), ("order", 8)]),
    ),
    "dueok_fireisles": dict(
        doctrines=[
            ("ash_walls", "war", "잿빛 성벽", "Ash Walls", "식은 용암은 어느 돌보다 단단하다.", "Cooled lava is harder than any stone.", [("walls", 1), ("order", 2)]),
            ("fire_forges", "economy", "불의 대장간", "Fire Forges", "화산의 불로 쇠를 벼린다.", "Iron forged in the volcano's fire.", [("income", 10), ("recruits", 10)]),
            ("mountain_of_fire", "war", "불의 산", "The Mountain of Fire", "모든 족장이 불의 산 앞에 선다. 화산 제단을 세울 수 있다.", "Every chieftain stands before the mountain of fire; the Volcano Altar may be raised.", [("recruits", 20), ("rest", 2)]),
        ],
        wonder=("volcano_altar", "화산 제단", "Volcano Altar", "불의 산 분화구 가장자리에 세운 제단. 섬의 모든 족장이 이곳에서 맹세한다.", "An altar on the rim of the crater, where every chieftain of the isles swears.", [("walls", 2), ("order", 8)]),
    ),
}
