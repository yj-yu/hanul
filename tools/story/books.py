"""The world's books: readable documents found in libraries, temples, shops and the hearts of ruins and tombs.

Each book is written by someone with a side to take, teaches the codex entries it tells, and may point at a hidden
place. Books that belong together form a set with a riddle; gathering them all answers it and wakes a skill.
Run through gen.py (writes content/core/books and content/core/booksets).
"""

import json
import os

BOOKS = []
SETS = []


def B(name, ko, en, author, genre, pages, read=(), sold=(), found=(), cultures=(), price=10, teaches=(), reveals=(), archives=()):
    # A library stands only where a court has built one, so what it lends is also kept at schools and palaces; the tea
    # house belongs to some town styles only, so its books are sung and read in taverns too.
    read = list(read)
    for extra, alts in (("library", ("school", "palace")), ("tea_house", ("tavern",))):
        if extra in read:
            read += [a for a in alts if a not in read]
    BOOKS.append(dict(
        id="core:book/" + name,
        names=dict(ko=ko, en=en),
        author=dict(ko=author[0], en=author[1]),
        genre=genre,
        pages=[dict(ko=p[0], en=p[1]) for p in pages],
        readAt=["core:structure/" + s for s in read],
        archiveCopies=[dict(region="core:region/" + region, structure="core:structure/" + structure) for region, structure in archives],
        soldAt=["core:structure/" + s for s in sold],
        foundIn=list(found),
        cultures=["core:culture/" + c for c in cultures],
        price=price,
        teaches=["core:lore/" + t for t in teaches],
        reveals=["core:sitekind/" + r for r in reveals],
    ))
    return "core:book/" + name


def S(name, ko, en, riddle, answer, books, abilities=None, skill=None, levels=1, fame=0):
    d = dict(id="core:bookset/" + name, names=dict(ko=ko, en=en), riddle=dict(ko=riddle[0], en=riddle[1]),
             answer=dict(ko=answer[0], en=answer[1]), books=list(books), abilities=abilities or {}, levels=levels, fame=fame)
    if skill:
        d["skill"] = "core:skill/" + skill
    SETS.append(d)


# ---------------------------------------------------------------- the four hymns (faith)

hymns = [
    B("hymn_moeeomi", "뫼어미 찬가", "The Hymn of Moeeomi",
      ("산사 노승들이 돌에 새긴 것을 옮겨 적음. 산이 무너지지 않는 것은 기도 덕이라 믿는 이들이다.",
       "Copied from what the mountain monks cut in stone; they believe the mountains stand because they pray."),
      "hymn",
      [("어깨가 무거운 어미여, 하늘이 내려앉지 않게 오늘도 서 계시라.\n\n우리가 돌을 하나 쌓으면 당신의 짐이 그만큼 가볍고, 우리가 돌을 하나 빼면 당신의 무릎이 그만큼 굽는다.",
        "Mother of the heavy shoulders, stand again today so the sky does not come down.\n\nEvery stone we pile lightens your load by that much; every stone we take bends your knee by that much."),
       ("열두 봉우리는 열두 해의 기도요, 골짜기는 당신이 쉰 한숨이다.\n\n이름을 다 부르고 나서 우리는 한 줄을 비워 둔다. 그 줄은 읽지 않는다.",
        "The twelve peaks are twelve years of prayer; the valleys are the sighs you let out.\n\nWhen every name has been called we leave one line empty. That line is never read.")],
      read=["temple", "shrine"], found=["shrine"], teaches=["god_moeeomi"]),
    B("hymn_mulmaru", "물마루의 노래", "The Song of Mulmaru",
      ("나룻배 사공들이 물때마다 부르는 노래를 받아 적은 책. 노래꾼마다 가사가 조금씩 다르다.",
       "The song the ferrymen sing at every tide, written down; no two singers keep the same words."),
      "hymn",
      [("하늘도 아니고 땅도 아닌 이여, 갈라짐 때 고인 이여.\n\n당신은 위에서 떨어진 것도 아래에서 솟은 것도 아니라, 둘이 떨어지며 남긴 눈물이라 한다.",
        "You who are neither sky nor ground, you who pooled at the Parting.\n\nThey say you neither fell from above nor rose from below: you are the tears the two left as they came apart."),
       ("배를 띄우는 이는 셋을 부르고, 그물을 거두는 이는 넷을 부른다.\n\n그러나 물에 빠진 이는 다섯째를 부른다고 한다. 살아 돌아온 이는 그 이름을 말하지 않는다.",
        "Those who push off call three names; those who haul the nets call four.\n\nBut the drowning, they say, call a fifth. Those who come back alive will not speak it.")],
      read=["temple"], sold=["market"], found=["spring", "cave"], price=8, teaches=["god_mulmaru"]),
    B("litany_birot", "비롯 탄원서", "The Litany of Birot",
      ("첫불 사제단의 오래된 기도문. 비롯을 해방자로 섬기는 쪽의 글이라, 온을 감옥이라 부른다.",
       "An old prayer of the First Fire's priests. It serves Birot as liberator, so it calls On a prison."),
      "scripture",
      [("처음에 모든 것이 한 몸에 갇혀 있었다. 아무도 숨 쉬지 못했고 아무도 이름이 없었다.\n\n비롯이 스스로를 태워 틈을 열었다. 그 불이 아니었다면 너도 나도 없었다.",
        "In the beginning all things were shut inside one body. Nobody breathed and nobody had a name.\n\nBirot burned itself to open the gap. Without that fire there would be neither you nor me."),
       ("그러므로 불을 두려워하지 말라. 불은 가르는 것이고, 가르는 것은 낳는 것이다.\n\n다만 기억하라. 비롯도 다 타고 남은 것이 있었다. 그것을 누가 가져갔는지는 이 기도문에 적혀 있지 않다.",
        "So do not fear the fire. Fire parts, and to part is to give birth.\n\nBut remember: even Birot left something unburnt. Who took it away, this litany does not say.")],
      read=["temple"], found=["shrine", "ruin"], teaches=["god_birot"]),
    B("lullaby_dalgeureut", "달그릇 자장가", "The Lullaby of Dalgeureut",
      ("무덤 벽에 쓰인 자장가. 아이를 잃은 어미가 썼다고도, 무덤지기가 썼다고도 한다.",
       "A lullaby written on a tomb wall. Some say a mother who lost her child wrote it, some say the tomb-keeper."),
      "verse",
      [("자거라, 달그릇이 차오른다. 오늘 꾼 꿈은 그릇에 담겨 내일 비워진다.\n\n자거라, 떠난 이도 그 그릇 안에 있다. 그릇이 비면 그들은 어디로 가나.",
        "Sleep: the moon bowl is filling. Tonight's dreams go into the bowl and tomorrow it is emptied.\n\nSleep: those who left are in the bowl too. When it empties, where do they go?"),
       ("한울에게 묻지 마라, 너무 멀다. 누리에게 묻지 마라, 다 기억해 버린다.\n\n이름 없는 검은 달에게도 묻지 마라. 대답할 것이다.",
        "Do not ask Hanul; it is too far. Do not ask Nuri; it remembers everything.\n\nAnd do not ask the nameless black moon. It will answer.")],
      found=["tomb"], sold=["shop"], price=6, teaches=["god_dalgeureut", "god_geumeum"]),
]
S("hymns", "네 찬가", "The Four Hymns",
  ("어느 사원도 신을 같은 수로 세지 않는다. 네 찬가를 모두 읽고, 늘 비워 두는 한 줄이 누구의 것인지 찾으라.",
   "No temple counts the gods alike. Read all four hymns and find whose line is always left empty."),
  ("네 찬가는 모두 마지막에 한 이름을 비워 둔다. 그믐, 태어나기를 거절한 신이다. 부르지 않는 이름도 처음부터 셈에 들어 있었다. 기도는 그 빈 줄을 지키려고 생겼다.",
   "All four hymns leave one name empty at the end: Geumeum, the god that refused to be born. The name nobody calls was in the count from the start, and prayer began as a way of guarding that empty line."),
  hymns, abilities={"wisdom": 1}, skill="faith", levels=1, fame=6)

