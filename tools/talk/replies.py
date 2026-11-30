"""The lines of the replies, by case. Korean first, then English that should read as if written in English.

GENERIC: (interaction[+interaction...], outcome, relation band) -> lines, said by anyone.
VOICED: voice -> (interaction, outcome) -> lines in that voice's register (preferred when the speaker has the voice).
SITUATIONS: key -> (interaction or "", outcome, circumstances, band, lines): the world and the moment speaking.
TEMPERED: key -> (interaction or "", outcome, facet bounds, lines): the speaker's temperament speaking.
"""

GENERIC = {
    # ------------------------------------------------------------------ chat
    ("chat", "success", "hostile"): [
        ("…말은 섞어 주지. 오늘만이다.", "...Fine, I'll talk. Today only."),
        ("네가 싫은 건 여전한데, 이야기는 재미있군.", "I still can't stand you. The talk was good, though."),
        ("이상하군. 너와 웃게 될 줄은 몰랐다.", "Strange. I never thought I'd laugh with you."),
    ],
    ("chat", "success", "cold"): [
        ("그래, 그런 일도 있었지.", "Aye, that did happen."),
        ("생각보다 말이 통하는군.", "You're easier to talk to than I thought."),
        ("다음에 또 보면 인사나 합시다.", "Next time we cross paths, let's at least nod."),
        ("시간 가는 줄 몰랐네.", "I lost track of the time."),
    ],
    ("chat", "success", "warm"): [
        ("하하, 그 이야기는 몇 번을 들어도 웃기네.", "Ha, that story never gets old."),
        ("자네랑 있으면 하루가 짧아.", "The day runs short when you're around."),
        ("또 와. 할 이야기가 산더미야.", "Come back soon. I've a mountain of things to tell you."),
        ("요즘 {region} 돌아가는 꼴 하며, 말도 마.", "And the way things are going in {region} lately, don't get me started."),
    ],
    ("chat", "success", "close"): [
        ("너 아니면 누구한테 이런 말을 하겠어.", "Who else could I say this to, if not you?"),
        ("우리 처음 만났을 때 기억나? 그때 넌 참…", "Remember when we first met? You were such a..."),
        ("오늘 같은 날이 오래 갔으면 좋겠다.", "I wish days like this would last."),
        ("네 얼굴 보니 살 것 같다.", "Seeing your face, I can breathe again."),
    ],
    ("chat", "failure", "hostile"): [
        ("할 말 없으면 꺼져.", "If you've nothing to say, get lost."),
        ("너하고 나눌 이야기는 없다.", "There's nothing between us worth saying."),
        ("등 뒤를 조심해라. 그게 내 대답이다.", "Watch your back. That's my answer."),
    ],
    ("chat", "failure", "cold"): [
        ("…그렇군요.", "...I see."),
        ("바빠서요. 다음에.", "I'm busy. Some other time."),
        ("음. 날씨가 그렇네.", "Hm. Weather, isn't it."),
        ("무슨 말을 하려는 건지 모르겠군.", "I've no idea what you're driving at."),
    ],
    ("chat", "failure", "warm"): [
        ("미안, 오늘은 머리가 딴 데 가 있어.", "Sorry, my head's somewhere else today."),
        ("우리 오늘 영 박자가 안 맞네.", "We're just not in step today, are we."),
        ("다음에 술 한잔하면서 다시 이야기하자.", "Let's try again over a drink sometime."),
    ],
    ("chat", "failure", "close"): [
        ("너한테까지 짜증 내서 미안해. 그냥… 힘든 날이야.", "Sorry for snapping at you of all people. It's just... a hard day."),
        ("오늘은 그냥 옆에 있어 줘. 말은 안 해도 돼.", "Just sit with me today. No need to talk."),
    ],
    # ------------------------------------------------------------------ share a drink
    ("share_drink", "any", "hostile"): [
        ("공짜 술은 마시지. 그렇다고 친구가 되는 건 아니다.", "I'll drink your free wine. That doesn't make us friends."),
        ("독은 안 탔겠지? …농이다. 반쯤은.", "You didn't poison it? ...A joke. Half of one."),
    ],
    ("share_drink", "any", "cold"): [
        ("한 잔만이오.", "Just the one."),
        ("술맛은 괜찮군.", "Decent wine."),
        ("이런 걸로 내 마음을 살 수 있을 거라 생각했소?", "Did you think a jug would buy you my good will?"),
        ("…한 잔 더.", "...One more."),
    ],
    ("share_drink", "any", "warm"): [
        ("캬, 이 맛이지! 한 잔 더 받아.", "Ahh, that's the stuff! Here, have another."),
        ("이런 밤엔 술이 달다니까.", "Wine always tastes sweeter on a night like this."),
        ("자, 우리 앞날에!", "To the road ahead!"),
        ("{region} 술은 역시 순해.", "They brew it gentle in {region}."),
    ],
    ("share_drink", "any", "close"): [
        ("너랑 마시는 술이 제일 맛있어.", "Nothing tastes better than wine with you."),
        ("취했나 봐. 너 같은 친구가 있어서 다행이란 말이 막 나와.", "I must be drunk. I keep wanting to say how glad I am to have you."),
        ("오늘은 내가 업고 갈게. 마셔.", "I'll carry you home tonight. Drink up."),
    ],
    # ------------------------------------------------------------------ gifts
    ("gift_small", "any", "hostile"): [
        ("이걸로 뭘 바라는 거지?", "And what do you want for this?"),
        ("받긴 받겠다. 잊진 않겠지만.", "I'll take it. I won't forget, mind."),
    ],
    ("gift_small", "any", "cold"): [
        ("이런 걸 왜… 고맙소.", "Why would you... thank you."),
        ("뜻밖이군. 마음은 받겠소.", "Unexpected. I'll take it in the spirit it's given."),
        ("빚진 셈 치겠소.", "Consider me in your debt."),
    ],
    ("gift_small", "any", "warm"): [
        ("아이, 뭘 이런 걸 다.", "Oh, you didn't have to."),
        ("마침 필요했는데! 어떻게 알았어?", "I needed exactly this! How did you know?"),
        ("다음엔 내가 한턱낼게.", "Next round's on me."),
    ],
    ("gift_small", "any", "close"): [
        ("너는 늘 이렇게 챙겨 주더라.", "You always look after me like this."),
        ("돈보다 네 마음이 더 고마워.", "It's the thought I'm grateful for, more than the silver."),
    ],
    ("gift_large", "any", "hostile"): [
        ("…이만한 걸 받고도 미워하긴 어렵군.", "...Hard to hate someone who gives this much."),
        ("무슨 속셈이냐. 그래도 돈은 돈이지.", "What's your game? Still, silver is silver."),
    ],
    ("gift_large", "any", "cold"): [
        ("이, 이렇게 많이? 받아도 되는 겁니까?", "S-so much? Are you sure I can take this?"),
        ("그대를 다시 봐야겠군.", "I may have to think again about you."),
        ("이 은혜는 잊지 않겠소.", "I won't forget this kindness."),
    ],
    ("gift_large", "any", "warm"): [
        ("이건 너무 과해! …고마워, 정말로.", "This is far too much! ...Thank you. Truly."),
        ("이걸로 식구들 겨울은 나겠어.", "This will see my family through the winter."),
        ("언젠가 꼭 갚을게. 약속해.", "I'll pay you back one day. I promise."),
    ],
    ("gift_large", "any", "close"): [
        ("넌 정말… 말이 안 나온다.", "You really... I don't know what to say."),
        ("너 같은 사람을 만난 게 내 평생 복이야.", "Meeting you is the luckiest thing that's ever happened to me."),
    ],
    # ------------------------------------------------------------------ flattery
    ("flatter", "success", "any"): [
        ("허허, 그렇게까지야.", "Oh, hardly as much as all that."),
        ("보는 눈이 있군!", "You've a good eye!"),
        ("누가 그렇게 말해 준 건 처음이오.", "No one's ever said that to me before."),
        ("그 말, 오래 기억하겠소.", "I'll remember you said that."),
    ],
    ("flatter", "failure", "any"): [
        ("입에 꿀을 발랐군. 원하는 게 뭐요?", "Honey on your tongue. What is it you want?"),
        ("칭찬이 너무 헤프면 값이 없는 법이오.", "Praise handed out that freely isn't worth much."),
        ("나를 바보로 아는가?", "Do you take me for a fool?"),
        ("그런 말은 장터 약장수한테나 하시오.", "Save that for the medicine pedlars at the market."),
    ],
    # ------------------------------------------------------------------ insults
    ("insult", "any", "hostile"): [
        ("말 다 했냐? 칼을 뽑기 전에 꺼져라.", "Done talking? Get out before I draw."),
        ("그 입, 언젠가 내가 꿰매 주마.", "One day I'll sew that mouth shut."),
        ("기다려라. 오늘 일은 갚는다.", "Mark me. I'll repay today."),
    ],
    ("insult", "any", "cold"): [
        ("…지금 뭐라고 했소?", "...What did you just say?"),
        ("말을 가려서 하시오.", "Choose your words more carefully."),
        ("그대가 어떤 사람인지 이제 알겠군.", "Now I know what sort you are."),
    ],
    ("insult", "any", "warm"): [
        ("너한테 그런 말을 들을 줄은 몰랐다.", "I never thought I'd hear that from you."),
        ("농담이지? …농담이라고 해.", "You're joking? ...Tell me you're joking."),
        ("그래, 그렇게 생각했구나.", "So that's what you really think."),
    ],
    ("insult", "any", "close"): [
        ("…너까지 이러는구나.", "...Even you, then."),
        ("오늘 무슨 일 있었어? 이건 너답지 않아.", "Did something happen today? This isn't like you."),
    ],
    # ------------------------------------------------------------------ intimidation
    ("intimidate", "success", "any"): [
        ("가, 가져가! 목숨만은…", "T-take it! Just spare me..."),
        ("이 원한, 잊지 않겠소.", "I won't forget this."),
        ("…세상 참 더럽군.", "...What a filthy world."),
    ],
    ("intimidate", "failure", "any"): [
        ("주먹이 그것뿐이냐?", "Is that all your fists have got?"),
        ("다음엔 상대를 보고 덤벼라.", "Next time, look before you pick a fight."),
        ("이 동네에서 나를 건드리다니, 겁도 없군.", "Laying hands on me in this town? You've no sense at all."),
    ],
    # ------------------------------------------------------------------ advice, rumours, loans, teaching
    ("ask_advice", "any", "cold"): [
        ("내가 말해도 듣지 않겠지만… 서두르지 마시오.", "You won't listen, but... don't rush."),
        ("남의 말보다 그대 발밑을 보시오.", "Look at the ground under your own feet, not at other men's words."),
    ],
    ("ask_advice", "any", "warm"): [
        ("길이 둘이면 사람이 더 많이 다닌 쪽을 피해 봐.", "When the road forks, try the one fewer people take."),
        ("은은 모으고, 사람은 더 모아.", "Gather silver, but gather people more."),
        ("싸움은 피할 수 있으면 피해. 이긴 싸움도 상처는 남아.", "Avoid the fight if you can. Even the ones you win leave scars."),
        ("하룻밤 자고 다시 생각해. 대개는 그게 맞아.", "Sleep on it and think again. That's usually right."),
    ],
    ("ask_advice", "any", "close"): [
        ("네가 원하는 게 뭔지 먼저 알아. 그다음은 쉬워.", "Know what you truly want first. The rest comes easy."),
        ("너무 많은 걸 혼자 지지 마. 내가 있잖아.", "Don't carry everything alone. I'm here."),
        ("넌 생각보다 강해. 그걸 잊지 마.", "You're stronger than you think. Don't forget that."),
    ],
    ("ask_rumors", "any", "any"): [
        ("{region} 쪽 길에 산적이 다시 나온답디다.", "They say the bandits are back on the roads around {region}."),
        ("관아에서 세금을 또 올린다는 소문이 있소.", "Word is the magistrate is raising taxes again."),
        ("{court} 군주가 요즘 잠을 못 이룬다지.", "They say the ruler of {court} can't sleep these days."),
        ("어젯밤 산 너머에서 불빛이 보였다는 사람이 있소.", "Someone swears they saw lights beyond the ridge last night."),
        ("장터 소금값이 오르면 전쟁이 난다던데… 요즘 올랐소.", "They say salt goes up before a war... and it's gone up."),
        ("우물가 아낙들 말로는 그 집 며느리가 도망을 갔대요.", "The women at the well say that family's daughter-in-law ran off."),
        ("북쪽에서 온 상인들 낯빛이 어둡더군.", "The merchants up from the north looked grim."),
        ("옛 절터에 뭔가 묻혀 있다는 이야기, 들어 봤소?", "Heard the tale of something buried at the old temple site?"),
    ],
    ("ask_loan", "success", "any"): [
        ("갚을 수 있을 때 갚아.", "Pay me back when you can."),
        ("돈 문제로 사이 틀어지는 건 싫으니, 잊지만 마.", "I'd hate for silver to come between us, so just don't forget."),
        ("이자는 술 한 잔이면 돼.", "The interest is one drink."),
    ],
    ("ask_loan", "failure", "any"): [
        ("나도 빈털터리라오.", "I'm as broke as you are."),
        ("미안하오. 지난번에 빌려준 돈도 아직이라.", "Sorry. I'm still waiting on the last loan I gave someone."),
        ("돈 빌려주고 친구 잃는 게 세상 이치라.", "Lend a friend money and you lose both, as they say."),
    ],
    ("ask_teaching", "success", "any"): [
        ("손목에 힘을 빼. 그래, 그렇게.", "Loosen your wrist. Yes, like that."),
        ("내 스승이 내게 해 준 말을 그대로 해 주지.", "I'll tell you exactly what my teacher told me."),
        ("오늘 배운 건 사흘 안에 몸에 익혀야 해.", "What you learned today has to be in your bones in three days."),
    ],
    ("ask_teaching", "failure", "any"): [
        ("아직은 이르다.", "It's too soon."),
        ("가르침은 그냥 주는 게 아니야. 먼저 보여 줘.", "Teaching isn't handed out. Show me something first."),
    ],
    # ------------------------------------------------------------------ romance
    ("court_romance", "success", "any"): [
        ("…나도 같은 마음이었어.", "...I felt the same."),
        ("그런 말을 그렇게 쉽게 하면… 반칙이야.", "Saying it that easily... that's not fair."),
        ("오늘 밤 달이 유난히 밝네.", "The moon's so bright tonight."),
        ("기다렸어. 네가 먼저 말해 주길.", "I was waiting. For you to say it first."),
    ],
    ("court_romance", "failure", "any"): [
        ("미안해. 그런 마음은 아니야.", "I'm sorry. I don't feel that way."),
        ("우린 지금 이대로가 좋지 않을까?", "Aren't we better just as we are?"),
        ("…갑자기 그러면 어떡해.", "...You can't just spring that on me."),
        ("마음은 고마워. 그런데 내 마음엔 다른 사람이 있어.", "Thank you. But there's someone else in my heart."),
    ],
    # ------------------------------------------------------------------ reconciliation
    ("reconcile", "success", "any"): [
        ("나도 잘한 건 없지. 털어 버리자.", "I wasn't blameless either. Let's shake it off."),
        ("그 말 한마디 듣자고 오래 기다렸다.", "I've waited a long time to hear that."),
        ("좋아. 다시 시작하지.", "All right. We start again."),
    ],
    ("reconcile", "failure", "any"): [
        ("말로 덮을 수 있는 일이 아니다.", "Words can't cover what you did."),
        ("사과는 받겠다. 용서는 아직이다.", "I accept the apology. Forgiveness is another matter."),
        ("시간이 더 필요하다.", "I need more time."),
    ],
    # ------------------------------------------------------------------ fights
    ("spar+duel", "any", "any"): [
        ("좋아, 덤벼라!", "Good. Come on, then!"),
        ("칼끝에 사정은 없다.", "There's no mercy on the edge of a blade."),
        ("한 수 배우겠소.", "Teach me something, then."),
    ],
    ("spar", "success", "any"): [
        ("하, 졌다! 그 발놀림 어디서 배웠냐?", "Ha, you've got me! Where'd you learn that footwork?"),
        ("다음엔 안 진다.", "Next time I won't lose."),
        ("땀 흘리니 개운하군.", "Feels good to sweat."),
    ],
    ("spar", "failure", "any"): [
        ("어깨가 열렸어. 그걸 고쳐.", "Your shoulder opened up. Fix that."),
        ("나쁘지 않아. 석 달만 더 굴러.", "Not bad. Give it three more months of bruises."),
        ("괜찮냐? 손이 좀 매웠지.", "You all right? I hit a bit hard."),
    ],
    ("duel", "success", "any"): [
        ("…졌소. 그대의 이름을 기억하겠소.", "...I yield. I'll remember your name."),
        ("명예롭게 졌으니 부끄럽지 않다.", "I lost with honour. There's no shame in it."),
    ],
    ("duel", "failure", "any"): [
        ("일어나라. 오늘은 목숨까지는 안 받는다.", "Get up. I won't take your life today."),
        ("다음엔 이름값을 하고 와라.", "Next time, come living up to your name."),
    ],
    ("death_duel", "failure", "any"): [
        ("하늘이 내 편이었다.", "Heaven was on my side."),
    ],
    # ------------------------------------------------------------------ the rest
    ("gamble_with", "success", "any"): [
        ("오늘 운이 네 편이구나.", "Luck's riding with you tonight."),
        ("한 판 더! 이대로는 못 끝내.", "Another hand! I can't stop here."),
        ("손이 빠른 건지 운이 좋은 건지.", "Quick hands, or just lucky?"),
    ],
    ("gamble_with", "failure", "any"): [
        ("하하, 잘 먹겠습니다!", "Ha! Thanks for the silver!"),
        ("패를 너무 오래 쥐고 있더군.", "You held your cards too long."),
        ("다음에 또 털리러 와.", "Come back and lose some more."),
    ],
    ("pick_pocket", "failure", "any"): [
        ("이 도둑놈이! 순라꾼! 순라꾼!", "Thief! Watch! Watch!"),
        ("손모가지를 부러뜨리기 전에 놔라.", "Let go before I break that wrist."),
        ("내 주머니에 손을 대? 간이 배 밖에 나왔구나.", "Your hand in my purse? You've got some nerve."),
    ],
    ("play_music", "success", "any"): [
        ("고향 생각이 나는군.", "It makes me think of home."),
        ("한 곡만 더… 부탁이오.", "Just one more... please."),
        ("손끝에서 바람 소리가 나는구려.", "There's wind in your fingertips."),
    ],
    ("play_music", "failure", "any"): [
        ("…연습을 좀 더 하시오.", "...Practise a bit more."),
        ("줄이 끊어진 게 차라리 다행이오.", "Honestly, the snapped string was a mercy."),
    ],
    ("preach_to", "success", "any"): [
        ("오랜만에 마음이 고요하군.", "My heart is quiet for the first time in a while."),
        ("그 말씀, 오늘 밤 되새겨 보겠습니다.", "I'll turn those words over tonight."),
    ],
    ("preach_to", "failure", "any"): [
        ("하늘이 그렇게 착하면 세상이 이 꼴이겠소?", "If heaven were that kind, would the world look like this?"),
        ("나는 내 손으로 산다.", "I live by my own hands."),
        ("설교는 됐소.", "Spare me the sermon."),
    ],
    ("treat", "any", "any"): [
        ("한결 가볍군. 고맙소.", "That's much lighter. Thank you."),
        ("약값은 어떻게 갚아야 하나.", "How do I repay you for the medicine?"),
        ("의원보다 낫구려.", "You're better than the physician."),
        ("쓰다… 그래도 낫겠지.", "Bitter... but I suppose it'll work."),
    ],
    ("fortune", "success", "any"): [
        ("정말이오? 큰 복이 온다고?", "Truly? Great fortune's coming?"),
        ("믿지는 않지만… 기분은 좋군.", "I don't believe it, but... it's nice to hear."),
    ],
    ("fortune", "failure", "any"): [
        ("재수 없는 소리 마시오.", "Don't say such ill-starred things."),
        ("내 운명은 내가 정하오.", "I decide my own fate."),
    ],
}

