"""Site kinds, charts, legendary landmark treasures and exploration feats for tools/explore/content.py."""

def L(ko, en):
    return {"ko": ko, "en": en}


def fx(kind, amount=None, mx=None, **extra):
    e = {"kind": kind}
    if amount is not None:
        e["amount"] = amount
    if mx is not None:
        e["max"] = mx
    e.update(extra)
    return e


RUIN_ROOMS = [
    L("무너진 계단이 아래로 이어진다. 돌 틈에서 찬 바람이 올라온다.", "A broken stair leads down. Cold air rises between the stones."),
    L("벽마다 지워진 글자가 빼곡하다. 누군가 일부러 긁어낸 자국이다.", "Every wall is crowded with effaced writing, scraped away on purpose."),
    L("천장이 반쯤 내려앉은 큰 방. 기둥 하나가 위태롭게 버티고 있다.", "A great hall with half its roof fallen in; one pillar holds on."),
    L("옛사람의 화로가 아직 따뜻한 것 같다. 그럴 리가 없는데.", "The old hearth almost feels warm. It cannot be."),
    L("바닥에 별자리가 새겨져 있다. 몇 개의 별은 이 하늘에 없는 별이다.", "Constellations are cut into the floor; some of the stars are not in this sky."),
]

CAVE_ROOMS = [
    L("물방울 소리가 끝없이 울린다. 횃불이 흔들린다.", "Dripping echoes without end. The torch gutters."),
    L("좁은 틈을 몸을 비틀어 빠져나간다. 저편이 넓다.", "You squeeze through a narrow gap; it opens out beyond."),
    L("종유석이 이빨처럼 늘어선 굴. 무언가 지나간 자국이 있다.", "Stalactites hang like teeth. Something has passed this way."),
    L("푸른 이끼가 희미하게 빛난다. 맥이 가까이 흐른다.", "Blue moss glows faintly. A vein runs close."),
]

LAIR_ROOMS = [
    L("뼈가 수북이 쌓였다. 사람의 것도 있다.", "Bones lie heaped. Some are human."),
    L("짐승 냄새가 짙다. 어둠 속에서 숨소리가 들린다.", "The beast-reek is thick; something breathes in the dark."),
    L("발톱 자국이 바위를 깊게 갈랐다.", "Claw marks have split the rock deep."),
    L("둥지에 반짝이는 것들이 모여 있다. 짐승도 빛나는 것을 좋아한다.", "Shiny things are gathered in the nest; beasts love a glitter too."),
]

SHRINE_ROOMS = [
    L("향이 다 탄 지 오래인데 향내가 남아 있다.", "The incense burned out long ago, yet its scent lingers."),
    L("금줄이 걸린 문. 넘어서면 공기가 달라진다.", "A rope of offering hangs across the door; past it the air changes."),
    L("돌 위에 작은 제물들이 놓여 있다. 누가 매일 오는 걸까.", "Small offerings lie on the stone. Who comes here every day?"),
]

TOMB_ROOMS = [
    L("무덤길 양쪽에 돌사람이 늘어서 있다. 눈이 따라오는 것 같다.", "Stone figures line the grave road; their eyes seem to follow."),
    L("관 뚜껑이 열려 있다. 안은 비었다.", "A coffin lid stands open. It is empty."),
    L("부장품을 담던 항아리들이 깨져 있다. 도굴꾼이 먼저 왔다.", "Grave jars lie broken; robbers came first."),
]

DROWNED_ROOMS = [
    L("발목까지 찬 바닷물 아래로 옛 길바닥의 무늬가 비친다.", "Under ankle-deep seawater the patterned paving of an old street shows through."),
    L("기둥마다 따개비가 허리까지 붙었다. 물이 빠지는 소리가 숨소리 같다.", "Barnacles crust every pillar to the waist; the sound of the draining water is like breathing."),
    L("물고기 떼가 옛 회랑을 제 집처럼 드나든다.", "A shoal of fish comes and goes along the old gallery as if it were home."),
    L("벽화 속 사람들은 모두 바다를 등지고 서 있다. 무엇을 피해 달아나던 걸까.", "Everyone in the wall painting stands with their back to the sea. What were they running from?"),
    L("물이 들어오기 시작한다. 서두르지 않으면 돌아갈 길이 잠긴다.", "The tide is starting to come in. Hurry, or the way back will be under water."),
]

RELIC_ROOMS = [
    L("녹슨 창날이 땅에 꽂힌 채 늘어서 있다.", "Rusted spearheads stand in rows where they were driven into the ground."),
    L("바람에 찢긴 깃발 조각. 무늬를 알아볼 수 없다.", "A wind-torn scrap of banner; its device is past reading."),
    L("버려진 짐 꾸러미. 주인은 돌아오지 않았다.", "An abandoned pack. Its owner never came back."),
]


def kind(name, ko, en, category, text, prefixes, rooms=0, danger=30, hidden=0, terrains=None, continents=None,
         weight=10, silver=(4, 20), tiers=(1, 2), fame=3, refill=90, visit=None, visit_text=None, room_texts=None, people=None):
    k = {
        "id": f"core:sitekind/{name}",
        "names": L(ko, en),
        "text": text,
        "category": category,
    }
    if terrains:
        k["terrains"] = terrains
    if continents:
        k["continents"] = continents
    if people:
        k["people"] = people
    k["weight"] = weight
    if hidden:
        k["hidden"] = hidden
    k["rooms"] = rooms
    k["danger"] = danger
    k["silverMin"], k["silverMax"] = silver
    k["itemTierMin"], k["itemTierMax"] = tiers
    k["fame"] = fame
    k["refillDays"] = refill
    if visit:
        k["visit"] = visit
    if visit_text:
        k["visitText"] = visit_text
    if prefixes:
        k["prefixes"] = [L(a, b) for a, b in prefixes]
    if room_texts:
        k["roomTexts"] = room_texts
    return k