# ---------------------------------------------------------------- the star-iron dispute (smithing, valour)

iron = [
    B("iron_needle", "한울의 바늘에 관하여", "On the Needle of Hanul",
      ("천원 천문관 학사가 쓴 논고. 별쇠가 하늘의 뜻이어야 황실이 서므로, 학사는 결론을 먼저 정해 두었다.",
       "A treatise by a scholar of the Cheonwon observatory. The throne stands only if star-iron is heaven's will, so the scholar chose the conclusion first."),
      "treatise",
      [("별쇠는 갈라짐의 상처를 꿰매라고 한울이 내린 바늘이다. 태조는 그 바늘로 천추를 세웠고, 천추는 하늘과 땅을 잇는 마지막 땀이었다.\n\n바늘이 부러졌다면 꿰맬 이가 다시 나타나야 한다.",
        "Star-iron is the needle Hanul sent down to stitch the wound of the Parting. The Founder raised Heavenspire with it, and Heavenspire was the last stitch between sky and ground.\n\nIf the needle has snapped, someone must come again to sew."),
       ("붙임. 바늘의 무게를 달았더니 천 근이었다. 기록이 이상하다. 바늘이 그렇게 무거울 리 없다. 다른 이들의 기록과 맞추어 보아야 한다.",
        "Note: the needle weighed a thousand measures. The record is strange; no needle could weigh so much. It must be compared with the others' accounts.")],
      read=["library", "school"], cultures=["cheonwon", "seorihol"], teaches=["star_iron_needle"]),
    B("iron_bone", "비롯의 뼈 (금서)", "Birot's Bones (Forbidden)",
      ("첫불의 이단 설교자 무리가 몰래 찍어 돌린 책. 사원은 이 책을 불태우라 했다. 첫불 사원이 불태우라 한 책이다.",
       "Printed in secret by heretic preachers of the First Fire and passed hand to hand. The temple ordered it burned, which from a temple of fire is saying something."),
      "scripture",
      [("비롯은 다 타지 않았다. 남은 뼈가 하늘에서 떨어졌고, 사람들은 그것을 별쇠라 불렀다.\n\n그러니 별쇠로 세운 천추는 신의 무덤 위에 세운 집이었다. 무덤 위에서 잠든 자가 깨어난 것을 누가 탓하랴.",
        "Birot did not burn away entirely. The bones that remained fell from the sky, and people called them star-iron.\n\nSo Heavenspire, built of star-iron, was a house raised on a god's grave. Who can blame the sleeper for waking?"),
       ("뼈를 달아 보았다는 자의 말을 옮긴다. 천 근이었다고 한다.\n\n이 책을 읽은 자는 별쇠를 벼리지 말라. 뼈는 벼리는 것이 아니라 묻는 것이다.",
        "We pass on the word of one who claims to have weighed the bones: a thousand measures.\n\nWhoever reads this, do not forge star-iron. Bones are not for forging; they are for burying.")],
      sold=["market"], found=["shrine"], price=24, teaches=["star_iron_bone"]),
    B("iron_tooth", "깊은홀 채굴 장부", "The Deephall Mining Ledger",
      ("돌메 깊은홀의 망치꾼들이 쓴 장부. 셈은 정확하지만, 돌메는 하늘 이야기를 믿지 않는다.",
       "A ledger kept by the hammerers of the Dolme deephalls. Its sums are exact, but the Dolme do not believe in sky stories."),
      "ledger",
      [("열두째 갱도, 아흐레째. 맏이의 이빨 맥을 찾았다. 쇠가 아니다. 망치가 튄다.\n\n하늘에서 떨어졌다는 소리는 땅 위 사람들 말이다. 우리는 이것을 아래에서 파냈다. 땅이 이를 갈 때 부러진 이빨이다.",
        "Twelfth shaft, ninth day. Found the vein of the Eldest's Tooth. Not iron; the hammer bounces.\n\nThat it fell from the sky is surface talk. We dug it up from below: a tooth that broke when the ground ground its teeth."),
       ("달아 보니 천 근. 같은 덩이가 셋 더 있다고 옛 장부에 적혀 있다. 하나는 우리가 팔았고, 셋은 행방을 모른다.\n\n산 자는 누구였나. 장부의 그 줄은 누군가 긁어 지웠다.",
        "Weighed: a thousand measures. The old ledgers say there were three more lumps like it. We sold one; the other three are lost.\n\nWho bought it? Someone has scraped that line out of the ledger.")],
      found=["cave", "ruin"], read=["library"], cultures=["dolme_deephold"], teaches=["star_iron_tooth"], reveals=["deep_sinkhole"]),
    B("iron_dark", "그늘의 쪽지 다섯째 장", "The Fifth Leaf of the Unlit",
      ("검은 달 교단이 무덤에 숨겨 둔 쪽지. 누가 읽을지 알고 쓴 글처럼 읽힌다.",
       "A leaflet the Black Moon cult hid in a tomb. It reads as if it knew who would find it."),
      "letter",
      [("너는 바늘이라 들었을 것이고, 뼈라 들었을 것이고, 이빨이라 들었을 것이다.\n\n별쇠는 쇠가 아니다. 빛을 붙잡아 두는 그믐의 한 조각이다. 그래서 무겁다. 빛은 원래 무거운 것이다.",
        "You will have heard it was a needle, a bone, a tooth.\n\nStar-iron is not iron. It is a sliver of Geumeum that holds light fast. That is why it is heavy: light was always heavy."),
       ("네 기록을 다 모은 자는 알 것이다. 모두 같은 무게를 적었다는 것을.\n\n하나를 넷이 달았다면 무게가 같을 것이다. 넷을 넷이 달았어도 같을 수 있다. 어느 쪽인지 알게 되거든, 검은 달이 뜨는 밤에 말하라.",
        "Whoever gathers all four accounts will see they all wrote the same weight.\n\nIf four people weighed one lump, the weights would match. If four weighed four lumps, they might match too. When you know which, say it under the black moon.")],
      found=["tomb"], teaches=["star_iron_dark", "black_moon"]),
]
S("star_iron", "별쇠 네 조각의 논쟁", "The Star-Iron Dispute",
  ("네 기록이 모두 같은 무게를 적었다. 별쇠가 하나였다면, 왜 네 믿음이 저마다 달아 보아야 했나?",
   "All four accounts wrote the same weight. If there was one star-iron, why did four faiths each have to weigh it?"),
  ("넷이 같은 저울을 썼다. 별쇠는 처음부터 네 덩이였고, 믿음마다 제 몫만 보고 그것을 전부라 불렀다. 태조는 넷을 다 모아 천추를 세웠다. 쇠를 읽을 줄 알게 된 손은 이제 별쇠의 결을 안다.",
   "All four used the same scales. The star-iron was four lumps from the first, and each faith saw only its own and called it the whole. The Founder gathered all four to raise Heavenspire. Hands that have learned to read the metal now know the grain of star-iron."),
  iron, abilities={"valour": 1}, skill="smithing", levels=2, fame=8)