# Voice registers. Keys are the voice names of content/core/voices.
VOICED = {
    "rough_banmal": {
        ("chat", "success"): [
            ("야, 너 생각보다 괜찮은 놈이네.", "Huh. You're not half bad, you know that?"),
            ("하하! 그 녀석 표정 봤어야 했는데, 젠장.", "Ha! Damn, you should've seen his face."),
            ("말 좀 통하네. 술이나 한잔하러 가자.", "You talk sense. Let's go get a drink."),
        ],
        ("chat", "failure"): [
            ("뭔 소리야. 할 일 없으면 가.", "What're you on about? Go on, beat it."),
            ("귀찮게 하지 마라, 이놈아.", "Don't pester me, you lump."),
        ],
        ("share_drink", "any"): [
            ("캬! 이 맛에 산다. 더 따라 봐!", "Hah! This is what I live for. Pour another!"),
            ("술 사는 놈치고 나쁜 놈 없지.", "Never met a bad man who buys the round."),
        ],
        ("gift_small+gift_large", "any"): [
            ("오, 뭐야 이거? 웬일이냐?", "Oh? What's this? What's got into you?"),
            ("고맙다. …뭐, 쳐다보지 마. 고맙다고.", "Thanks. ...Don't stare. I said thanks."),
        ],
        ("insult", "any"): [
            ("뭐? 너 지금 뭐라 그랬냐? 다시 말해 봐.", "What? What'd you just say? Say it again."),
            ("이 자식이 죽고 싶어 환장했나.", "You itching to die or what?"),
        ],
        ("flatter", "any"): [
            ("뭘 원하는데. 돌려 말하지 말고.", "What d'you want? Spit it out."),
            ("하, 그래 내가 좀 잘났지.", "Ha, well, I am pretty great."),
        ],
        ("ask_advice", "any"): [
            ("고민은 무슨. 일단 부딪쳐 봐.", "Quit fretting. Just go at it."),
            ("아픈 건 아픈 거고, 밥은 먹어야지.", "Hurts or not, you still gotta eat."),
        ],
        ("court_romance", "success"): [
            ("…야, 너 그런 말 진심이냐? 나, 나도.", "...You mean that? Me— me too, damn it."),
        ],
        ("court_romance", "failure"): [
            ("미쳤냐? 술 깨고 다시 와.", "You out of your mind? Sober up and try again."),
        ],
    },
    "polite_haeyo": {
        ("chat", "success"): [
            ("말씀 나누니까 정말 즐거워요.", "I really enjoyed talking with you."),
            ("어머, 그런 일이 있었어요? 더 들려주세요.", "Oh, did that really happen? Tell me more."),
            ("오늘 만나서 다행이에요.", "I'm glad we met today."),
        ],
        ("chat", "failure"): [
            ("죄송해요, 제가 지금 좀 정신이 없어서요.", "I'm sorry, I'm a little scattered right now."),
            ("아, 네… 그렇군요.", "Ah, yes... I see."),
        ],
        ("share_drink", "any"): [
            ("한 잔만 받을게요. 고마워요.", "I'll take just one. Thank you."),
            ("이런 자리는 오랜만이네요.", "It's been a long time since I sat like this."),
        ],
        ("gift_small+gift_large", "any"): [
            ("어머, 이걸 저한테요? 정말 감사해요.", "Oh, this is for me? Thank you so much."),
            ("마음 써 주셔서 고마워요. 잘 쓸게요.", "Thank you for thinking of me. I'll put it to good use."),
        ],
        ("insult", "any"): [
            ("…그런 말씀은 좀 서운하네요.", "...That hurts a little, you know."),
            ("제가 뭘 잘못했나요?", "Have I done something wrong?"),
        ],
        ("ask_advice", "any"): [
            ("너무 서두르지 마세요. 다 때가 있어요.", "Don't rush. Everything has its time."),
            ("저라면 일단 사람부터 믿어 볼 것 같아요.", "If it were me, I'd start by trusting people."),
        ],
        ("court_romance", "success"): [
            ("저도… 사실 오래전부터요.", "Me too... for a long time, actually."),
        ],
        ("court_romance", "failure"): [
            ("고마워요. 그런데 저는… 죄송해요.", "Thank you. But I... I'm sorry."),
        ],
    },
    "noble_hao": {
        ("chat", "success"): [
            ("그대와의 담소, 실로 유쾌하였소.", "A most agreeable conversation, I must say."),
            ("과연, 견문이 넓구려.", "You are well travelled, I see."),
            ("다음에는 내 집에서 차를 대접하겠소.", "Next time you shall take tea at my house."),
        ],
        ("chat", "failure"): [
            ("흠. 그 이야기는 이쯤 해 두는 것이 좋겠소.", "Hm. I believe we may leave that subject there."),
            ("내 시간을 그리 가볍게 여기지 마시오.", "Do not treat my time so lightly."),
        ],
        ("share_drink", "any"): [
            ("술은 사람을 드러내는 법. 그대는 맑구려.", "Wine shows a person as they are. You are clear water."),
            ("좋은 술이오. 사양하지 않겠소.", "A fine vintage. I shan't refuse it."),
        ],
        ("gift_small+gift_large", "any"): [
            ("귀한 마음을 받았소. 예로써 갚으리다.", "I accept your kindness, and shall answer it in kind."),
            ("이러지 않아도 되었거늘… 고맙소.", "You needn't have... but you have my thanks."),
        ],
        ("insult", "any"): [
            ("말이 지나치구려. 가문의 이름을 걸고 묻겠소, 진심이오?", "You go too far. On my house's name I ask: do you mean it?"),
            ("천한 말은 입을 더럽힐 뿐이오.", "Base words only soil the mouth that speaks them."),
        ],
        ("flatter", "any"): [
            ("과찬이오. 허나 싫지는 않구려.", "You flatter me. I can't say I mind."),
        ],
        ("ask_advice", "any"): [
            ("근본을 잊지 마시오. 사람은 근본에서 무너지오.", "Never forget your roots. People fall from the root up."),
            ("이름은 하루에 쌓이지 않으나 하루에 무너지오.", "A name is not built in a day, but it can fall in one."),
        ],
        ("court_romance", "success"): [
            ("…그대의 마음, 내 가슴에 새기겠소.", "...I shall keep your heart as I keep my own."),
        ],
        ("court_romance", "failure"): [
            ("그대의 뜻은 고마우나, 받을 수 없소.", "I am grateful for the sentiment, but I cannot accept it."),
        ],
    },
    "elder_hage": {
        ("chat", "success"): [
            ("허허, 자네 말을 들으니 젊을 적 생각이 나네.", "Heh heh, listening to you takes me back to my young days."),
            ("내가 자네 나이 때는 말일세…", "When I was your age, you know..."),
            ("요즘 젊은이 같지 않구먼. 마음에 드네.", "You're not like the young ones these days. I like you."),
        ],
        ("chat", "failure"): [
            ("허, 늙은이는 이만 쉬어야겠네.", "Well, this old man had best go and rest."),
            ("자네는 아직 귀가 덜 열렸구먼.", "Your ears haven't quite opened yet, young one."),
        ],
        ("share_drink", "any"): [
            ("한 잔은 약이요, 두 잔은 벗이요, 석 잔은 화근이라네.", "One cup is medicine, two are a friend, three are trouble."),
            ("어허, 늙은이 술을 다 챙기고. 고맙네.", "Well now, looking after an old man's cup. Thank you."),
        ],
        ("gift_small+gift_large", "any"): [
            ("이 늙은이한테 뭘 이런 걸 다. 손주 엿이나 사 줘야겠네.", "For an old man like me? I'll buy my grandchildren some taffy."),
        ],
        ("insult", "any"): [
            ("허허, 자네 부모가 들으면 울겠네.", "Heh. Your parents would weep to hear you."),
            ("나이 먹은 사람한테 그 무슨 말버릇인가.", "Is that any way to speak to your elders?"),
        ],
        ("ask_advice", "any"): [
            ("급할수록 돌아가게. 늙은이 말 틀린 적 없네.", "The more you hurry, the longer the way round. Old men are seldom wrong."),
            ("사람은 세 번 보고 믿게. 한 번은 웃을 때, 한 번은 화날 때, 한 번은 취했을 때.", "Look at a person three times before you trust them: laughing, angry, and drunk."),
            ("밥 잘 먹고 잠 잘 자게. 나머지는 그다음 일이야.", "Eat well and sleep well. Everything else comes after."),
        ],
        ("ask_teaching", "success"): [
            ("잘 보게. 이건 내 스승의 스승께서 남기신 거라네.", "Watch closely. This came down from my teacher's teacher."),
        ],
    },
    "terse_soldier": {
        ("chat", "success"): [
            ("좋은 이야기였소.", "Good talk."),
            ("다음 싸움에서 보세.", "See you at the next fight."),
            ("믿을 만하군.", "You'll do."),
        ],
        ("chat", "failure"): [
            ("용건만.", "Get to the point."),
            ("할 말 끝났으면 가 보시오.", "If you're done, move along."),
        ],
        ("share_drink", "any"): [
            ("한 잔. 그 이상은 안 하오. 내일 행군이라.", "One. No more. We march tomorrow."),
            ("고맙소.", "Thanks."),
        ],
        ("gift_small+gift_large", "any"): [
            ("필요한 데 쓰겠소.", "It'll go where it's needed."),
        ],
        ("insult", "any"): [
            ("물러서시오. 경고는 한 번이오.", "Step back. I warn you once."),
        ],
        ("ask_advice", "any"): [
            ("높은 곳을 잡으시오. 물은 등 뒤에 두지 말고.", "Take the high ground. Never fight with water at your back."),
            ("잘 먹고, 장비 닦고, 잠은 틈날 때.", "Eat, clean your kit, sleep when you can."),
        ],
        ("spar+duel", "any"): [
            ("자세 잡으시오.", "On guard."),
        ],
    },
    "shy_stammer": {
        ("chat", "success"): [
            ("저, 저기… 오늘 이야기, 재, 재미있었어요.", "I-I, um... I liked talking today."),
            ("이렇게 말을 많이 한 건 처음이에요…", "I've never talked this much before..."),
        ],
        ("chat", "failure"): [
            ("아, 저, 그게… 죄, 죄송해요.", "Ah, I, um... s-sorry."),
            ("…….", "......"),
        ],
        ("share_drink", "any"): [
            ("저, 술은 잘 못 하는데… 한 모금만요.", "I-I'm not much of a drinker... just a sip."),
        ],
        ("gift_small+gift_large", "any"): [
            ("저, 저한테요? 이, 이걸… 고, 고맙습니다!", "F-for me? This... th-thank you!"),
        ],
        ("insult", "any"): [
            ("…….(고개를 푹 숙인다)", "......(they hang their head)"),
            ("왜, 왜 그런 말을…", "W-why would you say that..."),
        ],
        ("flatter", "any"): [
            ("제, 제가요? 아니에요…", "M-me? No, I'm not..."),
        ],
        ("court_romance", "success"): [
            ("저, 저도… 저도요.", "I— me too. Me too."),
        ],
        ("court_romance", "failure"): [
            ("저, 저는 그런… 죄송해요!", "I-I don't... I'm sorry!"),
        ],
    },
    "boastful_loud": {
        ("chat", "success"): [
            ("하하하! 이 몸 이야기 좀 들어 보게. 산적 열 놈을 혼자서 말이야!", "Ha ha! Listen to this: ten bandits, and me all alone!"),
            ("내 이름 정도는 알고 있겠지? 하하!", "You've heard my name, surely? Ha!"),
            ("자네도 제법이군. 이 몸 다음으로!", "You're not bad yourself. Second only to me!"),
        ],
        ("chat", "failure"): [
            ("흥, 내 이야기를 들을 그릇이 아니군.", "Hmph. You're not big enough to take in my stories."),
        ],
        ("share_drink", "any"): [
            ("술독째 가져와라! 오늘은 내가 다 마셔 주지!", "Bring the whole jar! I'll drink it dry tonight!"),
            ("이 정도로는 취하지도 않아! 하하하!", "This won't even get me tipsy! Ha ha!"),
        ],
        ("gift_small+gift_large", "any"): [
            ("영웅을 알아보는군! 받아 두지!", "You know a hero when you see one! I'll take it!"),
        ],
        ("insult", "any"): [
            ("뭐라? 이 몸이 누군 줄 알고! 칼을 들어라!", "What?! Do you know who I am? Pick up your sword!"),
        ],
        ("flatter", "any"): [
            ("하하하! 그래, 그래! 더 말해 보게!", "Ha ha ha! Yes, yes! Go on!"),
        ],
        ("spar+duel", "any"): [
            ("세 합이면 끝이다! 각오해라!", "Three passes and it's over! Brace yourself!"),
        ],
        ("ask_advice", "any"): [
            ("나처럼 하면 돼! 크게 외치고 먼저 달려들어!", "Just do what I do! Shout loud and charge first!"),
        ],
    },
    "cold_sneer": {
        ("chat", "success"): [
            ("흥. 생각보다 머리가 비진 않았군.", "Hm. Not as empty-headed as I'd assumed."),
            ("나쁘지 않은 시간 낭비였다.", "As wastes of time go, not the worst."),
        ],
        ("chat", "failure"): [
            ("그래서? 그 이야기를 내가 왜 들어야 하지?", "And? Why should I care?"),
            ("하품이 나는군.", "I'm yawning."),
        ],
        ("share_drink", "any"): [
            ("싸구려 술이군. …마시긴 하지.", "Cheap wine. ...I'll drink it anyway."),
        ],
        ("gift_small+gift_large", "any"): [
            ("뭘 바라고 주는 거지? 세상에 공짜는 없다.", "What do you want for it? Nothing is free."),
            ("받아 두지. 고맙다고는 안 했다.", "I'll keep it. I didn't say thank you."),
        ],
        ("insult", "any"): [
            ("그게 다인가? 실망이군.", "Is that all? How disappointing."),
            ("개가 짖는다고 달이 흔들리나.", "The moon doesn't tremble when a dog barks."),
        ],
        ("flatter", "any"): [
            ("아첨은 더 잘하는 놈들한테 많이 들어 봤다.", "I've heard better flattery from better liars."),
        ],
        ("ask_advice", "any"): [
            ("남을 믿지 마라. 그게 내 조언이다. 나도 포함해서.", "Trust no one. That's my advice. Myself included."),
        ],
        ("court_romance", "failure"): [
            ("…농담이지? 웃기지도 않는군.", "...You're joking? Not even funny."),
        ],
    },
    "merchant_chatter": {
        ("chat", "success"): [
            ("아이고 손님, 말씀 한번 시원하게 하시네! 요즘 비단값이 말이죠…", "Oh, friend, you speak my language! Now, silk prices lately..."),
            ("세상 돌아가는 걸 아시는 분이네. 이런 분이랑 장사를 해야 하는데!", "You know how the world turns. You're the sort I should be doing business with!"),
            ("다음에 오시면 싸게 해 드릴게요. 진짜로!", "Come back and I'll give you a good price. Honestly!"),
        ],
        ("chat", "failure"): [
            ("아이고, 그런 이야기로는 쌀 한 됫박도 안 나와요.", "Oh dear, that kind of talk won't buy a cup of rice."),
            ("바쁘다, 바빠! 손님 오셨네, 이따 봬요!", "Busy, busy! A customer, see you later!"),
        ],
        ("share_drink", "any"): [
            ("술 한 잔에 거래 하나! 농담이에요, 반만.", "One drink, one deal! Joking. Half joking."),
            ("이 술 어디서 사셨어요? 나라면 반값에 구해 드리는데.", "Where'd you buy this? I could've got it for half."),
        ],
        ("gift_small+gift_large", "any"): [
            ("아이고, 장사꾼한테 은을 주시면 이자가 붙어 돌아갑니다!", "Ah, give silver to a merchant and it comes back with interest!"),
            ("이 은혜는 장부에 적어 둘게요. 꼭 갚습니다.", "I'm writing this in my ledger. I'll repay it, mark me."),
        ],
        ("insult", "any"): [
            ("아이고, 손님 잃는 소리. 장사 망하겠네.", "Ouch. That's the sound of a customer walking away."),
        ],
        ("ask_rumors", "any"): [
            ("{region} 쌀값이 오른다니 지금 사 두세요. 제가 말했다고는 하지 말고요.", "Rice is going up in {region}. Buy now. Don't say I told you."),
            ("북쪽 길이 막혔다더라고요. 소금 장수들이 죄다 발이 묶였대요.", "The north road's closed, they say. The salt traders are all stuck."),
        ],
        ("ask_advice", "any"): [
            ("싸게 사서 비싸게 파세요. 그게 다예요, 손님.", "Buy cheap, sell dear. That's the whole secret, friend."),
            ("사람이 재산이에요. 아는 얼굴 하나가 은 백 냥이에요.", "People are wealth. One friendly face is worth a hundred silver."),
        ],
    },
    "pious_preacher": {
        ("chat", "success"): [
            ("오늘의 만남도 하늘의 뜻이겠지요.", "Today's meeting, too, must be heaven's will."),
            ("그대의 말에서 맑은 기운이 느껴지는군요.", "I feel a clear spirit in your words."),
        ],
        ("chat", "failure"): [
            ("마음이 어지러우면 말도 어지럽지요. 기도해 보시오.", "A troubled heart makes troubled words. Try praying."),
        ],
        ("share_drink", "any"): [
            ("술은 마음을 흐린다 하였으나… 오늘은 한 잔만.", "They say wine clouds the heart... but just one, today."),
            ("저는 차로 대신하겠습니다. 마음만은 함께요.", "I'll take tea instead. My heart is in the cup with yours."),
        ],
        ("gift_small+gift_large", "any"): [
            ("이 은은 굶는 이들에게 나누겠습니다. 복 받으실 겁니다.", "I'll share this with those who go hungry. Blessings on you."),
        ],
        ("insult", "any"): [
            ("그대의 업이 그대를 무겁게 하는군요. 용서하겠습니다.", "Your deeds weigh on you. I forgive you."),
        ],
        ("ask_advice", "any"): [
            ("남에게 베푼 것은 언젠가 돌아옵니다. 해친 것도요.", "What you give returns one day. So does what you take."),
            ("두려움은 마음의 그림자입니다. 등불을 드세요.", "Fear is the heart's shadow. Lift a lamp."),
        ],
        ("preach_to", "success"): [
            ("같은 길을 걷는 이를 만나니 기쁩니다.", "What joy, to meet someone on the same path."),
        ],
    },
    "poet_lyrical": {
        ("chat", "success"): [
            ("그대와의 이야기는 봄비 같구려. 젖는 줄도 모르고 젖었소.", "Talking with you is like spring rain: soaked before I knew it."),
            ("달이 기울도록 이야기하고 싶은 밤이오.", "A night for talking until the moon goes down."),
        ],
        ("chat", "failure"): [
            ("말은 바람과 같아, 오늘은 닿지 않는구려.", "Words are like the wind; today they don't reach."),
        ],
        ("share_drink", "any"): [
            ("잔에 달이 떴소. 마시면 달도 내 것이겠지.", "There's a moon in my cup. Drink, and it's mine."),
            ("술 한 잔에 시 한 수. 들어 보시겠소?", "A verse for every cup. Will you hear one?"),
        ],
        ("gift_small+gift_large", "any"): [
            ("이 은빛이 강물 같구려. 고맙소, 벗이여.", "This silver shines like a river. Thank you, friend."),
        ],
        ("insult", "any"): [
            ("가시 돋친 말도 꽃의 일부라 하더이다. 오늘은 아프구려.", "They say thorns are part of the flower. Today they sting."),
        ],
        ("court_romance", "success"): [
            ("그대 말 한마디에 겨울이 녹는구려.", "One word from you and winter melts."),
        ],
        ("court_romance", "failure"): [
            ("지는 꽃도 아름다운 법이지요. 오늘의 이 마음처럼.", "Falling petals are lovely too. Like this heart, today."),
        ],
        ("play_music", "success"): [
            ("그 가락에 내 시를 얹고 싶구려.", "I'd like to set my verses to that melody."),
        ],
    },
    "northern_dialect": {
        ("chat", "success"): [
            ("야, 동무 말 참 잘하누만. 재미있었슴메.", "Ha, you've a way with words. That was good talk, aye."),
            ("우리 고장에선 이런 말 하는 사람 귀하오다.", "Not many folk talk like that where I'm from."),
        ],
        ("chat", "failure"): [
            ("일 없슴다. 가 보오.", "Never mind. On your way."),
        ],
        ("share_drink", "any"): [
            ("이 술 독하오다. 북쪽 술보다는 덜하지만.", "Strong stuff. Not as strong as ours up north, mind."),
            ("고맙슴다. 한 잔 받으오.", "Thank you kindly. Here, take one from me."),
        ],
        ("gift_small+gift_large", "any"): [
            ("이걸 내게? 일 없는데… 고맙슴다.", "For me? There was no need... thank you kindly."),
        ],
        ("insult", "any"): [
            ("말 다 했슴메? 주먹으로 대답하겠소.", "Finished, have you? My fists'll answer."),
        ],
        ("ask_advice", "any"): [
            ("겨울 준비는 여름에 하는 거요. 그게 다요.", "You get ready for winter in summer. That's all there is."),
        ],
    },
    "southern_dialect": {
        ("chat", "success"): [
            ("아이고, 말 참 맛깔나게 하네예. 또 오이소.", "Oh, you do tell it well. Come back soon, y'hear."),
            ("그라믄 그렇지! 내 말이 그 말 아입니꺼.", "That's what I'm saying! Isn't that just it?"),
        ],
        ("chat", "failure"): [
            ("머라카노. 내는 모르겠다.", "What're you on about? Beats me."),
        ],
        ("share_drink", "any"): [
            ("자, 한잔 받으이소! 오늘 마 끝까지 가 봅시데이.", "Here, have one! Let's see this night through to the end."),
            ("캬, 술이 달다 달아.", "Ooh, that's sweet stuff."),
        ],
        ("gift_small+gift_large", "any"): [
            ("아이고 마, 이런 거 안 줘도 되는데예. 고맙심더.", "Oh, go on, there was no need. Thank you kindly."),
        ],
        ("insult", "any"): [
            ("니 지금 내한테 시비 거나?", "You picking a fight with me?"),
        ],
        ("ask_advice", "any"): [
            ("사람 사는 거 다 똑같심더. 밥 묵고 힘내이소.", "Life's the same for everyone. Eat something and keep your chin up."),
        ],
    },
}

