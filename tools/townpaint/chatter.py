#!/usr/bin/env python3
"""Writes the street talk of the towns (content/core/chatter): what townsfolk say when the hero stops them, and the
short words passers-by let fall. Edit the table here and re-run, or edit the JSON directly.

Each entry has a topic (when it is said), optional roles (the folk looks of content/core/sprites/folk.json that say it;
empty for anyone), optional cultures, `bark` for one-liners said in passing, and one or more lines said in turn.
Placeholders the town screen fills: {town} the town (a Korean particle after a word is written {town:은}, as in the rumour lines), {hero} the hero's name, {lord} who holds the town, {place} a
building in town and {way} which way it lies, {festival} the festival, {rumour} a piece of news heard here,
{legend} the name of an old tale and {tale} its telling.

    python3 tools/townpaint/chatter.py --content content
"""
import argparse
import json
import pathlib

ELDERS = ["elder", "monk", "scholar"]
WORKERS = ["farmer", "farmwife", "porter"]
TRADERS = ["merchant"]
YOUNG = ["youth", "maid"]

# id, topic, roles, bark, lines [(ko, en), ...], extra
CHATTER = [
    # Greetings and partings.
    ("greet_plain", "greeting", [], False, [("어서 오시오. {town:은} 처음이시오?", "Welcome. First time in {town}?")]),
    ("greet_busy", "greeting", WORKERS, False, [("바쁘니 짧게 하시오. 해 지기 전에 일을 끝내야 하니.", "Keep it short. I have to finish before the sun goes down.")]),
    ("greet_trader", "greeting", TRADERS, False, [("손님이시오? 아니면 구경꾼이시오? 둘 다 환영이오.", "A customer? Or just looking? Both are welcome.")]),
    ("greet_scholar", "greeting", ["scholar"], False, [("허허, 길손이시구먼. 길에서 본 것 중 기이한 게 있으면 들려주시게.", "Ah, a traveller. If you saw anything strange on the road, do tell.")]),
    ("greet_monk", "greeting", ["monk"], False, [("나무… 먼 길 오셨소. 발이 무거우면 마음도 무거운 법이오.", "Peace. You've come far. Heavy feet make a heavy heart.")]),
    ("greet_youth", "greeting", YOUNG, False, [("어, 칼 찼네요? 진짜 싸워 본 적 있어요?", "Oh, you carry a sword? Have you really fought?")]),
    ("greet_lady", "greeting", ["lady"], False, [("길을 막으시면 곤란합니다. 무슨 일이신지요?", "You're in my way. What is it?")]),
    ("bye_plain", "farewell", [], False, [("그럼 살펴 가시오.", "Go carefully, then.")]),
    ("bye_monk", "farewell", ["monk"], False, [("가는 길에 복이 따르길.", "May fortune walk with you.")]),
    ("bye_done", "farewell", [], False, [("할 말은 다 했소. 다른 사람한테도 물어보시오.", "That's all I know. Ask someone else.")]),

    # The hour.
    ("morning_bread", "morning", [], True, [("아침 장작 냄새가 좋구먼.", "Smell that morning woodsmoke.")]),
    ("morning_well", "morning", ["farmwife", "maid"], True, [("우물가 줄이 벌써 이렇게 길어?", "The well line is this long already?")]),
    ("morning_field", "morning", ["farmer"], False, [("해 뜨기 전에 논에 물을 대고 왔지. 이제야 한숨 돌리오.", "Watered the paddies before sunrise. Only now can I breathe.")]),
    ("day_heat", "day", [], True, [("해가 중천이니 그늘이 금값이오.", "Sun's high. Shade is worth gold.")]),
    ("day_sell", "day", TRADERS, True, [("싸요 싸! 오늘만 이 값이오!", "Cheap, cheap! This price today only!")]),
    ("day_sell2", "day", TRADERS, True, [("비단 한 필에 은 두 냥! 보고나 가시오!", "A bolt of silk for two silver! Have a look!")]),
    ("day_carry", "day", ["porter"], True, [("비켜요, 비켜! 짐 지나가오!", "Make way, make way! Load coming through!")]),
    ("day_gossip", "day", ["farmwife", "maid", "lady"], False, [("저기 대장간 집 아들이 서당 훈장 딸한테 장가간대요.", "The smith's boy is marrying the schoolmaster's daughter, they say."), ("쉿, 크게 말하면 안 돼요.", "Hush, not so loud.")]),
    ("day_study", "day", ["scholar"], False, [("시험이 석 달 남았소. 글 한 줄이 칼 한 자루보다 무겁지.", "Three months to the exam. One line of writing weighs more than a sword.")]),
    ("evening_home", "evening", [], True, [("해 넘어간다, 들어가자.", "Sun's going down. Let's head in.")]),
    ("evening_tavern", "evening", WORKERS + ["youth"], True, [("일 끝났으니 주막에서 한 잔!", "Work's done. One cup at the tavern!")]),
    ("evening_tavern2", "evening", [], False, [("주막 아궁이에 불 들어갔구먼. 오늘 국밥이 기막히다더이다.", "The tavern's fire is lit. They say tonight's soup is something else.")]),
    ("night_watch", "night", [], True, [("불조심! 문단속!", "Mind your fires! Bar your doors!")], dict(watch=True)),
    ("night_watch2", "night", [], False, [("이 밤중에 어딜 가시오? …아, 길손이구먼. 조심히 다니시오.", "Where to at this hour? …Ah, a traveller. Walk carefully."), ("요즘 밤길에 도둑이 들끓소.", "Thieves are thick on the night roads lately.")], dict(watch=True)),
    ("night_late", "night", [], True, [("이 밤에 왜 아직 안 자고…", "Why still awake at this hour…")]),
    ("night_stars", "night", ELDERS, False, [("저 별 보이오? 북쪽 끝에 붙박인 별. 길 잃으면 저것만 보고 걸으시오.", "See that star? The one nailed to the north. Lost, walk toward it and nothing else.")]),

    # The season and weather.
    ("spring_blossom", "spring", [], True, [("꽃 피니 마음도 들뜨네.", "Blossoms out, and the heart lifts.")]),
    ("spring_sow", "spring", ["farmer", "farmwife"], False, [("볍씨를 담갔소. 올해는 비가 제때 와야 할 텐데.", "I've soaked the seed. Pray the rain comes on time this year.")]),
    ("summer_heat", "summer", [], True, [("아이고 더워라.", "Oof, the heat.")]),
    ("summer_river", "summer", YOUNG, False, [("밤에 냇가에 가면 반딧불이가 쏟아져요. 같이 갈래요?", "At night the creek is full of fireflies. Want to come?")]),
    ("autumn_harvest", "autumn", ["farmer", "farmwife"], True, [("올해 벼가 잘 여물었소!", "The rice ripened well this year!")]),
    ("autumn_tax", "autumn", WORKERS, False, [("거둬들이기 무섭게 세금이 오른다오.", "Taxes rise as fast as the harvest comes in.")]),
    ("winter_cold", "winter", [], True, [("손이 다 얼었네.", "My hands are frozen.")]),
    ("winter_food", "winter", ELDERS, False, [("겨울은 곳간 바닥을 보는 철이오. 사람 속도 그렇고.", "Winter is when you see the bottom of the granary. And of people too.")]),
    ("rain_grumble", "rain", [], True, [("또 비야…", "Rain again…")]),
    ("rain_roof", "rain", ["farmer", "porter"], False, [("지붕이 새서 밤새 대야를 받쳤소.", "Roof leaks. I held a basin under it all night.")]),
    ("snow_play", "snow", YOUNG, True, [("눈이다! 눈싸움하자!", "Snow! Snowball fight!")]),
    ("snow_quiet", "snow", ELDERS, False, [("눈 오는 날은 발자국이 거짓말을 못 하지.", "On a snowy day, footprints cannot lie.")]),

    # Festivals.
    ("festival_joy", "festival", [], True, [("오늘은 {festival}! 실컷 놀자!", "It's {festival}! Let's make merry!")]),
    ("festival_food", "festival", ["farmwife", "maid"], True, [("떡 한 접시 드시고 가시오!", "Have a plate of rice cake!")]),
    ("festival_contest", "festival", ["youth", "porter"], False, [("{festival}에 겨루기가 열린대요. 장사 나리도 나가 보시지요?", "They hold a contest at {festival}. Won't you enter, sir?")]),
    ("festival_old", "festival", ELDERS, False, [("{festival:은} 우리 할아버지의 할아버지 때부터 지켜 온 날이오.", "We've kept {festival} since my grandfather's grandfather."), ("조상님들도 오늘 밤엔 등불 따라 내려오신다지.", "They say the ancestors come down tonight, following the lanterns.")]),
    ("eve_prepare", "eve", [], True, [("내일이 {festival}이라 바쁘다 바빠!", "{festival} tomorrow. So much to do!")]),
    ("eve_lantern", "eve", ["farmwife", "maid", "youth"], False, [("등을 다 달았어요. 내일 밤 불 켜면 장관일 거예요.", "All the lanterns are hung. Tomorrow night, when they're lit, it'll be a sight.")]),

    # The hero's name in town.
    ("famous_whisper", "famous", [], True, [("저분이 {hero}래!", "That's {hero}!")]),
    ("famous_ask", "famous", YOUNG, False, [("혹시 {hero} 님이세요? 이야기 많이 들었어요!", "Are you {hero}? I've heard so much about you!"), ("나중에 저도 데려가 주세요!", "Take me with you someday!")]),
    ("famous_elder", "famous", ELDERS, False, [("{hero}… 이름값이 무거울 게요. 이름은 칼보다 오래 남으니 함부로 쓰지 마시오.", "{hero}… a heavy name to carry. A name outlives a sword; don't spend it lightly.")]),
    ("stranger_eye", "stranger", [], True, [("못 보던 얼굴인데…", "Never seen that face before…")]),
    ("stranger_warn", "stranger", WORKERS, False, [("떠돌이시구먼. 여기선 관아 눈에 띄지 않는 게 좋소.", "A wanderer, eh. Best not to catch the magistrate's eye here.")]),

    # The town and its holder.
    ("lord_good", "lord", [], False, [("{lord} 나리가 다스린 뒤로 길에 도둑이 줄었소.", "Since {lord} took the town, there are fewer thieves on the road.")]),
    ("lord_tax", "lord", WORKERS, False, [("{lord:은} 세금은 잘 걷는데 다리는 언제 고쳐 주려나.", "{lord} collects taxes well enough. When will the bridge get fixed?")]),
    ("war_fear", "war", [], True, [("또 싸움이 난다는데…", "They say there'll be fighting again…")]),
    ("war_sons", "war", ["farmwife", "elder"], False, [("아들 녀석이 징집돼 갔소. 소식이 없으니 속이 타들어 가오.", "My boy was called up. No word yet; it eats me inside.")]),

    # Directions: point at a building in town.
    ("direct_place", "directions", [], False, [("{place:을} 찾으시오? {way:으로} 가 보시오.", "Looking for the {place}? Head {way}.")]),
    ("direct_place2", "directions", ["porter", "youth"], False, [("{place}요? 제가 하루에 열 번은 지나가요. {way}이에요.", "The {place}? I pass it ten times a day. It's {way}.")]),

    # News: a rumour heard in this town.
    ("rumour_heard", "rumour", [], False, [("들었소? {rumour}", "Have you heard? {rumour}")]),
    ("rumour_tavern", "rumour", WORKERS + TRADERS, False, [("주막에서 들은 얘긴데, {rumour}", "Heard it at the tavern: {rumour}"), ("믿거나 말거나요.", "Believe it or not.")]),
    ("rumour_whisper", "rumour", ["maid", "lady", "farmwife"], False, [("이건 비밀인데요… {rumour}", "This is a secret, but… {rumour}")]),

    # Old tales: the elders tell legends from the lore.
    ("legend_tell", "legend", ELDERS, False, [("옛이야기 하나 해 주리까? '{legend}'라는 이야기요.", "Shall I tell you an old tale? It's called '{legend}'."), ("{tale}", "{tale}"), ("믿든 말든 그건 듣는 사람 몫이오.", "Whether to believe it is up to the listener.")]),
    ("legend_child", "legend", YOUNG, False, [("할머니가 '{legend}' 얘기를 해 줬는데요, 진짜일까요?", "Grandma told me the tale of '{legend}'. Do you think it's true?"), ("{tale}", "{tale}")]),

    # Trades.
    ("trade_farmer", "trade", ["farmer"], False, [("땅은 거짓말을 안 하오. 사람이 하지.", "The land never lies. People do.")]),
    ("trade_merchant", "trade", TRADERS, False, [("물건은 싸게 사서 먼 데 판다. 장사는 그게 다요. 길이 막히면 굶는 거고.", "Buy cheap, sell far. That's all trade is. When the road closes, you starve.")]),
    ("trade_porter", "trade", ["porter"], False, [("내 등에 실린 소금 가마니가 저 성벽 돌보다 많을 거요.", "My back has carried more sacks of salt than there are stones in that wall.")]),
    ("trade_scholar", "trade", ["scholar"], False, [("붓은 칼보다 느리지만 더 멀리 가오.", "The brush is slower than the sword, but it goes further.")]),
    ("trade_monk", "trade", ["monk"], False, [("절에 시주하시면 등불 하나 더 켜겠소.", "Give to the temple and we'll light one more lamp.")]),
    ("trade_maid", "trade", ["maid"], False, [("대갓집 심부름이 하루 스무 번이에요. 발바닥에 불이 나요.", "Twenty errands a day for the big house. My soles are on fire.")]),
    ("trade_lady", "trade", ["lady"], False, [("저희 집안이 이 고을에서 제일 오래됐답니다. 문 앞 은행나무가 증거지요.", "My family is the oldest in this town. The ginkgo by our gate is proof.")]),
    ("trade_elder", "trade", ["elder"], False, [("이 고을 우물이 마른 적은 딱 한 번뿐이오. 그해 일은 말하지 않겠소.", "This town's well ran dry only once. I won't speak of that year.")]),
    ("trade_youth", "trade", ["youth"], False, [("저도 언젠가 큰 장수가 될 거예요. 지금은 나무 칼이지만요.", "I'll be a great general someday. It's a wooden sword for now.")]),
]