# ---------------------------------------------------------------- the tower keepers' logs (divination, wisdom)

towers = [
    B("tower_log_east", "동탑지기 일지", "Log of the East Tower Keeper",
      ("탑 아래 움막에서 평생을 산 탑지기의 일지. 글씨가 해마다 작아진다.",
       "The log of a keeper who lived his whole life in a hut beneath a tower. The writing grows smaller every year."),
      "log",
      [("마흔한 해째. 오늘 밤 탑이 울었다. 문도 창도 없는 탑이 어떻게 우는가.\n\n돌에 귀를 대 보니 위가 아니라 아래에서 울린다. 아버지도 할아버지도 이런 말은 남기지 않았다.",
        "Forty-first year. Tonight the tower wept. How does a tower with no door or window weep?\n\nI put my ear to the stone: it rings from below, not above. Neither father nor grandfather wrote of this."),
       ("마흔두 해째. 같은 소리. 이번에는 날짜를 적는다. 천추가 깨진 지 꼭 한 해 되는 밤이다.\n\n다른 탑의 지기들도 들었을까. 서쪽 탑까지는 사흘 길이다.",
        "Forty-second year. The same sound. This time I write the date: one year to the night since Heavenspire broke.\n\nDid the keepers of the other towers hear it? The west tower is three days' walk.")],
      found=["ruin"], read=["library"], teaches=["old_towers", "towers_stir"], reveals=["old_tower"]),
    B("tower_log_west", "서탑지기 일지", "Log of the West Tower Keeper",
      ("서탑지기의 일지. 학당에 보낸 편지의 초안이 끼어 있다.",
       "The log of the west tower's keeper, with drafts of letters to the Star Academy tucked inside."),
      "log",
      [("별의 학당 어른들께. 탑 안에서 소리가 납니다. 숫자를 셀 수 있는 소리입니다. 하나, 쉬고, 하나, 쉬고.\n\n답장이 없으면 다음 보름에 다시 쓰겠습니다.",
        "To the elders of the Star Academy: there is a sound inside the tower, a sound one can count. One, rest, one, rest.\n\nIf no answer comes I will write again at the next full moon."),
       ("답장이 왔다. 옛사람들은 혈마다 탑을 세웠고, 탑은 맥을 듣는 귀였다고 한다.\n\n그렇다면 귀가 왜 소리를 내는가. 학당은 그 물음에는 답하지 않았다.",
        "An answer came. The old folk raised a tower over every well, it says, and each tower was an ear for listening to the Maek.\n\nThen why would an ear make a sound? The Academy did not answer that.")],
      found=["ruin", "relic"], read=["library", "school"], teaches=["long_silence", "star_academy"], reveals=["star_observatory"]),
    B("tower_log_last", "마지막 탑지기의 쪽지", "The Last Keeper's Note",
      ("세 탑지기 가운데 마지막으로 살아남은 이가 남긴 짧은 쪽지. 탑 틈에 끼워져 있었다.",
       "A short note left by the last of the three keepers still living, wedged into a crack in a tower."),
      "letter",
      [("동탑지기는 죽었고 서탑지기는 학당으로 갔다가 돌아오지 않았다. 나는 셋째 탑에서 같은 밤에 같은 소리를 들었다.\n\n셋을 이으면 혈 하나를 둘러싼다. 탑은 귀가 아니다.",
        "The east keeper is dead, and the west keeper went to the Academy and never came back. In the third tower I heard the same sound on the same night.\n\nJoin the three and they ring a single well. The towers are not ears."),
       ("옛사람들은 사라진 것이 아니라 내려간 것이 아닐까. 그리고 탑으로 입구를 막은 것이 아닐까.\n\n이 쪽지를 찾은 이여, 탑에 귀를 대지 말라. 저쪽도 듣고 있다.",
        "What if the old folk did not vanish but went down, and sealed the way behind them with the towers?\n\nWhoever finds this note: do not put your ear to a tower. The other side is listening too.")],
      found=["wonder", "ruin", "shard"], teaches=["era_03_tower_builders"], reveals=["buried_hall"]),
]
S("towers", "탑지기들의 일지", "The Tower Keepers' Logs",
  ("세 탑지기가 같은 밤에 같은 소리를 적었다. 소리는 어디서 왔고, 탑은 무엇이었나?",
   "Three keepers wrote down the same sound on the same night. Where did it come from, and what were the towers?"),
  ("소리는 탑 안이 아니라 아래, 혈 깊은 곳에서 올라왔다. 탑은 귀가 아니라 마개였다. 옛사람들은 사라진 것이 아니라 내려갔고, 천추가 깨지자 마개가 헐거워졌다. 이제 너는 별과 맥의 박자를 함께 셀 수 있다.",
   "The sound came not from inside the towers but from below, deep in the wells. The towers were not ears but stoppers. The old folk did not vanish; they went down, and when Heavenspire broke the stoppers worked loose. Now you can count the beat of the stars and the Maek together."),
  towers, abilities={"wisdom": 1}, skill="divination", levels=2, fame=10)

# ---------------------------------------------------------------- travels of the long road (trade, charm)