# The world and the moment: weight 3, so a fitting circumstance tends to win over a generic line.
SITUATIONS = {
    "war_chat": ("chat", "any", ["at_war"], "any", [
        ("전쟁 통에 이렇게 웃는 것도 사치지.", "Laughing like this in wartime feels like a luxury."),
        ("아들놈이 징집됐소. 무사해야 할 텐데.", "My boy was taken for the levy. I pray he's safe."),
        ("{court} 군대가 지나간 마을은 닭 한 마리 안 남았다더군.", "They say not a hen was left in the villages {court}'s army passed through."),
        ("싸움이 언제 끝날지, 하늘만 알겠지.", "Only heaven knows when the fighting will end."),
    ]),
    "peace_chat": ("chat", "success", ["at_peace"], "any", [
        ("요즘처럼만 조용하면 살 만하지.", "If it stays quiet like this, life's good."),
        ("전쟁 없는 해가 몇 해째더라. 고마운 일이야.", "How many years without war now? Something to be grateful for."),
    ]),
    "spring_chat": ("chat", "any", ["spring"], "any", [
        ("모내기 철이라 손이 열 개라도 모자라.", "It's planting season. Ten hands wouldn't be enough."),
        ("꽃 피는 거 봤소? 저 언덕에 진달래가 한창이오.", "Seen the blossoms? The azaleas are out on that hill."),
        ("봄바람이 부니 괜히 어디론가 떠나고 싶네.", "Spring wind always makes me want to wander off somewhere."),
    ]),
    "summer_chat": ("chat", "any", ["summer"], "any", [
        ("덥다, 더워. 냇가에 발 담그고 싶구먼.", "Hot, so hot. I want my feet in the stream."),
        ("장마가 길면 올해 농사 걱정이오.", "If the rains drag on, I fear for the harvest."),
        ("모기 때문에 밤에 잠을 못 자겠어.", "The mosquitoes won't let me sleep."),
    ]),
    "autumn_chat": ("chat", "any", ["autumn"], "any", [
        ("올 가을은 볏단이 묵직하오. 풍년이야.", "The sheaves are heavy this autumn. A good year."),
        ("단풍 구경은 다녀왔소?", "Been out to see the autumn leaves?"),
        ("추수 끝나면 세금 걷으러 오겠지. 에휴.", "Once the harvest's in, the tax men will come. Sigh."),
    ]),
    "winter_chat": ("chat", "any", ["winter"], "any", [
        ("이 추위에 어디를 그리 다니오? 손 좀 녹이고 가시오.", "Where are you off to in this cold? Warm your hands first."),
        ("장작이 벌써 바닥나 간다오.", "The firewood's already running low."),
        ("눈 덮인 길은 산적보다 무섭지.", "A snowed-in road is worse than bandits."),
    ]),
    "winter_drink": ("share_drink", "any", ["winter"], "any", [
        ("이런 날엔 뜨끈한 술이 최고지.", "Nothing beats warm wine on a day like this."),
    ]),
    "stressed_chat": ("chat", "any", ["stressed"], "any", [
        ("미안하오. 요즘 잠을 통 못 자서.", "Sorry. I've hardly slept lately."),
        ("머리가 터질 것 같소. 말이 귀에 안 들어오는군.", "My head's splitting. I can't take anything in."),
        ("다 내려놓고 어디 멀리 가 버리고 싶다.", "I want to drop everything and go somewhere far away."),
    ]),
    "stressed_drink": ("share_drink", "any", ["stressed"], "any", [
        ("이거라도 마셔야 버티지.", "I need this just to keep going."),
        ("한 잔 더… 아니, 병째 주시오.", "Another... no, give me the bottle."),
    ]),
    "calm_chat": ("chat", "success", ["calm"], "any", [
        ("요즘 마음이 편하오. 이런 날도 있구먼.", "My heart's at ease lately. Who'd have thought."),
    ]),
    "rich_hero": ("chat+share_drink", "any", ["hero_rich"], "any", [
        ("주머니가 두둑해 보이시오. 조심하시오, 눈들이 많소.", "Your purse looks heavy. Careful, there are eyes about."),
        ("돈 냄새가 나는구려. 한 수 가르쳐 주시오.", "I smell silver on you. Teach me your trick."),
    ]),
    "poor_hero": ("chat", "any", ["hero_poor"], "any", [
        ("행색이 말이 아니구려. 밥은 먹었소?", "You look rough. Have you eaten?"),
        ("빈 주머니로 길을 나서는 건 용기요, 무모함이오?", "Setting out with an empty purse: courage or folly?"),
    ]),
    "poor_hero_gift": ("gift_small", "any", ["hero_poor"], "any", [
        ("당신도 빠듯할 텐데… 이걸 받아도 되나.", "You can hardly spare it... should I really take this?"),
    ]),
    "famous_hero": ("chat+flatter+share_drink", "any", ["hero_famous"], "warm", [
        ("{hero}! 당신 이야기는 장터 아이들도 다 안다오.", "{hero}! Even the market children know your tales."),
        ("그 유명한 분과 술을 다 마셔 보는군.", "Fancy sharing a cup with someone so famous."),
        ("이름값을 하시는구려.", "You live up to your name."),
    ]),
    "famous_cold": ("chat", "any", ["hero_famous"], "cold", [
        ("유명하다고 다 좋은 사람은 아니더군.", "Famous doesn't always mean good, I've found."),
        ("소문만큼 대단한지는 두고 보겠소.", "We'll see if you're as great as they say."),
    ]),
    "unknown_hero": ("chat", "any", ["hero_unknown"], "any", [
        ("처음 보는 얼굴이구려. 어디서 왔소?", "Haven't seen you before. Where are you from?"),
        ("이름이 뭐라 했지? 기억해 두리다.", "What was your name again? I'll remember it."),
    ]),
    "foreign": ("chat", "any", ["foreign"], "any", [
        ("말씨를 들으니 먼 데서 왔구려.", "By your speech, you've come a long way."),
        ("그쪽 고장에선 이럴 때 어떻게 하오?", "What do they do in your country at a time like this?"),
        ("우리 풍속이 낯설지는 않소?", "Do our ways seem strange to you?"),
    ]),
    "foreign_cold": ("chat", "failure", ["foreign"], "cold", [
        ("이방인은 이방인끼리 놀아라.", "Outsiders should stick with outsiders."),
        ("여기 사람이 아니면 말을 아끼시오.", "If you're not from here, mind your tongue."),
    ]),
    "same_culture": ("chat", "success", ["same_culture"], "warm", [
        ("고향 사람을 만나니 반갑구먼.", "Good to meet someone from home."),
        ("우리 쪽 사람은 역시 말이 통해.", "Our own folk always understand each other."),
    ]),
    "elder": ("chat+ask_advice", "any", ["elder"], "any", [
        ("이 나이가 되면 하루하루가 덤이라네.", "At my age, every day is a gift."),
        ("허리가 쑤시는 걸 보니 비가 오려나 보네.", "My back's aching. Rain's coming."),
        ("내 친구들은 다 먼저 갔네. 자네는 오래 살게.", "My friends have all gone ahead. Live long, you."),
    ]),
    "young": ("chat", "any", ["young"], "any", [
        ("나도 언젠간 이름을 떨칠 거예요. 두고 보세요!", "One day my name will ring out too. Just you watch!"),
        ("어른들은 맨날 기다리래요. 언제까지요?", "The grown-ups always say wait. Until when?"),
    ]),
    "spouse_chat": ("chat+share_drink", "any", ["spouse"], "any", [
        ("오늘은 일찍 들어와요. 국 끓여 놓을게.", "Come home early today. I'll have soup on."),
        ("당신 얼굴 보니 하루 피로가 풀리네.", "Seeing your face, the day's weariness melts away."),
        ("애들이 당신만 찾아요.", "The children keep asking for you."),
        ("무리하지 마요. 당신 없으면 우린 어떡하라고.", "Don't push yourself. What would we do without you?"),
    ]),
    "spouse_gift": ("gift_small+gift_large", "any", ["spouse"], "any", [
        ("이런 거 안 사 와도 돼요. 당신만 무사하면.", "You don't need to bring me things. Just come home safe."),
    ]),
    "kin_chat": ("chat", "any", ["kin"], "any", [
        ("피는 못 속인다더니, 너 웃는 게 아버님 똑같다.", "Blood will out. You laugh just like Father."),
        ("집안 어른들이 너 걱정 많이 하신다.", "The elders of the family worry about you a lot."),
        ("우리 집안 이름에 먹칠만 하지 마라.", "Just don't shame our family's name."),
    ]),
    "ruler_chat": ("chat", "any", ["ruler"], "any", [
        ("나라를 짊어진다는 건 잠을 내주는 일이오.", "Carrying a realm means giving up your sleep."),
        ("왕좌에선 친구가 귀하오. 자주 오시오.", "Friends are rare on a throne. Come often."),
        ("{court}의 일이 산더미요. 짧게 하시오.", "{court}'s business is piled high. Be brief."),
    ]),
    "ruler_flatter": ("flatter", "failure", ["ruler"], "any", [
        ("궁에서 매일 듣는 소리요. 새로운 걸 가져오시오.", "I hear that at court every day. Bring me something new."),
    ]),
    "general_chat": ("chat", "any", ["general"], "any", [
        ("병사들이 지쳤소. 보급이 늦어서.", "The men are worn out. The supplies came late."),
        ("다음 싸움은 {region} 근처일 거요. 지형이 고약해.", "The next fight will be near {region}. Nasty ground."),
        ("장수는 칼보다 입이 무거워야 하오.", "A general's tongue must be heavier than his sword."),
    ]),
    "wounded": ("chat+treat", "any", ["wounded"], "any", [
        ("상처가 욱신거리는군. 오래 서 있기 힘드오.", "The wound throbs. I can't stand long."),
        ("이번엔 정말 죽는 줄 알았소.", "I really thought I was done for this time."),
    ]),
    "hostile_war": ("chat+insult", "any", ["at_war"], "hostile", [
        ("전장에서 만나면 사정 두지 않겠다.", "If we meet on the field, expect no mercy."),
    ]),
}