# 천추사: places a past age (a game the player finished) left behind. Never scattered by weight; the world lays them
# from the annals over the seats, last places and bloody fields the age remembered.
AGE_RUIN_ROOMS = [
    L("옥좌가 있던 단 위에 들풀이 자랐다. 누구의 자리였는지 아는 이는 이제 없다.",
      "Wild grass grows on the dais where a throne once stood. Nobody now knows whose seat it was."),
    L("불탄 들보에 옛 왕실의 문장이 반쯤 남았다. 이 땅을 다스리던 이름이다.",
      "Half of an old royal crest survives on a charred beam: the name that once ruled this land."),
    L("창고마다 썩은 곡식 냄새. 마지막 겨울을 버티려 쌓아 둔 것이다.",
      "Every storeroom smells of rotted grain, laid by for a last winter."),
    L("벽에 아이의 키를 잰 금이 남아 있다. 여기서도 사람이 살았다.",
      "A child's height is marked in notches on the wall. People lived here too."),
]

AGE_TOMB_ROOMS = [
    L("비석에 새긴 이름은 닳았지만 공적을 적은 줄은 아직 읽힌다.",
      "The name on the stele is worn away, but the lines of deeds can still be read."),
    L("누군가 다녀간 지 얼마 안 된 술잔이 놓여 있다. 아직 이 사람을 기억하는 이가 있다.",
      "A cup of wine left not long ago. Someone still remembers who lies here."),
    L("무덤 지기의 옛 노래가 벽에 적혀 있다. 한 영웅의 일생이다.",
      "An old keeper's song is written on the wall: the life of one hero."),
]

AGE_FIELD_ROOMS = [
    L("안개 속에서 북소리가 들린다. 둘러보아도 아무도 없다.",
      "Drums sound in the mist. Look around, and there is nobody."),
    L("녹슨 투구 하나가 이쪽을 보고 있다. 그 안에서 누가 이름을 묻는다.",
      "A rusted helm lies facing you. From inside it, someone asks your name."),
    L("반투명한 병사들이 아직도 줄을 맞춰 선다. 끝나지 않은 싸움이다.",
      "Pale soldiers still form their ranks. Their battle never ended."),
    L("원혼 하나가 고향 쪽을 가리킨다. 돌려보내 달라는 듯하다.",
      "One of the restless dead points toward home, as if asking to be sent back."),
]

JAMGIN = ["core:continent/jamgin"]