road = [
    B("road_east", "긴 길 여정기 첫째 권: 동쪽 관문에서", "Travels on the Long Road I: From the East Gate",
      ("길벗 연합의 늙은 대상 우두머리가 쓴 여정기. 자기 상단 이야기는 언제나 조금 부풀린다.",
       "Travels written by an old caravan master of the Gilbeot League, who always swells his own caravan's part a little."),
      "travel",
      [("동쪽 관문을 나서면 첫날은 비단, 둘째 날은 소금, 셋째 날은 소문을 판다.\n\n소문이 가장 비싸다. 무게가 없어서 낙타가 지치지 않고, 팔아도 줄지 않는다.",
        "Out of the east gate, on the first day you sell silk, on the second salt, on the third rumours.\n\nRumours fetch the most: they weigh nothing, so the camels never tire, and selling them does not use them up."),
       ("관문에서 사흘 거리에 우물이 하나 있다. 지도에는 없다. 물이 뜨겁고, 마시면 꿈을 꾼다.\n\n우리 상단은 늘 거기서 쉬었다. 다른 상단은 그 우물을 모른다. 이제 너도 안다. 값은 나중에 치르라.",
        "Three days from the gate there is a well, not on any map. The water is hot, and those who drink it dream.\n\nOur caravan always rested there; the others do not know it. Now you do. Pay me later.")],
      sold=["market", "shop"], read=["tea_house"], price=12, teaches=["long_road", "gilbeot"], reveals=["hot_spring"]),
    B("road_desert", "긴 길 여정기 둘째 권: 모래의 바다", "Travels on the Long Road II: The Sea of Sand",
      ("같은 대상 우두머리의 둘째 권. 첫째 권보다 덜 부풀렸다고 서문에 적었지만 믿기 어렵다.",
       "The same master's second volume. The preface swears it exaggerates less than the first, which is hard to believe."),
      "travel",
      [("모래 위에서는 별이 길이다. 그런데 별이 길이라면, 길은 왜 오아시스에서 오아시스로만 이어지나.\n\n늙은 낙타몰이가 말하기를, 길이 별을 따른 게 아니라 별이 혈을 따른다 했다. 나는 그 말을 반만 믿는다.",
        "On sand the stars are the road. But if the stars are the road, why does it only run from oasis to oasis?\n\nAn old camel driver told me the road does not follow the stars; the stars follow the wells. I believe half of that."),
       ("모래에 반쯤 묻힌 상단을 보았다. 짐은 그대로였다. 사람만 없었다.\n\n우리는 짐에 손대지 않았다. 다음 상단이 손댔을 것이다. 너라면 어떻게 하겠나.",
        "We passed a caravan half buried in sand. The loads were all there. Only the people were gone.\n\nWe did not touch the goods. The next caravan will have. What would you do?")],
      sold=["market"], read=["tea_house"], price=12, teaches=["realm_karamsar"], reveals=["lost_caravan", "oasis_pool"]),
    B("road_sea", "긴 길 여정기 셋째 권: 길이 바다에 닿는 곳", "Travels on the Long Road III: Where the Road Meets the Sea",
      ("셋째 권. 우두머리가 늙어 손자가 받아 적었다. 손자의 의견이 군데군데 섞여 있다.",
       "The third volume. The master grew old and his grandson took it down; the grandson's opinions creep in here and there."),
      "travel",
      [("길은 향료 해안에서 끝나지 않는다. 배를 갈아탈 뿐이다. 바다 너머에도 대륙이 있고, 그곳 사람들은 우리 하늘을 다르게 센다.\n\n(손자 붙임: 할아버지는 바다를 싫어하셨다. 그래서 이 권은 짧다.)",
        "The road does not end at the spice coast; you only change to a ship. There are continents beyond the sea, and their people count our sky differently.\n\n(Grandson's note: Grandfather hated the sea. That is why this volume is short.)"),
       ("가라앉은 배 이야기를 하나 적는다. 별쇠를 실었다는 배다. 선원들이 바늘이 북쪽을 가리키지 않는다고 했다.\n\n배는 곶 아래 어딘가에 있다. 할아버지는 그 곶 이름을 끝내 말하지 않으셨다.",
        "One story of a sunken ship: a ship, they say, that carried star-iron. The crew said the compass needle would not point north.\n\nThe ship lies somewhere under a headland. Grandfather never would name it.")],
      sold=["market", "shop"], price=14, teaches=["beyond_sea", "spice_houses"], reveals=["shipwreck"]),
    B("road_ledger", "어느 대상의 빚 장부", "A Caravan's Debt Book",
      ("여정기 네 권째로 엮여 팔리는 장부. 누구에게 무엇을 빚졌는지, 길 위의 모든 이름이 들어 있다.",
       "A ledger sold bound as the fourth volume of the Travels: who owed what to whom, with every name on the road in it."),
      "ledger",
      [("빚진 이: 동관 객주 셋, 모래우물 무녀 하나, 나룻사공 하나 (한 푼, 갚지 않음).\n\n빚을 준 이: 이름 없는 늙은이 하나. 우리가 길을 잃었을 때 길을 가르쳐 주었다. 값을 물으니 웃기만 했다.",
        "Owed to: three innkeepers of the east gate, one sand-well priestess, one ferryman (one copper, never paid).\n\nOwed by us to: a nameless old man who showed us the way when we were lost. When we asked his price he only laughed."),
       ("마지막 줄. 길을 따라 혈을 이어 그리면, 길이 사람을 따라 난 것이 아니라 사람이 맥을 따라 걸었다는 것을 안다.\n\n그러니 길에 진 빚은 땅에 진 빚이다.",
        "Last line: draw the wells along the road and join them, and you see the road did not follow people; people walked along the Maek.\n\nSo a debt to the road is a debt to the ground.")],
      sold=["market"], found=["relic", "village"], price=10, teaches=["ferry_debt", "maek"]),
]
S("long_road", "긴 길 여정기", "Travels on the Long Road",
  ("여정기 네 권에 적힌 우물과 쉼터를 지도 위에 이으면 무엇이 그려지는가?",
   "Join the wells and resting places of the four volumes on a map. What do they draw?"),
  ("길은 맥을 따라 났다. 상인들은 모르는 채 혈에서 혈로 걸었고, 그래서 긴 길 위의 장터는 늘 붐볐다. 이제 너는 어느 고을에 무엇이 모자라고 무엇이 남는지, 땅의 결로 읽는다.",
   "The road follows the Maek. Merchants walked from well to well without knowing it, and that is why the markets of the Long Road were always busy. Now you read what a town lacks and what it has to spare in the grain of the land itself."),
  road, abilities={"charm": 1}, skill="trade", levels=2, fame=6)

# ---------------------------------------------------------------- six ways of war (command, arms)

