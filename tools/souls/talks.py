"""Conversations people of the road have when they meet; imported by content.py.

Each talk: (id, tone, aim or None, traits list, [(speaker, ko, en), ...]). Speaker "a" opens; "b" answers.
For aim talks "a" is the person of the road and "b" the hero they come up to.
"""

T = []


def talk(tid, tone, lines, aim=None, traits=()):
    T.append((tid, tone, aim, list(traits), lines))


# ---------------------------------------------------------------- greetings
talk("greet_road", "greeting", [
    ("a", "먼 길 오셨소? 내 이름은 {a}, 반갑소.", "Come far? The name's {a}."),
    ("b", "나는 {b}. {region}에는 처음이라오.", "{b}. First time in {region}."),
])
talk("greet_inn", "greeting", [
    ("a", "이 자리 비었소? 주막이 꽉 찼구려.", "This seat free? The inn's packed."),
    ("b", "앉으시오. 길동무는 많을수록 좋지.", "Sit. The more company on the road the better."),
    ("a", "고맙소. 술 한 잔 내가 사리다.", "Thanks. The next cup's on me."),
])
talk("greet_wary", "greeting", [
    ("a", "...칼 손잡이에서 손 떼시오. 싸우자는 게 아니오.", "...Hand off the hilt. I'm not here for a fight."),
    ("b", "요즘 길이 험해서 그렇소. 실례했소.", "The roads are rough these days. No offence."),
], traits=["cautious"])
talk("greet_cheer", "greeting", [
    ("a", "하하, 오늘 날씨 한번 좋구려! 어디로 가시오?", "Ha, what a day! Where are you headed?"),
    ("b", "정한 데는 없소. 바람 부는 대로.", "Nowhere in particular. Wherever the wind goes."),
    ("a", "나랑 같구려. 반갑소!", "Same as me. Glad to meet you!"),
], traits=["charming", "wanderer"])
talk("greet_pious", "greeting", [
    ("a", "하늘의 가호가 있기를. 길손은 어디서 오셨소?", "Heaven keep you. Where do you come from, traveller?"),
    ("b", "{region} 너머에서 왔소. 축원 고맙소.", "From beyond {region}. Thank you for the blessing."),
], traits=["pious"])
talk("greet_proud", "greeting", [
    ("a", "내 이름은 들어 봤겠지? 내가 바로 {a}!", "You'll have heard my name. {a}."),
    ("b", "...글쎄, 처음 듣는데.", "...Can't say I have."),
    ("a", "흥, 곧 듣게 될 거요.", "Hmph. You will."),
], traits=["ambitious"])

# ---------------------------------------------------------------- banter
talk("banter_food", "banter", [
    ("a", "{region} 국밥은 짜기로 유명하다던데, 정말이오?", "They say the soup in {region} is famously salty. True?"),
    ("b", "짜다마다. 대신 술이 술술 넘어가지.", "Salty as the sea. Makes the wine go down easy, though."),
])
talk("banter_weather", "banter", [
    ("a", "비가 사흘째요. 신발이 다 젖었소.", "Third day of rain. My boots are soaked through."),
    ("b", "산 너머는 눈이 온다더구먼. 여기가 낫소.", "Snowing over the mountains, they say. This is better."),
])
talk("banter_horse", "banter", [
    ("a", "그 말, 다리가 참 곧구려. 얼마 줬소?", "That horse has fine straight legs. What did you pay?"),
    ("b", "노름판에서 땄소. 그래서 정이 안 가오.", "Won it at dice. That's why I can't love it."),
    ("a", "하하, 그럼 나한테 파시오.", "Ha, then sell it to me."),
])
talk("banter_gossip", "banter", [
    ("a", "들었소? 도성의 누구누구가 또 귀양 갔다더군.", "Heard? Someone at the capital got exiled again."),
    ("b", "조정 일은 알수록 머리만 아프오.", "The more you know of court business, the worse your head."),
])
talk("banter_dice", "banter", [
    ("a", "한 판 어떻소? 은전 세 닢.", "A round? Three silver."),
    ("b", "지난번에 털렸소. 이번엔 안 속소.", "Got fleeced last time. Not falling for it again."),
    ("a", "아니 사람을 뭘로 보고!", "What do you take me for!"),
], traits=["greedy"])
talk("banter_song", "banter", [
    ("a", "이 고장 노래 아시오? 한 소절만 불러 주시오.", "Know any songs of these parts? Give us a verse."),
    ("b", "목소리가 영 아니올시다만... 흠흠.", "My voice is nothing to speak of... ahem."),
], traits=["charming"])
talk("banter_book", "banter", [
    ("a", "그 책 무엇이오? 길에서도 책을 읽으시는구려.", "What's that book? You read even on the road."),
    ("b", "옛 병법서요. 한 장 넘기는 데 사흘 걸리오.", "An old book of war. Three days to a page."),
], traits=["scholarly"])
talk("banter_road", "banter", [
    ("a", "이 길로 쭉 가면 어디가 나오오?", "Where does this road come out if you follow it?"),
    ("b", "고개 셋 넘으면 큰 장이 서는 고을이오.", "Three passes on, a town with a big market."),
    ("a", "고개 셋이라... 다리야 버텨 다오.", "Three passes... legs, hold out for me."),
])
talk("banter_star", "banter", [
    ("a", "어젯밤 별똥별 봤소? 하늘이 갈라지는 줄 알았소.", "See that falling star last night? Thought the sky had split."),
    ("b", "별조각이 또 떨어졌나 보오. 사람들이 몰려가겠구려.", "Another shard come down, maybe. People will be flocking."),
])