KINDS = [
    kind("old_tower", "옛탑", "Old Tower", "ruin",
         L("긴 침묵 이전의 옛사람이 혈 위에 세운 탑이다. 꼭대기는 무너졌지만 아래층은 땅속 깊이 이어진다.",
           "A tower the old folk raised over a vein before the Long Silence. Its top has fallen, but its lower floors run deep underground."),
         [("무너진", "Fallen"), ("이끼 낀", "Moss-grown"), ("말 없는", "Silent"), ("{region}의", "{region}"), ("별이 깃든", "Star-touched"), ("반쪽", "Half-")],
         rooms=4, danger=38, terrains=["hills", "mountain", "plain", "steppe", "desert"], weight=9, silver=(6, 24), tiers=(1, 3), fame=5, room_texts=RUIN_ROOMS),
    kind("fallen_fort", "무너진 성채", "Ruined Fort", "ruin",
         L("어느 왕조의 국경을 지키던 성채. 성벽은 무너졌어도 창고와 지하 감옥이 남아 있다.",
           "A fort that guarded some dynasty's border. Its walls are down, but the stores and dungeons remain."),
         [("버려진", "Abandoned"), ("불탄", "Burnt"), ("{region}", "{region}"), ("까마귀", "Crow's"), ("옛", "Old")],
         rooms=3, danger=30, weight=8, silver=(6, 22), tiers=(1, 2), fame=3, room_texts=RUIN_ROOMS),
    kind("buried_hall", "묻힌 전각", "Buried Hall", "ruin",
         L("흙과 풀 아래 기와 지붕 끝이 삐죽 나와 있다. 한 시대의 관청이 통째로 묻혔다.",
           "The tip of a tiled roof juts from the turf; a whole age's office of state lies buried."),
         [("흙에 묻힌", "Earth-swallowed"), ("잊힌", "Forgotten"), ("기울어진", "Leaning"), ("{region}", "{region}")],
         rooms=3, danger=28, hidden=35, terrains=["plain", "river", "forest", "hills"], weight=6, silver=(8, 26), tiers=(1, 3), fame=4, room_texts=RUIN_ROOMS),
    kind("star_observatory", "무너진 별대", "Fallen Observatory", "ruin",
         L("별을 읽던 옛 학당의 관측대. 깨진 혼천의가 아직 하늘을 가리킨다.",
           "An observatory of an old school of star-readers; a cracked armillary still points at the sky."),
         [("깨진", "Broken"), ("바람 부는", "Windswept"), ("{region}", "{region}"), ("높은", "High")],
         rooms=3, danger=30, terrains=["desert", "hills", "mountain", "steppe"], weight=4, silver=(4, 18), tiers=(1, 3), fame=5, room_texts=RUIN_ROOMS),
    kind("wayside_shrine", "길가 사당", "Wayside Shrine", "shrine",
         L("길 옆 돌무더기 위에 작은 사당이 앉아 있다. 나그네들이 돌 하나씩 얹고 간다.",
           "A little shrine sits on a cairn by the road; travellers each add a stone as they pass."),
         [("돌무더기", "Cairn"), ("나그네", "Wayfarers'"), ("{region}", "{region}"), ("서낭", "Guardian"), ("고갯마루", "Pass-top")],
         weight=10, visit=[fx("stress", -10), fx("fame", 1)],
         visit_text=L("돌 하나를 얹고 두 손을 모았다. 마음이 조금 가벼워진다.", "You add a stone and bow. Your heart is a little lighter.")),
    kind("spirit_gate", "정령 문", "Spirit Gate", "shrine",
         L("붉은 기둥 두 개가 아무것도 없는 숲을 향해 서 있다. 문 너머에서 누군가 지켜본다.",
           "Two red pillars stand facing empty woods. Something watches from beyond the gate."),
         [("붉은", "Vermilion"), ("천 겹", "Thousandfold"), ("여우의", "Fox"), ("{region}", "{region}"), ("안개", "Mist")],
         rooms=2, danger=25, terrains=["forest", "mountain", "coast", "hills"], weight=6, silver=(4, 14), tiers=(1, 2), fame=4,
         visit=[fx("stress", -15)], visit_text=L("문을 지나자 바람이 멎었다. 무언가 너를 받아들였다.", "As you pass through, the wind stops. Something has let you in."), room_texts=SHRINE_ROOMS),
    kind("vein_altar", "맥 제단", "Vein Altar", "shrine",
         L("맥이 땅 위로 솟는 자리에 놓인 검은 돌 제단. 손을 얹으면 심장이 땅과 함께 뛴다.",
           "A black stone altar where a vein wells to the surface; lay a hand on it and your heart beats with the earth."),
         [("숨쉬는", "Breathing"), ("검은", "Black"), ("{region}", "{region}"), ("뜨거운", "Warm")],
         terrains=["mountain", "hills", "desert", "steppe"], weight=5, visit=[fx("stress", -20), fx("fame", 2)],
         visit_text=L("손을 얹자 땅 밑 맥박이 몸을 타고 오른다. 지친 몸이 되살아난다.", "The pulse beneath the ground climbs through you; weariness drains away.")),
    kind("hermit_cell", "은자의 암자", "Hermit's Cell", "shrine",
         L("벼랑에 붙은 작은 암자. 늙은 은자가 차를 끓이며 손님을 기다린 듯 웃는다.",
           "A cell clinging to a cliff; an old hermit brewing tea smiles as if he expected you."),
         [("구름 위", "Cloud-high"), ("솔바람", "Pine-wind"), ("{region}", "{region}"), ("외딴", "Lonely")],
         terrains=["mountain", "forest", "hills"], weight=5, hidden=30,
         visit=[fx("stress", -10), fx("reveal", 2)],
         visit_text=L("은자가 차를 따라 주며 근처의 숨은 곳들을 일러 준다.", "Pouring tea, the hermit tells you of hidden places nearby.")),
    kind("echo_cave", "울림 동굴", "Echo Cave", "cave",
         L("입구에서 소리치면 열 번은 되돌아온다. 깊이를 아는 사람이 없다.",
           "Shout at the mouth and it answers ten times over. No one knows how deep it goes."),
         [("울부짖는", "Howling"), ("박쥐", "Bat"), ("{region}", "{region}"), ("깊은", "Deep"), ("물 흐르는", "Streaming")],
         rooms=3, danger=30, hidden=20, terrains=["mountain", "hills", "forest"], weight=8, silver=(4, 18), tiers=(1, 2), fame=3, room_texts=CAVE_ROOMS),
    kind("sea_grotto", "바닷굴", "Sea Grotto", "cave",
         L("썰물 때만 입을 여는 바위굴. 밀물이 들기 전에 나와야 한다.",
           "A rock cave that opens only at low tide. You must be out before the flood."),
         [("밀물", "Tide"), ("소라", "Conch"), ("{region}", "{region}"), ("해적의", "Smugglers'"), ("물빛", "Glimmering")],
         rooms=3, danger=34, hidden=30, terrains=["coast"], weight=8, silver=(8, 28), tiers=(1, 2), fame=4, room_texts=CAVE_ROOMS),
    kind("deep_sinkhole", "깊은 구멍", "Deep Sinkhole", "cave",
         L("숲 한가운데 땅이 꺼져 거대한 구멍이 열렸다. 밑에서 다른 숲이 자란다.",
           "In the midst of the woods the ground has given way; another forest grows at the bottom."),
         [("밑 없는", "Bottomless"), ("초록", "Green"), ("{region}", "{region}"), ("하늘을 삼킨", "Sky-swallowing")],
         rooms=4, danger=40, hidden=40, terrains=["jungle", "forest", "plain"], weight=4, silver=(6, 24), tiers=(2, 3), fame=6, room_texts=CAVE_ROOMS),
    kind("vein_beast_den", "맥짐승 굴", "Vein-Beast Den", "lair",
         L("거친 혈의 기운을 먹고 자란 맥짐승이 사는 굴. 주변 나무가 모두 한쪽으로 휘었다.",
           "The den of a vein beast fattened on a wild vein; every tree around it leans away."),
         [("피비린", "Blood-reeking"), ("뼈 쌓인", "Bone-strewn"), ("{region}", "{region}"), ("으르렁대는", "Growling"), ("검은 털", "Black-furred")],
         rooms=3, danger=50, terrains=["mountain", "forest", "jungle", "hills", "steppe"], weight=7, silver=(10, 30), tiers=(2, 3), fame=8, refill=60, room_texts=LAIR_ROOMS),
    kind("bandit_hideout", "산적 소굴", "Bandit Hideout", "lair",
         L("바위 틈에 숨긴 산채. 망루에서 피운 연기가 가늘게 오른다.",
           "A stockade hidden among the rocks; a thin thread of smoke rises from the lookout."),
         [("붉은 두건", "Red Hood"), ("외눈", "One-Eye's"), ("{region}", "{region}"), ("늑대", "Wolf"), ("검은 바람", "Black Wind")],
         rooms=2, danger=36, hidden=25, terrains=["hills", "forest", "mountain", "steppe"], weight=6, silver=(14, 40), tiers=(1, 2), fame=5, refill=45, room_texts=RELIC_ROOMS),
    kind("serpent_hollow", "큰구렁이 굴", "Great Serpent Hollow", "lair",
         L("강가의 진흙 언덕에 집채만 한 구멍이 뚫려 있다. 허물이 돛처럼 걸려 있다.",
           "A hole big as a house is bored into the river bank; a shed skin hangs like a sail."),
         [("허물 벗는", "Sloughing"), ("늪", "Marsh"), ("{region}", "{region}"), ("노란 눈", "Yellow-eyed")],
         rooms=3, danger=55, terrains=["jungle", "river"], weight=4, silver=(10, 34), tiers=(2, 3), fame=9, refill=80, room_texts=LAIR_ROOMS),
    kind("barrow", "고분", "Barrow", "tomb",
         L("들판에 솟은 둥근 흙무덤. 무덤길 입구를 큰 돌이 막고 있다.",
           "A round mound rising from the fields; a great stone seals the grave road."),
         [("왕의", "King's"), ("쌍", "Twin"), ("{region}", "{region}"), ("말 탄", "Horseman's"), ("일곱", "Seven")],
         rooms=3, danger=34, hidden=20, terrains=["plain", "steppe", "hills"], weight=7, silver=(8, 26), tiers=(1, 3), fame=4, refill=0, room_texts=TOMB_ROOMS),
    kind("old_king_tomb", "옛 왕릉", "Old Royal Tomb", "tomb",
         L("이름이 지워진 왕의 능. 석수와 문인석이 아직 길을 지킨다.",
           "The tomb of a king whose name has been effaced; stone beasts and stone scholars still keep the way."),
         [("이름 없는", "Nameless"), ("금관", "Gold-Crown"), ("{region}", "{region}"), ("저주받은", "Cursed")],
         rooms=4, danger=45, hidden=40, terrains=["plain", "river", "desert", "hills"], weight=3, silver=(14, 40), tiers=(2, 3), fame=8, refill=0, room_texts=TOMB_ROOMS),
    kind("hot_spring", "온천", "Hot Spring", "spring",
         L("바위 사이에서 김이 오른다. 맥의 열이 데운 물은 상처를 아물게 한다고 한다.",
           "Steam rises among the rocks; water warmed by the vein is said to close wounds."),
         [("달빛", "Moonlit"), ("원숭이", "Monkey"), ("{region}", "{region}"), ("유황", "Sulphur")],
         terrains=["mountain", "hills"], weight=6, hidden=15, visit=[fx("cure"), fx("stress", -25)],
         visit_text=L("뜨거운 물에 몸을 담갔다. 몸도 마음도 녹는다.", "You sink into the hot water; body and mind both melt.")),
    kind("healing_well", "약샘", "Healing Well", "spring",
         L("마을 사람들이 몰래 길어 가는 샘. 마시면 오래된 병이 낫는다고 한다.",
           "A spring the villagers draw from in secret; they say its water cures old ills."),
         [("할미", "Grandmother's"), ("거북", "Turtle"), ("{region}", "{region}"), ("맑은", "Clear")],
         terrains=["forest", "plain", "river", "hills"], weight=5, hidden=25, visit=[fx("cure"), fx("stress", -10)],
         visit_text=L("물이 차고 달다. 오래 묵은 근심이 씻겨 내려간다.", "The water is cold and sweet; an old weight washes away.")),
    kind("oasis_pool", "숨은 오아시스", "Hidden Oasis", "spring",
         L("사구 사이에 야자 몇 그루와 맑은 못이 숨어 있다. 대상들은 이곳을 지도에 그리지 않는다.",
           "A few palms and a clear pool hide among the dunes; caravans never put it on their maps."),
         [("별빛", "Starlit"), ("푸른", "Blue"), ("{region}", "{region}"), ("세 야자", "Three-Palm")],
         terrains=["desert"], weight=7, hidden=35, visit=[fx("stress", -20), fx("chart", 2)],
         visit_text=L("못가에서 쉬던 대상 길잡이가 모래 위에 길을 그려 준다.", "A caravan guide resting by the pool sketches the routes in the sand for you.")),
    kind("old_battlefield", "옛 싸움터", "Old Battlefield", "relic",
         L("풀이 유난히 짙은 들판. 쟁기질하면 아직도 화살촉이 나온다.",
           "A field where the grass grows strangely thick; the plough still turns up arrowheads."),
         [("피의", "Bloody"), ("까마귀", "Raven"), ("{region}", "{region}"), ("천 명이 쓰러진", "Thousand-Fallen")],
         rooms=2, danger=26, terrains=["plain", "steppe", "hills", "river"], weight=6, silver=(4, 16), tiers=(1, 2), fame=3, room_texts=RELIC_ROOMS),
    kind("shipwreck", "난파선", "Shipwreck", "relic",
         L("바위에 걸린 큰 배의 뼈대. 선창 깊은 곳은 아직 물에 잠겨 있다.",
           "The ribs of a great ship caught on the rocks; its deepest hold is still under water."),
         [("유령", "Ghost"), ("보물", "Treasure"), ("{region}", "{region}"), ("뒤집힌", "Capsized"), ("검은 돛", "Black-sailed")],
         rooms=2, danger=30, hidden=15, terrains=["coast"], weight=7, silver=(10, 34), tiers=(1, 3), fame=4, refill=120, room_texts=RELIC_ROOMS),
    kind("lost_caravan", "사라진 대상", "Lost Caravan", "relic",
         L("모래에 반쯤 묻힌 짐수레와 낙타 뼈. 상인들은 어디로 갔을까.",
           "Wagons and camel bones half buried in sand. Where did the merchants go?"),
         [("모래에 묻힌", "Sand-buried"), ("소금", "Salt"), ("{region}", "{region}"), ("마지막", "Last")],
         rooms=2, danger=30, hidden=30, terrains=["desert", "steppe"], weight=6, silver=(12, 36), tiers=(1, 2), fame=4, refill=120, room_texts=RELIC_ROOMS),
    kind("star_crater", "별똥 구덩이", "Star Crater", "shard",
         L("땅이 둥글게 패고 가운데 돌이 녹아 유리가 되었다. 하늘에서 무언가 떨어진 자리다.",
           "The ground is dished round and the rock at its heart has melted to glass; something fell from the sky here."),
         [("유리", "Glass"), ("빛나는", "Glowing"), ("{region}", "{region}"), ("아홉 번째의", "Ninth-Star")],
         rooms=3, danger=46, hidden=50, weight=2, silver=(10, 30), tiers=(2, 3), fame=10, refill=0, room_texts=RUIN_ROOMS),
    # ---- the Drowned Lands: what the sea left of old Yunhae
    kind("drowned_palace", "잠긴 궁궐", "Sunken Palace", "ruin",
         L("썰물이 지붕까지 드러낸 옛 윤해의 궁궐. 아래층은 아직 바닷물에 잠겨 있다.",
           "A palace of old Yunhae, bared to the roofs by the ebb; its lower floors still lie under the sea."),
         [("따개비 낀", "Barnacled"), ("물 빠진", "Ebb-bared"), ("{region}", "{region}"), ("윤해의", "Yunhae's"), ("기울어진", "Listing")],
         rooms=4, danger=46, continents=JAMGIN, weight=14, silver=(14, 40), tiers=(2, 3), fame=6, refill=120, room_texts=DROWNED_ROOMS),
    kind("ebb_causeway", "썰물 돌길", "Ebb Causeway", "relic",
         L("하루 두 번 물이 빠질 때만 드러나는 돌길. 옛 수레바퀴 자국이 그대로 남았다.",
           "A stone road that surfaces only at the two ebbs of the day; the ruts of old cart wheels are still in it."),
         [("반쯤 잠긴", "Half-drowned"), ("왕의", "King's"), ("{region}", "{region}"), ("이끼 낀", "Weed-grown")],
         rooms=2, danger=26, hidden=25, continents=JAMGIN, weight=10, silver=(10, 30), tiers=(1, 2), fame=4, refill=90, room_texts=DROWNED_ROOMS),
    kind("coral_shrine", "산호 사당", "Coral Shrine", "shrine",
         L("산호가 자라 덮은 사당. 물속에서 누군가 아직 향을 피우는지 물거품이 오른다.",
           "A shrine overgrown with coral; bubbles rise as if someone beneath the water still burns incense."),
         [("붉은 산호", "Red-coral"), ("물거품", "Bubbling"), ("{region}", "{region}"), ("물밑", "Undersea")],
         rooms=2, danger=30, continents=JAMGIN, weight=8, silver=(6, 18), tiers=(1, 2), fame=4,
         visit=[fx("stress", -15), fx("fame", 2)],
         visit_text=L("물에 손을 담그고 절을 올렸다. 물결이 손가락을 감싸며 받아 준다.", "You dip your hands in the water and bow; the ripples close round your fingers and accept it."),
         room_texts=DROWNED_ROOMS),
    kind("dark_lighthouse", "꺼진 등대", "Dark Lighthouse", "ruin",
         L("옛탑을 닮은 등대. 꼭대기 거울은 깨졌지만, 옛사람은 이 불빛으로 먼 탑들과 말을 나눴다고 한다.",
           "A lighthouse built like an old tower. Its mirror is broken, but the old folk are said to have spoken with distant towers by its light."),
         [("말 없는", "Silent"), ("깨진 거울", "Broken-mirror"), ("{region}", "{region}"), ("마지막", "Last")],
         rooms=3, danger=40, continents=JAMGIN, terrains=["coast", "hills", "plain"], weight=7, silver=(8, 26), tiers=(1, 3), fame=5,
         visit=[fx("chart", 2)], visit_text=L("등대 꼭대기에서 바다를 내려다보니 물안개 사이로 뱃길이 보인다.", "From the top of the lighthouse you see the sea lanes through the mist."),
         room_texts=RUIN_ROOMS),
    kind("tide_tomb", "물무덤", "Tide Tomb", "tomb",
         L("밀물이면 잠기고 썰물이면 드러나는 왕족의 무덤. 도굴꾼들이 물때를 잘못 읽어 많이 죽었다.",
           "A royal tomb drowned at every flood and bared at every ebb; many robbers have died misreading the tide."),
         [("물에 잠긴", "Tide-drowned"), ("진주 박힌", "Pearl-set"), ("{region}", "{region}"), ("옛왕의", "Old King's")],
         rooms=3, danger=44, hidden=30, continents=JAMGIN, weight=8, silver=(16, 44), tiers=(2, 3), fame=5, refill=0, room_texts=TOMB_ROOMS),
    kind("pearl_bed", "진주밭", "Pearl Bed", "spring",
         L("물이 얕고 맑은 여울 바닥에 큰 조개가 빽빽하다. 잠수부들이 이곳을 서로 숨긴다.",
           "Great shells crowd the bed of a clear, shallow shoal; the divers keep this place from one another."),
         [("숨은", "Hidden"), ("맑은", "Clear"), ("{region}", "{region}"), ("달빛", "Moonlit")],
         continents=JAMGIN, terrains=["coast", "river", "jungle", "plain"], weight=6, hidden=40,
         visit=[fx("silver", 12, 30), fx("stress", -8)],
         visit_text=L("숨을 참고 몇 번 들어갔다 나오니 손에 진주 몇 알이 남았다.", "A few dives on a held breath, and a handful of pearls is left in your palm.")),
    kind("tide_serpent_hole", "물구렁이 굴", "Tide Serpent's Hole", "lair",
         L("갯벌 한가운데 검은 구멍. 물이 들면 구멍에서 거대한 머리가 올라온다.",
           "A black hole in the middle of the mudflats; when the tide comes in, a huge head rises out of it."),
         [("검은 뻘", "Black-mud"), ("물때", "Tide-time"), ("{region}", "{region}"), ("천 발", "Thousand-foot")],
         rooms=3, danger=54, continents=JAMGIN, weight=6, silver=(12, 36), tiers=(2, 3), fame=7, refill=120, room_texts=LAIR_ROOMS),
    kind("great_ruin", "큰 유적", "Great Ruin", "ruin",
         L("한 도시가 통째로 잠든 유적.", "A whole city lies asleep in ruin."), [], rooms=5, danger=50, weight=0, silver=(10, 36), tiers=(2, 3), fame=10, refill=0, room_texts=RUIN_ROOMS),
    kind("wonder", "경이", "Wonder", "wonder",
         L("온 세상이 이야기하는 광경.", "A sight the whole world speaks of."), [], weight=0,
         visit=[fx("stress", -20), fx("fame", 4)], visit_text=L("한참을 말없이 바라보았다. 이것을 보러 먼 길을 왔다.", "You stand and look a long while in silence. This is what you came all this way to see.")),
    kind("shard_shrine", "별조각 성소", "Shard Sanctum", "shard",
         L("천추의 별조각을 모신 곳.", "Where a star shard of the Heavenspire is kept."), [], weight=0,
         visit=[fx("stress", -15), fx("fame", 6)], visit_text=L("조각이 내는 빛이 살갗을 스친다. 하늘이 아주 가까이 있다.", "The shard's light brushes your skin. Heaven is very near.")),
    kind("shard_vault", "별의 무덤", "Star Vault", "shard",
         L("떨어진 별이 땅속에 잠든 곳.", "Where a fallen star sleeps under the earth."), [], rooms=6, danger=62, weight=0, silver=(16, 40), tiers=(3, 4), fame=20, refill=0, room_texts=RUIN_ROOMS),
    kind("age_ruin", "옛 왕조의 폐허", "Ruin of a Former Age", "ruin",
         L("지난 시대 한 나라의 도읍이 있던 자리. 성벽은 언덕이 되고 궁궐은 들판이 되었다.",
           "Where a court of a former age kept its seat. The walls have become hills, the palace a meadow."),
         [], rooms=4, danger=44, weight=0, silver=(12, 40), tiers=(2, 3), fame=8, refill=0, room_texts=AGE_RUIN_ROOMS),
    kind("age_tomb", "옛 영웅의 무덤", "Barrow of a Former Hero", "tomb",
         L("지난 시대 이름을 떨친 이가 잠든 무덤. 그가 들던 것이 아직 곁에 있다고 한다.",
           "Where one renowned in a former age lies. They say what the hero bore still lies beside them."),
         [], rooms=3, danger=42, hidden=20, weight=0, silver=(8, 30), tiers=(2, 3), fame=8, refill=0, room_texts=AGE_TOMB_ROOMS),
    kind("age_field", "원혼의 싸움터", "Field of the Restless Dead", "relic",
         L("지난 시대 가장 많은 피가 흐른 들판. 밤이면 원혼들이 아직 싸움을 이어 간다.",
           "The field where a former age bled most. At night its restless dead fight on."),
         [], rooms=3, danger=48, weight=0, silver=(8, 28), tiers=(1, 3), fame=8, refill=0, room_texts=AGE_FIELD_ROOMS),
    kind("hidden_hold", "숨은 터전", "Hidden Hold", "village",
         L("겨레가 바깥 사람에게 보이지 않는 터전.", "A home a people keep hidden from outsiders."), [], weight=0, hidden=60,
         visit=[fx("stress", -15), fx("fame", 5), fx("reveal", 2)], visit_text=L("경계하던 눈빛이 풀리고, 불가에 자리가 하나 났다.", "Wary eyes soften, and a place is made for you at the fire.")),
]