war = [
    B("war_ice", "얼음강 진중일기", "The Ice River Campaign Diary",
      ("얼음강 전투에 종군한 서기의 일기. 이긴 쪽 서기라 이긴 장수를 너무 좋아한다.",
       "The diary of a clerk who marched to the Ice River. He served the winning side and is too fond of its general."),
      "chronicle",
      [("강이 얼었다. 적은 얼음을 믿고 건넜고, 장군은 얼음을 믿지 않았다.\n\n장군은 사흘 동안 북을 치지 않았다. 병사들은 겁을 먹었다고 수군댔다. 넷째 날 아침, 해가 얼음을 데울 때 북이 울렸다.",
        "The river froze. The enemy trusted the ice and crossed; the general did not trust it.\n\nFor three days the general beat no drums, and the soldiers whispered that he was afraid. On the fourth morning, as the sun warmed the ice, the drums sounded."),
       ("땅을 아는 장수는 칼을 덜 쓴다. 장군의 말이다.\n\n덧붙임: 이 일기의 마지막 장은 누가 찢어 갔다. 무엇이 적혀 있었는지 아는 이는 장군뿐이다.",
        "A general who knows the ground uses the sword less. So the general said.\n\nAddendum: someone tore out the last page of this diary. Only the general knows what it said.")],
      read=["library", "palace"], sold=["shop"], found=["relic"], price=16, teaches=["ice_river"]),
    B("war_fire", "빛과 불의 전쟁 패전기", "The Light and Fire War: An Account of Defeat",
      ("진 쪽 장수가 귀양지에서 쓴 글. 패배의 까닭을 남 탓으로 돌리는 대목이 많지만, 그만큼 솔직한 대목도 있다.",
       "Written in exile by a general on the losing side. He blames others often, and is honest just as often."),
      "chronicle",
      [("우리는 믿음 때문에 싸웠고, 적은 보급 때문에 싸웠다. 그래서 우리가 졌다.\n\n성전을 외치는 병사는 첫날 가장 용감하고 열흘째에 가장 배고프다.",
        "We fought for faith and the enemy fought for supply. That is why we lost.\n\nA soldier who cries holy war is bravest on the first day and hungriest on the tenth."),
       ("기병은 옆구리를 칠 때 열 배가 되고, 앞을 칠 때 절반이 된다. 나는 그것을 알면서도 앞을 쳤다. 사제가 보고 있었기 때문이다.\n\n장수여, 누가 보고 있는지보다 어디가 비었는지를 보라.",
        "Horse strikes a flank at ten times its worth and a front at half. I knew it and struck the front anyway, because the priest was watching.\n\nGeneral, look less at who is watching and more at where the line is thin.")],
      read=["library"], sold=["shop"], found=["relic", "ruin"], price=16, teaches=["light_fire_war"]),
    B("war_gate", "북관을 연 장군의 변명", "The Apology of the General Who Opened the North Gate",
      ("천하가 배신자라 부르는 장군이 처형 전날 썼다는 글. 진본인지는 아무도 모른다.",
       "Said to have been written the night before his execution by the general the world calls a traitor. Nobody knows if it is genuine."),
      "letter",
      [("나는 성문을 열었다. 그것은 사실이다. 열지 않았다면 성 안의 굶주린 이들이 서로를 먹었을 것이다. 그것도 사실이다.\n\n사관은 첫째 사실만 적을 것이다.",
        "I opened the gate. That is true. Had I not, the starving inside the walls would have eaten one another. That is true too.\n\nThe historians will write down only the first."),
       ("포위하는 이에게 한마디 남긴다. 성을 이기는 것은 돌이 아니라 날짜다. 곳간이 비는 날을 세라.\n\n포위당한 이에게도 한마디. 곳간을 세는 것은 적만이 아니다. 네 성 안에도 날짜를 세는 이가 있다.",
        "A word for those who besiege: walls are beaten not by stones but by days. Count the day the granary empties.\n\nAnd for the besieged: the enemy is not the only one counting your granary. Someone inside your walls is counting too.")],
      sold=["market"], found=["tomb", "relic"], price=20, teaches=["traitor_general", "gatekeeper_seol"]),
    B("war_banners", "깃발 읽는 법", "How to Read Banners",
      ("군사 학당에서 쓰는 교본. 그림이 많고 글은 적다.",
       "A primer used at a military school: many pictures, few words."),
      "manual",
      [("깃발이 높이 서면 장수가 겁이 없거나 어리석다. 깃발이 낮으면 장수가 꾀가 있거나 이미 졌다.\n\n어느 쪽인지 알려면 깃발 아래의 말 발굽을 보라. 진흙이 마르지 않았다면 방금 왔다.",
        "A banner held high means a fearless general or a foolish one. A banner held low means a cunning one or one already beaten.\n\nTo tell which, look at the hooves beneath it. If the mud is still wet, they have only just arrived."),
       ("진형은 셋이면 족하다. 막는 꼴, 찌르는 꼴, 감싸는 꼴. 나머지는 이름만 다르다.\n\n어느 꼴이든, 바꿀 때가 가장 약하다. 적이 진형을 바꾸는 순간을 놓치지 말라.",
        "Three formations are enough: the one that holds, the one that pierces, the one that wraps. The rest are only names.\n\nWhichever it is, it is weakest while it changes. Do not miss the moment the enemy shifts formation.")],
      read=["school", "library"], sold=["shop"], price=12, teaches=["lovers_banners"]),
]
S("ways_of_war", "싸움의 네 갈래", "Four Ways of War",
  ("이긴 장수, 진 장수, 배신한 장수, 가르치는 장수가 같은 것을 말한다. 넷이 입을 모은 한 가지는 무엇인가?",
   "A victor, a loser, a traitor and a teacher all say the same thing. What is the one thing the four agree on?"),
  ("넷 모두 칼보다 먼저 땅과 날짜를 보라고 했다. 얼음이 녹는 날, 보급이 끊기는 날, 곳간이 비는 날, 진형이 바뀌는 날. 싸움은 그날을 먼저 아는 쪽이 이긴다. 이제 너는 군사를 부릴 때 그날을 본다.",
   "All four said to look at the ground and the calendar before the sword: the day the ice melts, the day supply runs out, the day the granary empties, the day the formation changes. The side that knows that day first wins. Now, when you lead troops, you see it."),
  war, abilities={"command": 1}, skill="arms", levels=1, fame=10)

B("oath_by_the_threshold", "문턱 아래 접힌 쪽지", "A Folded Note at the Threshold",
  ("바람재 큰 절 문지기가 새벽마다 받아 적은 말. 부엌에서 밥을 짓지 못한 날마다 검은 점을 찍었다.",
   "Words recorded at dawn by the doorkeeper of Baramjae Temple. A black dot marks each day the kitchen went cold."),
  "letter",
  [("문을 열어 주고 나면 우리가 그 사람을 안다고 생각하기 쉽다. 먹고 난 자리에 그 집 숟가락 자국이 남아도, 그 집 사정을 다 안다고 여기지 마시오. 우리가 놓아 준 사람 가운데 다른 집에 들어가 거기 사람을 끌고 나온 자도 있었소.",
    "Once you open your door to someone, it is easy to think you know them. Even if their spoon leaves a mark on your table, do not suppose you know the whole of their story. We have let people go who later went into other houses and dragged someone out."),
   ("문을 열자고 했던 사람한테 우리가 어찌할지를 물었소. 그는 밥을 더 하자고 했소. 한 사람 몫만 지으면 문 앞에 누가 왔을 때 어느 사람한테 먹일지 또 우리가 정하게 된다고 했소.",
    "I asked the woman who first proposed opening the door what we should do. She said to put more rice on. If we cooked for only one, then every time someone came to the door it would be up to us again to decide who got fed.")],
  read=["shrine"], found=["shrine", "cave"], price=10, teaches=["era_18_black_moon_rises", "black_moon_widows_oath"],
  archives=[("baramjae", "temple")])

B("night_sluice_roll", "날짜를 지우지 않은 장부", "The Ledger with Both Dates",
  ("태경 궁궐에 남은 수로계 서리 유명하의 사본. 아들의 이름은 한 줄도 쓰지 않았다.",
   "The copy kept at Taegyeong Palace by Yu Myeongha, a water clerk. His son's name appears nowhere in it."),
  "chronicle",
  [("상류 장부에는 초열흘, 하류 장부에는 열이틀. 사흘 동안 물을 받은 적 없다는 밭에서도 아침마다 수문 당번을 냈다. 그 집들이 낸 당번 이름을 베꼈다. 조정에서 정한 물의 양은 베끼지 않았다.",
    "The upper ledger says the tenth, the lower one the twelfth. Down at the fields that saw no water for three days, families still sent someone every morning to take a turn at the sluice. I copied the names of those they sent. I did not copy the amount of water the court said we had received."),
   ("아들이 쓰던 도장이 돌아왔다. 무슨 뜻으로 이 도장이 돌아왔느냐고 물었다. 가져온 사람은 대답 대신 그것을 놓고 나갔다. 나도 그의 이름은 묻지 않았다. 이제는 그 이름을 물을 기회가 있었던 것이 생각난다.",
    "My son's seal came back. I asked what it meant to bring it back like this. The man who brought it set it down and left. I did not ask his name either. Now I remember that I had the chance.")],
  read=["library"], found=["ruin"], price=12, teaches=["era_18_black_moon_rises", "black_moon_night_roll"],
  archives=[("taegyeong", "palace")])

# ---------------------------------------------------------------- the leaves of the Unlit (thievery, charm)

