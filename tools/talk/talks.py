"""Overheard talks bound to the opener's voice, temperament or feeling for the other (content/<pack>/talks/v_*.json).

Each entry: tone, optional voices / facets / band (hostile, cold, warm, close), and lines of (speaker, ko, en).
Lines take {a}, {b}, {region}, {faction} and Korean particle forms such as {a:이}.
"""

TALKS = {
    # ------------------------------------------------------------------ greetings, by voice
    "greet_rough": {"tone": "greeting", "voices": ["rough_banmal"], "lines": [
        ("a", "어이, {b}! 아직 안 뒈졌냐?", "Oi, {b}! Not dead yet?"),
        ("b", "덕분에. 너야말로 멀쩡하네.", "Thanks to you. You look all in one piece yourself."),
        ("a", "나야 뭐, 질긴 놈이니까.", "Me? I'm too tough to kill."),
    ]},
    "greet_polite": {"tone": "greeting", "voices": ["polite_haeyo"], "lines": [
        ("a", "{b} 님, 안녕하세요! 오랜만이에요.", "Hello, {b}! It's been a while."),
        ("b", "그러게요. 잘 지내셨어요?", "It has. Have you been well?"),
        ("a", "덕분에요. {region} 날씨가 좋아서 다행이에요.", "I have, thanks. Lucky the weather's been kind in {region}."),
    ]},
    "greet_noble": {"tone": "greeting", "voices": ["noble_hao"], "lines": [
        ("a", "{b} 공, 강녕하셨소?", "Lord {b}, I trust you are well?"),
        ("b", "덕택에. 그대도 무고하시구려.", "Quite, thank you. And you look in good health."),
    ]},
    "greet_elder": {"tone": "greeting", "voices": ["elder_hage"], "lines": [
        ("a", "어허, {b} 아닌가. 많이 컸네그려.", "Well now, if it isn't {b}. Haven't you grown."),
        ("b", "어르신, 정정하십니다.", "You look hale as ever, sir."),
        ("a", "정정은 무슨. 무릎이 날씨를 먼저 알아.", "Hale, nothing. My knees know the weather before I do."),
    ]},
    "greet_soldier": {"tone": "greeting", "voices": ["terse_soldier"], "lines": [
        ("a", "{b}.", "{b}."),
        ("b", "{a}.", "{a}."),
        ("a", "살아 있었군.", "Still alive, then."),
        ("b", "너도.", "You too."),
    ]},
    "greet_shy": {"tone": "greeting", "voices": ["shy_stammer"], "lines": [
        ("a", "아, 안녕하세요, {b}…", "H-hello, {b}..."),
        ("b", "응? 아, {a}! 거기 있는 줄 몰랐어.", "Hm? Oh, {a}! I didn't see you there."),
        ("a", "네, 저, 그냥… 지나가다가요.", "Y-yes, I was just... passing by."),
    ]},
    "greet_boast": {"tone": "greeting", "voices": ["boastful_loud"], "lines": [
        ("a", "{b}! 이 몸이 돌아왔다! 소식 들었지?", "{b}! I'm back! You heard, surely?"),
        ("b", "무슨 소식?", "Heard what?"),
        ("a", "내가 {region} 고개에서 호랑이를 맨손으로…", "Me, bare-handed, on the {region} pass, against a tiger..."),
        ("b", "지난번엔 곰이라더니.", "Last time it was a bear."),
    ]},
    "greet_sneer": {"tone": "greeting", "voices": ["cold_sneer"], "lines": [
        ("a", "아직도 {region}에 있었나. 갈 데가 없는 모양이군.", "Still in {region}? Nowhere else will have you, I suppose."),
        ("b", "반가워서 하는 소리로 듣겠소.", "I'll take that as a warm welcome."),
    ]},
    "greet_merchant": {"tone": "greeting", "voices": ["merchant_chatter"], "lines": [
        ("a", "아이고, {b} 나리! 마침 좋은 물건이 들어왔어요!", "Ah, {b}! Just the person, I've some fine new stock!"),
        ("b", "인사부터 장사요?", "Selling before you've even said hello?"),
        ("a", "장사가 인사지요, 하하!", "Selling is how I say hello! Ha!"),
    ]},
    "greet_pious": {"tone": "greeting", "voices": ["pious_preacher"], "lines": [
        ("a", "하늘의 가호가 함께하길, {b}.", "Heaven's blessing on you, {b}."),
        ("b", "그쪽도요. 오늘도 사당에 다녀오시오?", "And on you. Back from the shrine again?"),
        ("a", "마음을 닦는 데 하루도 쉬면 안 되지요.", "You can't let a day go by without tending the heart."),
    ]},
    "greet_poet": {"tone": "greeting", "voices": ["poet_lyrical"], "lines": [
        ("a", "{b}, 바람이 그대를 데려왔구려.", "{b}, the wind has carried you here."),
        ("b", "말을 타고 왔는데.", "I came on a horse."),
        ("a", "말도 바람의 일부지요.", "The horse is part of the wind."),
    ]},
    "greet_north": {"tone": "greeting", "voices": ["northern_dialect"], "lines": [
        ("a", "{b} 동무, 오랜만이오다. 밥은 먹었슴메?", "{b}, it's been a long time. Have you eaten, aye?"),
        ("b", "먹었소. 그쪽은 여전하구려.", "I have. You haven't changed."),
    ]},
    "greet_south": {"tone": "greeting", "voices": ["southern_dialect"], "lines": [
        ("a", "아이고 {b}! 우째 지냈노?", "Oh, {b}! How've you been keeping?"),
        ("b", "그럭저럭. 니는?", "Getting by. And you?"),
        ("a", "내사 맨날 똑같지 머. 묵고 일하고 자고.", "Same as ever. Eat, work, sleep."),
    ]},
    # ------------------------------------------------------------------ banter, by voice
    "banter_rough_food": {"tone": "banter", "voices": ["rough_banmal"], "lines": [
        ("a", "여기 국밥집 주인 놈, 고기를 쥐똥만큼 넣더라.", "The bloke who runs the soup house puts in meat the size of a mouse dropping."),
        ("b", "그래도 또 가잖아.", "And you keep going back."),
        ("a", "…국물이 맛있어서 그래. 젠장.", "...The broth is good. Damn it."),
    ]},
    "banter_merchant_price": {"tone": "banter", "voices": ["merchant_chatter"], "lines": [
        ("a", "요즘 {region} 장터 쌀값 보셨어요? 아주 금값이에요.", "Seen the rice prices in the {region} market? Worth its weight in gold."),
        ("b", "그쪽이 올린 거 아니오?", "Didn't you put them up?"),
        ("a", "아이고, 저는 따라 올렸을 뿐이에요!", "Oh, I only followed everyone else!"),
    ]},
    "banter_poet_moon": {"tone": "banter", "voices": ["poet_lyrical"], "lines": [
        ("a", "오늘 달은 누가 떨어뜨린 은전 같구려.", "Tonight's moon is like a silver coin someone dropped."),
        ("b", "줍고 싶소?", "Want to pick it up?"),
        ("a", "줍는 순간 시가 사라지지.", "The moment you do, the poem's gone."),
    ]},
    "banter_elder_youth": {"tone": "banter", "voices": ["elder_hage"], "lines": [
        ("a", "요즘 것들은 고생을 몰라.", "Young folk these days don't know hardship."),
        ("b", "어르신 젊을 적엔요?", "And when you were young, sir?"),
        ("a", "우리 땐 눈길을 십 리씩 걸어서… 허허, 매번 하는 소리지.", "In my day we walked ten li through snow... heh, I say that every time, don't I."),
    ]},
    "banter_boast_fish": {"tone": "banter", "voices": ["boastful_loud"], "lines": [
        ("a", "어제 잡은 물고기가 이만했다니까!", "The fish I caught yesterday was this big!"),
        ("b", "그 팔 길이면 고래인데.", "With your arms spread like that, it's a whale."),
        ("a", "고래 비슷했지!", "Near enough a whale!"),
    ]},
    "banter_soldier_rations": {"tone": "banter", "voices": ["terse_soldier"], "lines": [
        ("a", "건량이 또 눅었소.", "The dry rations are damp again."),
        ("b", "먹을 순 있소?", "Edible?"),
        ("a", "살 수는 있소.", "Survivable."),
    ]},
    "banter_south_rain": {"tone": "banter", "voices": ["southern_dialect"], "lines": [
        ("a", "비가 와 이래 오노. 하늘에 구멍 났나.", "Why won't this rain stop? Has the sky sprung a leak?"),
        ("b", "논에는 좋다 안 카나.", "Good for the paddies, they say."),
        ("a", "논은 좋고 내 빨래는 우짜노.", "Good for the paddies, and what about my washing?"),
    ]},
    "banter_north_cold": {"tone": "banter", "voices": ["northern_dialect"], "lines": [
        ("a", "이게 춥다고? 우리 고장선 이건 봄이오다.", "You call this cold? Where I'm from, this is spring."),
        ("b", "그럼 왜 털옷을 세 겹이나 입었소?", "Then why are you wearing three furs?"),
        ("a", "…멋이오.", "...Style."),
    ]},
    "banter_shy_song": {"tone": "banter", "voices": ["shy_stammer"], "lines": [
        ("a", "저, 저기… 어제 장터에서 노래하던 사람, 보셨어요?", "D-did you see the singer at the market yesterday?"),
        ("b", "봤지. 너 거기서 끝까지 서 있더라.", "I did. You stood there till the very end."),
        ("a", "…모, 모른 척해 주세요.", "...P-please pretend you didn't notice."),
    ]},
    "banter_pious_fortune": {"tone": "banter", "voices": ["pious_preacher"], "lines": [
        ("a", "점쟁이 말은 믿지 마시오. 운명은 마음이 짓는 것이오.", "Don't trust fortune-tellers. The heart makes its own fate."),
        ("b", "그쪽도 지난달에 점 봤잖소.", "You had your fortune told last month."),
        ("a", "…그건 공부 삼아서였소.", "...That was research."),
    ]},
    "banter_sneer_fashion": {"tone": "banter", "voices": ["cold_sneer"], "lines": [
        ("a", "그 옷, 어디서 주웠지?", "That coat. Where did you find it?"),
        ("b", "{region} 장터에서 샀소.", "Bought it at the {region} market."),
        ("a", "속았군.", "You were cheated."),
    ]},
    "banter_noble_tea": {"tone": "banter", "voices": ["noble_hao"], "lines": [
        ("a", "차는 물맛이 반이오. {region} 샘물이 일품이지.", "Tea is half the water. The {region} springs are the finest."),
        ("b", "저는 그냥 뜨거우면 좋던데요.", "I just like it hot."),
        ("a", "…그대와는 차를 마시지 않겠소.", "...I shall not take tea with you."),
    ]},
    "banter_polite_cooking": {"tone": "banter", "voices": ["polite_haeyo"], "lines": [
        ("a", "어제 처음으로 떡을 쪄 봤어요.", "I tried steaming rice cakes yesterday for the first time."),
        ("b", "어땠어요?", "How did it go?"),
        ("a", "돌 같았어요. 그래도 개가 좋아했어요.", "Like stones. The dog loved them, though."),
    ]},
    # ------------------------------------------------------------------ temperament
    "advice_brave": {"tone": "advice", "facets": [{"facet": "courage", "min": 50}], "lines": [
        ("a", "망설이면 진다. 칼은 먼저 뽑는 놈 것이다.", "Hesitate and you lose. The blade belongs to whoever draws first."),
        ("b", "먼저 뽑고 먼저 죽는 놈도 봤소.", "I've seen men draw first and die first."),
        ("a", "그놈들은 느리게 뽑았겠지.", "They drew slowly, then."),
    ]},
    "advice_cautious": {"tone": "advice", "facets": [{"facet": "courage", "max": -40}], "lines": [
        ("a", "강은 얕아 보여도 건너기 전에 장대로 재 봐.", "Even if the river looks shallow, test it with a pole before you cross."),
        ("b", "그러다 해 지겠소.", "The sun will set while I'm at it."),
        ("a", "해 지는 게 빠져 죽는 것보단 낫지.", "Better the sun sets than you drown."),
    ]},
    "friendly_kind": {"tone": "friendly", "facets": [{"facet": "compassion", "min": 50}], "lines": [
        ("a", "얼굴이 안돼 보여. 요즘 끼니는 챙기고 있어?", "You look peaky. Are you eating properly?"),
        ("b", "그럭저럭.", "More or less."),
        ("a", "그럭저럭이 아니라. 내일 우리 집에 와. 밥 해 줄게.", "Not more or less. Come round tomorrow. I'll cook."),
    ]},
    "friendly_curious": {"tone": "friendly", "facets": [{"facet": "curiosity", "min": 50}], "lines": [
        ("a", "{region} 너머 산에 아무도 안 가 본 동굴이 있대.", "They say there's a cave past {region} no one's ever been in."),
        ("b", "그래서?", "And?"),
        ("a", "그래서는 무슨. 같이 가자는 거지.", "And nothing. I'm saying let's go."),
    ]},
    "boast_ambitious": {"tone": "boast", "facets": [{"facet": "ambition", "min": 60}], "lines": [
        ("a", "십 년 안에 나는 {faction}의 대장군이 될 거다.", "Within ten years I'll be grand general of {faction}."),
        ("b", "지금은 십부장이잖아.", "You're a squad leader."),
        ("a", "그러니까 십 년이지.", "Hence the ten years."),
    ]},
    "banter_social": {"tone": "banter", "facets": [{"facet": "sociability", "min": 60}], "lines": [
        ("a", "오늘 밤 주막에 다 모이기로 했어. 너도 와!", "Everyone's meeting at the tavern tonight. You're coming!"),
        ("b", "다 누군데?", "Who's everyone?"),
        ("a", "모르지. 가 보면 알겠지!", "No idea. We'll find out when we get there!"),
    ]},
    "rivalry_proud": {"tone": "rivalry", "facets": [{"facet": "honor", "min": 50}], "lines": [
        ("a", "어제 일은 비겁했다. 정정당당하게 다시 겨루자.", "What you did yesterday was low. Face me again, fairly."),
        ("b", "이긴 건 이긴 거요.", "A win is a win."),
        ("a", "그런 승리는 이름을 더럽힐 뿐이다.", "A win like that only stains your name."),
    ]},
    "rivalry_sly": {"tone": "rivalry", "facets": [{"facet": "honor", "max": -50}], "lines": [
        ("a", "요즘 {region} 관아에 자주 드나들더군. 무슨 꿍꿍이지?", "You've been in and out of the {region} magistrate's a lot. What are you up to?"),
        ("b", "그쪽이야말로 밤마다 어디 가시오?", "Where is it you go every night, then?"),
        ("a", "…서로 묻지 맙시다.", "...Let's not ask each other."),
    ]},
    "grudge_hothead": {"tone": "grudge", "facets": [{"facet": "temperance", "max": -50}], "lines": [
        ("a", "네 얼굴만 보면 피가 끓는다.", "My blood boils just looking at you."),
        ("b", "그럼 보지 마시오.", "Then don't look."),
        ("a", "이 자식이…!", "Why, you...!"),
    ]},
    "advice_pious": {"tone": "advice", "facets": [{"facet": "piety", "min": 60}], "lines": [
        ("a", "떠나기 전에 사당에 들러 향을 올리게.", "Stop at the shrine and light incense before you go."),
        ("b", "향 한 대로 길이 편해지겠소?", "Will one stick of incense smooth the road?"),
        ("a", "길은 몰라도 마음은 편해지지.", "The road, maybe not. Your heart, yes."),
    ]},
    # ------------------------------------------------------------------ feeling
    "friendly_close_memory": {"tone": "friendly", "band": "close", "lines": [
        ("a", "기억나? 우리 처음 만난 날, 둘 다 비 쫄딱 맞고.", "Remember the day we met? Both of us soaked to the bone."),
        ("b", "네가 내 우산 뺏어 갔잖아.", "You stole my umbrella."),
        ("a", "빌린 거야. 아직 안 돌려줬을 뿐.", "Borrowed. I just haven't given it back yet."),
    ]},
    "friendly_close_worry": {"tone": "friendly", "band": "close", "lines": [
        ("a", "너 요즘 무리하는 거 다 보여.", "I can see you're pushing yourself too hard."),
        ("b", "괜찮아.", "I'm fine."),
        ("a", "괜찮다는 말을 세 번째 듣는다. 오늘은 쉬어.", "That's the third time you've said fine. Rest today."),
    ]},
    "friendly_warm_trade": {"tone": "friendly", "band": "warm", "lines": [
        ("a", "이번 장에 같이 물건 떼러 갈래?", "Want to go buying stock together at this market?"),
        ("b", "네가 흥정하면 내가 들게.", "You haggle, I'll carry."),
        ("a", "그럼 이익은 칠 대 삼.", "Then profits are seventy-thirty."),
        ("b", "오 대 오.", "Fifty-fifty."),
    ]},
    "grudge_hostile_war": {"tone": "grudge", "band": "hostile", "lines": [
        ("a", "네놈 때문에 내 형제가 죽었다.", "My brother died because of you."),
        ("b", "전쟁이었소.", "It was war."),
        ("a", "그 말로 끝날 일이 아니다.", "Those words won't end this."),
    ]},
    "rivalry_cold_market": {"tone": "rivalry", "band": "cold", "lines": [
        ("a", "{region} 장터 자리, 내가 먼저 맡았소.", "That pitch at the {region} market was mine first."),
        ("b", "먼저 온 사람이 임자지.", "First come, first served."),
        ("a", "그럼 내일은 닭 울기 전에 오겠소.", "Then tomorrow I'll be here before the cock crows."),
    ]},
    "romance_close_shy": {"tone": "romance", "band": "close", "voices": ["shy_stammer"], "lines": [
        ("a", "저, 저기… 이거, 직접 만든 거예요.", "U-um... I made this myself."),
        ("b", "나한테? 고마워. 예쁘다.", "For me? Thank you. It's lovely."),
        ("a", "…다, 당신만큼은 아니에요.", "...N-not as lovely as you."),
    ]},
    "romance_close_poet": {"tone": "romance", "band": "close", "voices": ["poet_lyrical"], "lines": [
        ("a", "그대를 보면 봄이 늦게 와도 좋을 것 같소.", "Looking at you, I wouldn't mind if spring came late."),
        ("b", "왜요?", "Why?"),
        ("a", "그대가 이미 봄이니까.", "Because you're spring already."),
    ]},
    "romance_close_rough": {"tone": "romance", "band": "close", "voices": ["rough_banmal"], "lines": [
        ("a", "야. 너 다치지 마라.", "Hey. Don't you get hurt."),
        ("b", "왜, 걱정돼?", "Why, worried?"),
        ("a", "…시끄러. 그냥 다치지 마.", "...Shut up. Just don't get hurt."),
    ]},
}