# The hidden villages of the eight peoples.
VILLAGES = [
    ("dolme", "돌메 산굴 마을", "Dolme Hill-Delve", "바위벽에 작은 쇠문이 박혀 있다. 두드리면 누군가 오래 망설이다 연다.",
     "A small iron door is set in the rock face; knock, and someone hesitates a long while before opening.",
     "돌메 대장장이들이 말없이 대장간 불을 나눠 준다.", "Dolme smiths share their forge fire without a word.",
     [("연기 오르는", "Smoking"), ("쇠문", "Iron-Door"), ("{region}", "{region}")]),
    ("solbaram", "솔바람 나무 위 마을", "Solbaram Treetop Village", "높은 가지 사이에 다리와 오두막이 걸려 있다. 아래서는 잎만 보인다.",
     "Bridges and huts hang among the high branches; from below you see only leaves.",
     "솔바람 사람들이 바람 소리로 노래를 가르쳐 준다.", "The Solbaram teach you a song sung in the voice of the wind.",
     [("구름 닿는", "Cloud-brushing"), ("잎사귀", "Leafhush"), ("{region}", "{region}")]),
    ("dueok", "두억 바위 고을", "Dueok Boulder Hamlet", "바위인 줄 알았던 것이 일어선다. 거인들의 고을이다.",
     "What you took for boulders stand up. It is a hamlet of giants.",
     "두억 사람들이 산돼지 한 마리를 통째로 구워 내놓는다.", "The Dueok roast a whole boar for you.",
     [("천둥", "Thunder"), ("큰 발", "Bigfoot"), ("{region}", "{region}")]),
    ("haein", "해인 물밑 마을", "Haein Tide Village", "썰물에 드러난 산호 계단이 물속 마을로 이어진다.",
     "A coral stair bared by the ebb leads down to a village under the water.",
     "해인 사람들이 진주 한 알과 물때를 읽는 법을 일러 준다.", "The Haein give you a pearl and teach you to read the tides.",
     [("산호", "Coral"), ("밀물 아래", "Under-tide"), ("{region}", "{region}")]),
    ("moraeiri", "모래이리 굴 마을", "Moraeiri Burrow Camp", "사구 그늘에 굴이 여럿 뚫려 있다. 노란 눈들이 일제히 너를 본다.",
     "Burrows are dug into the lee of a dune. Yellow eyes all turn to you at once.",
     "모래이리 무리가 사냥한 고기를 나누며 길을 일러 준다.", "The Moraeiri pack shares its kill and tells you the trails.",
     [("노란 눈", "Yellow-eye"), ("바람 아래", "Leeward"), ("{region}", "{region}")]),
    ("yeoubi", "여우비 등불 마을", "Yeoubi Lantern Village", "해가 났는데 비가 온다. 빗속에 등불이 줄지어 켜진다.",
     "The sun shines yet it rains, and lanterns light one by one in the shower.",
     "여우비 사람들이 수수께끼 셋을 내고, 맞히자 웃으며 문을 연다.", "The Yeoubi set you three riddles and open the gate laughing when you answer.",
     [("여우볕", "Sunshower"), ("아홉 등불", "Nine-Lantern"), ("{region}", "{region}")]),
    ("barga", "바르가 눈집 마을", "Barga Snowhouse Camp", "눈 언덕인 줄 알았는데 연기가 오른다. 눈집들이 모여 있다.",
     "What looked like snowdrifts are smoking: a cluster of snow houses.",
     "바르가 사람들이 털옷 한 벌과 뜨거운 국을 내준다.", "The Barga give you a fur coat and a bowl of hot broth.",
     [("눈보라", "Blizzard"), ("곰 발자국", "Bear-track"), ("{region}", "{region}")]),
    ("garam", "가람 강배 마을", "Garam Riverboat Village", "갈대숲 안쪽에 배들이 서로 묶여 떠 있다. 물 위의 마을이다.",
     "Deep in the reeds, boats lie lashed together: a village on the water.",
     "가람 사람들이 강물 이야기를 들려주고 배를 저어 건네 준다.", "The Garam tell you river tales and row you across.",
     [("갈대", "Reed"), ("물안개", "River-mist"), ("{region}", "{region}")]),
]