# Temperament: weight 2. Facet bounds as in content/core/facets (-100..100).
TEMPERED = {
    "brave_chat": ("chat", "any", [{"facet": "courage", "min": 50}], [
        ("겁쟁이들 이야기는 지겹소. 칼 맞대 볼 일은 없소?", "I'm sick of cowards' talk. Any blades need crossing?"),
        ("두려움? 그건 아침밥 먹듯 삼키는 거요.", "Fear? You swallow it like breakfast."),
    ]),
    "timid_chat": ("chat", "any", [{"facet": "courage", "max": -50}], [
        ("요즘 밤길이 무서워서 해 지면 안 나가요.", "The roads frighten me at night. I don't go out after dark."),
        ("싸움 이야기는 하지 말아 주시오. 듣기만 해도 떨리오.", "Please, no war stories. I shake just hearing them."),
    ]),
    "kind_gift": ("gift_small+gift_large", "any", [{"facet": "compassion", "min": 50}], [
        ("이건 저 아래 굶는 집에 나눠 줘도 되겠소?", "Would you mind if I shared this with the hungry family down the lane?"),
    ]),
    "cruel_insult": ("insult", "any", [{"facet": "compassion", "max": -50}], [
        ("재미있군. 네 혀를 잘라 걸어 두면 더 재미있겠지.", "Amusing. It'd be more amusing with your tongue on a nail."),
    ]),
    "ambitious_chat": ("chat+ask_advice", "any", [{"facet": "ambition", "min": 50}], [
        ("이 고을은 내게 작소. 언젠간 {court}의 궁에 설 거요.", "This town's too small for me. One day I'll stand in {court}'s palace."),
        ("기회는 한 번 오오. 그걸 잡느냐 마느냐지.", "Opportunity comes once. You grab it or you don't."),
    ]),
    "content_chat": ("chat", "success", [{"facet": "ambition", "max": -50}], [
        ("나는 이대로가 좋소. 밭 조금, 술 조금, 벗 조금.", "I'm happy as I am. A little field, a little wine, a few friends."),
    ]),
    "honest_flatter": ("flatter", "any", [{"facet": "honor", "min": 50}], [
        ("칭찬보다 바른말이 더 고맙소.", "I'd rather have honest words than praise."),
    ]),
    "sly_chat": ("chat+ask_rumors", "any", [{"facet": "honor", "max": -50}], [
        ("세상은 속이는 놈과 속는 놈뿐이오. 어느 쪽이오?", "The world has two kinds: the cheats and the cheated. Which are you?"),
        ("좋은 이야기 하나 해 주지. 공짜는 아니고.", "I've a juicy tale for you. Not for free, though."),
    ]),
    "curious_chat": ("chat+ask_rumors", "any", [{"facet": "curiosity", "min": 50}], [
        ("바다 건너엔 뭐가 있을까? 늘 궁금하오.", "What lies across the sea? I always wonder."),
        ("어디까지 가 봤소? 지도에 없는 데도?", "How far have you been? Anywhere not on the maps?"),
    ]),
    "hothead_insult": ("insult+chat", "failure", [{"facet": "temperance", "max": -50}], [
        ("한 번만 더 그래 봐라!", "Try that one more time!"),
        ("확 그냥…! 참는다, 참아.", "I swear I'll...! Breathe. Breathe."),
    ]),
    "patient_insult": ("insult", "any", [{"facet": "temperance", "min": 50}], [
        ("화낼 가치도 없는 말이군.", "Not worth getting angry over."),
    ]),
    "loner_chat": ("chat+share_drink", "any", [{"facet": "sociability", "max": -50}], [
        ("나는 혼자가 편하오. 오늘은 이쯤 합시다.", "I'm better on my own. Let's leave it there for today."),
    ]),
    "social_drink": ("share_drink+chat", "success", [{"facet": "sociability", "min": 50}], [
        ("사람 많은 데가 좋아! 다 같이 마십시다!", "The more the merrier! Everyone, drink!"),
    ]),
    "pious_chat": ("chat", "any", [{"facet": "piety", "min": 50}], [
        ("오늘 아침에도 사당에 들렀소. 마음이 맑아지지.", "I stopped at the shrine again this morning. Clears the heart."),
    ]),
    "godless_preach": ("preach_to", "failure", [{"facet": "piety", "max": -40}], [
        ("하늘? 하늘은 비나 내리지.", "Heaven? Heaven makes rain, that's all."),
    ]),
}

