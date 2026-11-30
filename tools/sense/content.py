#!/usr/bin/env python3
"""Writes the intents and the built-in actions of the action menu (content/core/intents, content/core/actions).

An intent is something a player may want ("돈을 벌고 싶다"): many ways to say it, which actions serve it, and when the
hero needs it. A built-in action is a verb of the game that is not already content (eat, sleep, open the court...).
Edit the tables below and run:

    python3 tools/sense/content.py --content content
"""
import argparse
import json
import os

# category ids: talk work war rule travel life
INTENTS = [
    # ---- 대화·관계 ----------------------------------------------------------------------------------------------
    dict(name="befriend", category="talk", ko="친해지기", en="Make friends",
         reason=("가까운 사람이 없다", "No one is close to you"),
         ko_ex=["친구를 사귀고 싶어", "친해지고 싶다", "이 사람과 가까워지고 싶어", "사이 좋게 지내고 싶다", "말을 걸어 보자",
                "이야기 나누기", "수다 떨고 싶어", "정을 쌓고 싶다", "인맥을 넓히고 싶어", "마음을 얻고 싶다", "호감을 사고 싶어",
                "사람을 사귀자", "동무가 필요해", "외로워", "벗을 만들고 싶다"],
         en_ex=["I want to make friends", "get closer to this person", "chat with someone", "build a friendship",
                "win their favour", "I feel lonely", "talk to people"],
         links=dict(effects=["relation+"], interactions=["core:interaction/chat", "core:interaction/share_drink",
                    "core:interaction/gift_small", "core:interaction/flatter", "core:interaction/play_music", "core:interaction/treat"]),
         needs=[dict(stat="friends", below=1, weight=30), dict(stat="relation", below=20, weight=15)]),
    dict(name="romance", category="talk", ko="사랑과 혼인", en="Love and marriage",
         reason=("아직 짝이 없다", "You have no spouse yet"),
         ko_ex=["결혼하고 싶다", "장가가고 싶어", "시집가고 싶어", "연애하고 싶다", "사랑을 고백하고 싶어", "청혼하자", "혼인을 청하다",
                "짝을 찾고 싶어", "마음을 전하고 싶다", "애인이 필요해", "배필을 구하자", "혼담을 넣자", "좋아하는 사람이 있어"],
         en_ex=["I want to marry", "propose marriage", "find a spouse", "romance someone", "confess my love", "court her", "court him"],
         links=dict(interactions=["core:interaction/court_romance", "core:interaction/gift_large"], actions=["core:action/propose"]),
         needs=[dict(stat="unmarried", above=0, weight=25)]),
    dict(name="news", category="talk", ko="소문과 소식", en="News and rumours",
         reason=("세상 소식이 궁금하다", "You know little of the world"),
         ko_ex=["소문을 듣고 싶어", "요즘 무슨 일이 있지", "소식을 알고 싶다", "정보를 모으자", "뒷소문 캐기", "세상 돌아가는 이야기",
                "누가 어디 있는지 알고 싶어", "정세를 알아보자", "새 소식 없나"],
         en_ex=["hear rumours", "what is the news", "gather information", "ask around", "learn what is happening"],
         links=dict(effects=["rumor+"], interactions=["core:interaction/ask_rumors"], activities=["core:activity/listen_rumors"])),
    dict(name="advice", category="talk", ko="조언과 가르침 청하기", en="Seek advice or teaching",
         reason=("배울 사람이 곁에 있다", "Someone here could teach you"),
         ko_ex=["조언을 구하고 싶어", "어떻게 해야 할까 묻고 싶다", "가르침을 청하자", "스승을 찾고 싶어", "제자가 되고 싶다",
                "길을 묻고 싶다", "충고가 필요해", "무공을 배우고 싶어"],
         en_ex=["ask for advice", "find a teacher", "ask them to teach me", "become a disciple", "I need counsel"],
         links=dict(interactions=["core:interaction/ask_advice", "core:interaction/ask_teaching"], specials=["teach"])),
    dict(name="mend", category="talk", ko="화해하기", en="Make peace",
         reason=("사이가 틀어진 사람이 있다", "Someone here bears you a grudge"),
         ko_ex=["화해하고 싶어", "사과하고 싶다", "사이를 풀고 싶어", "원한을 풀자", "오해를 풀고 싶다", "용서를 빌자"],
         en_ex=["make peace", "apologise", "patch things up", "end the feud"],
         links=dict(interactions=["core:interaction/reconcile"]),
         needs=[dict(stat="relation", below=-20, weight=40)]),
    dict(name="duel", category="talk", ko="겨루기와 결투", en="Spar or duel",
         reason=("원수가 눈앞에 있다", "A foe stands before you"),
         ko_ex=["결투하고 싶어", "한판 붙자", "겨루어 보고 싶다", "대련하자", "누가 더 센지 보자", "칼을 맞대자", "도전하고 싶다",
                "목숨을 건 결투", "원수를 갚고 싶어", "복수하자", "싸움을 걸자", "일대일로 싸우자"],
         en_ex=["challenge to a duel", "spar with them", "fight one on one", "take revenge", "test my blade"],
         links=dict(specials=["spar", "duel", "death_duel"]),
         needs=[dict(stat="relation", below=-50, weight=35)]),
    dict(name="threaten", category="talk", ko="겁주고 뜯어내기", en="Threaten and squeeze",
         ko_ex=["협박하자", "겁을 주고 싶어", "을러대자", "돈을 뜯어내자", "모욕하고 싶다", "망신을 주자", "기를 꺾어 놓자"],
         en_ex=["threaten them", "intimidate", "insult him", "shake them down"],
         links=dict(interactions=["core:interaction/intimidate", "core:interaction/insult", "core:interaction/pick_pocket"])),
    dict(name="company", category="talk", ko="동료와 의형제", en="Companions and sworn kin",
         reason=("함께 다닐 동료가 없다", "You travel alone"),
         ko_ex=["동료를 구하고 싶어", "같이 다닐 사람", "일행을 늘리자", "부하로 삼고 싶다", "의형제를 맺자", "도원결의", "결의형제",
                "의자매를 맺고 싶다", "인재를 등용하고 싶어", "사람을 모으자", "따르는 무리가 필요해"],
         en_ex=["recruit a companion", "swear brotherhood", "hire this person", "build my company", "gather followers"],
         links=dict(actions=["core:action/hire_companion", "core:action/swear_kinship", "core:action/name_successor", "core:action/recruit_band"], effects=["companion+"]),
         needs=[dict(stat="companions", below=1, weight=25)]),
    # ---- 일·생계 ----------------------------------------------------------------------------------------------
    dict(name="earn", category="work", ko="돈 벌기", en="Earn money",
         reason=("주머니가 가볍다", "Your purse is light"),
         ko_ex=["돈을 벌고 싶어", "돈이 필요해", "은자가 모자라", "일자리를 찾자", "품을 팔자", "생계를 꾸려야 해", "먹고 살 길", "벌이가 필요해",
                "돈 좀 벌자", "일하고 싶다", "알바", "부업", "빈털터리야", "돈이 없어", "삯을 받는 일", "밥벌이"],
         en_ex=["I want to earn money", "I need money", "find work", "make a living", "get a job", "I am broke", "earn silver"],
         links=dict(effects=["silver+"]),
         needs=[dict(stat="silver", below=15, weight=60), dict(stat="silver", below=40, weight=25)]),
    dict(name="trade", category="work", ko="장사와 흥정", en="Trade and haggle",
         ko_ex=["장사하고 싶어", "물건을 팔자", "사고 팔자", "흥정하자", "행상", "무역하자", "이문을 남기자", "상인이 되고 싶어", "시세 차익"],
         en_ex=["trade goods", "be a merchant", "buy low sell high", "peddle wares", "haggle"],
         links=dict(skills=["core:skill/trade"], venues=["market"], effects=["silver+"])),
    dict(name="business", category="work", ko="사업 벌이기", en="Run a business",
         reason=("모은 돈을 굴릴 때다", "Your savings could work for you"),
         ko_ex=["사업을 하고 싶어", "가게를 열자", "주막을 차리고 싶다", "상단을 꾸리자", "투자하자", "돈을 굴리자", "가게 주인이 되고 싶어",
                "무관을 열자", "서당을 세우자", "가업을 일으키자"],
         en_ex=["start a business", "open a shop", "invest my silver", "own an inn", "run a trading house"],
         links=dict(kinds=["venture"]),
         needs=[dict(stat="silver", above=150, weight=35)]),
    dict(name="contracts", category="work", ko="의뢰와 일감", en="Contracts and jobs",
         reason=("떠돌이 무리에게 일감이 필요하다", "Your band needs work"),
         ko_ex=["의뢰를 받고 싶어", "일감을 찾자", "용병 일", "현상금 사냥", "호위 일", "심부름", "임무를 받자", "방을 보자", "퀘스트"],
         en_ex=["take a contract", "find a job", "mercenary work", "bounty hunting", "escort duty", "accept a quest"],
         links=dict(actions=["core:action/contract", "core:action/quest_board"], venues=["office"], activities=["core:activity/bounty_board"])),
    dict(name="craft", category="work", ko="만들고 고치기", en="Craft and mend",
         ko_ex=["무기를 만들고 싶어", "대장일", "칼을 벼리자", "갑옷을 짓자", "고치자", "손재주를 쓰고 싶다", "물건을 만들자"],
         en_ex=["forge a weapon", "craft armour", "smithing", "repair tools", "make things"],
         links=dict(venues=["smithy"], skills=["core:skill/smithing"])),
    dict(name="crime", category="work", ko="뒷골목 일", en="Shady work",
         ko_ex=["도둑질하고 싶어", "훔치자", "소매치기", "털자", "밀수하자", "나쁜 짓", "몰래 한탕", "장물", "도적질", "범죄"],
         en_ex=["steal", "pick pockets", "burgle a house", "smuggle", "commit a crime", "a quick score"],
         links=dict(effects=["heat+"], skills=["core:skill/thievery"], venues=["alley"], interactions=["core:interaction/pick_pocket"])),
    # ---- 생활 ----------------------------------------------------------------------------------------------
    dict(name="rest", category="life", ko="쉬기", en="Rest",
         reason=("시름이 깊다", "Your stress runs high"),
         ko_ex=["쉬고 싶어", "좀 쉬자", "피곤해", "지쳤어", "스트레스 풀기", "마음을 달래고 싶다", "기분 전환", "휴식", "머리를 식히자",
                "힘들어", "놀고 싶다", "여유를 갖자", "시름을 덜자", "한숨 돌리자"],
         en_ex=["I want to rest", "relax", "relieve stress", "take a break", "I am tired", "unwind", "have fun"],
         links=dict(effects=["stress-"]),
         needs=[dict(stat="stress", above=40, weight=45), dict(stat="stress", above=70, weight=30)]),
    dict(name="sleep", category="life", ko="잠자리", en="Sleep",
         reason=("몸이 무겁다", "You are weary"),
         ko_ex=["자고 싶어", "잠을 자자", "졸려", "눈 좀 붙이자", "여관에 묵자", "방을 잡자", "하룻밤 묵을 곳", "잘 곳이 필요해", "숙소"],
         en_ex=["sleep", "I am sleepy", "find an inn", "rent a room", "a place to stay the night"],
         links=dict(actions=["core:action/sleep", "core:action/lodge", "core:action/buy_home"], activities=["core:activity/camp_out"]),
         needs=[dict(stat="fatigue", above=30, weight=40), dict(stat="fatigue", above=70, weight=40)]),
    dict(name="eat", category="life", ko="먹기", en="Eat",
         reason=("배가 고프다", "You are hungry"),
         ko_ex=["배고파", "밥 먹고 싶어", "끼니를 때우자", "식사하자", "뭐 좀 먹자", "국밥 한 그릇", "허기져", "밥"],
         en_ex=["I am hungry", "eat something", "have a meal", "grab some food"],
         links=dict(actions=["core:action/dine", "core:action/pack"]),
         needs=[dict(stat="hunger", above=40, weight=45), dict(stat="hunger", above=70, weight=40)]),
    dict(name="drink", category="life", ko="술과 주막", en="Drink",
         ko_ex=["술 마시고 싶다", "술 한잔", "한잔하자", "주막에 가자", "막걸리", "탁주 한 사발", "취하고 싶어", "술자리"],
         en_ex=["have a drink", "go to the tavern", "get drunk", "drink with friends"],
         links=dict(venues=["tavern"], interactions=["core:interaction/share_drink", "core:interaction/treat"])),
    dict(name="gamble", category="life", ko="노름", en="Gamble",
         ko_ex=["노름하고 싶어", "도박", "내기하자", "주사위", "투전", "한판 걸자", "돈을 걸자", "운을 시험하자", "판돈"],
         en_ex=["gamble", "play dice", "make a bet", "try my luck", "wager silver"],
         links=dict(kinds=["gamble"], skills=["core:skill/gambling"], interactions=["core:interaction/gamble_with"])),
    dict(name="faith", category="life", ko="기도와 신앙", en="Pray and worship",
         ko_ex=["기도하고 싶어", "절에 가자", "참배하자", "빌고 싶다", "신께 바치자", "제사", "마음을 닦자", "시주하자", "점을 보자", "운세",
                "순례를 떠나자", "성지에 가자", "제례를 올리자", "개종하자", "신앙심을 쌓자", "성전을 선포하자", "파문을 풀자"],
         en_ex=["pray", "visit the temple", "make an offering", "worship", "have my fortune told",
                "go on pilgrimage", "hold a great rite", "convert to another faith", "call a holy war", "seek absolution"],
         links=dict(venues=["temple"], skills=["core:skill/faith", "core:skill/divination"], interactions=["core:interaction/preach_to", "core:interaction/fortune"],
                    actions=["core:action/faith", "core:action/pilgrimage", "core:action/holy_war"])),
    dict(name="study", category="life", ko="공부와 글", en="Study",
         ko_ex=["공부하고 싶어", "책을 읽자", "글을 배우자", "지식을 쌓고 싶다", "과거 시험", "학문", "시를 짓자", "경전 공부", "똑똑해지고 싶어"],
         en_ex=["study", "read books", "learn letters", "sit the exam", "become wiser", "write poetry"],
         links=dict(venues=["school"], skills=["core:skill/letters", "core:skill/medicine"])),
    dict(name="train", category="life", ko="무예 수련", en="Train at arms",
         reason=("칼솜씨가 아직 무디다", "Your arms are still green"),
         ko_ex=["수련하고 싶어", "강해지고 싶다", "무예를 익히자", "칼 쓰는 법", "싸움 실력을 키우고 싶어", "몸을 단련하자", "훈련", "검술",
                "활쏘기 연습", "말 타기 연습", "병법을 익히자", "힘을 기르자"],
         en_ex=["train", "get stronger", "practise swordplay", "martial training", "learn tactics", "ride horses"],
         links=dict(venues=["yard"], skills=["core:skill/arms"], effects=["ability+"])),
    dict(name="shop", category="life", ko="물건 사기", en="Buy things",
         ko_ex=["물건을 사고 싶어", "장 보러 가자", "무기를 사자", "갑옷을 사고 싶다", "말을 사자", "쇼핑", "장비를 갖추자", "좋은 칼"],
         en_ex=["buy gear", "go shopping", "buy a sword", "buy armour", "buy a horse"],
         links=dict(effects=["item+"], venues=["market"])),
    dict(name="fame", category="life", ko="이름 알리기", en="Win renown",
         reason=("아직 이름이 알려지지 않았다", "Few know your name"),
         ko_ex=["유명해지고 싶다", "이름을 날리자", "명성을 쌓자", "사람들이 알아주면 좋겠어", "공을 세우자", "영웅이 되고 싶어", "평판"],
         en_ex=["become famous", "win renown", "make a name for myself", "be a hero"],
         links=dict(effects=["fame+"]),
         needs=[dict(stat="fame", below=10, weight=20)]),
    dict(name="heal", category="life", ko="병 고치기", en="Heal",
         ko_ex=["아파", "병을 고치고 싶어", "의원에게 가자", "치료", "약을 구하자", "다쳤어", "몸이 안 좋아"],
         en_ex=["I am sick", "see a healer", "cure my illness", "heal wounds"],
         links=dict(effects=["cure+"], skills=["core:skill/medicine"])),
    dict(name="lie_low", category="life", ko="몸 사리기", en="Lie low",
         reason=("관아가 눈에 불을 켜고 있다", "The watch is after you"),
         ko_ex=["숨어 있자", "몸을 사리자", "잠잠해질 때까지", "관아를 피하자", "뇌물로 무마하자", "수배를 풀자", "도망치자"],
         en_ex=["lie low", "hide from the watch", "bribe the guards", "clear my name"],
         links=dict(effects=["heat-"], actions=["core:action/travel"]),
         needs=[dict(stat="heat", above=20, weight=50)]),
    # ---- 전쟁·군사 ----------------------------------------------------------------------------------------------
    dict(name="serve", category="war", ko="출사와 섬김", en="Serve a lord",
         reason=("아직 섬기는 주인이 없다", "You serve no one yet"),
         ko_ex=["벼슬을 하고 싶어", "주군을 섬기자", "출사하자", "입조하고 싶다", "관직", "나라를 위해 일하고 싶어", "장수가 되고 싶다",
                "군주 밑으로", "충성을 바치자"],
         en_ex=["serve a lord", "enter service", "join a court", "become a general", "swear fealty"],
         links=dict(actions=["core:action/enter_service", "core:action/oath"]),
         needs=[dict(stat="masterless", above=0, weight=20)]),
    dict(name="leave", category="war", ko="떠나기와 반기", en="Leave or rebel",
         ko_ex=["벼슬을 그만두자", "주군을 떠나자", "퇴조하고 싶다", "산적이 되자", "반란", "도적 떼", "자유롭게 살고 싶어"],
         en_ex=["leave service", "quit the court", "become an outlaw", "rebel"],
         links=dict(actions=["core:action/leave_service", "core:action/outlaw"])),
    dict(name="army", category="war", ko="군사 부리기", en="Command troops",
         ko_ex=["군사를 모으자", "병사를 모집하고 싶어", "군대를 일으키자", "진군하자", "공격하자", "쳐들어가자", "약탈하자", "전쟁",
                "성을 치자", "부대를 움직이자", "군대를 멈춰", "합류하자", "병력을 늘리자"],
         en_ex=["raise an army", "recruit soldiers", "march on them", "attack", "raid the land", "go to war", "halt the army"],
         links=dict(actions=["core:action/recruit_band", "core:action/drill", "core:action/raid", "core:action/halt", "core:action/merge",
                             "core:action/next_army", "core:action/follow_army", "core:action/raise_army"])),
    # ---- 내정·경영 ----------------------------------------------------------------------------------------------
    dict(name="govern", category="rule", ko="나라 다스리기", en="Govern",
         ko_ex=["나라를 다스리자", "내정", "세금을 정하자", "건물을 짓자", "개발하자", "칙령", "백성을 돌보자", "정책", "국력을 키우자"],
         en_ex=["govern the realm", "set taxes", "build things", "issue an edict", "develop the land"],
         links=dict(actions=["core:action/realm", "core:action/council", "core:action/faith", "core:action/culture"], venues=["office"], effects=["order+"])),
    dict(name="court", category="rule", ko="궁정과 가문", en="Court and house",
         ko_ex=["궁정을 보자", "신하를 임명하자", "가문을 키우자", "후계자를 정하자", "음모를 꾸미자", "비밀을 캐자", "외교", "동맹을 맺자",
                "혼사를 맺어 주자", "벼슬을 내리자"],
         en_ex=["open the court", "appoint officers", "name an heir", "plot a scheme", "diplomacy", "make an alliance"],
         links=dict(actions=["core:action/court", "core:action/people"])),
    dict(name="manor", category="rule", ko="장원 경영", en="Run a manor",
         ko_ex=["장원을 세우자", "땅을 일구자", "농사", "영지를 꾸리자", "집을 짓자", "일꾼을 부리자", "곳간을 채우자"],
         en_ex=["found a manor", "run my estate", "farm the land", "build a homestead"],
         links=dict(actions=["core:action/manor", "core:action/found_manor"])),
    # ---- 여행·탐험 ----------------------------------------------------------------------------------------------
    dict(name="travel", category="travel", ko="길 떠나기", en="Travel",
         ko_ex=["여행하고 싶어", "다른 고을로 가자", "떠나자", "길을 나서자", "이동하자", "멀리 가고 싶다", "고향에 가자", "바다 건너"],
         en_ex=["travel", "go to another town", "leave this place", "set out on the road", "journey"],
         links=dict(actions=["core:action/travel", "core:action/town", "core:action/fields"])),
    dict(name="explore", category="travel", ko="탐험", en="Explore",
         ko_ex=["탐험하고 싶어", "보물을 찾자", "유적을 뒤지자", "숨은 곳을 찾자", "모험", "던전", "길잡이를 구하자", "지도를 사자",
                "사냥하자", "들판을 걷자", "주변을 살피자"],
         en_ex=["explore", "find treasure", "search the ruins", "go on an adventure", "hire a guide", "hunt in the wilds"],
         links=dict(venues=["wilds"], effects=["cache+", "chart+"], actions=["core:action/search_region", "core:action/hire_guide",
                                                                              "core:action/journal", "core:action/fields"])),
]