for key, ko, en, text_ko, text_en, visit_ko, visit_en, prefixes in VILLAGES:
    KINDS.append(kind(f"village_{key}", ko, en, "village", L(text_ko, text_en), prefixes, weight=3, hidden=65,
                      people=f"core:people/{key}", visit=[fx("stress", -12), fx("fame", 3), fx("reveal", 1)],
                      visit_text=L(visit_ko, visit_en)))


def chart(name, ko, en, desc, continent, value, sites=None, landmarks=False, tier=1, sold=True):
    c = {"continent": f"core:continent/{continent}"}
    if sites:
        c["sites"] = sites
    if landmarks:
        c["landmarks"] = True
    if not sold:
        c["sold"] = False
    return {
        "id": f"core:item/{name}",
        "names": L(ko, en),
        "description": desc,
        "slot": "treasure",
        "tier": tier,
        "value": value,
        "chart": c,
    }


CHARTS = [
    chart("chart_hanul", "한울 대륙 전도", "Map of the Hanul Continent",
          L("태경 지도방이 그린 대륙 전도. 길과 고을이 빠짐없이 있다.", "The continent as the Taegyeong map office drew it: every road and town."), "hanul", 40),
    chart("chart_seori", "서리땅 해도", "Chart of the Frostlands",
          L("피오르와 얼음길을 표시한 뱃사람의 해도.", "A seafarer's chart of the fjords and the ice roads."), "seori", 70),
    chart("chart_byeot", "볕땅 대상 지도", "Caravan Map of the Sunlands",
          L("대상들이 물웅덩이마다 표시한 지도. 오아시스도 적혀 있다.", "A caravan map with every waterhole marked, oases too."), "byeot", 70, sites=["spring"]),
    chart("chart_saebyeok", "새벽땅 안개 지도", "Mist Map of the Dawnlands",
          L("안개탑 학자들이 그린 지도. 옛탑 자리가 붉게 찍혀 있다.", "Drawn by the Misttower scholars; the old towers are marked in red."), "saebyeok", 90, sites=["ruin"]),
    chart("chart_baramseom", "바람섬 뱃길 지도", "Sea Roads of the Windward Isles",
          L("섬마다 숨은 만과 해적 소굴이 적힌 지도.", "A map of every hidden cove and pirate nest in the isles."), "baramseom", 60, sites=["cave", "lair"]),
    chart("chart_kkeut", "끝땅 탐험 수기", "Journal of the Far South",
          L("돌아오지 못한 탐험가의 수기 사본. 마지막 장이 찢겨 있다.", "A copy of the journal of an explorer who never came back; the last page is torn."), "kkeut", 140, landmarks=True, tier=2),
    chart("chart_jamgin", "잠긴땅 물때 해도", "Tide Chart of the Drowned Lands",
          L("잠긴땅 잠수부들이 물때와 썰물 돌길을 적은 해도. 잠긴 궁궐 자리가 동그라미로 표시되어 있다.",
            "The Drowned Lands divers' chart of the tides and ebb causeways; the sunken palaces are ringed."), "jamgin", 120, sites=["ruin", "tomb"], tier=2),
    chart("guide_pilgrim", "순례자의 길잡이책", "Pilgrim's Guidebook",
          L("한울의 사당과 약샘, 온천을 모두 적은 순례자용 책.", "A pilgrim's book listing every shrine, healing well and hot spring of Hanul."), "hanul", 50, sites=["shrine", "spring"]),
    chart("guide_hunter", "맥짐승 사냥꾼 수첩", "Vein-Hunter's Notebook",
          L("이름난 사냥꾼이 맥짐승 굴과 큰구렁이 굴을 적어 둔 수첩.", "A famed hunter's notes on vein-beast dens and serpent hollows."), "hanul", 70, sites=["lair"], tier=2),
    chart("guide_antiquary", "옛것 수집가의 목록", "Antiquary's Catalogue",
          L("고분과 옛 왕릉, 묻힌 전각을 적은 도굴꾼의 목록. 반쯤은 소문이다.", "A grave robber's list of barrows, royal tombs and buried halls; half of it is rumour."), "hanul", 80, sites=["tomb", "ruin"], tier=2),
    chart("guide_wonders", "천하 경관록", "Book of the World's Wonders",
          L("별의 학당이 엮은 이름난 곳들의 기록.", "The star-school's record of the famous places of the world."), "hanul", 90, landmarks=True, tier=2),
    chart("guide_dawn_wonders", "새벽땅 경관록", "Wonders of the Dawnlands",
          L("새벽땅의 이름난 곳들을 그린 화첩.", "A painted album of the famous places of the Dawnlands."), "saebyeok", 110, landmarks=True, tier=2),
    chart("guide_sun_wonders", "볕땅 경관록", "Wonders of the Sunlands",
          L("볕땅의 큰 강과 궁전과 짐승 떼를 그린 화첩.", "An album of the great rivers, palaces and herds of the Sunlands."), "byeot", 110, landmarks=True, tier=2),
    chart("guide_frost_wonders", "서리땅 경관록", "Wonders of the Frostlands",
          L("서리땅 사가 시인이 읊은 장소들.", "The places the saga-poets of the Frostlands sing of."), "seori", 100, landmarks=True, tier=2),
]