# Memories: key -> (interaction or "", outcome, [(memory kind, about the hero?, days)], band, lines). Weight 4: a fresh
# memory is the first thing on a person's mind. Lines may name {them} (who the memory is about) and {where}.
REMEMBERED = {
    "won_battle": ("chat+share_drink", "any", [("beat_in_battle", False, 40)], "any", [
        ("{where}에서 이긴 이야기 들었소? 내가 거기 있었지.", "Heard about the win at {where}? I was there."),
        ("{them}의 군대가 등을 보이며 도망치던 모습, 평생 못 잊을 거요.", "I'll never forget {them}'s army turning tail."),
        ("이긴 싸움 뒤의 술은 왜 이리 단지.", "Why is wine so sweet after a victory?"),
    ]),
    "lost_battle": ("chat+share_drink", "any", [("beaten_in_battle", False, 40)], "any", [
        ("{where}에서 진 뒤로 잠이 안 오오.", "I haven't slept since we lost at {where}."),
        ("{them}에게 졌소. 다음엔 이렇게 안 끝나.", "{them} beat us. It won't end like that next time."),
        ("죽은 병사들 얼굴이 자꾸 떠오르오.", "The faces of the dead keep coming back to me."),
    ]),
    "lost_battle_advice": ("ask_advice", "any", [("beaten_in_battle", False, 60)], "any", [
        ("나한테 묻지 마시오. 얼마 전 {where}에서 진 사람이오.", "Don't ask me. I'm the one who lost at {where}."),
    ]),
    "fought_with_hero": ("chat+share_drink", "any", [("fought_beside", True, 90)], "any", [
        ("{where}에서 그대가 내 옆을 지켜 줬지. 그 빚은 잊지 않소.", "You held my flank at {where}. I haven't forgotten that debt."),
        ("같이 피를 본 사이 아니오. 사양 말고 드시오.", "We've bled together. Don't be shy, drink."),
        ("{where} 그날 그대가 아니었으면 난 여기 없소.", "If not for you that day at {where}, I wouldn't be here."),
    ]),
    "rode_with_hero": ("chat", "success", [("rode_with", True, 120)], "any", [
        ("또 같이 말 달릴 날이 오겠지요.", "We'll ride together again, I'm sure."),
        ("그대 휘하에 있던 때가 그립소.", "I miss the days I rode under you."),
    ]),
    "won_duel_hero": ("chat+insult", "any", [("won_duel", True, 90)], "any", [
        ("지난번 결투 기억하시오? 또 붙어 볼 생각은 없겠지.", "Remember our last duel? I don't suppose you want another."),
    ]),
    "lost_duel_hero": ("chat+spar+duel", "any", [("lost_duel", True, 90)], "any", [
        ("그날 그대 칼에 무릎을 꿇었지. 그 뒤로 매일 연습했소.", "I went down to your blade that day. I've practised every day since."),
        ("이번엔 다를 거요.", "This time will be different."),
    ]),
    "quarrel_hero": ("chat+reconcile+gift_small+gift_large", "any", [("quarrelled", True, 60)], "any", [
        ("지난번 일은 아직 마음에 걸리오.", "What happened last time still weighs on me."),
        ("그렇게 싸우고도 다시 찾아오다니.", "After that fight, and still you come back."),
    ]),
    "friend_hero": ("chat+share_drink", "success", [("befriended", True, 120)], "warm", [
        ("그날 이후로 그대를 벗이라 여겼소.", "Since that day I've counted you a friend."),
    ]),
    "sworn_hero": ("chat+share_drink+ask_advice", "any", [("sworn_kin", True, 365)], "any", [
        ("형제여! 우리가 맹세한 날을 잊지 마시오.", "Sworn kin! Never forget the day we swore."),
        ("피는 안 섞였어도 우린 한 핏줄이오.", "Not one drop of blood shared, and still one blood."),
    ]),
    "wed": ("chat", "any", [("wed", False, 60)], "any", [
        ("얼마 전에 혼례를 올렸소. {them}, 참 좋은 사람이오.", "I was married not long ago. {them} is a good soul."),
        ("장가든 뒤로 집에 일찍 들어가게 되더군.", "Since the wedding I find myself going home early."),
    ]),
    "courted": ("chat", "any", [("courted", False, 30)], "any", [
        ("요즘 {them} 생각만 하면 일이 손에 안 잡히오.", "These days I can't think straight for thinking of {them}."),
    ]),
    "came_home": ("chat", "any", [("came_home", False, 30)], "any", [
        ("오랜만에 {where}에 돌아왔소. 골목 냄새가 그대로더군.", "Back in {where} after so long. The alleys smell just the same."),
    ]),
    "saw_wonder": ("chat+ask_rumors", "any", [("saw_wonder", False, 60)], "any", [
        ("{where}에서 본 걸 말해도 믿지 않을 거요. 하늘이 열린 것 같았소.", "You wouldn't believe what I saw at {where}. It was like heaven opened."),
    ]),
    "new_land": ("chat+ask_rumors+ask_advice", "any", [("saw_new_land", False, 40)], "any", [
        ("{where}까지 다녀왔소. 거기 사람들은 아침에 죽 대신 떡을 먹더군.", "I've been as far as {where}. They eat rice cake for breakfast there, not porridge."),
        ("{where} 길은 험하지만 경치는 기막히오.", "The road to {where} is rough, but the views are something."),
    ]),
    "studied": ("chat+ask_advice+ask_teaching", "any", [("studied", False, 60)], "any", [
        ("{where}에서 공부하며 깨달은 게 있소. 아는 게 많을수록 모르는 게 보인다는 것.", "Studying at {where} taught me this: the more you know, the more you see you don't."),
    ]),
    "made_fortune": ("chat+ask_loan+share_drink", "any", [("made_fortune", False, 60)], "any", [
        ("{where}에서 한밑천 잡았소. 오늘 술은 내가 사지!", "I made a pile at {where}. Drinks are on me today!"),
    ]),
    "made_fortune_loan": ("ask_loan", "failure", [("made_fortune", False, 60)], "any", [
        ("돈 벌었다는 소문 듣고 왔구먼. 소문은 늘 부풀려지는 법이오.", "Heard I'd made money, did you? Rumours always swell."),
    ]),
    "gave_up": ("chat+ask_advice", "any", [("gave_up", False, 60)], "any", [
        ("오래 품었던 뜻을 내려놓았소. 홀가분하면서도 허전하구려.", "I've let go of something I chased for years. Lighter, and emptier."),
    ]),
    "left_court": ("chat+ask_rumors", "any", [("left_court", False, 90)], "any", [
        ("{them}의 궁을 나왔소. 그 밑에선 더는 못 있겠더군.", "I left {them}'s court. I couldn't serve under them any longer."),
    ]),
    "turned_away": ("chat", "any", [("turned_away", False, 60)], "any", [
        ("{them}의 궁에서 문전박대를 당했소. 사람 볼 줄 모르는 자요.", "{them}'s court turned me away at the gate. No eye for people."),
    ]),
    "taken_in": ("chat", "success", [("taken_in", False, 60)], "any", [
        ("{them}께서 나를 거둬 주셨소. 그 은혜를 갚아야지.", "{them} took me in. I mean to repay that."),
    ]),
    "met_hero_again": ("chat", "success", [("met_hero", True, 30)], "any", [
        ("또 보는군요! 지난번 이야기가 아직 귀에 맴돌아요.", "We meet again! Your stories from last time are still in my ears."),
    ]),
    # Grief: the speaker lost someone dear not long ago ({them} is the one they lost).
    "grief_chat": ("chat", "any", [("mourned", False, 40)], "any", [
        ("미안하오. 요즘은 말할 기운이 없소. {them}의 장례를 치른 지 얼마 안 되어서.", "Forgive me. I've no heart for talk. We only just buried {them}."),
        ("아침마다 {them}의 자리를 보게 되오. 아직 비어 있다는 게 믿기지 않소.", "Every morning I look at {them}'s place. I still can't believe it's empty."),
        ("{them}의 웃음소리가 아직 귀에 남아 있소.", "I can still hear {them} laughing."),
        ("사람이 떠나도 해는 뜨는구려. 그게 야속하오.", "Someone dies and the sun still rises. It feels cruel."),
    ]),
    "grief_chat_kind": ("chat", "success", [("mourned", False, 40)], "any", [
        ("들러 줘서 고맙소. 혼자 있으면 {them} 생각만 나서.", "Thank you for coming by. Alone, all I think of is {them}."),
        ("{them}도 그대를 좋게 말했었소.", "{them} always spoke well of you."),
    ]),
    "grief_drink": ("share_drink", "any", [("mourned", False, 40)], "any", [
        ("한 잔은 {them}의 몫으로 따라 둡시다.", "Let's pour one for {them}."),
        ("{them}의 몫까지 마시겠소. 그 사람이 그걸 원했을 거요.", "I'll drink {them}'s share too. That's what they'd have wanted."),
        ("술이 써도 오늘은 괜찮소.", "Bitter wine suits the day."),
    ]),
    "grief_music": ("play_music", "success", [("mourned", False, 40)], "any", [
        ("그 가락... {them:이} 즐겨 듣던 곡이오. 고맙소.", "That tune... {them} loved it. Thank you."),
        ("눈물이 나는데, 이상하게 가슴은 조금 풀리는구려.", "It brings tears, and somehow my chest feels a little lighter."),
    ]),
    "grief_gift": ("gift_small+gift_large+treat", "success", [("mourned", False, 40)], "any", [
        ("마음 써 줘서 고맙소. 요즘 같은 때엔 작은 정이 크게 느껴지오.", "Thank you for thinking of me. Small kindnesses weigh a lot just now."),
    ]),
    "grief_advice": ("ask_advice", "any", [("mourned", False, 40)], "any", [
        ("나도 길을 잃은 사람이오. {them:이} 있었다면 뭐라고 했을지만 생각하오.", "I've lost my own way. All I can think is what {them} would have said."),
    ]),
    "grief_rebuff": ("insult+intimidate+flatter+gamble_with", "any", [("mourned", False, 30)], "any", [
        ("지금 그런 말을 들을 기분이 아니오. 상중이오.", "I'm in no mood for that. I'm in mourning."),
        ("{them:을} 보낸 지 얼마나 됐다고. 물러가시오.", "We've barely laid {them} to rest. Leave me be."),
    ]),
    "grief_prayer": ("preach_to", "any", [("mourned", False, 40)], "any", [
        ("{them}의 넋이 편히 쉬기를 같이 빌어 주시오.", "Pray with me that {them} rests easy."),
        ("하늘이 데려갔다 하니, 하늘에 묻고 싶은 게 많소.", "They say heaven took them. I have a lot to ask heaven."),
    ]),
    # Outliving a foe ({them} is the dead nemesis or rival).
    "foe_gone": ("chat+share_drink", "any", [("outlived_foe", False, 60)], "any", [
        ("{them:이} 죽었다더군. 기뻐해야 하는데, 이상하게 허전하오.", "They say {them} is dead. I ought to be glad, but it feels hollow."),
        ("{them:와} 겨룰 일은 이제 없겠구려. 그것도 섭섭하네.", "No more matches with {them}, then. I'll almost miss it."),
        ("원수가 먼저 가니 칼을 어디에 겨눠야 할지 모르겠소.", "My enemy's gone first. I don't know where to point my sword now."),
    ]),
    "foe_gone_glad": ("share_drink+gamble_with", "success", [("outlived_foe", False, 60)], "any", [
        ("오늘은 내가 사겠소! {them:이} 드디어 갔으니.", "Drinks are on me! {them} is finally gone."),
    ]),
}