unlit = [
    B("unlit_first", "그늘의 쪽지 첫째 장", "The First Leaf of the Unlit",
      ("검은 달 교단이 사당에 남긴 쪽지. 날짜 대신 달 모양이 그려져 있다.",
       "A leaflet the Black Moon cult left in a shrine, with the shape of a moon drawn where a date should be."),
      "letter",
      [("이 쪽지를 찾았다면 너는 이미 우리를 찾고 있었다.\n\n한울은 멀고 누리는 무겁다. 그믐만이 가깝다. 태어나지 않았으니 죽지도 않고, 이름이 없으니 지워지지도 않는다.",
        "If you have found this leaf, you were already looking for us.\n\nHanul is far and Nuri is heavy. Only Geumeum is near: never born, it cannot die; nameless, it cannot be erased."),
       ("다음 쪽지는 지워진 이름이 있는 곳에 있다. 사람들이 일부러 긁어낸 글자를 찾으라.",
        "The next leaf lies where a name was erased. Look for writing that someone scraped away on purpose.")],
      found=["shrine", "cave"], teaches=["black_moon", "god_geumeum"], reveals=["spirit_gate"]),
    B("unlit_scraped", "긁힌 비문 탁본", "Rubbing of a Scraped Inscription",
      ("누군가 무덤 벽의 긁힌 비문을 종이에 떠 왔다. 사이사이에 다른 손으로 쓴 글씨가 있다.",
       "Someone took a rubbing of a scraped inscription on a tomb wall. Between the lines, another hand has written."),
      "riddle",
      [("[긁혀 읽을 수 없음] 은 처음부터 있었다. 한울보다 먼저, 누리보다 먼저.\n\n(다른 손: 신의 수를 세는 자들은 늘 하나를 빼고 센다. 그 하나가 여기 있었다.)",
        "[scraped, unreadable] was there from the first: before Hanul, before Nuri.\n\n(Another hand: those who count the gods always leave one out. That one was here.)"),
       ("[긁혀 읽을 수 없음] 를 부른 이는 셋. 하나는 미쳤고, 하나는 사라졌고, 하나는 황제가 되었다.\n\n(다른 손: 셋째가 누구인지는 쪽지 셋째 장에.)",
        "Three called on [scraped, unreadable]. One went mad, one vanished, one became emperor.\n\n(Another hand: who the third was is on the third leaf.)")],
      found=["tomb", "ruin"], teaches=["myth_scraped_name", "era_18_black_moon_rises"]),
    B("unlit_third", "그늘의 쪽지 셋째 장", "The Third Leaf of the Unlit",
      ("마지막 쪽지. 다른 둘과 달리 글씨가 떨린다.",
       "The last leaf. Unlike the other two, the handwriting shakes."),
      "letter",
      [("황제는 그믐을 부르지 않았다. 그믐이 황제를 불렀다. 황제는 대답했고, 그 밤 천명이 흩어졌다.\n\n우리는 그 밤을 기다렸다. 그러나 우리가 바란 것은 이것이 아니었다.",
        "The emperor did not call Geumeum. Geumeum called the emperor. He answered, and that night the Mandate scattered.\n\nWe had waited for that night. But this was not what we wanted."),
       ("쪽지들의 달 모양을 이어 보라. 차오르는 달이 아니다. 줄어드는 달이다.\n\n우리는 날을 세는 것이 아니었다. 남은 것을 세고 있었다.",
        "Join the moons drawn on the leaves. It is not a waxing moon; it is a waning one.\n\nWe were never counting days. We were counting what is left.")],
      found=["tomb", "shrine", "shard"], teaches=["night_scattered", "moon_shadow"]),
]
S("unlit_leaves", "그늘의 쪽지", "The Leaves of the Unlit",
  ("쪽지마다 날짜 대신 달의 모양이 적혀 있다. 그 달이 다시 차는 날은 언제인가?",
   "Each leaf bears a moon's shape where a date should be. On what day will that moon be full again?"),
  ("검은 달은 차지 않는다. 쪽지는 날을 세는 것이 아니라 남은 것을 세고 있었다. 교단도 무엇이 줄어들고 있는지 모른다. 이 비밀을 아는 이는 이제 그늘 속을 걷는 법을 조금 안다.",
   "The black moon never fills. The leaves were not counting days but what is left, and even the cult does not know what is running out. Whoever holds this secret now knows a little of how to walk in shadow."),
  unlit, abilities={"charm": 1}, skill="thievery", levels=2, fame=8)

# ---------------------------------------------------------------- the herbalist's seasons (medicine)

herbs = [
    B("herbal_spring", "약초꾼의 사계: 봄과 여름", "The Herbalist's Seasons: Spring and Summer",
      ("떠돌이 약초꾼이 쓴 책. 약효는 정확하고 신들 이야기는 제멋대로다.",
       "Written by a wandering herbalist; exact about remedies and wilful about the gods."),
      "manual",
      [("잎새가 처음 자란 곳은 갈라짐의 틈이었다. 그래서 풀은 틈에서 잘 자란다. 바위 틈, 담장 틈, 상처의 틈.\n\n상처에 쑥을 붙이는 것은 잎새에게 틈을 돌려주는 일이다.",
        "Ipsae first grew in the gap of the Parting, which is why herbs thrive in gaps: cracks in rock, cracks in walls, the gaps of wounds.\n\nTo lay mugwort on a wound is to give the gap back to Ipsae."),
       ("여름 볕이 닿은 자리의 풀은 열을 내리고, 그늘의 풀은 잠을 부른다.\n\n볕은 해가 아니라 해가 닿은 자리다. 그러니 같은 풀도 어디서 땄는지가 약이다.",
        "Herbs from where summer's Byeot has touched bring fever down; herbs from the shade bring sleep.\n\nByeot is not the sun but where the sun touches. So with the same herb, where it was picked is the medicine.")],
      read=["temple"], sold=["market", "shop"], found=["spring"], price=10, teaches=["god_ipsae", "god_byeot"], reveals=["healing_well"]),
    B("herbal_autumn", "약초꾼의 사계: 가을과 겨울", "The Herbalist's Seasons: Autumn and Winter",
      ("같은 약초꾼의 둘째 권. 첫째 권보다 쓸쓸하다.",
       "The same herbalist's second volume, lonelier than the first."),
      "manual",
      [("신들이 편을 갈랐을 때 가을은 누리 편에, 봄은 한울 편에 섰다고 한다. 겨울은 아무 편도 들지 않았다.\n\n그래서 겨울 약은 쓰다. 어느 신의 위로도 받지 못했기 때문이다.",
        "When the gods took sides, they say, autumn stood with Nuri and spring with Hanul. Winter took no side.\n\nThat is why winter medicine is bitter: no god comforted it."),
       ("뿌리는 가을에 캐라. 땅이 기억을 내려놓는 철이다.\n\n덧붙임: 맥이 흐르는 혈 곁의 뿌리는 두 배로 듣는다. 다만 맥짐승이 지키고 있으니 혼자 가지 말라.",
        "Dig roots in autumn, the season when the ground sets its memories down.\n\nAddendum: roots by a well where the Maek flows work twice as strong. But vein beasts guard them; do not go alone.")],
      read=["temple"], sold=["market"], found=["spring", "lair"], price=10, teaches=["myth_seasons", "wild_wells"], reveals=["vein_beast_den"]),
    B("herbal_death", "첫 죽음에 관한 의원의 메모", "A Physician's Notes on the First Death",
      ("오래 산 의원이 마지막에 남긴 메모. 의술 책이라기보다 고백이다.",
       "The last notes of a long-lived physician; less a book of medicine than a confession."),
      "letter",
      [("사람은 처음에 죽지 않았다고 한다. 첫 죽음 이후 우리는 늦출 수는 있어도 막을 수는 없게 되었다.\n\n나는 평생 늦추는 일을 했다. 그것으로 충분했다고 믿고 싶다.",
        "People did not die at first, they say. After the first death we could delay it but never stop it.\n\nI spent my life delaying. I want to believe that was enough."),
       ("달그릇이 차고 비는 것을 탓하지 말라. 비지 않는 그릇은 썩는다.\n\n의원이 할 일은 그릇이 너무 일찍 비지 않게 하는 것뿐이다.",
        "Do not blame the moon bowl for filling and emptying. A bowl that never empties goes foul.\n\nA physician's work is only to keep it from emptying too soon.")],
      read=["library", "temple"], found=["tomb"], teaches=["myth_first_death"]),
]
S("herbal", "약초꾼의 사계", "The Herbalist's Seasons",
  ("네 계절의 약을 다 배운 이가 마지막으로 배우는 다섯째 약은 무엇인가?",
   "Whoever has learned the remedies of all four seasons learns a fifth last of all. What is it?"),
  ("다섯째 약은 늦추는 것이다. 어떤 약도 죽음을 막지 못하지만, 알맞은 때 알맞은 자리의 풀은 그릇이 비는 날을 미룬다. 이제 너의 손은 다친 이를 더 오래 붙든다.",
   "The fifth remedy is delay. No medicine stops death, but the right herb from the right place at the right time puts off the day the bowl empties. Your hands now hold the wounded a little longer."),
  herbs, skill="medicine", levels=2, fame=5)