# Built-in actions: verbs of the game that are not content of their own. "verb" ones run at once through the client's
# action runner (it knows each verb's command and obstacle); "hotkey" ones press a key of client/src/KeyMap/HotkeyTable.cs.
ACTIONS = [
    dict(name="dine", category="life", verb="dine", ko="밥 사 먹기", en="Buy a meal",
         text=("주막에서 따뜻한 밥 한 상을 사 먹는다.", "Buy a hot meal at the inn."), mode="hero"),
    dict(name="lodge", category="life", verb="lodge", ko="여관에 묵기", en="Take a room",
         text=("여관에 하룻밤 방을 잡는다.", "Rent a room at the inn for the night."), mode="hero"),
    dict(name="pack", category="life", verb="pack", ko="길양식 챙기기", en="Pack road food",
         text=("길에서 먹을 말린 양식을 꾸러미에 챙긴다.", "Fill the saddlebag with dried food for the road."), mode="hero"),
    dict(name="buy_home", category="life", verb="buy_home", ko="집 사기", en="Buy a house",
         text=("이 고을에 집을 사서 돌아올 곳을 둔다.", "Buy a house in this town to come home to."), mode="hero"),
    dict(name="sleep", category="life", verb="sleep", ko="잠자기", en="Sleep",
         text=("여덟 시간 푹 잔다.", "Sleep for eight hours."), mode="hero"),
    dict(name="gamble_odd_even", category="life", verb="gamble", arg="odd_even", ko="홀짝 노름", en="Odds and evens",
         text=("주사위 두 개의 합이 홀인지 짝인지 건다.", "Bet on whether two dice sum odd or even."), mode="hero"),
    dict(name="gamble_high_low", category="life", verb="gamble", arg="high_low", ko="대소 노름", en="High or low",
         text=("주사위 두 개가 크게 나올지 작게 나올지 건다.", "Bet on two dice rolling high or low."), mode="hero"),
    dict(name="gamble_cards", category="life", verb="gamble", arg="cards", ko="투전", en="Cards",
         text=("투전 패를 뽑아 높은 쪽이 이긴다.", "Draw cards; the higher wins."), mode="hero"),
    dict(name="market", category="life", hotkey="hero.market", ko="저잣거리 둘러보기", en="Walk the market",
         text=("이 고을에서 할 수 있는 일을 모두 본다.", "See everything there is to do in this town."), mode="hero"),
    dict(name="hire_companion", category="talk", verb="hire_companion", target="person", ko="동료로 삼기", en="Take as companion",
         text=("{other}에게 함께 다니자고 청한다.", "Ask {other} to ride with you."), mode="hero"),
    dict(name="swear_kinship", category="talk", verb="swear_kinship", target="person", ko="의형제 맺기", en="Swear kinship",
         text=("{other}와 피로 형제의 연을 맺는다.", "Swear blood kinship with {other}."), mode="hero"),
    dict(name="drill", category="war", verb="drill", ko="무리 조련하기", en="Drill the band",
         text=("쉬는 무리를 하루 조련해 풋내기 가운데 얼마를 노련병으로 키운다.", "Drill the resting band for a day, seasoning some of its green men into veterans."), mode="hero"),
    dict(name="name_successor", category="talk", verb="name_successor", target="person", ko="뒤를 맡기기", en="Name as heir",
         text=("{other}에게 내 뒤를 잇게 한다 — 내가 쓰러지면 이야기는 이 사람에게로.", "Name {other} to take up your story if you fall."), mode="hero"),
    dict(name="propose", category="talk", verb="propose", target="person", ko="청혼하기", en="Propose marriage",
         text=("{other}에게 혼인을 청한다.", "Ask {other} to marry you."), mode="hero"),
    dict(name="people", category="talk", hotkey="map.court", ko="곁의 사람 보기", en="See your people",
         text=("궁정과 곁의 사람, 가문과 혼사를 살핀다.", "Look over your court, your people, your house and matches."), mode="any"),
    dict(name="recruit_band", category="war", hotkey="hero.recruit", ko="사람 모으기", en="Gather men",
         text=("돈을 주고 무리를 모은다.", "Pay to gather a band."), mode="hero"),
    dict(name="contract", category="work", hotkey="hero.contract", ko="의뢰 받기", en="Take a contract",
         text=("세력에 무리를 빌려주고 삯을 받는다.", "Hire your band out to a power for pay."), mode="hero"),
    dict(name="quest_board", category="work", hotkey="map.court", ko="방 보고 임무 받기", en="Read the quest board",
         text=("궁정 게시판의 심부름과 호위를 맡는다.", "Take errands and escorts from the court board."), mode="any"),
    dict(name="enter_service", category="war", hotkey="hero.serve", ko="입조하기", en="Enter service",
         text=("이 땅의 주인을 섬기러 들어간다.", "Enter the service of this land's lord."), mode="hero"),
    dict(name="leave_service", category="war", hotkey="hero.leave", ko="퇴조하기", en="Leave service",
         text=("섬기던 주인을 떠난다.", "Leave the lord you serve."), mode="hero"),
    dict(name="outlaw", category="war", hotkey="hero.outlaw", ko="산적이 되기", en="Turn outlaw",
         text=("법 밖으로 나가 산적 무리를 이끈다.", "Step outside the law and lead outlaws."), mode="hero"),
    dict(name="oath", category="war", hotkey="hero.oath", ko="서약하기", en="Swear an oath",
         text=("평생 지킬 맹세를 세운다.", "Swear an oath to keep for life."), mode="hero"),
    dict(name="raid", category="war", hotkey="map.raid", ko="약탈하기", en="Raid",
         text=("고른 부대가 머문 땅을 턴다.", "The chosen army plunders the land it stands on."), mode="ruler"),
    dict(name="halt", category="war", hotkey="map.halt", ko="부대 멈추기", en="Halt the army",
         text=("고른 부대를 그 자리에 세운다.", "Stop the chosen army where it stands."), mode="ruler"),
    dict(name="merge", category="war", hotkey="map.merge", ko="부대 합치기", en="Merge armies",
         text=("고른 부대를 곁의 부대에 합친다.", "Merge the chosen army into one beside it."), mode="ruler"),
    dict(name="next_army", category="war", hotkey="map.next_army", ko="다음 부대 고르기", en="Next army",
         text=("거느린 다음 부대를 고른다.", "Select your next army."), mode="ruler"),
    dict(name="follow_army", category="war", hotkey="map.follow", ko="부대 따라가기", en="Follow the army",
         text=("지도가 고른 부대를 따라간다.", "Keep the map on the chosen army."), mode="any"),
    dict(name="raise_army", category="war", hotkey="map.realm", ko="군대 일으키기", en="Raise an army",
         text=("나라 화면에서 고을의 장정을 모아 군대를 세운다.", "Raise an army from a town's men in the realm screen."), mode="ruler"),
    dict(name="realm", category="rule", hotkey="map.realm", ko="나라 살피기", en="Govern the realm",
         text=("세금, 건물, 칙령, 학문과 나랏일을 본다.", "Taxes, works, edicts, learning and affairs of state."), mode="ruler"),
    dict(name="council", category="rule", hotkey="map.council", ko="조정 회의 열기", en="Hold council",
         text=("대신을 앉히고 직무를 맡기며, 국법을 고치고 신분 세력을 달랜다.", "Seat ministers and set their duties, reform the laws and keep the estates content."), mode="ruler"),
    dict(name="faith", category="rule", hotkey="map.faith", ko="신앙 살피기", en="Keep the faith",
         text=("신앙과 교의, 성지, 신앙심과 명성을 보고 제례를 올린다.", "Your faith, its tenets and holy sites, your piety and renown; hold the great rites."), mode="any"),
    dict(name="pilgrimage", category="rule", hotkey="map.faith", ko="성지 순례 떠나기", en="Go on pilgrimage",
         text=("믿음의 성지를 찾아 길을 떠나 신앙심을 얻는다.", "Journey to a holy site of your faith and come home the holier for it."), mode="any"),
    dict(name="holy_war", category="rule", hotkey="map.faith", ko="성전 선포하기", en="Call a holy war",
         text=("신앙심을 바쳐 이교도의 손에 든 성지를 되찾을 전쟁을 일으킨다.", "Spend piety to wrest a holy site from the unbelievers."), mode="ruler"),
    dict(name="culture", category="rule", hotkey="map.culture", ko="문화와 전통 가꾸기", en="Shape the culture",
         text=("명성을 들여 전통을 받아들이고, 시대의 흐름과 다른 문화와의 융화를 본다.", "Spend renown on traditions, and watch your age unfold and foreign peoples grow into the realm."), mode="ruler"),
    dict(name="court", category="rule", hotkey="map.court", ko="궁정 열기", en="Open the court",
         text=("벼슬, 외교, 음모, 가문, 재정을 다룬다.", "Ranks, diplomacy, intrigue, house and treasury."), mode="any"),
    dict(name="manor", category="rule", hotkey="map.manor", ko="장원 보기", en="Visit the manor",
         text=("장원의 건물과 일꾼, 곳간을 돌본다.", "Tend the manor's buildings, workers and stores."), mode="any"),
    dict(name="found_manor", category="rule", hotkey="map.found_manor", ko="장원 세우기", en="Found a manor",
         text=("이 땅에 장원을 세운다.", "Found a manor on this land."), mode="any"),
    dict(name="travel", category="travel", verb="travel", ko="다른 고을로 길 떠나기", en="Set out for another town",
         text=("지도에서 갈 고을을 누른다.", "Click the town to go to on the map."), mode="hero"),
    dict(name="town", category="travel", hotkey="hero.town", ko="마을 걷기", en="Walk the town",
         text=("이 고을의 거리를 직접 걷는다.", "Walk this town's streets yourself."), mode="hero"),
    dict(name="fields", category="travel", hotkey="hero.fields", ko="들판 걷기", en="Walk the fields",
         text=("고을 밖 들판을 걸으며 살핀다.", "Walk the fields outside town."), mode="hero"),
    dict(name="journal", category="travel", hotkey="hero.journal", ko="여행 일지 보기", en="Open the journal",
         text=("가 본 곳, 이룬 일, 지도를 본다.", "Places seen, feats done and charts held."), mode="hero"),
    dict(name="search_region", category="travel", verb="search_region", ko="주변 뒤지기", en="Search the land",
         text=("이 땅의 숨은 곳을 찾아 헤맨다.", "Search this land for hidden places."), mode="hero"),
    dict(name="hire_guide", category="travel", verb="hire_guide", ko="길잡이 구하기", en="Hire a guide",
         text=("이 땅을 잘 아는 길잡이를 산다.", "Hire a guide who knows this land."), mode="hero"),
]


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
    for folder in ("intents", "actions"):
        target = os.path.join(core, folder)
        if os.path.isdir(target):
            for name in os.listdir(target):
                if name.endswith(".json"):
                    os.remove(os.path.join(target, name))
    for i in INTENTS:
        data = {
            "id": f"core:intent/{i['name']}",
            "category": i["category"],
            "names": {"ko": i["ko"], "en": i["en"]},
        }
        if "reason" in i:
            data["reason"] = {"ko": i["reason"][0], "en": i["reason"][1]}
        data["examples"] = {"ko": i["ko_ex"], "en": i["en_ex"]}
        data["links"] = i["links"]
        if "needs" in i:
            data["needs"] = i["needs"]
        write(os.path.join(core, "intents", i["name"] + ".json"), data)
    for a in ACTIONS:
        data = {
            "id": f"core:action/{a['name']}",
            "category": a["category"],
            "names": {"ko": a["ko"], "en": a["en"]},
            "text": {"ko": a["text"][0], "en": a["text"][1]},
            "target": a.get("target", "self"),
            "mode": a["mode"],
        }
        if "verb" in a:
            data["verb"] = a["verb"]
        if "arg" in a:
            data["arg"] = a["arg"]
        if "hotkey" in a:
            data["hotkey"] = a["hotkey"]
        write(os.path.join(core, "actions", a["name"] + ".json"), data)
    print(f"{len(INTENTS)} intents, {len(ACTIONS)} actions")


if __name__ == "__main__":
    main()