# Cultures: culture name -> [(interaction(s), outcome, lines)]. Weight 2, said only by people of that culture, so each
# land greets, toasts, counsels and swears in its own way. The sayings are the world's own.
CULTURED = {
    "amanagi": [
        ("chat", "success", [("칼집 속의 칼이 가장 날카로운 법이오. 그대와의 대화가 그랬소.", "The sharpest blade is the one still sheathed. So was our talk."),
                             ("파도 소리 들으며 차 한 잔, 섬사람의 낙이오.", "A cup of tea to the sound of waves: an islander's joy.")]),
        ("share_drink", "any", [("잔을 비우기 전에 고개를 숙이는 것이 섬의 예법이오.", "In the isles we bow before we empty the cup.")]),
        ("ask_advice", "any", [("이기는 싸움은 칼을 뽑기 전에 끝나 있소.", "A won fight is over before the blade leaves the sheath."),
                               ("벚꽃이 아름다운 건 지기 때문이오. 서두르지 마시오.", "Blossom is lovely because it falls. Don't hurry.")]),
        ("insult+duel", "any", [("그 말, 칼로 거두어 가겠소.", "I will take those words back with my blade.")]),
    ],
    "barga_clans": [
        ("chat", "success", [("불가에 앉으시오! 바르가의 불은 손님을 가리지 않소.", "Sit by the fire! A Barga fire turns no guest away.")]),
        ("share_drink", "any", [("거인의 불에 건배! 이 술이면 눈보라도 녹소.", "To the giants' fire! This brew melts a blizzard."),
                                 ("한 잔은 추위에게, 한 잔은 벗에게.", "One cup for the cold, one for a friend.")]),
        ("ask_advice", "any", [("겨울을 두려워 마시오. 불을 나눌 사람이 없는 걸 두려워하시오.", "Don't fear the winter. Fear having no one to share a fire with.")]),
        ("insult", "any", [("눈 속에 묻어 주마. 봄에나 찾게 될 거다.", "I'll bury you in the snow. They'll find you in spring.")]),
    ],
    "black_sails": [
        ("chat", "success", [("육지 놈치고는 말이 통하는군. 배 탈 생각 없나?", "You talk sense for a landlubber. Fancy a berth?"),
                             ("바다는 쫓겨난 놈들을 받아 주지. 나도 그렇게 왔소.", "The sea takes in the ones the land throws out. That's how I came.")]),
        ("share_drink", "any", [("럼… 아니, 이 동네 술이라도 좋다. 바다에 건배!", "Rum... no, local stuff'll do. To the sea!")]),
        ("ask_advice", "any", [("돛은 바람 따라, 의리는 선원 따라. 그거면 돼.", "Trim your sails to the wind and your loyalty to the crew. That's all."),
                               ("항구마다 친구 하나, 숨을 곳 하나는 만들어 둬.", "In every port, keep one friend and one hiding place.")]),
        ("insult+intimidate", "any", [("상어 밥이 되고 싶은 모양이군.", "Looking to feed the sharks, are we?")]),
    ],
    "byeotnuri": [
        ("chat", "success", [("햇살이 그대를 비추는구려. 볕누리에선 좋은 징조요.", "The sun is on you. In Byeotnuri that's a good omen.")]),
        ("share_drink", "any", [("해가 지기 전에 한 잔, 왕의 가면을 위하여!", "One before sunset, to the king's mask!")]),
        ("ask_advice", "any", [("해는 매일 다시 뜨오. 오늘 진 것은 오늘로 끝이오.", "The sun rises again every day. What you lost today ends today.")]),
        ("insult", "any", [("햇빛 아래 그런 말을 하다니, 그늘에서 살아야 할 자로군.", "Saying that under the sun? You belong in the shade.")]),
    ],
    "cheonwon": [
        ("chat", "success", [("천명은 덕 있는 자에게 간다 했소. 그대는 덕이 있어 보이는구려.", "The Mandate goes to the virtuous, they say. You seem to have virtue."),
                             ("황도에서 들은 소식인데, 조정이 또 시끄럽다오.", "Word from the capital: the court's in uproar again.")]),
        ("share_drink", "any", [("예를 갖추어 잔을 올리겠소. 천원의 이름으로.", "I raise my cup with proper form. In Cheonwon's name.")]),
        ("ask_advice", "any", [("나라를 얻는 건 말 위에서지만, 다스리는 건 말 위에서가 아니오.", "You win a realm on horseback, but you can't rule it from there."),
                               ("예가 무너지면 나라가 무너지오.", "When propriety falls, the realm falls.")]),
        ("insult", "any", [("오랑캐나 할 말이로군.", "Words fit for a barbarian.")]),
    ],
    "dolme_deephold": [
        ("chat", "success", [("돌은 잊지 않소. 오늘 이야기도 내 마음에 새기겠소.", "Stone doesn't forget. I'll carve today's talk into my heart.")]),
        ("share_drink", "any", [("깊은홀 버섯술에 비하면 물이지만… 마시겠소.", "Water, next to Deephold mushroom ale... but I'll drink it.")]),
        ("ask_advice", "any", [("약속은 돌에 새기듯 하시오. 쉽게 하지 말고, 깨지도 말고.", "Make promises as if carving stone: not lightly, and never broken."),
                               ("기초가 나쁜 탑은 높을수록 빨리 무너지오.", "A tower on a bad footing falls faster the higher it goes.")]),
        ("insult", "any", [("그 말은 내 장부에 적어 두겠소. 돌 장부에.", "I'm writing that in my ledger. The stone one.")]),
    ],
    "dueok_fireisles": [
        ("chat", "success", [("하하! 너 마음에 든다. 내기 한판 할래?", "Ha! I like you. Fancy a wager?")]),
        ("share_drink", "any", [("화산주다! 목이 타면 제대로 마신 거야!", "Volcano brew! If your throat burns, you're doing it right!")]),
        ("ask_advice", "any", [("내기는 신중히 걸고, 걸었으면 끝까지 지켜. 화산이 터져도.", "Wager carefully, and once you've wagered, keep it. Even if the volcano blows.")]),
        ("insult+duel", "any", [("좋아! 진 놈이 이긴 놈 짐을 지는 거다!", "Good! Loser carries the winner's pack!")]),
    ],
    "eldmark": [
        ("chat", "success", [("빛이 그대의 길을 밝히길. 엘드마르크 기사의 인사요.", "May the light open your road. A knight of Eldmark's greeting.")]),
        ("share_drink", "any", [("왕과 빛을 위하여! 잔을 높이!", "To the king and the light! Raise your cups!")]),
        ("ask_advice", "any", [("빛이 길을 열면 쇠가 따른다 했소. 먼저 옳은 길을 찾으시오.", "Light opens the road; iron follows. Find the right road first.")]),
        ("insult+duel", "any", [("명예를 걸고 결투를 청하겠소. 장갑을 던지지.", "On my honour, I challenge you. Consider the gauntlet thrown.")]),
    ],
    "garam_thrones": [
        ("chat", "success", [("강은 서두르지 않아도 바다에 닿소. 이야기도 그렇지요.", "The river never hurries and still reaches the sea. Talk is the same.")]),
        ("share_drink", "any", [("강물에 한 방울 바치고 마시는 게 가람 법이오.", "In Garam we give one drop to the river before we drink.")]),
        ("ask_advice", "any", [("돌아가는 물이 막힌 물보다 빠르오.", "Water that winds around is faster than water that's dammed.")]),
        ("insult", "any", [("강은 모든 걸 실어 가오. 그대 말도.", "The river carries everything away. Your words too.")]),
    ],
    "haein_tidecourt": [
        ("chat", "success", [("파도는 모든 걸 기억하오. 오늘 일도 노래가 되겠지요.", "The waves remember everything. Today will become a song.")]),
        ("share_drink", "any", [("조수가 들어올 때 마시는 술이 가장 달지요.", "Wine is sweetest when the tide comes in.")]),
        ("ask_advice", "any", [("밀물이 있으면 썰물이 있소. 지금이 어느 쪽인지 보시오.", "Every flood has its ebb. Look which one you're in now.")]),
        ("play_music", "success", [("파도의 노래를 아는구려! 물궁정에 데려가고 싶소.", "You know the song of the waves! I'd take you to the Tide Court.")]),
    ],
    "hanmoe": [
        ("chat", "success", [("산은 지키는 자의 것이라 했지. 우리 고장 말이오.", "The mountain belongs to those who hold it. We say that back home."),
                             ("한뫼 사람은 정이 많소. 한번 맺으면 끝까지 가지.", "Hanmoe folk have big hearts. Once we're bound, it's to the end.")]),
        ("share_drink", "any", [("막걸리는 한 사발에 정 한 사발이오.", "One bowl of rice wine, one bowl of warmth.")]),
        ("ask_advice", "any", [("산을 넘으려면 숨을 아끼시오. 오르막은 길고 꼭대기는 짧소.", "Save your breath to cross the mountain. The climb is long and the top is short.")]),
        ("insult", "any", [("산사람 성질 건드리면 골짜기가 울리는 법이오.", "Rile a mountain man and the valley echoes.")]),
    ],
    "hornwind": [
        ("chat", "success", [("바람이 길을 내 준다. 오늘 바람은 너에게 불었다.", "The wind makes the road. Today it blew your way.")]),
        ("share_drink", "any", [("세 뿔에 걸고! 쭉 들이켜라!", "By the three horns! Down it goes!")]),
        ("ask_advice", "any", [("무리를 떠난 짐승은 늑대 밥이다. 혼자 다니지 마라.", "The beast that leaves the herd feeds the wolves. Don't walk alone.")]),
        ("insult", "any", [("뿔로 받아 주마!", "I'll gore you for that!")]),
    ],
    "jargai": [
        ("chat", "success", [("하늘은 넓고 말은 지치지 않지. 너도 초원을 아는 눈이다.", "The sky is wide and the horses don't tire. You've a steppe-born eye.")]),
        ("share_drink", "any", [("마유주다! 하늘에 한 방울, 땅에 한 방울, 나머지는 우리 거다!", "Mare's milk wine! A drop for the sky, a drop for the earth, the rest is ours!")]),
        ("ask_advice", "any", [("말이 지치기 전에 말을 바꿔라. 사람도 마찬가지다.", "Change horses before they tire. People too.")]),
        ("insult+duel", "any", [("말 위에서 겨루자. 땅에서 싸우는 건 겁쟁이 짓이다.", "Fight me on horseback. Fighting on foot is for cowards.")]),
    ],
    "karamsar": [
        ("chat", "success", [("바람은 길을 알고, 별은 값을 알지요. 그대는 둘 다 아는 사람 같소.", "The wind knows the road, the stars know the price. You seem to know both.")]),
        ("share_drink", "any", [("오아시스의 대추야자술이오. 사막에선 물 다음으로 귀하지.", "Date wine from the oasis. In the desert, it's second only to water.")]),
        ("ask_advice", "any", [("사막에선 물 있는 곳을 아는 자가 왕이오.", "In the desert, whoever knows the wells is king."),
                               ("값은 별을 보고 매기시오. 오늘 비싼 건 내일 싸오.", "Price by the stars. What's dear today is cheap tomorrow.")]),
        ("gift_small+gift_large", "any", [("선물에는 선물로 답하는 게 사막의 법이오. 기억하겠소.", "In the desert a gift is answered with a gift. I'll remember.")]),
    ],
    "mahadipa": [
        ("chat", "success", [("바퀴는 돌고, 코끼리는 멈추지 않지요. 오늘 만남도 바퀴의 한 바퀴요.", "The wheel turns and the elephants don't stop. Today's meeting is one turn of the wheel.")]),
        ("share_drink", "any", [("향신료 넣은 따뜻한 술이오. 마하디파의 맛이지요.", "Warm spiced wine. The taste of Mahadipa.")]),
        ("ask_advice", "any", [("오늘 뿌린 것을 다음 바퀴에서 거둔다오.", "What you sow this turn, you reap the next."),
                               ("코끼리처럼 천천히, 그러나 멈추지 마시오.", "Slow as an elephant, but never stop.")]),
        ("preach_to", "success", [("바퀴의 가르침과 닮았구려.", "That's close to the teaching of the wheel.")]),
    ],
    "misttower": [
        ("chat", "success", [("탑은 옛 존재들의 것이지만 등불은 우리 거요. 오늘 밤도 등불 아래서 이야기합시다.", "The towers are the old ones', but the lanterns are ours. Let's talk under them tonight.")]),
        ("share_drink", "any", [("안개 속에서 마시는 술은 취하는 줄도 모르지요.", "Wine drunk in the mist sneaks up on you.")]),
        ("ask_advice", "any", [("안개가 짙을 땐 등불 하나만 보고 걸으시오.", "When the mist is thick, walk toward one lantern and nothing else.")]),
        ("ask_rumors", "any", [("탑 꼭대기에서 또 불빛이 깜빡였다오. 옛 존재들이 깨어나는 걸까.", "The light flickered atop the tower again. Are the old ones waking?")]),
    ],
    "moraeiri_pack": [
        ("chat", "success", [("모래는 길을 기억하고, 우리는 모래를 기억하지. 네 냄새도 기억하겠다.", "The sand remembers the roads and we remember the sand. I'll remember your scent too.")]),
        ("share_drink", "any", [("무리와 함께 마시는 술이 진짜 술이다.", "Wine drunk with the pack is the only real wine.")]),
        ("ask_advice", "any", [("혼자 사냥하면 배고프고, 무리로 사냥하면 배부르다.", "Hunt alone and go hungry; hunt as a pack and eat.")]),
        ("insult", "any", [("이빨을 보여 줘야 알아듣겠나?", "Do I have to bare my teeth before you understand?")]),
    ],
    "seorihol": [
        ("chat", "success", [("얼음에 새긴 맹세처럼 단단한 이야기였소.", "Talk as solid as an oath carved in ice.")]),
        ("share_drink", "any", [("뿔잔을 들어라! 긴 배와 먼 바다를 위하여!", "Raise your horn! To long ships and far seas!")]),
        ("ask_advice", "any", [("맹세는 얼음에 새기고, 원한은 물에 새기시오.", "Carve oaths in ice and grudges in water."),
                               ("폭풍 앞에선 노를 더 세게 저으시오. 돌아갈 곳은 없으니.", "Before a storm, row harder. There's no going back.")]),
        ("insult+duel", "any", [("서리홀에선 그런 말이 나오면 도끼가 대답하오.", "In Frosthall, words like that are answered by an axe.")]),
    ],
    "solbaram_greatwood": [
        ("chat", "success", [("나무들이 노래하는 동안 숲은 쓰러지지 않지요. 그대 목소리도 노래 같구려.", "While the trees sing, the forest won't fall. Your voice sings too.")]),
        ("share_drink", "any", [("솔잎 술이오. 숲의 숨결을 마신다고 하지요.", "Pine-needle wine. They say you drink the forest's breath.")]),
        ("ask_advice", "any", [("뿌리 깊은 나무는 바람을 탓하지 않소.", "A deep-rooted tree doesn't blame the wind.")]),
        ("insult", "any", [("숲에선 그런 말이 메아리로 돌아오오. 조심하시오.", "In the forest, words like that come back as echoes. Careful.")]),
    ],
    "yeoubi_markets": [
        ("chat", "success", [("값은 깎아도 약속은 깎지 마라! 여우비 장터 첫째 법이지.", "Haggle the price, never the promise! First rule of the Yeoubi markets.")]),
        ("share_drink", "any", [("등불 아래 한 잔! 오늘 밤 장은 길 거야.", "A cup under the lanterns! Tonight's market will run late.")]),
        ("ask_advice", "any", [("웃는 얼굴에 장사가 붙어. 그리고 꼬리는 숨겨.", "Business sticks to a smiling face. And keep your tail tucked away.")]),
        ("gamble_with", "any", [("여우랑 내기하는 건 바보짓이라던데. 그래도 해 볼래?", "They say only a fool bets against a fox. Still want to?")]),
    ],
}