# ---------------------------------------------------------------- friendship
talk("friend_cup", "friendly", [
    ("a", "자네를 만나니 객지 같지가 않네.", "Meeting you, it doesn't feel like a strange land."),
    ("b", "나도 그렇네. 한 잔 더 하세.", "Same here. Another cup."),
])
talk("friend_debt", "friendly", [
    ("a", "지난번 {region}에서 자네가 도와준 거, 잊지 않았네.", "I haven't forgotten how you helped me in {region}."),
    ("b", "무슨 소리. 친구 사이에 빚이 어디 있나.", "Nonsense. There are no debts between friends."),
])
talk("friend_worry", "friendly", [
    ("a", "얼굴이 어둡네. 무슨 일 있나?", "You look grim. Something wrong?"),
    ("b", "...길이 막막해서 그러네.", "...Just can't see the road ahead."),
    ("a", "내가 있잖나. 같이 생각해 보세.", "You've got me. We'll think it through together."),
], traits=["kind"])
talk("friend_memory", "friendly", [
    ("a", "처음 만났을 때 기억나나? 서로 도둑인 줄 알았지.", "Remember when we first met? We each took the other for a thief."),
    ("b", "하하, 자네 칼 뽑는 꼴이 아주 가관이었지.", "Ha, the way you drew your sword was a sight."),
])
talk("friend_share", "friendly", [
    ("a", "돈이 떨어졌다며? 이거 받게.", "Out of silver, you said? Take this."),
    ("b", "이러지 말게... 꼭 갚겠네.", "You shouldn't... I'll pay it back, I swear."),
])
talk("friend_future", "friendly", [
    ("a", "언젠가 우리 둘이 이름 떨칠 날이 올 걸세.", "One day the two of us will make our names."),
    ("b", "그날 오면 제일 먼저 자네한테 술 사지.", "When it comes, the first drink's on me."),
], traits=["ambitious", "brave"])
talk("friend_quiet", "friendly", [
    ("a", "...", "..."),
    ("b", "말 안 해도 아네. 그냥 같이 앉아 있세.", "No need to talk. Let's just sit."),
], traits=["cautious", "stubborn"])

# ---------------------------------------------------------------- rivalry
talk("rival_needle", "rivalry", [
    ("a", "아직도 그 칼 들고 다니나? 장식인 줄 알았네.", "Still carrying that sword? I thought it was for show."),
    ("b", "시험해 보고 싶으면 언제든지.", "Try it whenever you like."),
])
talk("rival_fame", "rivalry", [
    ("a", "요즘 자네 이름이 좀 들리더군. 운이 좋았지.", "Your name's been going round. Lucky, weren't you."),
    ("b", "운도 실력이라네.", "Luck is a skill too."),
], traits=["ambitious"])
talk("rival_silver", "rivalry", [
    ("a", "그 일감, 내가 먼저 봤소.", "I saw that job first."),
    ("b", "먼저 본 사람이 아니라 먼저 잡은 사람 것이오.", "It goes to who takes it, not who sees it."),
], traits=["greedy"])
talk("rival_cold", "rivalry", [
    ("a", "...또 만났군.", "...You again."),
    ("b", "세상 참 좁소.", "Small world."),
])
talk("rival_mock", "rivalry", [
    ("a", "{region} 싸움에서 도망쳤다며?", "I hear you ran at {region}."),
    ("b", "물러선 거요. 살아야 또 싸우지.", "Fell back. You have to live to fight again."),
    ("a", "말은 잘하는구먼.", "Nice words."),
], traits=["cruel"])