# Shared memories: the opener remembers something about the other (recalls: (memory kind, True, days)).
TALKS.update({
    "memory_fought_beside": {"tone": "friendly", "recalls": [("fought_beside", True, 120)], "lines": [
        ("a", "그날 그대가 왼쪽을 막아 주지 않았으면 난 죽었소.", "If you hadn't held the left that day, I'd be dead."),
        ("b", "그대도 내 등을 지켜 줬잖소.", "You watched my back too."),
        ("a", "그럼 서로 목숨 하나씩 빚진 걸로 합시다.", "Then we each owe the other a life."),
    ]},
    "memory_fought_beside_drink": {"tone": "banter", "recalls": [("fought_beside", True, 120)], "lines": [
        ("a", "그 싸움 끝나고 마신 술 기억나?", "Remember the wine after that fight?"),
        ("b", "그게 술이었나? 흙탕물 같던데.", "Was that wine? Tasted like ditchwater."),
        ("a", "살아서 마시니 꿀맛이었지.", "Alive to drink it, it tasted like honey."),
    ]},
    "memory_rode_with": {"tone": "friendly", "recalls": [("rode_with", True, 180)], "lines": [
        ("a", "장군 휘하에서 말 달리던 때가 엊그제 같습니다.", "Riding under your banner feels like it was only yesterday."),
        ("b", "또 부를 일이 있을 거다. 칼 녹슬게 하지 마라.", "I'll call on you again. Don't let your blade rust."),
    ]},
    "memory_duel_won": {"tone": "rivalry", "recalls": [("won_duel", True, 180)], "lines": [
        ("a", "지난번엔 내가 이겼지.", "I won last time."),
        ("b", "운이 좋았을 뿐이다.", "You were lucky."),
        ("a", "운도 실력이야.", "Luck is a skill too."),
    ]},
    "memory_duel_lost": {"tone": "rivalry", "recalls": [("lost_duel", True, 180)], "lines": [
        ("a", "그날 일은 잊지 않았다. 다음엔 내가 이긴다.", "I haven't forgotten that day. Next time, I win."),
        ("b", "언제든지.", "Any time."),
    ]},
    "memory_quarrel": {"tone": "grudge", "recalls": [("quarrelled", True, 90)], "lines": [
        ("a", "아직도 그때 한 말을 사과할 생각이 없소?", "Still no apology for what you said back then?"),
        ("b", "사과할 사람은 내가 아니오.", "I'm not the one who owes it."),
        ("a", "그렇다면 할 말 없소.", "Then we've nothing to say."),
    ]},
    "memory_befriended": {"tone": "friendly", "recalls": [("befriended", True, 120)], "lines": [
        ("a", "우리 처음 술잔 나눈 게 {region}이었지?", "The first time we shared a cup, it was in {region}, wasn't it?"),
        ("b", "그날 네가 다 마시고 나한테 계산하라고 했지.", "You drank it all and left me the bill."),
        ("a", "그게 우정의 시작이었다.", "That's how friendship starts."),
    ]},
    "memory_sworn": {"tone": "oath", "recalls": [("sworn_kin", True, 3650)], "lines": [
        ("a", "같은 날 태어나지는 못했어도 같은 날 죽기로 한 맹세, 기억하는가.", "We weren't born on the same day, but we swore to die on one. Remember?"),
        ("b", "하루도 잊은 적 없소.", "Not for a single day."),
    ]},
    "memory_wed": {"tone": "romance", "recalls": [("wed", True, 3650)], "lines": [
        ("a", "혼례 날 당신 손이 떨리던 거 기억나요.", "I remember your hands shaking on our wedding day."),
        ("b", "당신 손이 떨린 거겠지.", "Those were your hands."),
        ("a", "둘 다였나 봐요.", "Both, then."),
    ]},
    "memory_courted": {"tone": "romance", "recalls": [("courted", True, 60)], "lines": [
        ("a", "요즘 왜 이렇게 자주 마주치지요?", "Why do we keep running into each other lately?"),
        ("b", "글쎄요. 우연이겠지요.", "Who knows. Coincidence."),
        ("a", "우연치고는 너무 자주예요.", "Too often for coincidence."),
    ]},
    "memory_beat_them": {"tone": "boast", "recalls": [("beat_in_battle", True, 120)], "lines": [
        ("a", "들판에서 내 깃발을 보고 도망치던 게 누구였더라?", "Who was it who ran from my banner on that field?"),
        ("b", "물러난 거다. 도망친 게 아니라.", "I withdrew. That's not running."),
    ]},
    "memory_beaten_by_them": {"tone": "grudge", "recalls": [("beaten_in_battle", True, 120)], "lines": [
        ("a", "그 싸움에서 잃은 병사들 이름을 다 외우고 있다.", "I know the name of every soldier I lost in that battle."),
        ("b", "전쟁이었다.", "It was war."),
        ("a", "그러니 다음 전쟁도 있겠지.", "Then there'll be another war."),
    ]},
})