# ---------------------------------------------------------------- books that stand alone

B("crier_pamphlet", "누가 천추를 깨뜨렸나 (저잣거리 벽보)", "Who Broke Heavenspire? (A Market Broadsheet)",
  ("장터 벽에 붙는 벽보. 쓴 사람은 해마다 범인을 바꾼다. 올해는 이웃 나라다.",
   "A broadsheet pasted on market walls. Its writer changes the culprit every year; this year it is the neighbouring realm."),
  "tale",
  [("스물네 해가 지났다. 아직 아무도 답하지 못했다. 그래서 우리가 답한다.\n\n범인은 언제나 국경 너머에 있다. 작년에도 그랬고, 내년에도 그럴 것이다.",
    "Twenty-four years have passed and nobody has answered, so we will.\n\nThe culprit is always across the border. It was last year, and it will be next year."),
   ("(벽보 아래 누가 연필로 적었다) 천추가 깨진 밤, 국경은 없었다. 그 밤엔 모두가 하늘을 보고 있었다.",
    "(Pencilled beneath the broadsheet:) The night Heavenspire broke there were no borders. That night everyone was looking at the sky.")],
  sold=["market"], read=["tavern", "tea_house"], price=2, teaches=["who_broke"])

B("somyeong_edict", "소명제의 마지막 칙서 사본", "A Copy of Emperor Somyeong's Last Edict",
  ("황실 서고에서 몰래 베껴 나온 사본. 원본은 불탔다고 한다. 이 사본이 진짜라면 많은 이가 곤란해진다.",
   "Copied in secret from the imperial archive; the original is said to have burned. If this copy is real, a great many people are in trouble."),
  "scripture",
  [("짐은 하늘의 뜻을 묻지 않겠다. 하늘은 대답한 적이 없다. 대답한 것은 다른 것이었다.\n\n천명을 지키려면 천명을 내려놓아야 한다. 짐이 오늘 밤 그렇게 하겠다.",
    "We will not ask heaven's will. Heaven has never answered. What answered was something else.\n\nTo keep the Mandate, the Mandate must be set down. Tonight we shall do so."),
   ("이 칙서를 읽는 이는 알라. 천추를 깨뜨린 것은 한 나라가 아니었다. 한 사람의 결심이었고, 그 결심을 부른 것은 아래에서 올라온 소리였다.\n\n(사본 끝에 붉은 먹으로) 베낀 자는 목이 없다.",
    "Whoever reads this edict, know: it was no realm that broke Heavenspire. It was one man's resolve, and what called that resolve was a sound rising from below.\n\n(At the end, in red ink:) The copyist has no head.")],
  read=["palace"], found=["tomb", "shard"], price=60, teaches=["truth_somyeong", "somyeong"])

B("zaira_tables", "자이라의 계산표", "Zaira's Reckoning Tables",
  ("별의 학자 자이라가 남긴 숫자 표. 학당은 이 표를 다 이해한 이가 없다고 인정한다.",
   "Tables of numbers left by the star scholar Zaira. The Academy admits nobody has understood all of them."),
  "treatise",
  [("조각의 수를 세는 믿음마다 셈이 다르다. 그러나 조각들이 떨어진 자리를 잇는 선은 모두 같은 점으로 모인다.\n\n그 점은 끝땅의 얼음 아래에 있다.",
    "Every faith counts the shards differently. But the lines joining the places where they fell all meet at a single point.\n\nThat point lies under the ice of the Last Land."),
   ("마지막 표는 비어 있다. 자이라는 여백에 이렇게 적었다. '이 칸을 채우려면 하나를 더 찾아야 한다. 아무도 세지 않은 하나.'",
    "The last table is blank. In the margin Zaira wrote: 'To fill this column one more must be found: the one nobody counted.'")],
  read=["library", "school"], cultures=["jargai", "karamsar", "cheonwon"], teaches=["zaira_reckoning", "ninth_shard"], reveals=["star_crater"])

B("vein_rules", "수맥원 수칙", "The Rules of the Vein Keepers",
  ("수맥원이 새 수맥지기에게 주는 수칙서. 금지 조항이 허락 조항보다 세 배 많다.",
   "The rulebook the Vein Keepers give each new keeper; it has three prohibitions for every permission."),
  "manual",
  [("하나. 혈 위에서 맹세하지 말라. 맥은 맹세를 기억한다.\n\n둘. 맥정을 혼자 마시지 말라. 마신 이가 돌아오지 않으면 아무도 까닭을 모른다.",
    "One: swear no oaths over a well. The Maek remembers oaths.\n\nTwo: never drink maekjeong alone. If the drinker does not come back, nobody will know why."),
   ("서른일곱. 제단의 돌을 옮기지 말라. 옮겨야 한다면 그 자리에 같은 무게를 두라.\n\n마지막. 이 수칙의 까닭을 묻지 말라. 까닭을 아는 이는 이미 수맥원에 없다.",
    "Thirty-seven: never move the stones of an altar. If you must, leave the same weight in their place.\n\nLast: do not ask the reasons for these rules. Those who knew them are no longer with the Vein Keepers.")],
  read=["library", "temple"], price=15, teaches=["vein_keepers", "maekjeong"], reveals=["vein_altar"])

B("almanac_book", "천문관 날력", "The Observatory Almanac",
  ("해마다 찍어 파는 날력. 장날과 제삿날, 그리고 천문관이 믿는 길흉이 적혀 있다.",
   "A calendar printed and sold every year, with market days, rites and the omens the observatory believes in."),
  "ledger",
  [("올해는 바퀴가 반 바퀴 도는 해다. 씨는 일찍 뿌리고, 혼인은 늦게 하라.\n\n꼬리 둘 달린 혜성이 다시 오지는 않는다. 적어도 천문관은 그렇게 본다.",
    "This is a year when the Wheel turns by half. Sow early and marry late.\n\nThe two-tailed comet will not return. At least, the observatory does not think so."),
   ("검은 달이 뜨는 밤 표시: 없음.\n\n(누군가 펜으로 동그라미 하나를 그려 넣었다. 날짜는 적혀 있지 않다.)",
    "Nights of the black moon: none.\n\n(Someone has drawn a circle in pen. No date is written beside it.)")],
  sold=["shop", "market"], price=4, teaches=["almanac", "two_tailed_comet"])

B("wheel_sayings", "바퀴의 말 모음", "Collected Sayings of the Wheel",
  ("수레바퀴 사원의 승려들이 모은 말. 짧고, 대부분 같은 뜻을 다른 말로 한다.",
   "Sayings gathered by the monks of the Wheel temple: short, and mostly the same meaning in other words."),
  "scripture",
  [("바퀴는 돌아온다. 다만 같은 자리로 돌아오지는 않는다. 그 사이에 수레가 앞으로 갔기 때문이다.\n\n시대가 반복된다고 슬퍼하지 말라. 반복되는 것은 모양이지 자리가 아니다.",
    "The wheel comes round, but never to the same place, because the cart has moved forward in between.\n\nDo not grieve that ages repeat. What repeats is the shape, not the place."),
   ("수레가 멈추면 바퀴도 멈춘다. 수레를 끄는 것이 무엇인지는 말하지 않는다.\n\n승려들도 모른다.",
    "When the cart stops the wheel stops. What pulls the cart, the sayings do not tell.\n\nThe monks do not know either.")],
  read=["temple"], cultures=["mahadipa", "byeotnuri", "karamsar"], price=6, teaches=["wheel_saying", "era_24_ages_turn", "god_sure"])