# Ways of life: lifestyle name -> [(interaction(s), outcome, lines)]. Weight 2, said only by someone walking that way.
WAYS = {
    "martial": [
        ("chat", "any", [("오늘 아침에도 창을 천 번 내질렀소. 하루라도 거르면 손이 먼저 아오.", "A thousand spear thrusts again this morning. Skip one day and the hands know."),
                         ("진법 책을 다시 읽는 중이오. 읽을 때마다 새로운 수가 보이지.", "I'm rereading the book of formations. Every time, a new move shows itself.")]),
        ("ask_advice", "any", [("병사를 먼저 먹이고 장수는 나중에 먹으시오. 그래야 병사가 장수를 위해 죽소.", "Feed the soldiers first and the general last. That's why soldiers die for generals.")]),
        ("spar+duel", "any", [("좋소! 요즘 칼끝이 근질거렸소.", "Good! My blade's been itching lately.")]),
    ],
    "stewardship": [
        ("chat", "any", [("장부를 맞추느라 밤을 새웠소. 은 세 냥이 비는데 도무지 찾을 수가 없구려.", "Up all night balancing the ledgers. Three silver missing and I can't find them anywhere."),
                         ("올해 곳간은 넉넉하오. 내가 세어 봤지. 두 번.", "The granaries are full this year. I counted. Twice.")]),
        ("ask_advice", "any", [("나라는 곳간에서 무너지오. 곳간부터 보시오.", "Realms fall from the granary up. Look to the granary first.")]),
        ("ask_loan", "any", [("빌려주는 건 좋은데, 언제 갚을지 날짜를 적어 두겠소.", "I'll lend it, but I'm writing down the day you'll pay it back.")]),
    ],
    "diplomacy": [
        ("chat", "any", [("어제 연회에서 세 나라 사신과 술을 마셨소. 다들 속은 달라도 술맛은 같더군.", "Drank with envoys from three realms at last night's feast. Different hearts, same taste in wine."),
                         ("사람 이름은 한 번 들으면 잊지 않소. 그게 내 재주지.", "I never forget a name once I've heard it. That's my gift.")]),
        ("ask_advice", "any", [("적을 친구로 만드는 게 적을 죽이는 것보다 싸게 먹히오.", "Turning an enemy into a friend costs less than killing them.")]),
        ("share_drink", "any", [("이 잔으로 우리 사이에 다리를 하나 놓읍시다.", "Let this cup build a bridge between us.")]),
    ],
    "intrigue": [
        ("chat", "any", [("벽에도 귀가 있소. 그 귀가 다 내 거라는 게 문제지.", "The walls have ears. The trouble is, they're all mine."),
                         ("그대에 대해 몇 가지 들었소. 걱정 마시오, 아직은 내 입이 무거우니.", "I've heard a few things about you. Don't worry, my lips are sealed. For now.")]),
        ("ask_rumors", "any", [("공짜 소문은 가짜요. 진짜는… 나중에 따로 이야기합시다.", "Free rumours are false ones. The real ones... let's talk later, alone.")]),
        ("ask_advice", "any", [("웃는 얼굴로 다가오는 자의 손을 먼저 보시오.", "When someone comes at you smiling, look at their hands first.")]),
    ],
    "learning": [
        ("chat", "any", [("요즘 옛 글자를 풀고 있소. 천 년 전 사람도 우리처럼 세금 불평을 했더군.", "I've been deciphering old script. People a thousand years ago grumbled about taxes too."),
                         ("책 한 권에 세상이 다 들어 있소. 문제는 책이 너무 많다는 거지.", "The whole world fits in a book. The trouble is there are too many books.")]),
        ("ask_advice", "any", [("모르면 묻고, 물었으면 적으시오. 적지 않은 건 사흘이면 잊소.", "Ask when you don't know, and write down what you're told. What isn't written is gone in three days.")]),
        ("ask_teaching", "success", [("가르치는 게 배우는 것의 절반이오. 고맙소.", "Teaching is half of learning. Thank you.")]),
    ],
    "mysticism": [
        ("chat", "any", [("어젯밤 별자리가 이상했소. 큰 바람이 오려나.", "The stars sat strangely last night. A great wind may be coming."),
                         ("숨을 고르면 기가 보이오. 그대 기는 지금 조금 흐트러졌구려.", "Steady your breath and you see the flow. Yours is a little scattered right now.")]),
        ("fortune", "any", [("남의 손금은 그렇게 보는 게 아니오. 손을 주시오, 내가 보여 주지.", "That's not how you read a palm. Give me your hand, I'll show you.")]),
        ("ask_advice", "any", [("부적보다 마음이 먼저요. 마음이 흔들리면 부적도 소용없소.", "The heart before the talisman. If the heart wavers, no charm will help.")]),
    ],
}