# Each land's own talk: the opener belongs to the culture (cultures: names of content/core/cultures).
def _c(culture, tone, lines):
    return {"tone": tone, "cultures": [culture], "lines": lines}


TALKS.update({
    "culture_amanagi": _c("amanagi", "advice", [
        ("a", "칼을 자주 뽑는 자는 칼을 모르는 자요.", "Whoever draws often doesn't know the sword."),
        ("b", "그럼 언제 뽑소?", "Then when do you draw?"),
        ("a", "뽑을 필요가 없게 될 때까지 기다리시오.", "Wait until you no longer need to."),
    ]),
    "culture_barga": _c("barga_clans", "greeting", [
        ("a", "불 옆으로 와라, {b}! 바깥은 얼어 죽기 딱 좋다.", "Come by the fire, {b}! Out there is a fine place to freeze."),
        ("b", "고맙소. 거인들도 이렇게 손님을 맞소?", "Thanks. Do the giants welcome guests like this?"),
        ("a", "거인들은 손님을 불에 굽지. 우린 불 옆에 앉히고.", "Giants roast their guests. We just sit them by the fire."),
    ]),
    "culture_black_sails": _c("black_sails", "banter", [
        ("a", "육지 음식은 왜 이렇게 안 흔들리지? 어지럽다.", "Why doesn't land food sway? Makes me dizzy."),
        ("b", "흔들리는 건 그쪽이오.", "You're the one swaying."),
        ("a", "그럼 됐다. 한 잔 더.", "Well then. Another."),
    ]),
    "culture_byeotnuri": _c("byeotnuri", "greeting", [
        ("a", "해가 당신 이마에 먼저 닿았네요, {b}. 좋은 날이 될 거예요.", "The sun touched your brow first, {b}. It'll be a good day."),
        ("b", "볕누리 사람들은 매일 그 말을 하오?", "Do Byeotnuri folk say that every day?"),
        ("a", "해가 매일 뜨니까요.", "The sun rises every day, doesn't it?"),
    ]),
    "culture_cheonwon": _c("cheonwon", "advice", [
        ("a", "조정에서 살아남으려면 웃는 얼굴에 칼을 숨겨야 하오.", "To survive at court you hide a knife behind a smile."),
        ("b", "그쪽도 그렇소?", "Do you?"),
        ("a", "나는 웃지 않소. 그래서 아직 말단이오.", "I don't smile. That's why I'm still a clerk."),
    ]),
    "culture_dolme": _c("dolme_deephold", "friendly", [
        ("a", "그대 이름을 내 돌판에 새겼소.", "I've carved your name on my stone tablet."),
        ("b", "그게 무슨 뜻이오?", "What does that mean?"),
        ("a", "깊은홀에선 평생 벗이라는 뜻이오. 지울 수 없지.", "In the Deephold, it means a friend for life. It can't be erased."),
    ]),
    "culture_dueok": _c("dueok_fireisles", "challenge", [
        ("a", "저 바위 들 수 있나? 못 들면 오늘 술값은 네 거다!", "Can you lift that boulder? If not, tonight's drinks are on you!"),
        ("b", "들면?", "And if I can?"),
        ("a", "그럼 내가 사지! 하하! 두억은 내기를 어기지 않는다!", "Then I pay! Ha! A Dueok never breaks a wager!"),
    ]),
    "culture_eldmark": _c("eldmark", "oath", [
        ("a", "빛 앞에 맹세하오. 그대가 부르면 내 창이 가겠소.", "I swear before the light: when you call, my lance will come."),
        ("b", "엘드마르크의 맹세는 무겁다 들었소.", "I hear Eldmark oaths are heavy."),
        ("a", "쇠보다 무겁지.", "Heavier than iron."),
    ]),
    "culture_garam": _c("garam_thrones", "advice", [
        ("a", "급할수록 강가에 앉아 물을 보시오.", "The more you're in a hurry, the more you should sit by the river and watch."),
        ("b", "그러다 일을 놓치면?", "And if I miss my chance?"),
        ("a", "강은 다음 물결을 또 보내오.", "The river always sends another wave."),
    ]),
    "culture_haein": _c("haein_tidecourt", "banter", [
        ("a", "어젯밤 파도가 새 노래를 불렀어요.", "Last night the waves sang a new song."),
        ("b", "무슨 노래였소?", "What song?"),
        ("a", "{b} 님 이야기였어요. 아직 끝은 안 났고요.", "It was about you, {b}. It hasn't ended yet."),
    ]),
    "culture_hanmoe": _c("hanmoe", "friendly", [
        ("a", "밥은 먹고 다니오? 한뫼 사람은 그걸 먼저 묻소.", "Have you eaten? That's what Hanmoe folk ask first."),
        ("b", "왜 그렇게 밥을 챙기시오?", "Why the fuss about food?"),
        ("a", "산에선 밥 굶으면 다음 고개를 못 넘거든.", "In the mountains, skip a meal and you won't make the next pass."),
    ]),
    "culture_hornwind": _c("hornwind", "boast", [
        ("a", "우리 무리는 하루에 세 골짜기를 넘는다.", "My herd crosses three valleys in a day."),
        ("b", "말이 그렇게 빠르오?", "Your horses are that fast?"),
        ("a", "말이 아니라 바람이 빠른 거다. 우린 바람을 탄다.", "Not the horses, the wind. We ride the wind."),
    ]),
    "culture_jargai": _c("jargai", "greeting", [
        ("a", "말은 잘 쉬었나, {b}? 사람보다 말이 먼저다.", "Is your horse well rested, {b}? The horse comes before the rider."),
        ("b", "내 안부는 안 묻소?", "Aren't you going to ask how I am?"),
        ("a", "말이 멀쩡하면 너도 멀쩡하겠지.", "If the horse is fine, you'll be fine."),
    ]),
    "culture_karamsar": _c("karamsar", "banter", [
        ("a", "어젯밤 별이 낮게 떴소. 소금값이 오를 거요.", "The stars hung low last night. Salt will go up."),
        ("b", "별이 값을 아오?", "The stars know prices?"),
        ("a", "카람사르에선 별이 장부를 쓴다오.", "In Karamsar, the stars keep the ledgers."),
    ]),
    "culture_mahadipa": _c("mahadipa", "advice", [
        ("a", "화내지 마시오. 그 화가 다음 바퀴에서 그대에게 돌아오오.", "Don't rage. That anger comes back to you on the next turn of the wheel."),
        ("b", "이번 바퀴에서 갚아 주면 안 되오?", "Can't I pay it back on this turn?"),
        ("a", "그러면 바퀴가 두 번 돌지요.", "Then the wheel turns twice."),
    ]),
    "culture_misttower": _c("misttower", "banter", [
        ("a", "탑 위에서 또 누가 노래하던데요.", "Someone was singing atop the tower again."),
        ("b", "그 탑엔 아무도 안 살잖소.", "No one lives in that tower."),
        ("a", "그러니까 등불을 하나 더 켜 두는 거예요.", "That's why we light one more lantern."),
    ]),
    "culture_moraeiri": _c("moraeiri_pack", "greeting", [
        ("a", "킁… 바람에 네 냄새가 먼저 왔다, {b}.", "Sniff... the wind brought your scent ahead of you, {b}."),
        ("b", "씻고 왔는데.", "I washed."),
        ("a", "그래서 알아본 거다. 너답지 않게 향긋해서.", "That's how I knew. You smell unusually sweet."),
    ]),
    "culture_seorihol": _c("seorihol", "oath", [
        ("a", "얼음에 그대 이름과 내 이름을 나란히 새기겠소.", "I'll carve your name beside mine in the ice."),
        ("b", "봄이 오면 녹지 않소?", "Won't it melt come spring?"),
        ("a", "서리홀의 얼음은 녹지 않소. 맹세도 그렇고.", "Frosthall ice doesn't melt. Nor do our oaths."),
    ]),
    "culture_solbaram": _c("solbaram_greatwood", "friendly", [
        ("a", "오늘 숲이 조용하네요. 나무들이 당신 이야기를 듣는 거예요.", "The forest is quiet today. The trees are listening to you."),
        ("b", "나무가 듣는다고요?", "The trees listen?"),
        ("a", "듣고, 기억하고, 백 년 뒤에 노래하지요.", "They listen, remember, and sing it a hundred years later."),
    ]),
    "culture_yeoubi": _c("yeoubi_markets", "banter", [
        ("a", "이 등불 세 개에 은 한 냥! 아니, 두 개에 한 냥!", "Three lanterns for one silver! No, two for one!"),
        ("b", "값이 왜 올라가오?", "Why did the price go up?"),
        ("a", "당신 눈이 반짝여서요. 여우는 그걸 놓치지 않지.", "Your eyes lit up. A fox never misses that."),
    ]),
})

