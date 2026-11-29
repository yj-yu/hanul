"""Travel encounters (venue "road", met on arrival) by season, ground, continent and hour, for tools/explore/content.py."""

from kinds import L, fx


def opt(ko, en, effects=None, check=None, text=None, fail=None, fail_text=None, cost=0, next_=None, requires=None):
    o = {"names": L(ko, en)}
    if requires:
        o["requires"] = requires
    if cost:
        o["cost"] = cost
    if check:
        ability, difficulty, *skill = check
        o["check"] = {"difficulty": difficulty, "ability": ability}
        if skill:
            o["check"]["skill"] = f"core:skill/{skill[0]}"
    if effects:
        o["effects"] = effects
    if text:
        o["text"] = L(*text)
    if next_:
        o["next"] = next_
    if fail:
        o["failEffects"] = fail
    if fail_text:
        o["failText"] = L(*fail_text)
    return o


def enc(name, ko, en, requires, text, options, weight=8, scenes=None):
    first = {"id": "start", "text": L(*text), "options": options}
    return {"id": f"core:encounter/{name}", "names": L(ko, en), "venues": ["road"], "weight": weight,
            "requires": requires, "scenes": [first] + (scenes or [])}


JOURNEYS = [
    enc("snowbound_pass", "눈보라 고개", "Snowbound Pass", {"seasons": ["winter"], "terrains": ["mountain", "hills"], "ground": "wild"},
        ("고개를 넘는데 눈보라가 몰아친다. 앞이 보이지 않는다. 바위 틈에 작은 굴이 보인다.",
         "A blizzard sweeps the pass as you climb; you cannot see ahead. There is a small cave among the rocks."),
        [opt("굴에서 눈보라가 그치길 기다린다", "Wait out the storm in the cave", [fx("busy", 6), fx("stress", 4), fx("reveal", 1)],
             text=("굴 벽에 옛사람의 그림이 있다. 근처 어딘가를 가리키는 것 같다.", "Old paintings line the cave wall, pointing somewhere nearby.")),
         opt("이를 악물고 넘는다", "Grit your teeth and push on", check=("valour", 50, "hunting"), effects=[fx("fame", 2)],
             text=("눈을 헤치고 고개를 넘었다. 아랫마을 사람들이 놀란다.", "You break through the snow and over the pass; the village below is amazed."),
             fail=[fx("stress", 12), fx("silver", -12, -4)], fail_text=("길을 잃고 헤매다 짐 일부를 잃었다.", "You lose your way and part of your pack."))]),
    enc("ferryman_tale", "나루터 사공", "The Ferryman", {"terrains": ["river"], "ground": "road"},
        ("나룻배 사공이 배를 대며 묻는다. \"건너시려우? 삯은 은 셋이오. 이야기 한 자락이면 깎아 드리지.\"",
         "The ferryman pulls in and asks, \"Crossing? Three silver. Less if you've a tale to tell.\""),
        [opt("삯을 치른다", "Pay the fare", [fx("stress", -2)], cost=3, text=("사공이 강 윗마을 소문을 들려준다.", "The ferryman passes on gossip from upriver.")),
         opt("이야기를 들려준다", "Tell him a tale", check=("charm", 40, "performance"), effects=[fx("reveal", 1), fx("fame", 1)],
             text=("사공이 무릎을 치며 웃더니 강 건너 숨은 곳을 일러 준다.", "He slaps his knee and tells you of a hidden place across the river."),
             fail=[fx("silver", -3)], fail_text=("사공이 하품을 한다. 삯은 다 받았다.", "He yawns and takes the full fare."))]),
    enc("desert_mirage", "신기루", "Mirage", {"terrains": ["desert"]},
        ("지평선에 물빛 도시가 떠오른다. 가까이 갈수록 멀어진다.", "A city of shining water rises on the horizon, retreating as you approach."),
        [opt("신기루를 따라간다", "Follow the mirage", check=("wisdom", 50), effects=[fx("reveal", 1), fx("chart", 2)],
             text=("신기루 아래, 진짜 물웅덩이가 있었다. 대상 길잡이의 표식도 있다.", "Beneath the mirage there is real water, and a caravan guide's marker."),
             fail=[fx("stress", 10), fx("busy", 4)], fail_text=("한나절을 헤맨 끝에 원래 길로 돌아왔다.", "Half a day lost before you find your road again.")),
         opt("눈을 돌리고 길을 간다", "Look away and keep to the road", [fx("stress", 2)])]),
    enc("will_o_wisps", "도깨비불", "Will-o'-the-Wisps", {"terrains": ["forest", "jungle", "hills"], "hourFrom": 19, "hourTo": 4},
        ("숲 속에서 푸른 불이 하나, 둘, 셋 떠오른다. 이리 오라는 듯 흔들린다.", "Blue lights rise in the woods, one, two, three, bobbing as if to beckon."),
        [opt("불을 따라간다", "Follow the lights", check=("wisdom", 45, "divination"), effects=[fx("reveal", 2), fx("fame", 1)],
             text=("불이 멈춘 곳에 오래된 돌문이 있었다.", "Where the lights stop stands an ancient stone door."),
             fail=[fx("stress", 8), fx("silver", -10, -2)], fail_text=("불이 꺼지고, 돌아오니 주머니가 가벼워져 있다. 도깨비 장난이다.", "The lights go out; back on the road your purse is lighter. Goblin tricks.")),
         opt("소금을 뿌리고 물러난다", "Throw salt and back away", [fx("stress", -2)])]),
    enc("steppe_herders", "초원의 천막", "Tent on the Steppe", {"terrains": ["steppe"]},
        ("유목민 천막에서 연기가 오른다. 아이가 달려와 손짓한다.", "Smoke rises from a herders' tent; a child runs out, waving you over."),
        [opt("천막에 들러 차를 얻어 마신다", "Stop for tea", [fx("stress", -8), fx("chart", 2)],
             text=("늙은 목자가 바람과 풀의 길을 손으로 그려 보인다.", "An old herder traces the wind-roads and grass-roads with a finger.")),
         opt("말타기 겨루기를 청한다", "Challenge them to a race", check=("valour", 45, "hunting"), effects=[fx("fame", 3), fx("silver", 6, 14)],
             text=("천막 사람들이 환호한다. 상으로 은을 준다.", "The camp cheers and gives you silver as a prize."),
             fail=[fx("stress", 4)], fail_text=("아이에게 졌다. 다들 웃는다.", "Beaten by the child; everyone laughs."))]),
    enc("ebb_tide_cave", "썰물 동굴", "Low-Tide Cave", {"terrains": ["coast"]},
        ("썰물에 드러난 바위 사이로 굴 입구가 보인다. 밀물이 들기까지 한 시진.", "The ebb has bared a cave mouth among the rocks. An hour until the flood."),
        [opt("서둘러 들어가 본다", "Hurry in", check=("wisdom", 45, "seafaring"), effects=[fx("silver", 6, 24), fx("reveal", 1)],
             text=("조개껍질 사이에 은화와 낡은 해도 조각이 있었다.", "Among the shells are coins and a scrap of old chart."),
             fail=[fx("stress", 10)], fail_text=("물이 들어와 겨우 빠져나왔다.", "The tide comes in; you barely escape.")),
         opt("물때를 적어 두고 지나간다", "Note the tide and move on", [fx("chart", 1)])]),
    enc("jungle_fever", "늪 열병", "Marsh Fever", {"terrains": ["jungle", "river"], "seasons": ["summer"]},
        ("습한 열기에 머리가 지끈거린다. 열병의 기운이다.", "The wet heat makes your head throb; fever is coming on."),
        [opt("약초를 찾아 달인다", "Find herbs and brew them", check=("wisdom", 45, "medicine"), effects=[fx("stress", -4)],
             text=("쓴 약초 덕에 열이 내렸다.", "The bitter herbs break the fever."),
             fail=[fx("stress", 14), fx("busy", 8)], fail_text=("하루를 앓아누웠다.", "You lie sick for a day.")),
         opt("마을에서 약을 산다", "Buy medicine in the village", [fx("stress", -2)], cost=8)]),
    enc("blossom_picnic", "꽃놀이", "Blossom Picnic", {"seasons": ["spring"], "ground": "road", "land": "held"},
        ("길가 꽃나무 아래 고을 사람들이 돗자리를 펴고 노래한다. 한 사람이 술잔을 내민다.",
         "Under the blossoming trees by the road townsfolk sit on mats singing; one holds out a cup."),
        [opt("잔을 받고 함께 노래한다", "Take the cup and sing along", [fx("stress", -12), fx("fame", 1)],
             text=("꽃잎이 술잔에 떨어진다. 좋은 봄날이다.", "Petals fall into the cup. A fine spring day.")),
         opt("시 한 수를 읊는다", "Recite a poem", check=("wisdom", 45, "letters"), effects=[fx("fame", 4), fx("relation_ruler", 3)],
             text=("고을 선비들이 시를 베껴 간다. 이름이 퍼진다.", "The local scholars copy your verse; your name spreads."),
             fail=[fx("stress", 3)], fail_text=("운이 맞지 않았다. 다들 웃어 넘긴다.", "The rhyme falls flat; everyone laughs it off."))]),
    enc("harvest_hands", "가을걷이 일손", "Harvest Hands", {"seasons": ["autumn"], "terrains": ["plain", "river", "hills"]},
        ("들판에서 가을걷이가 한창이다. 일손이 모자라 농부가 품삯을 내건다.", "The harvest is in full swing; short of hands, a farmer offers day wages."),
        [opt("하루 거든다", "Lend a hand for a day", [fx("busy", 8), fx("silver", 6, 12), fx("stress", -4)],
             text=("땀 흘린 뒤 먹는 햅쌀밥이 꿀맛이다.", "New rice after honest sweat tastes like honey.")),
         opt("지나간다", "Pass by")]),
    enc("old_map_seller", "늙은 지도장수", "The Old Map-Seller", {"ground": "road", "land": "held"},
        ("길가 바위에 앉은 노인이 둘둘 만 지도를 늘어놓았다. \"어디로 가시오? 길은 내가 다 안다오.\"",
         "An old man on a roadside rock has rolled maps laid out. \"Where are you bound? I know every road.\""),
        [opt("지도를 산다 (은 15)", "Buy a map (15 silver)", [fx("chart", 3)], cost=15,
             text=("지도를 펼치니 세 고을 너머까지 그려져 있다.", "Unrolled, it shows the land three regions out.")),
         opt("숨은 곳을 묻는다 (은 25)", "Ask about hidden places (25 silver)", [fx("reveal", 2)], cost=25,
             text=("노인이 목소리를 낮춘다. \"아무에게도 말하지 마시오…\"", "He lowers his voice. \"Tell no one…\"")),
         opt("값을 깎아 본다", "Haggle", check=("charm", 50, "trade"), effects=[fx("chart", 2), fx("silver", -6)],
             text=("노인이 투덜대며 헐값에 넘긴다.", "Grumbling, he lets one go cheap."),
             fail=[fx("stress", 2)], fail_text=("\"그 값엔 못 팔지!\" 노인이 지도를 걷는다.", "\"Not at that price!\" He rolls up his maps."))]),
    enc("lost_wanderer", "길 잃은 나그네", "A Lost Wanderer", {"ground": "wild"},
        ("넋 나간 얼굴의 나그네가 비틀거린다. 사흘을 헤맸다고 한다.", "A dazed traveller staggers toward you; three days lost, he says."),
        [opt("먹을 것을 나누고 길을 일러 준다", "Share food and point the way", [fx("stress", -6), fx("fame", 2), fx("reveal", 1)],
             text=("나그네가 고마워하며 자기가 헤매다 본 이상한 곳을 이야기한다.", "Grateful, he tells you of a strange place he saw while lost.")),
         opt("못 본 척 지나간다", "Pretend not to see", [fx("stress", 4)])]),
    enc("vein_tracks", "맥짐승 발자국", "Vein-Beast Tracks", {"terrains": ["mountain", "forest", "hills", "jungle"], "ground": "wild"},
        ("진흙에 사람 머리만 한 발자국이 찍혀 있다. 아직 따뜻한 냄새가 난다.", "Tracks the size of a man's head are pressed into the mud; the smell is still warm."),
        [opt("발자국을 따라간다", "Follow the tracks", check=("valour", 50, "hunting"), effects=[fx("reveal", 1), fx("fame", 2)],
             text=("굴이 있는 자리를 알아냈다. 다음엔 제대로 채비하고 오리라.", "You find where its den lies. Next time you will come prepared."),
             fail=[fx("stress", 12)], fail_text=("덤불 너머에서 짐승이 울었다. 정신없이 달아났다.", "A roar beyond the thicket sends you running.")),
         opt("돌아서 간다", "Go round", [fx("busy", 2)])]),
    enc("pilgrim_band", "순례자 무리", "A Band of Pilgrims", {"ground": "road"},
        ("방울을 단 지팡이를 짚은 순례자들이 노래하며 지나간다.", "Pilgrims with belled staves pass by, singing."),
        [opt("함께 걸으며 이야기를 듣는다", "Walk with them and listen", [fx("stress", -6), fx("reveal", 1)],
             text=("순례자들이 다음 사당 가는 길을 알려 준다.", "They tell you the way to the next shrine.")),
         opt("시주한다 (은 5)", "Give alms (5 silver)", [fx("fame", 2), fx("stress", -8)], cost=5)]),
    enc("falling_star", "별똥별", "A Falling Star", {"hourFrom": 20, "hourTo": 3},
        ("밤하늘을 가르며 큰 별똥별이 떨어진다. 산 너머에서 빛이 번쩍한다.", "A great falling star splits the night sky; light flashes beyond the hills."),
        [opt("빛이 난 곳을 눈여겨 둔다", "Mark where the light fell", check=("wisdom", 40, "divination"), effects=[fx("reveal", 1), fx("stress", -3)],
             text=("별이 떨어진 방향을 따져 보니 어딘가 짚이는 곳이 있다.", "Reckoning where it fell, you think you know the place."),
             fail=[fx("stress", -2)], fail_text=("어디였는지 금세 흐려졌다. 그래도 아름다운 밤이다.", "The place soon blurs in memory. Still, a lovely night.")),
         opt("소원을 빈다", "Make a wish", [fx("stress", -6)])]),
    enc("frost_aurora", "오로라 아래", "Beneath the Aurora", {"continents": ["core:continent/seori"], "hourFrom": 19, "hourTo": 4},
        ("하늘에 초록 비단이 펄럭인다. 서리홀 사람들은 조상의 혼이 춤춘다고 한다.",
         "Green silk ripples across the sky; the Frosthall folk say the ancestors are dancing."),
        [opt("밤새 하늘을 본다", "Watch the sky all night", [fx("stress", -14), fx("busy", 4)],
             text=("마음 깊은 곳까지 맑아졌다.", "You feel clear to the bottom of your heart.")),
         opt("오로라 아래서 노래를 짓는다", "Compose a song beneath it", check=("charm", 45, "performance"), effects=[fx("fame", 4)],
             text=("사가 시인들이 너의 노래를 외워 간다.", "The saga-poets learn your song by heart."), fail=[fx("stress", 2)],
             fail_text=("입김만 얼었다.", "Only your breath freezes."))]),
    enc("whiteout_far_south", "흰 어둠", "The Whiteout", {"continents": ["core:continent/kkeut"]},
        ("하늘과 땅이 하얗게 붙었다. 방향을 잃었다. 멀리서 무언가 발을 끄는 소리.",
         "Sky and ground have fused white; you have lost all direction. Something drags its feet far off."),
        [opt("나침반과 별을 믿는다", "Trust compass and stars", check=("wisdom", 55, "seafaring"), effects=[fx("fame", 3), fx("chart", 2)],
             text=("방향을 되찾았다. 이 땅에서 살아남는 법을 하나 배웠다.", "You find your bearings, and one more way to survive this land."),
             fail=[fx("stress", 16), fx("busy", 6)], fail_text=("하루를 눈 속에 웅크려 버텼다.", "You huddle in the snow for a day.")),
         opt("눈굴을 파고 기다린다", "Dig a snow hole and wait", [fx("busy", 8), fx("stress", 6)])]),
    enc("great_herd_crossing", "큰짐승 떼의 행진", "The Great Herd Crossing", {"continents": ["core:continent/byeot"], "terrains": ["steppe", "river"]},
        ("땅이 울린다. 세뿔짐승 떼가 길을 가로질러 끝없이 지나간다.", "The ground shakes; a herd of three-horns crosses the road without end."),
        [opt("떼가 지나가길 기다린다", "Wait for the herd to pass", [fx("busy", 4), fx("stress", -6)],
             text=("지평선 끝까지 이어진 떼를 보며 넋을 놓았다.", "You lose yourself watching the herd stretch to the horizon.")),
         opt("떼 사이로 뚫고 간다", "Weave through the herd", check=("valour", 55, "hunting"), effects=[fx("fame", 4)],
             text=("뿔바람 사냥꾼들이 휘파람으로 박수를 친다.", "Hornwind hunters whistle their applause."),
             fail=[fx("stress", 14), fx("silver", -10, -2)], fail_text=("짓밟힐 뻔했다. 짐이 흩어졌다.", "Nearly trampled; your pack scattered."))]),
    enc("mist_spirit", "안개 정령", "Mist Spirit", {"continents": ["core:continent/saebyeok"], "terrains": ["mountain", "hills", "forest", "river"]},
        ("짙은 안개 속에서 누군가 이름을 부른다. 돌아보면 아무도 없다.", "In the thick mist someone calls your name. You turn; no one is there."),
        [opt("대답한다", "Answer", check=("charm", 45, "faith"), effects=[fx("reveal", 2), fx("stress", -4)],
             text=("안개가 갈라지며 길 하나가 드러난다. 안개 정령의 선물이다.", "The mist parts to show a path: a gift of the mist spirit."),
             fail=[fx("stress", 10), fx("busy", 3)], fail_text=("안개가 너를 한참 돌려 세웠다.", "The mist turns you round and round.")),
         opt("입을 다물고 걷는다", "Walk on in silence", [fx("stress", 2)])]),
    enc("pirate_toll_isles", "해적의 통행세", "A Pirate Toll", {"continents": ["core:continent/baramseom"], "terrains": ["coast"]},
        ("검은 돛 쪽배가 다가와 칼을 흔든다. \"이 바다는 우리 바다다!\"", "A black-sailed skiff pulls close, blades waving. \"This sea is ours!\""),
        [opt("통행세를 낸다 (은 12)", "Pay the toll (12 silver)", [fx("stress", 3), fx("reveal", 1)], cost=12,
             text=("해적이 은을 세더니 기분이 좋아져 근처 보물굴 소문을 흘린다.", "Counting the silver, the pirate cheers up and lets slip a rumour of a treasure cave.")),
         opt("맞서 싸운다", "Fight", check=("valour", 55, "arms"), effects=[fx("fame", 4), fx("silver", 8, 24)],
             text=("해적들이 물에 뛰어들어 달아났다.", "The pirates dive overboard and flee."),
             fail=[fx("silver", -20, -6), fx("stress", 10)], fail_text=("털리고 말았다.", "You are robbed."))]),
    enc("roadside_inn_tales", "주막의 이야기꾼", "Tales at a Roadside Inn", {"ground": "road", "land": "held", "hourFrom": 17, "hourTo": 23},
        ("주막 마루에서 이야기꾼이 옛 유적 이야기를 늘어놓는다. 손님들이 숨을 죽인다.",
         "On the inn's porch a storyteller spins tales of old ruins; the guests hold their breath."),
        [opt("술 한 잔 사고 끝까지 듣는다 (은 2)", "Buy a cup and hear it out (2 silver)", [fx("reveal", 1), fx("stress", -5)], cost=2,
             text=("이야기 속 유적이 실제로 있는 곳 같다.", "The ruin in the tale sounds like a real place.")),
         opt("내 여행담으로 맞받아친다", "Answer with your own travels", check=("charm", 45, "performance"), effects=[fx("fame", 3)],
             text=("손님들이 네 이야기에 더 빠져들었다.", "The guests are more taken with your story."), fail=[fx("stress", 3)],
             fail_text=("아무도 믿지 않는다.", "No one believes you."))]),
]