B("shard_song_sheet", "조각의 노래 가사집", "Words to the Song of the Shards",
  ("주막에서 부르는 노래의 가사를 모은 얇은 책. 가락은 적혀 있지 않다. 다들 안다고 생각하기 때문이다.",
   "A thin book of the words to a tavern song. The tune is not written down, because everyone thinks they know it."),
  "verse",
  [("별이 깨져 조각이 되고, 조각은 흩어져 고을이 되고, 고을은 모여 다시 별이 된다네.\n\n(합창) 몇 개냐고 묻지 마오, 셀 때마다 하나씩 모자라니.",
    "The star broke into shards, the shards scattered into towns, and the towns gather to be a star again.\n\n(Chorus) Don't ask me how many; every time you count, one is missing."),
   ("마지막 절은 주막마다 다르다. 어떤 데서는 조각이 다시 모이고, 어떤 데서는 영영 흩어진다.\n\n어느 쪽을 부르는지 보면 그 고을이 무엇을 바라는지 안다.",
    "The last verse differs from tavern to tavern. In some the shards gather again; in others they scatter for ever.\n\nListen to which a town sings and you know what it hopes for.")],
  read=["tavern", "tea_house"], sold=["market"], price=3, teaches=["shard_song", "star_shards"], reveals=["shard_shrine"])

B("beast_guide", "맥짐승 도감", "A Field Guide to Vein Beasts",
  ("사냥꾼 조합이 펴낸 도감. 그림은 과장되었지만 급소 표시는 정확하다.",
   "A guide published by a hunters' guild. The pictures exaggerate, but the weak spots are marked true."),
  "manual",
  [("거친 혈이 열린 뒤로 짐승들이 맥을 마시고 커졌다. 뿔은 길어지고 눈은 밤에 빛난다.\n\n맥짐승은 혈을 떠나면 약해진다. 굴 밖으로 끌어내라.",
    "Since the wild wells opened, beasts have drunk the Maek and grown. Their horns lengthen and their eyes shine at night.\n\nA vein beast weakens away from its well. Draw it out of its den."),
   ("가장 위험한 것은 큰 짐승이 아니라 혈 곁에서 태어난 새끼다. 어미보다 맥을 더 많이 마시고 자란다.\n\n둥지를 보거든 셈하지 말고 물러나라.",
    "The most dangerous is not the great beast but the young born by the well: it grows up on more Maek than its mother ever drank.\n\nIf you see a nest, do not count, just back away.")],
  sold=["shop", "market"], found=["lair"], price=14, teaches=["wild_wells", "era_17_wild_wells"], reveals=["vein_beast_den", "serpent_hollow"])

B("prophecies_three", "예언 세 편", "Three Prophecies",
  ("서로 다른 세 무녀의 예언을 한 책에 엮었다. 엮은 이는 셋이 같은 것을 말한다고 믿었다.",
   "Three seers' prophecies bound into one book. The binder believed all three say the same thing."),
  "verse",
  [("올가이: 말 위에서 칸이 일어나고, 말에서 내려 칸이 무릎 꿇으리라.\n\n하늬: 바람이 바뀌는 날, 노래는 끝에서 처음으로 돌아가리라.",
    "Olgai: on horseback a khan shall rise, and dismounting, a khan shall kneel.\n\nHanui: on the day the wind turns, the song shall run from its end back to its beginning."),
   ("아마네: 물에 비친 하늘이 진짜 하늘보다 먼저 깨지리라.\n\n(엮은 이 붙임: 셋 다 '내려온다'는 말을 쓴다. 무엇이 내려오는지는 아무도 말하지 않았다.)",
    "Amane: the sky reflected in the water shall break before the true sky.\n\n(Binder's note: all three use the word 'come down'. None of them says what comes down.)")],
  read=["temple", "shrine"], sold=["shop"], price=18, teaches=["olgai_prophecy", "hanui_song", "amane_dream"])

B("nameless_letters", "이름 없는 이의 편지", "Letters of the Nameless One",
  ("암자 벽장에서 나온 편지 묶음. 받는 이도 보낸 이도 이름이 없다.",
   "A bundle of letters found in a hermitage cupboard. Neither sender nor recipient has a name."),
  "letter",
  [("그대가 이 길을 왔다면 이미 많이 잃었을 것이다. 잃은 것을 세지 말라. 남은 것을 세라.\n\n나는 이름을 버렸다. 이름이 있으면 부르는 이가 있다.",
    "If you came this way you will already have lost much. Do not count what is lost; count what remains.\n\nI gave up my name. Where there is a name, there is someone to call it."),
   ("달그림자를 만나거든 전하라. 나는 그대를 탓하지 않는다고.\n\n그리고 그대, 이 편지를 읽는 이여. 다음 암자에는 차가 있다. 마시고 가라.",
    "If you meet the Moon Shadow, tell them I do not blame them.\n\nAnd you, who read this letter: there is tea at the next hermitage. Drink before you go.")],
  found=["shrine"], teaches=["nameless_abbot"], reveals=["hermit_cell"])

B("seasons_door_tale", "네 계절의 문 (그림책)", "The Door of Four Seasons (A Picture Book)",
  ("아이들에게 읽어 주는 그림책. 어른이 읽으면 다른 이야기가 보인다.",
   "A picture book for reading to children. Read as an adult, it tells a different story."),
  "tale",
  [("옛날 옛적, 산속에 문이 넷 달린 집이 있었어요. 봄 문, 여름 문, 가을 문, 그리고 열면 안 되는 겨울 문.\n\n아이는 봄 문으로 들어가 꽃을 따고, 여름 문으로 들어가 멱을 감았지요.",
    "Once upon a time there was a house in the mountains with four doors: a spring door, a summer door, an autumn door, and a winter door that must never be opened.\n\nThe child went in by the spring door to pick flowers, and by the summer door to swim."),
   ("가을 문 뒤에는 하늘로 난 수레 자국이 있었어요. 아이는 그 자국을 따라 걷다가 겨울 문 앞에 섰답니다.\n\n그다음 장은 그림만 있다. 문이 조금 열려 있다.",
    "Behind the autumn door were cart ruts running up into the sky. The child followed them and came to stand before the winter door.\n\nThe next page is only a picture. The door is a little open.")],
  sold=["shop"], read=["school"], price=5, teaches=["four_seasons_door", "sky_cart_ruts"])


# ---------------------------------------------------------------- writing


def write(root):
    for folder, items in (("books", BOOKS), ("booksets", SETS)):
        path = os.path.join(root, folder)
        os.makedirs(path, exist_ok=True)
        for old in os.listdir(path):
            if old.endswith(".json"):
                os.remove(os.path.join(path, old))
        for item in items:
            name = item["id"].split("/")[-1]
            data = {k: v for k, v in item.items() if v not in ([], {}, None)}
            with open(os.path.join(path, name + ".json"), "w", encoding="utf-8") as f:
                json.dump(data, f, ensure_ascii=False, indent=2)
                f.write("\n")