LEGENDS = [
    {"id": "core:item/ninth_star_blade", "names": L("아홉째 별쇠 검", "Blade of the Ninth Star"),
     "description": L("끝땅 별의 무덤 바닥에서 나온 검. 칼날 속에 작은 별이 떠 있다.", "A sword from the floor of the far south's star vault; a tiny star floats inside its blade."),
     "slot": "weapon", "tier": 4, "abilities": {"valour": 6, "wisdom": 2}, "attackPercent": 30, "value": 2400, "prestige": 20, "unique": True},
    {"id": "core:item/tower_keeper_lamp", "names": L("옛탑지기의 등불", "Lamp of the Tower Keeper"),
     "description": L("옛사람이 탑을 지키며 켜던 등불. 맥이 흐르는 쪽으로 불꽃이 기운다.", "The lamp the old folk lit to keep their towers; its flame leans toward the veins."),
     "slot": "trinket", "tier": 4, "abilities": {"wisdom": 6, "charm": 2}, "value": 1600, "prestige": 12, "unique": True},
    {"id": "core:item/drowned_crown", "names": L("물에 잠긴 왕관", "The Drowned Crown"),
     "description": L("물밑 궁전 왕들의 왕관. 쓰면 귀에 파도 소리가 들린다.", "Crown of the kings of the palace beneath the waves; wear it and you hear the surf."),
     "slot": "treasure", "tier": 4, "abilities": {"charm": 5, "governance": 3}, "value": 2000, "prestige": 25, "unique": True},
    {"id": "core:item/yunhae_tide_seal", "names": L("윤해의 물때 옥새", "Tide Seal of Yunhae"),
     "description": L("잠긴 나라 윤해의 마지막 왕이 쥐고 있던 옥새. 귀에 대면 먼 바다의 물때가 들린다.", "The seal the last king of drowned Yunhae held; put it to your ear and you hear the tides of far seas."),
     "slot": "trinket", "tier": 4, "abilities": {"governance": 5, "wisdom": 3}, "value": 1900, "prestige": 20, "unique": True},
    {"id": "core:item/frost_wyrm_scale", "names": L("서리용 비늘 갑옷", "Frost-Wyrm Scale"),
     "description": L("빙하 아래 잠든 큰 짐승의 비늘로 엮은 갑옷. 불도 얼음도 스미지 않는다.", "Armour laced from the scales of a great beast asleep beneath the glacier; neither fire nor frost gets through."),
     "slot": "armour", "tier": 4, "abilities": {"valour": 3}, "hpPercent": 40, "defense": 8, "value": 1800, "prestige": 15, "unique": True},
    {"id": "core:item/first_stars_atlas", "names": L("첫 별의 천도", "Atlas of the First Stars"),
     "description": L("아홉 별이 떨어지기 전 하늘을 그린 별그림. 지금 하늘과 별 두 개가 다르다.", "A star chart of the sky before the nine stars fell; two of its stars differ from tonight's."),
     "slot": "trinket", "tier": 4, "abilities": {"wisdom": 5, "command": 3}, "value": 1700, "prestige": 15, "unique": True},
    {"id": "core:item/serpent_queen_fang", "names": L("구렁이 여왕의 송곳니", "Fang of the Serpent Queen"),
     "description": L("세 강이 만나는 늪의 여왕 구렁이에게서 뽑은 송곳니 단검.", "A dagger made from the fang of the queen serpent of the three-river marsh."),
     "slot": "weapon", "tier": 3, "abilities": {"valour": 3}, "attackPercent": 18, "speedPercent": 10, "value": 900, "unique": True},
]