# Two people on a way of life (the opener walks it).
def _w(way, tone, lines):
    return {"tone": tone, "lifestyles": [way], "lines": lines}


TALKS.update({
    "way_martial": _w("martial", "advice", [
        ("a", "창을 쥘 때 엄지를 이렇게 감아 보시오. 찌르는 힘이 달라지오.", "Wrap your thumb like this when you grip the spear. The thrust changes."),
        ("b", "…정말이네.", "...So it does."),
        ("a", "이 하나 배우는 데 나는 삼 년 걸렸소.", "That one took me three years to learn."),
    ]),
    "way_stewardship": _w("stewardship", "banter", [
        ("a", "{region} 창고 장부, 숫자가 안 맞소.", "The {region} storehouse ledger doesn't add up."),
        ("b", "쥐가 먹었겠지.", "Rats, probably."),
        ("a", "은을 먹는 쥐라면 잡아서 관아에 세워야겠소.", "Rats that eat silver ought to be caught and put on trial."),
    ]),
    "way_diplomacy": _w("diplomacy", "friendly", [
        ("a", "다음 연회 자리 배치 좀 도와주시오. 원수끼리 붙여 앉히면 큰일이오.", "Help me with the seating for the next feast. Sit two enemies together and it's a disaster."),
        ("b", "원수끼리 붙여 앉히면 오히려 화해하지 않소?", "Doesn't sitting enemies together make them reconcile?"),
        ("a", "술이 세 순배 돌기 전까지는 아니오.", "Not before the third round of drinks."),
    ]),
    "way_intrigue": _w("intrigue", "rivalry", [
        ("a", "어젯밤 {faction} 사신이 누구를 만났는지 아시오?", "Do you know who the {faction} envoy met last night?"),
        ("b", "그쪽은 아시오?", "Do you?"),
        ("a", "알지. 그대가 모른다는 것도 알고.", "I do. And I know you don't."),
    ]),
    "way_learning": _w("learning", "banter", [
        ("a", "옛 책에 바다 끝에 폭포가 있다고 적혀 있더군.", "An old book says there's a waterfall at the edge of the sea."),
        ("b", "누가 가 봤소?", "Has anyone been?"),
        ("a", "간 사람은 있는데 돌아온 사람이 없어서 확인이 안 되오.", "Some went. None came back, so it can't be confirmed."),
    ]),
    "way_mysticism": _w("mysticism", "advice", [
        ("a", "오늘은 동쪽으로 가지 마시오. 기운이 나쁘오.", "Don't go east today. The signs are bad."),
        ("b", "동쪽에 장이 서는데.", "The market's in the east."),
        ("a", "그럼 서쪽으로 돌아서 동쪽으로 가시오.", "Then go west and come round to the east."),
    ]),
})