# More street talk (2026-11-30): every topic gets several voices so a walk through town rarely repeats.
CHATTER += [
    ("greet_porter", "greeting", ["porter"], False, [("어이쿠, 짐 내려놓을 핑계가 생겼네. 무슨 일이오?", "Ah, an excuse to put my load down. What can I do for you?")]),
    ("greet_farmwife", "greeting", ["farmwife"], False, [("아이고, 손님이네. 물 한 바가지 떠 드릴까?", "Oh, a visitor. Shall I fetch you a dipper of water?")]),
    ("greet_elder2", "greeting", ["elder"], False, [("어디서 왔나? 내가 이 고을에서 칠십 년을 살았네. 모르는 게 없지.", "Where are you from? I've lived seventy years in this town. Nothing gets past me.")]),
    ("greet_maid", "greeting", ["maid"], False, [("마님 심부름 가는 길이라 오래는 못 서 있어요.", "I'm on an errand for the mistress, so I can't stop long.")]),
    ("greet_watch", "greeting", [], False, [("이 고을은 처음이오? 시비 붙지 말고 조용히 다니시오.", "First time here? Keep out of trouble and walk quietly.")], dict(watch=True)),
    ("greet_merchant2", "greeting", TRADERS, False, [("아이고, 귀한 걸음 하셨네! 차 한 잔 하고 가세요, 물건은 안 사셔도 돼요. …진짜로.", "Oh, an honoured guest! Have some tea, no need to buy anything. ...Really.")]),
    ("bye_trader", "farewell", TRADERS, False, [("또 오세요! 다음엔 더 좋은 물건 떼 놓을게요!", "Come again! I'll have even better stock next time!")]),
    ("bye_elder", "farewell", ELDERS, False, [("늙은이 말 들어 줘서 고맙네. 몸조심하게.", "Thank you for listening to an old man. Look after yourself.")]),
    ("bye_youth", "farewell", YOUNG, False, [("다음에 오시면 무용담 꼭 들려주세요!", "Next time you come, you have to tell me your adventures!")]),
    ("morning_rooster", "morning", [], True, [("저놈의 닭은 왜 해 뜨기 전부터 울어.", "Why does that rooster crow before the sun's even up?")]),
    ("morning_porridge", "morning", ["farmwife", "maid"], False, [("아침 죽 쑤느라 손목이 다 나갔어요. 그래도 식구들 먹는 거 보면 좋죠.", "Stirring the morning porridge wrecks my wrists. Still, it's nice watching the family eat.")]),
    ("morning_scholar", "morning", ["scholar"], False, [("새벽 공부가 머리에 제일 잘 들어오는 법이오.", "Study at dawn goes in deepest.")]),
    ("morning_market", "morning", TRADERS, True, [("장 섰소! 장 섰어!", "Market's open! Market's open!")]),
    ("day_lunch", "day", WORKERS, True, [("배꼽시계가 울린다. 점심 먹읍시다.", "My belly says it's noon. Let's eat.")]),
    ("day_children", "day", ["elder", "farmwife"], False, [("저 녀석들 또 서당 빼먹고 냇가에 갔구먼.", "Those rascals skipped school for the creek again.")]),
    ("day_haggle", "day", TRADERS, False, [("깎아 달라고요? 이 값이면 제가 손해예요. …알았어요, 조금만.", "A discount? At this price I'm losing money. ...Fine, a little."), ("대신 다음에 또 오셔야 해요.", "But you have to come back.")]),
    ("day_monk", "day", ["monk"], True, [("나무… 한 끼 공양을…", "Peace... alms for a meal...")]),
    ("day_watch", "day", [], False, [("요즘 소매치기가 늘었소. 전대는 앞으로 차시오.", "Pickpockets are on the rise. Wear your purse at the front.")], dict(watch=True)),
    ("evening_smoke", "evening", [], True, [("집집마다 밥 짓는 연기가 오르네.", "Supper smoke rising from every house.")]),
    ("evening_tired", "evening", ["porter", "farmer"], False, [("허리가 끊어질 것 같소. 오늘은 탁주 한 사발 하고 바로 자야지.", "My back's about to snap. One bowl of rice wine and straight to bed.")]),
    ("evening_story", "evening", ELDERS, False, [("해 질 녘엔 옛 생각이 많이 나는구먼.", "At dusk the old days come back to me.")]),
    ("evening_lovers", "evening", YOUNG, False, [("오늘 저녁에 누구 만나기로 했어요. 비밀이에요!", "I'm meeting someone tonight. It's a secret!")]),
    ("night_owl", "night", ELDERS, True, [("부엉이가 우는구먼. 내일 비가 오려나.", "Hear the owl? Rain tomorrow, maybe.")]),
    ("night_ghost", "night", YOUNG, False, [("이 시간엔 저 골목에 귀신 나온대요. 진짜로요.", "They say a ghost walks that alley at this hour. Really."), ("…저는 안 무서워요. 그냥 집에 가는 거예요.", "...I'm not scared. I'm just going home.")]),
    ("night_drunk", "night", WORKERS, True, [("한 잔만 더… 딱 한 잔만…", "Just one more... only one...")]),
    ("spring_cold", "spring", [], True, [("꽃샘추위가 매섭네.", "The cold snap's sharp for spring.")]),
    ("spring_herbs", "spring", ["farmwife", "elder"], False, [("들에 냉이가 올라왔소. 된장국 끓이면 봄이 입에 들어오지.", "The shepherd's purse is up in the fields. In a soup, it tastes of spring.")]),
    ("spring_wedding", "spring", ["maid", "lady"], False, [("봄엔 혼례가 많아요. 저 집도 다음 장날에 잔치래요.", "So many weddings in spring. That house has a feast next market day.")]),
    ("summer_storm", "summer", ["farmer"], False, [("소나기가 한 번 쏟아지면 좋겠소. 논바닥이 갈라지오.", "A good downpour would help. The paddies are cracking.")]),
    ("summer_melon", "summer", TRADERS, True, [("참외 사려! 꿀 참외!", "Melons! Sweet as honey!")]),
    ("summer_nap", "summer", ["elder", "porter"], True, [("이런 날은 정자 그늘에서 낮잠이 최고지.", "On a day like this, a nap in the pavilion's shade is best.")]),
    ("autumn_persimmon", "autumn", YOUNG, True, [("감 떨어진다! 줍자!", "Persimmons falling! Grab them!")]),
    ("autumn_moon", "autumn", [], False, [("올 보름달은 유난히 크다더이다. 소원 하나 빌어 보시오.", "They say this full moon's especially big. Make a wish.")]),
    ("autumn_store", "autumn", ["farmwife"], False, [("김장할 배추를 고르는 중이에요. 올겨울은 길대요.", "I'm picking cabbages for winter kimchi. They say it'll be a long one.")]),
    ("winter_fire", "winter", [], True, [("아궁이 불 꺼뜨리지 마라!", "Don't let the hearth go out!")]),
    ("winter_hungry", "winter", WORKERS, False, [("겨울엔 일거리가 없어 굶는 집이 많소.", "There's no work in winter. Many houses go hungry.")]),
    ("winter_sweet", "winter", TRADERS, True, [("군고구마 있어요! 뜨끈한 군고구마!", "Roast sweet potatoes! Piping hot!")]),
    ("rain_umbrella", "rain", TRADERS, True, [("삿갓 사세요! 비 올 때 사야 제값이지!", "Rain hats! Buy them while it's raining!")]),
    ("rain_frog", "rain", YOUNG, True, [("개구리 우는 소리 좀 봐!", "Listen to the frogs!")]),
    ("snow_shovel", "snow", WORKERS, True, [("눈 치워야 길이 나지, 원.", "Got to shovel or there's no road at all.")]),
    ("snow_tracks", "snow", [], False, [("눈 위 발자국은 도둑을 잡는 데 그만이오.", "Footprints in the snow are the best thief-catchers there are.")], dict(watch=True)),
    ("festival_dance", "festival", YOUNG, True, [("춤추러 가요! 북소리 들려요!", "Let's dance! I can hear the drums!")]),
    ("festival_drunk", "festival", WORKERS, False, [("{festival}엔 관아도 눈감아 주니 실컷 마시시오!", "Even the magistrate looks the other way on {festival}. Drink your fill!")]),
    ("festival_wish", "festival", ["lady", "maid"], False, [("{festival} 밤에 등을 띄우면 소원이 이뤄진대요.", "They say if you float a lantern on {festival} night, your wish comes true.")]),
    ("eve_cook", "eve", ["farmwife"], True, [("내일 잔치 음식 하느라 손이 열 개라도 모자라!", "Cooking for tomorrow's feast, ten hands wouldn't do!")]),
    ("famous_merchant", "famous", TRADERS, False, [("{hero} 님! 제 가게에 들러 주시면 소문이 나서 손님이 늘 거예요. 공짜로 드릴게요!", "{hero}! If you visit my stall, word will spread and customers will flock. On the house!")]),
    ("famous_watch", "famous", [], False, [("{hero}이라면… 이 고을에서 말썽은 없길 바라오.", "If you're {hero}... I hope there'll be no trouble in this town.")], dict(watch=True)),
    ("stranger_child", "stranger", YOUNG, True, [("저 사람 누구야? 엄청 멀리서 왔나 봐.", "Who's that? Must've come from really far.")]),
    ("stranger_elder", "stranger", ELDERS, False, [("나그네는 손님이니 대접하라 배웠네. 굶지는 마시게.", "I was taught a traveller is a guest. Don't go hungry here.")]),
    ("lord_fear", "lord", ["lady", "scholar"], False, [("{lord} 쪽 사람들이 요즘 관아를 자주 드나드오. 무슨 일이 있으려나.", "{lord}'s people have been in and out of the magistrate's a lot. Something's brewing.")]),
    ("lord_praise", "lord", ["elder", "monk"], False, [("{lord}께서 지난 흉년에 곳간을 여셨지. 그 은혜는 잊지 못하오.", "{lord} opened the granaries in the last lean year. We won't forget that.")]),
    ("war_rumour", "war", TRADERS, False, [("싸움이 나면 쌀값부터 뛰어요. 지금 사 두세요.", "War sends rice prices up first. Buy now.")]),
    ("war_young", "war", ["youth"], False, [("나도 창 들고 나가고 싶은데, 엄마가 안 된대요.", "I want to take up a spear too, but Mum says no.")]),
    ("trade_watch", "trade", [], False, [("밤새 고을을 돌면 아침에 발이 퉁퉁 붓소.", "Walk the town all night and your feet are swollen by morning.")], dict(watch=True)),
    ("trade_farmwife", "trade", ["farmwife"], False, [("장에 내다 팔 나물을 새벽부터 뜯었어요.", "I've been picking greens to sell since dawn.")]),
]

SCHEMA_TOPICS = sorted({row[1] for row in CHATTER})


def entry(row):
    key, topic, roles, bark, lines = row[:5]
    extra = row[5] if len(row) > 5 else {}
    data = {
        "id": f"core:chatter/{key}",
        "topic": topic,
    }
    if roles:
        data["roles"] = roles
    if bark:
        data["bark"] = True
    if extra.get("watch"):
        data["watch"] = True
    data["lines"] = [{"ko": ko, "en": en} for ko, en in lines]
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    out = pathlib.Path(args.content) / "core" / "chatter"
    out.mkdir(parents=True, exist_ok=True)
    keep = set()
    for row in CHATTER:
        data = entry(row)
        name = row[0] + ".json"
        keep.add(name)
        (out / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for old in out.glob("*.json"):
        if old.name not in keep:
            old.unlink()
    print(f"chatter: wrote {len(CHATTER)} entries, topics {', '.join(SCHEMA_TOPICS)}")


if __name__ == "__main__":
    main()