# Faith between the speaker and the hero: key -> (interaction(s), outcome, circumstances, lines). Weight 3.
FAITHS = {
    "same_chat": ("chat", "success", ["same_faith"], [
        ("같은 믿음을 가진 이를 만나니 반갑소. 같은 사당에서 절했을지도 모르겠구려.", "Good to meet one of the same faith. We may have bowed at the same shrine."),
        ("다음 제삿날에 같이 가시겠소?", "Will you come with me on the next holy day?"),
    ]),
    "same_preach": ("preach_to", "any", ["same_faith"], [
        ("아는 가르침이지만 그대 입으로 들으니 새롭소.", "I know the teaching, but it sounds new from your lips."),
    ]),
    "other_chat": ("chat", "any", ["other_faith"], [
        ("그쪽 신들은 무얼 바라시오? 우리 쪽은 향을 좋아하는데.", "What do your gods want? Ours like incense."),
        ("믿는 건 달라도 배고픈 건 같지요.", "We believe differently, but we get hungry the same."),
    ]),
    "other_preach": ("preach_to", "failure", ["other_faith"], [
        ("내 조상님들이 믿어 온 걸 하루아침에 버릴 순 없소.", "I can't throw away what my ancestors believed in one morning."),
    ]),
    "hostile_chat": ("chat+share_drink", "any", ["hostile_faith"], [
        ("그대 같은 이단과 마주 앉은 걸 사제가 알면 경을 칠 거요.", "If my priest knew I sat with a heretic like you, I'd be in for it."),
        ("…그대의 신은 거짓이오. 그래도 그대는 나쁘지 않군.", "...Your god is false. You, though, aren't so bad."),
    ]),
    "hostile_preach": ("preach_to", "any", ["hostile_faith"], [
        ("이단의 말로 내 귀를 더럽히지 마시오!", "Don't foul my ears with heresy!"),
    ]),
    "hostile_insult": ("insult", "any", ["hostile_faith"], [
        ("이단이 무슨 말을 하든 하늘은 듣지 않소.", "Whatever a heretic says, heaven isn't listening."),
    ]),
}