# ---------------------------------------------------------------- grudge
talk("grudge_threat", "grudge", [
    ("a", "네 얼굴 다시 보면 가만두지 않겠다고 했지.", "I said what I'd do if I saw your face again."),
    ("b", "해 보시든가.", "Go on, then."),
])
talk("grudge_old", "grudge", [
    ("a", "그날 일을 잊은 줄 아나?", "Think I've forgotten that day?"),
    ("b", "잊으라고 한 적 없소.", "I never asked you to."),
], traits=["stubborn"])
talk("grudge_spit", "grudge", [
    ("a", "같은 주막에서 숨 쉬는 것도 역겹군.", "Breathing the same inn's air turns my stomach."),
    ("b", "그럼 나가시오. 문은 저쪽이오.", "Then leave. The door's that way."),
], traits=["cruel"])
talk("grudge_cold", "grudge", [
    ("a", "길이 넓으니 서로 비켜 갑시다.", "The road is wide. Let's keep out of each other's way."),
    ("b", "...그게 서로 살 길이오.", "...That's how we both live."),
], traits=["cautious", "kind"])

# ---------------------------------------------------------------- romance
talk("love_meet", "romance", [
    ("a", "또 뵙는구려. 우연이 세 번이면 인연이라던데.", "We meet again. Three chances make a fate, they say."),
    ("b", "...이번이 몇 번째인지 세고 계셨소?", "...You've been counting?"),
])
talk("love_flower", "romance", [
    ("a", "길가에 핀 꽃인데... 그대 생각이 나서.", "Just a flower by the road... it made me think of you."),
    ("b", "참, 별걸 다. ...고맙소.", "Honestly, of all things. ...Thank you."),
], traits=["charming", "kind"])
talk("love_shy", "romance", [
    ("a", "그, 그러니까... 내일도 여기 계시오?", "So, um... will you be here tomorrow?"),
    ("b", "있을 거요. 그대가 온다면.", "I will, if you're coming."),
], traits=["cautious"])
talk("love_bold", "romance", [
    ("a", "길 위의 삶, 혼자보다 둘이 낫지 않겠소?", "A life on the road. Isn't two better than one?"),
    ("b", "...그 말, 농담 아니지요?", "...You're not joking?"),
    ("a", "하늘에 맹세하리다.", "I swear it by heaven."),
], traits=["brave", "ambitious"])
talk("love_stars", "romance", [
    ("a", "저 별 아래 함께 걸으면 어디든 고향 같구려.", "Walking under those stars with you, anywhere feels like home."),
    ("b", "그럼 우리 고향을 하나 만듭시다.", "Then let's make a home of our own."),
])
talk("love_song", "romance", [
    ("a", "그대를 위해 노래를 하나 지었소.", "I made a song for you."),
    ("b", "...부르지 마시오. 부끄럽소.", "...Don't sing it. I'll die of shame."),
    ("a", "그럼 귓속말로.", "Then I'll whisper it."),
], traits=["charming"])

# ---------------------------------------------------------------- advice
talk("advice_patience", "advice", [
    ("a", "젊을 때는 칼이 빠르지만, 오래 사는 건 참는 자일세.", "The young have the quicker blade, but the patient live longer."),
    ("b", "명심하겠습니다.", "I'll keep it in mind."),
])
talk("advice_lord", "advice", [
    ("a", "주군을 고를 때는 깃발보다 사람을 보게.", "When you choose a lord, look at the man, not the banner."),
    ("b", "사람을 어떻게 알아봅니까?", "How do you tell?"),
    ("a", "패했을 때 어떻게 하는지 보면 알지.", "Watch what they do when they lose."),
])
talk("advice_silver", "advice", [
    ("a", "은전은 쌓는 게 아니라 흐르게 하는 걸세.", "Silver isn't for piling up. It's for keeping in motion."),
    ("b", "흐르다 다 새면요?", "And if it all flows away?"),
    ("a", "그것도 배움이지. 허허.", "That's a lesson too. Heh."),
])
talk("advice_war", "advice", [
    ("a", "싸움은 들판에서 이기는 게 아니라 길에서 이기는 걸세. 양식, 길, 날씨.", "Wars are won on the roads, not the field. Food, roads, weather."),
    ("b", "병법서에서 읽은 것 같습니다.", "I think I read that in a book of war."),
    ("a", "내가 쓴 거라네.", "I wrote it."),
], traits=["scholarly"])
talk("advice_home", "advice", [
    ("a", "떠돌이도 언젠가는 돌아갈 곳이 있어야 하네.", "Even a wanderer needs somewhere to go back to someday."),
    ("b", "저는 돌아갈 곳이 없습니다.", "I have nowhere."),
    ("a", "그럼 만들게. 그게 사는 걸세.", "Then make one. That's what living is."),
], traits=["kind", "pious"])

