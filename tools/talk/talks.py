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