# Grief and outliving a foe: the opener lost someone not long ago.
TALKS.update({
    "grief_comfort": {"tone": "friendly", "recalls": [("mourned", False, 40)], "lines": [
        ("a", "요즘 잠을 못 자오. 눈을 감으면 그 사람 얼굴이 떠올라서.", "I can't sleep these days. I close my eyes and see their face."),
        ("b", "슬픔은 서두르지 않소. 천천히 보내 주시오.", "Grief won't be hurried. Let them go slowly."),
        ("a", "...고맙소. 그 말이 위로가 되오.", "...Thank you. That helps."),
    ]},
    "grief_memories": {"tone": "friendly", "recalls": [("mourned", False, 40)], "lines": [
        ("a", "그 사람은 늘 내 술잔이 비기 전에 채워 줬소.", "They always filled my cup before it was empty."),
        ("b", "좋은 사람이었구려.", "Sounds like a good soul."),
        ("a", "좋은 사람이었지. 그래서 더 아프오.", "They were. That's why it hurts."),
    ]},
    "grief_anger": {"tone": "grudge", "recalls": [("mourned", False, 40)], "lines": [
        ("a", "하늘은 왜 좋은 사람부터 데려가는 거요!", "Why does heaven always take the good ones first!"),
        ("b", "목소리 낮추시오. 다들 보고 있소.", "Keep your voice down. People are watching."),
        ("a", "보라지. 울 자격도 없단 말이오?", "Let them. Am I not even allowed to grieve?"),
    ]},
    "grief_vow": {"tone": "oath", "recalls": [("mourned", False, 60)], "lines": [
        ("a", "그 사람 몫까지 살아 보겠소. 그게 내가 할 수 있는 전부요.", "I'll live for the both of us. It's all I can do now."),
        ("b", "그 뜻, 하늘도 들었을 거요.", "Heaven heard that, I'm sure."),
    ]},
    "foe_gone_talk": {"tone": "banter", "recalls": [("outlived_foe", False, 60)], "lines": [
        ("a", "들었소? 내 오랜 원수가 죽었다오.", "Heard? My old enemy is dead."),
        ("b", "축하해야 하나, 위로해야 하나?", "Should I congratulate you or console you?"),
        ("a", "나도 모르겠소. 술이나 한잔 합시다.", "I don't know myself. Let's just have a drink."),
    ]},
    "zz_market_coworkers": {"tone": "banter", "recalls": [("shared_market_shift", True, 45)], "lines": [
        ("a", "지난번에 그대가 자루 반대쪽을 들어 줘서 허리를 폈소. 다음 일감도 같이 맡겠소?", "My back held out last time because you took the other end of the sacks. Shall we take the next shift together?"),
        ("b", "좋소. 이번엔 무거운 자루부터 둘이 나릅시다.", "Gladly. Let's carry the heavy ones together first this time."),
    ]},
})