# ---------------------------------------------------------------- boasts
talk("boast_battle", "boast", [
    ("a", "{region} 싸움 알지? 내가 맨 앞에 섰었네.", "You know the fight at {region}? I was in the front rank."),
    ("b", "그 얘기 벌써 세 번째요.", "That's the third time you've told me."),
])
talk("boast_strength", "boast", [
    ("a", "내가 저 바위를 들어 올린 적이 있다네.", "I lifted that boulder once."),
    ("b", "...저 바위요? 정말?", "...That one? Really?"),
    ("a", "...조금 더 작은 바위였던가.", "...A slightly smaller one, maybe."),
])
talk("boast_name", "boast", [
    ("a", "십 년 뒤면 천하가 내 이름을 노래할 걸세.", "In ten years the whole world will sing my name."),
    ("b", "노래가 좋으면 좋겠구려.", "Hope it's a good tune."),
], traits=["ambitious"])
talk("boast_bandits", "boast", [
    ("a", "도적 열 놈을 혼자 쫓아냈지. 아니, 스무 놈이었나.", "Chased off ten bandits alone. No, twenty, was it."),
    ("b", "다음엔 백 놈이 되겠구려.", "It'll be a hundred next time."),
], traits=["brave"])

# ---------------------------------------------------------------- challenges
talk("duel_call", "challenge", [
    ("a", "칼을 뽑아라. 오늘 끝을 보자.", "Draw. We finish this today."),
    ("b", "원한다면.", "If you want it."),
])
talk("duel_honour", "challenge", [
    ("a", "내 이름을 걸고 정당하게 겨루자.", "On my name, let's settle this fairly."),
    ("b", "좋다. 증인은 이 주막 사람들이다.", "Good. The whole inn will witness it."),
], traits=["brave", "pious"])
talk("duel_cruel", "challenge", [
    ("a", "살려 달라고 빌게 해 주마.", "I'll have you begging for your life."),
    ("b", "말이 많구나.", "You talk too much."),
], traits=["cruel"])
talk("duel_vengeance", "challenge", [
    ("a", "드디어 찾았다. 그날의 빚을 갚으러 왔다.", "Found you at last. I've come to collect on that day."),
    ("b", "...끝까지 쫓아왔구나.", "...You followed me all this way."),
])

# ---------------------------------------------------------------- oaths
talk("oath_heaven", "oath", [
    ("a", "한날한시에 태어나진 못했어도 한날한시에 죽기를 원하오.", "Not born on the same day, we ask to die on the same day."),
    ("b", "하늘과 땅이 증인이오. 오늘부터 형제요.", "Heaven and earth bear witness. From today we are kin."),
])
talk("oath_blood", "oath", [
    ("a", "이 술에 피 한 방울. 이제 자네 원수는 내 원수일세.", "A drop of blood in this cup. Your foes are mine now."),
    ("b", "자네 기쁨은 내 기쁨이고.", "And your joys are mine."),
])
talk("oath_quiet", "oath", [
    ("a", "거창한 말은 못 하겠네. 그냥... 끝까지 함께하세.", "I'm no good at grand words. Just... to the end, together."),
    ("b", "그거면 충분하네.", "That's enough."),
], traits=["cautious", "stubborn"])