def feat(name, ko, en, tko, ten, kind_, count, fame, category=None):
    f = {"id": f"core:feat/{name}", "names": L(ko, en), "text": L(tko, ten), "kind": kind_, "count": count, "fame": fame}
    if category:
        f["category"] = category
    return f


FEATS = [
    feat("first_steps", "첫걸음", "First Steps", "열 고을에 발을 디뎠다.", "Set foot in ten regions.", "regions", 10, 3),
    feat("roads_walker", "길 위의 사람", "Walker of Roads", "마흔 고을을 걸었다.", "Walked forty regions.", "regions", 40, 8),
    feat("hundred_lands", "백 고을 나그네", "Wanderer of a Hundred Lands", "백 고을을 걸었다.", "Walked a hundred regions.", "regions", 100, 20),
    feat("world_walker", "천하를 밟은 자", "Who Walked the World", "이백 고을을 걸었다.", "Walked two hundred regions.", "regions", 200, 40),
    feat("beyond_the_sea", "바다 건너", "Beyond the Sea", "다른 대륙에 처음 발을 디뎠다.", "Set foot on another continent.", "continents", 2, 8),
    feat("four_shores", "네 바닷가", "Four Shores", "네 대륙에 발을 디뎠다.", "Set foot on four continents.", "continents", 4, 20),
    feat("all_lands", "온 땅", "Every Land", "일곱 땅 모두에 발을 디뎠다.", "Set foot on all seven lands.", "continents", 7, 50),
    feat("sea_legs", "뱃사람 다리", "Sea Legs", "열 번 바다로 나섰다.", "Put out to sea ten times.", "voyages", 10, 6),
    feat("curious_eye", "호기심 많은 눈", "Curious Eye", "열 곳을 찾아냈다.", "Found ten sites.", "sites", 10, 4),
    feat("pathfinder", "길 찾는 이", "Pathfinder", "쉰 곳을 찾아냈다.", "Found fifty sites.", "sites", 50, 12),
    feat("cartographer", "지도 그리는 이", "Cartographer", "백오십 곳을 찾아냈다.", "Found a hundred and fifty sites.", "sites", 150, 30),
    feat("famous_places", "이름난 곳들", "Famous Places", "이름난 곳 다섯을 찾았다.", "Found five landmarks.", "landmarks", 5, 8),
    feat("wonder_seeker", "경이를 좇는 이", "Wonder-Seeker", "이름난 곳 스물을 찾았다.", "Found twenty landmarks.", "landmarks", 20, 25),
    feat("star_follower", "별을 따르는 이", "Star-Follower", "별조각과 얽힌 곳 셋을 찾았다.", "Found three places tied to the star shards.", "shards", 3, 15),
    feat("nine_stars", "아홉 별의 길", "Road of the Nine Stars", "별조각과 얽힌 곳 아홉을 모두 찾았다.", "Found all nine places of the star shards.", "shards", 9, 60),
    feat("delver", "굴 파는 이", "Delver", "세 번 탐색을 끝까지 마쳤다.", "Took three delves to the heart.", "delves", 3, 5),
    feat("tomb_breaker", "옛것을 깨운 자", "Waker of the Old", "열다섯 번 탐색을 끝까지 마쳤다.", "Took fifteen delves to the heart.", "delves", 15, 18),
    feat("pilgrim", "순례자", "Pilgrim", "사당 여덟 곳을 찾았다.", "Found eight shrines.", "category", 8, 8, "shrine"),
    feat("bath_lover", "물을 아는 이", "Of Waters", "샘과 온천 여섯 곳을 찾았다.", "Found six springs.", "category", 6, 6, "spring"),
    feat("beast_hunter", "맥짐승 사냥꾼", "Vein-Hunter", "짐승의 굴 여섯 곳을 찾았다.", "Found six lairs.", "category", 6, 8, "lair"),
    feat("tower_reader", "옛탑을 읽는 이", "Reader of Towers", "유적 열 곳을 찾았다.", "Found ten ruins.", "category", 10, 10, "ruin"),
    feat("guest_of_peoples", "겨레의 손님", "Guest of the Peoples", "세 겨레의 숨은 마을을 찾았다.", "Found the hidden villages of three peoples.", "peoples", 3, 10),
    feat("friend_of_eight", "여덟 겨레의 벗", "Friend of the Eight", "여덟 겨레의 숨은 마을을 모두 찾았다.", "Found the hidden villages of all eight peoples.", "peoples", 8, 40),
    feat("many_tables", "여러 밥상", "Many Tables", "다섯 문화의 밥상에 앉았다.", "Sat at the tables of five cultures.", "cuisines", 5, 5),
    feat("world_table", "천하의 밥상", "Table of the World", "열두 문화의 밥상에 앉았다.", "Sat at the tables of twelve cultures.", "cuisines", 12, 18),
]