# ---------------------------------------------------------------- aims told to a hero
AIM_TALKS = {
    "service": [
        [("a", "이름난 군주를 찾아가는 길이오. 뜻을 펼칠 곳이 필요하오.", "I'm on my way to a lord of renown. I need somewhere to put my gifts to use."),
         ("b", "어느 나라로 가시오?", "Which court?"),
         ("a", "소문을 들어 보니 그쪽 도성이 좋겠더이다.", "From what I hear, that seat is the one.")],
        [("a", "떠돌이 생활도 지쳤소. 섬길 주군을 찾고 있소.", "I'm tired of drifting. I'm looking for a lord to serve."),
         ("b", "좋은 주군을 만나길 바라오.", "I hope you find a good one.")],
    ],
    "fortune": [
        [("a", "돈 되는 일감 있으면 알려 주시오. 빈털터리요.", "Tell me if you hear of paying work. I'm broke."),
         ("b", "조정 일감판을 보시오. 심부름거리가 붙어 있더이다.", "Look at the court's board. There are errands posted.")],
        [("a", "큰 장이 서는 고을로 가는 중이오. 한밑천 잡아야지.", "Heading to a big market town. Time to make a stake."),
         ("b", "길 조심하시오. 장삿길엔 도적이 꼬이니.", "Mind the road. Bandits love a trader.")],
    ],
    "glory": [
        [("a", "무예 대회가 열린다는 소문 들었소? 거기서 이름을 떨칠 참이오.", "Heard there's a tournament? I mean to make my name there."),
         ("b", "실력을 보고 싶구려.", "I'd like to see you fight.")],
        [("a", "도적 떼가 들끓는 곳이 있다더군. 내 칼이 근질거리오.", "There's outlaw country nearby. My sword's itching."),
         ("b", "혼자서는 위험하오.", "Alone, that's dangerous."),
         ("a", "그래서 이름이 나는 거요.", "That's how a name is made.")],
    ],
    "pilgrimage": [
        [("a", "먼 성지에 순례를 가는 길이오. 죽기 전에 한 번은 봐야지.", "On pilgrimage to a far holy place. I want to see it once before I die."),
         ("b", "가호가 있기를.", "May heaven go with you.")],
        [("a", "별조각이 떨어진 땅이 있다더이다. 제 눈으로 보고 싶소.", "They say there's ground where a star shard fell. I want to see it with my own eyes."),
         ("b", "나도 언젠가 가 보고 싶소.", "I'd like to go one day too.")],
    ],
    "vengeance": [
        [("a", "원수를 쫓고 있소. 어디서 봤다는 소문 들으면 알려 주시오.", "I'm hunting a foe. Tell me if you hear where they were seen."),
         ("b", "복수는 끝이 없다던데.", "They say vengeance never ends."),
         ("a", "끝은 내가 정하오.", "I'll decide where it ends.")],
    ],
    "love": [
        [("a", "길 위에서 마음 맞는 사람 하나 만나는 게 꿈이오.", "My dream is to meet someone on the road who sees things my way."),
         ("b", "꼭 만나길 바라오.", "I hope you do.")],
        [("a", "혹시... 이 근처에서 혼자 다니는 좋은 사람 못 봤소? 하하.", "Seen any... good-hearted soul travelling alone hereabouts? Ha."),
         ("b", "중매쟁이가 아니라서.", "I'm no matchmaker.")],
    ],
    "homecoming": [
        [("a", "고향으로 돌아가는 길이오. 너무 오래 떠나 있었소.", "Going home. I've been away too long."),
         ("b", "고향 사람들이 반기겠구려.", "Your people will be glad.")],
        [("a", "나이가 드니 고향 흙냄새가 그리워지오.", "Getting old, I miss the smell of the soil back home."),
         ("b", "가는 길 평안하시오.", "Safe journey.")],
    ],
    "learning": [
        [("a", "지혜로운 군주의 조정에 큰 스승이 있다더이다. 배우러 가오.", "There's a great teacher at a wise lord's court. I'm going to learn."),
         ("b", "배움에는 끝이 없지요.", "There's no end to learning.")],
        [("a", "병법을 제대로 익히고 싶소. 이름난 장수 밑에서.", "I want to learn war properly, under a famed general."),
         ("b", "좋은 스승을 만나길.", "May you find a good teacher.")],
    ],
    "wander": [
        [("a", "산 너머엔 뭐가 있을까 늘 궁금했소. 그래서 가 보는 중이오.", "Always wondered what's over the mountains. So I'm going to see."),
         ("b", "나도 그런 마음으로 길에 나섰소.", "That's what brought me to the road too.")],
        [("a", "바다 건너 다른 대륙까지 가 볼 생각이오.", "I'm thinking of crossing the sea to another continent."),
         ("b", "배삯이 만만치 않을 텐데.", "Passage won't come cheap."),
         ("a", "노를 젓고라도 가야지.", "I'll row if I have to.")],
    ],
}
for kind, variants in AIM_TALKS.items():
    for i, lines in enumerate(variants):
        talk(f"aim_{kind}_{i + 1}", "aim", lines, aim=kind)
