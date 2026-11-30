#!/usr/bin/env python3
"""Writes how people behave by temperament: what they say when something happens to them, the little habits that fill
their days, and the talk two people fall into when they love the same thing.

    python3 tools/souls/behaviour.py --content content

Reactions go to content/core/reactions/ (one memory kind x facet conditions -> a line said aloud and a change of
stress), habits to content/core/habits/ (one per quirk: what they were seen doing and how it settles them), taste talks
to content/core/talks/ with the "taste" tone and the liked tags that call them up. Lines take {a} (the person), {b}
(the other person in the memory) and {region}, with Korean particles written {a:이} and the like.
"""

import argparse
import json
import re
import os

# ---------------------------------------------------------------- reactions
# (memory kind, id, conditions {facet: ">=40" | "<=-40"}, stress, ko, en)
REACTIONS = [
    # won a duel
    ("wonDuel", "won_duel_proud", {"ambition": ">=40"}, -6, "\"보았느냐! 이 {a}의 칼을!\"", "\"Did you see? That is {a}'s blade!\""),
    ("wonDuel", "won_duel_gracious", {"compassion": ">=40"}, -3, "\"{b}, 일어나시오. 좋은 승부였소.\"", "\"Up you get, {b}. A fine bout.\""),
    ("wonDuel", "won_duel_cold", {"compassion": "<=-40"}, -5, "\"다음엔 목숨을 걸고 오너라, {b}.\"", "\"Next time bring your life to stake, {b}.\""),
    ("wonDuel", "won_duel_humble", {"ambition": "<=-40"}, -2, "\"운이 좋았을 뿐이오.\"", "\"Luck, nothing more. Truly.\""),
    ("wonDuel", "won_duel_plain", {}, -4, "\"칼은 거짓말을 하지 않지.\"", "\"Steel does not lie.\""),
    # lost a duel
    ("lostDuel", "lost_duel_seethe", {"temperance": "<=-40"}, 8, "\"{b}... 이 치욕, 반드시 갚아 주마.\"", "\"{b}... I will pay this shame back.\""),
    ("lostDuel", "lost_duel_learn", {"curiosity": ">=40"}, 2, "\"방금 그 초식, 어디서 배운 거요?\"", "\"That stroke just now, where did you learn it?\""),
    ("lostDuel", "lost_duel_accept", {"temperance": ">=40"}, 1, "\"내 수련이 모자랐소. 인정하오.\"", "\"My training fell short. I own it.\""),
    ("lostDuel", "lost_duel_timid", {"courage": "<=-40"}, 5, "\"다, 다시는 칼을 맞대지 않겠소...\"", "\"N-never again will I cross blades...\""),
    ("lostDuel", "lost_duel_plain", {}, 4, "\"...오늘은 내가 졌소.\"", "\"...Today is yours.\""),
    # beat in battle
    ("beatInBattle", "beat_battle_glory", {"ambition": ">=40"}, -6, "\"{region}의 승리는 내 이름과 함께 전해질 것이다!\"", "\"The victory at {region} will be told with my name!\""),
    ("beatInBattle", "beat_battle_mercy", {"compassion": ">=40"}, -2, "\"이겼으나... 쓰러진 자들을 거두어 묻어 주어라.\"", "\"We won... gather the fallen and bury them.\""),
    ("beatInBattle", "beat_battle_pious", {"piety": ">=40"}, -4, "\"하늘이 우리 편에 섰도다.\"", "\"Heaven stood with us.\""),
    ("beatInBattle", "beat_battle_feast", {"temperance": "<=-40"}, -7, "\"오늘 밤은 술독을 다 비우자!\"", "\"Tonight we drain every jar!\""),
    ("beatInBattle", "beat_battle_cold", {"compassion": "<=-40"}, -5, "\"도망치는 놈들도 남김없이 베어라.\"", "\"Cut down the ones who run as well.\""),
    ("beatInBattle", "beat_battle_plain", {}, -4, "\"{region}, 우리가 지켜 냈다.\"", "\"{region} is ours.\""),
    # beaten in battle
    ("beatenInBattle", "beaten_vow", {"honor": ">=40"}, 6, "\"쓰러진 이들의 이름을 잊지 않겠다.\"", "\"I will not forget the names of the fallen.\""),
    ("beatenInBattle", "beaten_blame", {"honor": "<=-40"}, 4, "\"이건 내 탓이 아니다. 군량이 늦었기 때문이야.\"", "\"Not my fault. The supplies came late.\""),
    ("beatenInBattle", "beaten_shaken", {"courage": "<=-40"}, 10, "\"그 함성... 귀에서 떠나질 않는다.\"", "\"That roar... I cannot get it out of my ears.\""),
    ("beatenInBattle", "beaten_grim", {"courage": ">=40"}, 3, "\"물러설 뿐 꺾인 것은 아니다. 다시 간다.\"", "\"We fall back, not break. We go again.\""),
    ("beatenInBattle", "beaten_drink", {"temperance": "<=-40"}, 5, "\"술이나 가져와라. 오늘은 아무 말도 하기 싫다.\"", "\"Bring wine. I want no words today.\""),
    ("beatenInBattle", "beaten_plain", {}, 6, "\"{region}에서 졌다... 다음은 없다.\"", "\"Lost at {region}... there will be no next time.\""),
    # fought beside a comrade
    ("foughtBeside", "beside_brother", {"honor": ">=40"}, -4, "\"{b}, 그대가 등을 지켜 주니 두렵지 않았소.\"", "\"With you at my back, {b}, I had no fear.\""),
    ("foughtBeside", "beside_jest", {"sociability": ">=40"}, -4, "\"{b}, 그대 투구가 날아가는 거 봤소? 하하!\"", "\"{b}, did you see your helmet fly? Ha!\""),
    ("foughtBeside", "beside_plain", {}, -2, "\"{b}, 오늘은 그대 덕을 봤소.\"", "\"I owe you for today, {b}.\""),
    # rode out
    ("rodeWith", "rode_eager", {"courage": ">=40"}, -2, "\"드디어 출전이다! {b}, 앞장서시오.\"", "\"At last we ride! Lead on, {b}.\""),
    ("rodeWith", "rode_uneasy", {"courage": "<=-40"}, 4, "\"...정말 가야 하는 거요, {b}?\"", "\"...Must we really go, {b}?\""),
    ("rodeWith", "rode_duty", {"honor": ">=40"}, -1, "\"{b}의 깃발 아래라면 어디든.\"", "\"Under {b}'s banner, anywhere.\""),
    ("rodeWith", "rode_plain", {}, 0, "\"갑옷 끈을 다시 매자.\"", "\"Tighten the armour straps.\""),
    # befriended
    ("befriended", "friend_warm", {"compassion": ">=40"}, -4, "\"{b}, 그대를 만난 건 이 길의 복이오.\"", "\"Meeting you was this road's blessing, {b}.\""),
    ("befriended", "friend_drink", {"temperance": "<=-40"}, -5, "\"벗이 생겼으니 한잔해야지! {b}, 오늘은 내가 산다!\"", "\"A new friend calls for a drink! On me, {b}!\""),
    ("befriended", "friend_shy", {"sociability": "<=-40"}, -3, "\"...그, 그럼 우리 벗인 거요?\"", "\"...S-so we are friends now?\""),
    ("befriended", "friend_plain", {}, -3, "\"{b}, 다음 장날에 또 봅시다.\"", "\"See you next market day, {b}.\""),
    # quarrelled
    ("quarrelled", "quarrel_rage", {"temperance": "<=-40"}, 8, "\"{b}! 한 번만 더 그 입을 놀려 봐라!\"", "\"{b}! Say that once more!\""),
    ("quarrelled", "quarrel_cold", {"temperance": ">=40"}, 3, "\"말이 안 통하는 사람과는 더 할 말이 없소.\"", "\"I'll waste no more breath on someone who won't listen.\""),
    ("quarrelled", "quarrel_regret", {"compassion": ">=40"}, 5, "\"...내가 너무 심했나. {b}도 사정이 있었겠지.\"", "\"...Was I too harsh? {b} must have had reasons.\""),
    ("quarrelled", "quarrel_grudge", {"compassion": "<=-40"}, 4, "\"{b}, 오늘 일은 잊지 않겠다.\"", "\"{b}, I will remember today.\""),
    ("quarrelled", "quarrel_plain", {}, 4, "\"흥, {b} 같은 사람과는 상종 못 하겠군.\"", "\"Hmph, there's no dealing with the likes of {b}.\""),
    # sworn kin
    ("swornKin", "sworn_tears", {"compassion": ">=40"}, -8, "\"{b}, 이제 그대는 피를 나눈 형제나 다름없소.\"", "\"{b}, you are my blood now.\""),
    ("swornKin", "sworn_vow", {"honor": ">=40"}, -8, "\"같은 날 태어나지 못했어도 같은 날 죽기를.\"", "\"Not born on the same day, but may we die on the same day.\""),
    ("swornKin", "sworn_plain", {}, -6, "\"{b}, 이 잔을 받으시오. 오늘부터 우린 하나요.\"", "\"Take this cup, {b}. From today we are one.\""),
    # courted / wed
    ("courted", "court_bold", {"courage": ">=40"}, -2, "\"{b}, 내 마음을 숨기지 않겠소.\"", "\"{b}, I will not hide my heart.\""),
    ("courted", "court_shy", {"sociability": "<=-40"}, 2, "\"{b} 앞에만 서면 말이 안 나와...\"", "\"Before {b} the words will not come...\""),
    ("courted", "court_poet", {"curiosity": ">=40"}, -2, "\"달빛 아래 {b}의 얼굴이 떠오르는구나.\"", "\"{b}'s face rises in the moonlight.\""),
    ("courted", "court_plain", {}, -1, "\"{b}, 이 꽃... 보자마자 그대 생각이 났소.\"", "\"For you, {b}. The moment I saw it, I thought of you.\""),
    ("wed", "wed_joy", {"sociability": ">=40"}, -10, "\"오늘은 온 고을이 함께 춤을 추는 날이다!\"", "\"Today the whole town dances with us!\""),
    ("wed", "wed_pious", {"piety": ">=40"}, -8, "\"조상님 앞에 {b}와 함께 절을 올립니다.\"", "\"We bow together before the ancestors.\""),
    ("wed", "wed_plain", {}, -8, "\"{b}, 앞으로 잘 부탁하오.\"", "\"Here's to all the years ahead, {b}.\""),
    # taken in / turned away
    ("takenIn", "taken_loyal", {"honor": ">=40"}, -6, "\"이 은혜, 목숨으로 갚겠습니다.\"", "\"I will repay this kindness with my life.\""),
    ("takenIn", "taken_ambition", {"ambition": ">=40"}, -4, "\"이제 시작이다. 이 조정에서 이름을 높이리라.\"", "\"It begins. I will rise at this court.\""),
    ("takenIn", "taken_plain", {}, -4, "\"드디어 몸 둘 곳이 생겼구나.\"", "\"At last, a place to stand.\""),
    ("turnedAway", "turned_bitter", {"compassion": "<=-40"}, 6, "\"{b}, 오늘 나를 내친 걸 후회하게 해 주지.\"", "\"{b}, you will regret turning me away.\""),
    ("turnedAway", "turned_shrug", {"temperance": ">=40"}, 1, "\"인연이 아니었던 게지. 다른 문을 두드리면 그만.\"", "\"Not meant to be. There are other doors.\""),
    ("turnedAway", "turned_plain", {}, 4, "\"...문전박대라니. 서럽구나.\"", "\"...Shown the door. How bitter.\""),
    # wonders, study, lands
    ("sawWonder", "wonder_pious", {"piety": ">=40"}, -12, "\"이곳에 서니 하늘의 숨결이 느껴진다.\"", "\"Standing here, I feel heaven's breath.\""),
    ("sawWonder", "wonder_curious", {"curiosity": ">=40"}, -8, "\"대체 누가, 어떻게 이런 걸...!\"", "\"Who, and how, could make such a thing...!\""),
    ("sawWonder", "wonder_skeptic", {"piety": "<=-40"}, -3, "\"돌은 돌이지. 그래도 경치는 좋군.\"", "\"Stone is stone. Fine view, though.\""),
    ("sawWonder", "wonder_plain", {}, -6, "\"평생 잊지 못할 광경이다.\"", "\"A sight I will never forget.\""),
    ("studied", "study_hungry", {"curiosity": ">=40"}, -6, "\"배울수록 모르는 게 더 많아지는구나!\"", "\"The more I learn, the more I find I don't know!\""),
    ("studied", "study_restless", {"temperance": "<=-40"}, 2, "\"글공부는 이만하면 됐다. 엉덩이가 아프군.\"", "\"Enough letters. My backside aches.\""),
    ("studied", "study_plain", {}, -3, "\"{region}에서 귀한 가르침을 얻었다.\"", "\"Precious teaching, here in {region}.\""),
    ("sawNewLand", "land_curious", {"curiosity": ">=40"}, -6, "\"{region}! 지도에서만 보던 땅이다!\"", "\"{region}! A land I had only seen on maps!\""),
    ("sawNewLand", "land_homesick", {"curiosity": "<=-40"}, 3, "\"낯선 땅이로군... 고향 밥이 그립다.\"", "\"Strange land... I miss home cooking.\""),
    ("sawNewLand", "land_plain", {}, -2, "\"{region}의 바람은 냄새부터 다르구나.\"", "\"Even the wind smells different in {region}.\""),
    ("cameHome", "home_tears", {"compassion": ">=40"}, -12, "\"어머니가 끓여 주던 국 냄새가 나는 것 같구나.\"", "\"I can almost smell mother's soup.\""),
    ("cameHome", "home_restless", {"curiosity": ">=40"}, -3, "\"돌아오니 좋긴 한데... 벌써 길이 그립네.\"", "\"Good to be back... yet I already miss the road.\""),
    ("cameHome", "home_plain", {}, -8, "\"{region}, 마침내 돌아왔다.\"", "\"{region}. Home at last.\""),
    # fortune / giving up / leaving
    ("madeFortune", "fortune_greedy", {"ambition": ">=40"}, -5, "\"이 정도로는 모자라. 더, 더 벌어야 해.\"", "\"Not enough. More, I need more.\""),
    ("madeFortune", "fortune_spend", {"temperance": "<=-40"}, -6, "\"돈이 생겼으니 오늘은 주막을 통째로 빌리자!\"", "\"Money in hand! Let's hire the whole inn tonight!\""),
    ("madeFortune", "fortune_give", {"compassion": ">=40"}, -4, "\"절반은 굶는 이웃들에게 나눠 줘야겠다.\"", "\"Half of it goes to the hungry neighbours.\""),
    ("madeFortune", "fortune_plain", {}, -3, "\"주머니가 두둑하니 발걸음도 가볍다.\"", "\"A full purse makes light feet.\""),
    ("gaveUp", "gave_up_bitter", {"ambition": ">=40"}, 8, "\"...이렇게 접어야 한단 말인가.\"", "\"...Must I really give it up like this?\""),
    ("gaveUp", "gave_up_calm", {"temperance": ">=40"}, -2, "\"뜻대로 안 되는 것도 삶이지.\"", "\"Not everything goes one's way. That is life.\""),
    ("gaveUp", "gave_up_plain", {}, 4, "\"다른 길을 찾아봐야겠다.\"", "\"I must find another road.\""),
    ("leftCourt", "left_guilty", {"honor": ">=40"}, 8, "\"떠나는 발걸음이 이리도 무거울 줄이야.\"", "\"I never knew leaving could weigh so much.\""),
    ("leftCourt", "left_free", {"honor": "<=-40"}, -4, "\"홀가분하다! 더 나은 주인을 찾으면 그만.\"", "\"Free at last! There are better masters than that one.\""),
    ("leftCourt", "left_plain", {}, 2, "\"이제 내 길을 간다.\"", "\"Now I go my own way.\""),
    # mourned someone dear ({b} is the dead)
    ("mourned", "mourn_weep", {"compassion": ">=40"}, 10, "\"{b}... 어찌 나를 두고 먼저 갔소.\"", "\"{b}... how could you go before me?\""),
    ("mourned", "mourn_pray", {"piety": ">=40"}, 6, "\"{b}의 넋이 조상님 곁에서 편히 쉬기를.\"", "\"May {b} rest easy beside the ancestors.\""),
    ("mourned", "mourn_drink", {"temperance": "<=-40"}, 9, "\"술을 가져와라. 오늘은 {b}의 몫까지 마시겠다.\"", "\"Bring wine. Tonight I drink {b}'s share too.\""),
    ("mourned", "mourn_vow", {"honor": ">=40"}, 7, "\"{b}, 그대와 한 약속은 내가 끝까지 지키겠소.\"", "\"{b}, I will keep the promises we made, to the end.\""),
    ("mourned", "mourn_stone", {"compassion": "<=-40"}, 3, "\"죽은 자는 죽은 자다. 갈 길이나 가자.\"", "\"The dead are dead. Let's be on our way.\""),
    ("mourned", "mourn_alone", {"sociability": "<=-40"}, 8, "\"...한동안 아무도 들이지 마라.\"", "\"...Let no one in for a while.\""),
    ("mourned", "mourn_fear", {"courage": "<=-40"}, 9, "\"{b}도 가는데, 다음은 누구 차례란 말이오.\"", "\"If even {b} could go, whose turn is next?\""),
    ("mourned", "mourn_plain", {}, 7, "\"{b}... 편히 가시오.\"", "\"Go in peace, {b}.\""),
    # outlived a nemesis or rival
    ("outlivedFoe", "foe_gloat", {"compassion": "<=-40"}, -6, "\"{b:이} 죽었다고? 하하, 하늘도 내 편이구나!\"", "\"{b} is dead? Ha! Even heaven is on my side!\""),
    ("outlivedFoe", "foe_respect", {"honor": ">=40"}, -1, "\"적이었으나 대단한 자였다. {b}, 잘 가라.\"", "\"An enemy, but a great one. Farewell, {b}.\""),
    ("outlivedFoe", "foe_pity", {"compassion": ">=40"}, 2, "\"이렇게 끝날 줄 알았다면 먼저 손을 내밀 것을.\"", "\"Had I known it would end like this, I'd have offered my hand first.\""),
    ("outlivedFoe", "foe_cheated", {"ambition": ">=40"}, 3, "\"내 손으로 끝내고 싶었거늘. {b}, 끝까지 얄밉구나.\"", "\"I wanted to finish it myself. Galling to the last, {b}.\""),
    ("outlivedFoe", "foe_plain", {}, -3, "\"{b:이} 갔구나. 묵은 체증이 내려가는 것 같군.\"", "\"So {b} is gone. Feels like an old weight lifted.\""),
]

# ---------------------------------------------------------------- habits
# quirk -> (ko, en, stress change, silver spent, place: "inn" | "market" | "outdoors" | "shrine" | "home" | "any")
HABITS = {
    "drinker": ("주막 구석에서 혼자 술잔을 기울이고 있다", "is nursing a cup alone in a corner of the inn", -4, 3, "inn"),
    "tea_lover": ("찻물을 끓이며 잎이 퍼지는 것을 지켜본다", "watches the leaves unfurl as the tea steeps", -3, 1, "any"),
    "gambler": ("투전판에 앉아 패를 쪼고 있다", "is squeezing cards at a gambling table", -2, 6, "inn"),
    "miser": ("밤새 동전을 세고 또 센다", "counts the coins again and again by night", -1, 0, "home"),
    "spendthrift": ("장터에서 쓸데없는 장신구를 잔뜩 샀다", "bought a heap of trinkets nobody needs at the market", -4, 8, "market"),
    "poet": ("길가 바위에 시 한 수를 적어 두었다", "wrote a verse on a roadside rock", -4, 0, "outdoors"),
    "bookworm": ("등잔 아래서 책장을 넘긴다", "turns pages under the lamp", -3, 0, "any"),
    "hunter": ("새벽 산에 올라 꿩을 잡아 왔다", "climbed the hills at dawn and brought back a pheasant", -4, 0, "outdoors"),
    "horse_lover": ("말 갈기를 정성껏 빗기고 있다", "is lovingly grooming a horse's mane", -3, 0, "any"),
    "blade_collector": ("대장간에서 이름난 칼을 들여다본다", "is admiring a famous blade at the smithy", -2, 2, "market"),
    "cat_person": ("길고양이들에게 생선 대가리를 나눠 준다", "is handing fish heads to the street cats", -3, 1, "any"),
    "dog_person": ("사냥개들과 들판을 뛰어다닌다", "is running the fields with the hounds", -3, 0, "outdoors"),
    "bird_watcher": ("강가에서 철새 떼를 세고 있다", "is counting a flock of birds by the river", -3, 0, "outdoors"),
    "glutton": ("이름난 국밥집에서 세 그릇째 먹고 있다", "is on a third bowl at a famous soup house", -4, 3, "inn"),
    "sweet_tooth": ("꿀떡을 한 아름 사서 아이들과 나눠 먹는다", "bought an armful of honey cakes to share with children", -3, 2, "market"),
    "early_riser": ("동트기 전에 일어나 마당을 쓴다", "rose before dawn to sweep the yard", -2, 0, "home"),
    "night_owl": ("남들 잠든 밤에 홀로 등불을 밝혔다", "lit a lamp alone while others slept", -2, 0, "any"),
    "stargazer": ("지붕에 올라 별자리를 짚어 본다", "climbed the roof to trace the constellations", -3, 0, "outdoors"),
    "devout_praying": ("사당에 향을 사르고 오래 절을 올린다", "burns incense at the shrine and bows for a long time", -4, 1, "shrine"),
    "skeptic": ("점쟁이에게 따지다가 쫓겨났다", "argued with a fortune-teller and was chased off", -1, 0, "market"),
    "superstitious": ("까마귀 울음에 길을 하루 미뤘다", "put off the road a day because a crow called", -1, 0, "any"),
    "ghost_fearer": ("밤길을 피해 해 지기 전에 숙소로 들었다", "hurried indoors before sunset to avoid the dark road", -1, 0, "inn"),
    "storyteller": ("주막 사람들에게 옛이야기를 풀어놓는다", "is spinning old tales for the inn crowd", -4, 0, "inn"),
    "gossip": ("우물가에서 남의 집 이야기를 주워듣는다", "is picking up other people's business at the well", -3, 0, "market"),
    "tight_lipped": ("들은 이야기를 아무에게도 하지 않았다", "told no one what was heard", -1, 0, "any"),
    "joker": ("장터에서 사람들을 웃겨 박수를 받았다", "had the market laughing and clapping", -4, 0, "market"),
    "solemn": ("말없이 옷매무새를 가다듬는다", "silently straightens their robes", -1, 0, "any"),
    "crude": ("주막에서 걸쭉한 농담으로 판을 뒤집었다", "turned the inn upside down with filthy jokes", -3, 1, "inn"),
    "dandy": ("포목점에서 비단 한 필을 골랐다", "picked out a bolt of silk at the draper's", -3, 6, "market"),
    "neat": ("묵는 방을 구석구석 닦았다", "scrubbed every corner of their room", -2, 0, "home"),
    "slob": ("옷 터진 줄도 모르고 낮잠을 잔다", "naps without noticing the torn sleeve", -3, 0, "any"),
    "child_lover": ("동네 아이들에게 팽이 치는 법을 가르친다", "is teaching the village children to spin tops", -4, 0, "outdoors"),
    "animal_friend": ("다친 새를 돌봐 날려 보냈다", "nursed a hurt bird and let it fly", -4, 0, "outdoors"),
    "sea_lover": ("바닷가에 앉아 파도 소리를 듣는다", "sits by the shore listening to the waves", -4, 0, "outdoors"),
    "mountain_soul": ("홀로 산마루에 올라 바람을 맞는다", "climbed a ridge alone to stand in the wind", -4, 0, "outdoors"),
    "city_bird": ("장터 한복판을 기웃거리며 구경한다", "wanders the thick of the market, looking at everything", -3, 1, "market"),
    "homesick": ("고향 쪽 하늘을 오래 바라본다", "stares a long time at the sky toward home", 1, 0, "any"),
    "far_traveler": ("지나가는 상단에게 먼 고을 소식을 묻는다", "asks a passing caravan for news of far towns", -2, 0, "market"),
    "map_maker": ("오늘 걸은 길을 지도에 옮겨 그린다", "draws today's road onto a map", -3, 0, "any"),
    "herbalist": ("길가에서 약초를 캐어 말린다", "gathers herbs by the road and dries them", -3, 0, "outdoors"),
    "craftsman": ("부서진 수레바퀴를 고쳐 주었다", "mended a broken cart wheel for someone", -3, 0, "any"),
    "musician": ("피리를 불어 지나는 이들의 발을 멈춰 세웠다", "played the flute until passers-by stopped to listen", -4, 0, "any"),
    "singer": ("취해서 노래를 부르다 손님들과 합창이 됐다", "sang drunk until the whole inn joined in", -5, 1, "inn"),
    "dancer": ("장단에 맞춰 어깨춤을 추었다", "danced a shoulder dance to the drum", -4, 0, "market"),
    "chess_player": ("바둑판 앞에서 해 지는 줄 모른다", "sits over a go board and forgets the sun", -3, 0, "inn"),
    "strategist": ("모래 위에 진법을 그려 보인다", "draws formations in the sand", -2, 0, "any"),
    "war_storyteller": ("젊은이들에게 옛 전투 이야기를 들려준다", "tells the young ones about old battles", -3, 0, "inn"),
    "hates_violence": ("싸움판을 말리러 끼어들었다", "stepped in to break up a brawl", 1, 0, "inn"),
    "battle_hungry": ("연무장에서 목검을 휘두르고 있다", "is swinging a wooden sword in the yard", -3, 0, "any"),
    "grudge_keeper": ("묵은 원한을 장부에 적어 둔다", "writes old grudges into a ledger", 1, 0, "home"),
    "forgiving": ("어제 다툰 이에게 먼저 술을 권했다", "offered a drink first to yesterday's quarrel", -3, 1, "inn"),
    "hot_tempered": ("시비를 걸어온 장사꾼과 언성을 높였다", "shouted down a trader who picked a quarrel", 2, 0, "market"),
    "patient": ("물레방아 옆에서 하염없이 기다린다", "waits endlessly beside the water wheel", -2, 0, "outdoors"),
    "fisher": ("강가에 낚싯대를 드리우고 앉았다", "sits by the river with a line in the water", -4, 0, "outdoors"),
    "flower_lover": ("창가 화분에 물을 준다", "waters the pot of flowers at the window", -3, 0, "home"),
    "collector": ("고물상에서 낡은 청동 거울을 샀다", "bought an old bronze mirror from a junk dealer", -3, 4, "market"),
    "ruin_seeker": ("무너진 성터를 둘러보고 왔다", "went to look around a fallen fort", -3, 0, "outdoors"),
    "proud_lineage": ("조상의 공적을 늘어놓았다", "recited the ancestors' deeds again", -2, 0, "inn"),
    "self_made": ("일꾼들 틈에서 짐을 함께 날랐다", "hauled loads alongside the labourers", -2, 0, "market"),
    "humble": ("칭찬을 듣고 얼굴이 빨개져 자리를 피했다", "went red at praise and slipped away", -1, 0, "any"),
    "boaster": ("멧돼지 사냥 이야기를 곰 사냥으로 부풀렸다", "turned a boar hunt into a bear hunt in the telling", -3, 0, "inn"),
    "perfectionist": ("다 쓴 편지를 처음부터 다시 썼다", "rewrote a finished letter from the start", 1, 0, "home"),
    "lazy": ("해가 중천인데 아직 이불 속이다", "is still under the blanket at noon", -3, 0, "home"),
    "hard_worker": ("쉬는 날에도 장작을 팼다", "split firewood even on a day of rest", -1, 0, "home"),
    "flatterer": ("고을 관리에게 아첨하는 말을 늘어놓았다", "heaped flattery on a town official", -1, 1, "market"),
    "blunt": ("관리의 실수를 면전에서 지적했다", "told an official his mistake to his face", 1, 0, "market"),
    "justice_seeker": ("억울하게 맞은 머슴 편을 들어 주었다", "stood up for a farmhand beaten unjustly", -2, 0, "any"),
    "schemer": ("찻집 구석에서 누군가와 귓속말을 나눴다", "whispered with someone in a corner of the tea house", -2, 2, "inn"),
    "loyal_dog": ("주군의 깃발을 손수 닦았다", "polished their lord's banner by hand", -2, 0, "any"),
    "flirt": ("주막 여각 아가씨에게 꽃을 건넸다", "handed a flower to someone at the inn", -3, 1, "inn"),
    "romantic": ("마음에 둔 이에게 보낼 편지를 썼다 지웠다 한다", "writes and erases a letter to their beloved", -1, 0, "home"),
    "shy": ("사람 많은 자리를 피해 뒷마당에 앉았다", "sat out in the back yard away from the crowd", -2, 0, "any"),
    "leader_born": ("장정들을 모아 다리를 고쳤다", "gathered the young men and fixed the bridge", -2, 0, "outdoors"),
    "loner": ("모닥불을 홀로 피우고 앉았다", "sat alone by a fire of their own", -3, 0, "outdoors"),
    "healer_heart": ("다친 나그네의 상처를 싸매 주었다", "bound a hurt traveller's wound", -3, 1, "any"),
    "cruel_streak": ("거지를 걷어차고 웃었다", "kicked a beggar and laughed", -2, 0, "market"),
    "cold_eyes": ("말없이 사람들을 지켜보았다", "watched people without a word", -1, 0, "any"),
    "sentimental": ("옛 노래를 듣고 눈시울을 붉혔다", "teared up at an old song", -2, 0, "inn"),
    "ancestor_keeper": ("조상께 올릴 제수를 장만했다", "bought offerings for the ancestors", -3, 2, "market"),
    "dream_reader": ("간밤의 꿈을 곱씹으며 하루를 점쳤다", "chewed over last night's dream to read the day", -1, 0, "any"),
    "cook": ("일행에게 그럴듯한 밥상을 차려 냈다", "laid a fine table for the company", -3, 1, "any"),
    "ascetic": ("하루를 굶으며 마음을 다스렸다", "fasted the day to still the mind", -3, 0, "shrine"),
    "cold_lover": ("눈밭에서 웃통을 벗고 수련했다", "trained bare-chested in the snow", -2, 0, "outdoors"),
    "heat_lover": ("뙤약볕 아래 낮잠을 즐겼다", "napped happily under the blazing sun", -2, 0, "outdoors"),
    "rain_walker": ("비 오는 거리를 우산 없이 걸었다", "walked the rainy street without a hat", -3, 0, "outdoors"),
    "moon_watcher": ("달을 보며 홀로 잔을 들었다", "raised a cup alone to the moon", -3, 0, "outdoors"),
    "market_haggler": ("장터에서 짚신 값을 반으로 깎았다", "haggled a pair of straw sandals down to half", -3, 1, "market"),
    "generous_host": ("지나던 나그네들을 불러 밥을 먹였다", "called in passing travellers and fed them", -3, 3, "home"),
    "lone_wolf_fighter": ("홀로 산적 둘을 쫓아냈다", "drove off two bandits alone", -2, 0, "outdoors"),
    "duelist": ("길에서 만난 무사에게 겨루기를 청했다", "asked a swordsman on the road for a bout", -2, 0, "any"),
    "coward_secret": ("큰소리를 치다가 개 짖는 소리에 놀랐다", "was boasting until a dog's bark made them jump", 1, 0, "any"),
    "calm_in_storm": ("소란 속에서도 차분히 차를 마셨다", "drank tea calmly through the uproar", -2, 0, "any"),
    "lucky_charm": ("새 부적을 사서 허리춤에 달았다", "bought a new charm and hung it at the belt", -2, 1, "market"),
    "old_soldier_habits": ("잠자리를 군막처럼 각 잡아 정돈했다", "made their bed square like a barracks", -2, 0, "home"),
    "riddle_lover": ("주막 손님들에게 수수께끼를 냈다", "posed riddles to the inn guests", -3, 0, "inn"),
    "tinkerer": ("물레방아 축을 뜯어보고 있다", "is taking apart a water wheel's axle", -3, 0, "outdoors"),
    "snake_fear": ("새끼줄을 뱀으로 알고 기겁했다", "took a coil of rope for a snake and shrieked", 2, 0, "any"),
    "swamp_born": ("늪에서 미꾸라지를 한 바구니 건졌다", "netted a basket of loaches in the marsh", -3, 0, "outdoors"),
}

# ---------------------------------------------------------------- taste talks
# tag -> list of exchanges [(speaker, ko, en), ...]; two people both liking the tag fall into it.
TASTES = {
    "wine": [[("a", "{b}, 이 고을 막걸리 맛 봤소? 술맛이 기가 막히오.", "{b}, tried the rice wine here? Remarkable."),
              ("b", "맛만 봤겠소? 벌써 세 주전자째요.", "Tried it? I'm on my third jug."),
              ("a", "하하! 그럼 넷째는 내가 사리다.", "Ha! Then the fourth is mine.")]],
    "feasts": [[("a", "다음 잔치는 언제요? 몸이 근질근질하오.", "When's the next feast? I'm itching for one."),
                ("b", "그대도 그렇소? 북소리만 들리면 어깨가 들썩이지.", "You too? My shoulders go at the first drum.")]],
    "quiet": [[("a", "...", "..."), ("b", "...", "..."),
               ("a", "좋군요. 말 없이 있어도 편한 사람은 드문데.", "Good. Rare to find someone easy to be silent with.")]],
    "crowds": [[("a", "장날 북적거리는 게 난 그렇게 좋더이다.", "I love a crowded market day."),
                ("b", "나도요! 사람 구경이 제일 재미있지.", "Me too! People are the best show.")]],
    "books": [[("a", "{b}, 손에 든 그 책... 혹시 '산해기'요?", "{b}, that book... is it the Annals of Hills and Seas?"),
               ("b", "알아보시는구려! 셋째 권까지 다 읽었소.", "You know it! I've read to the third volume."),
               ("a", "넷째 권이 내 짐 속에 있소. 바꿔 봅시다.", "The fourth is in my pack. Let's trade.")]],
    "music": [[("a", "어젯밤 그 가락, 그대가 분 피리였소?", "That tune last night, was that your flute?"),
               ("b", "들으셨소? 부끄럽구려.", "You heard? How embarrassing."),
               ("a", "부끄럽다니. 오늘은 내 장구와 맞춰 봅시다.", "Embarrassing? Tonight, let's play it with my drum.")]],
    "war_stories": [[("a", "그때 그 싸움 말이오, 내가 오른쪽을 맡았는데...", "That fight back then, I held the right flank..."),
                     ("b", "아, 그 이야기! 나도 할 말이 많소. 술 한 잔 더!", "Ah, that one! I have plenty to add. Another cup!")]],
    "swords": [[("a", "그 칼, 날이 범상치 않구려. 어느 대장간 솜씨요?", "That blade's edge is no common work. Whose forge?"),
                ("b", "북쪽 산골 노장인이 벼렸소. 한번 쥐어 보시겠소?", "An old smith in the north hills. Care to hold it?")]],
    "mountains": [[("a", "{region} 뒷산 꼭대기에서 보는 해돋이, 본 적 있소?", "Ever seen the sunrise from the peak behind {region}?"),
                   ("b", "내일 새벽에 같이 오릅시다.", "Let's climb it together at dawn tomorrow.")]],
    "night": [[("a", "다들 잠들고 나서야 숨이 쉬어지는 기분이오.", "Only when everyone sleeps can I breathe."),
               ("b", "그 마음 아오. 밤은 우리 같은 사람들 몫이지.", "I know the feeling. The night belongs to our kind.")]],
    "poetry": [[("a", "\"바람은 길을 묻지 않고...\"", "\"The wind asks no road...\""),
                ("b", "\"...물은 돌을 탓하지 않네.\" 그 시를 아시오?", "\"...the water blames no stone.\" You know that poem?"),
                ("a", "어찌 모르겠소. 오늘 밤은 시나 한 수씩 주고받읍시다.", "How could I not. Let's trade verses tonight.")]],
    "battle": [[("a", "평화도 좋지만, 솔직히 북소리가 그립지 않소?", "Peace is fine, but don't you miss the drums?"),
                ("b", "그립다마다. 칼이 녹스는 소리가 들리는 것 같소.", "Miss them? I can hear my blade rusting.")]],
    "maps": [[("a", "이 지도 보시오. {region} 동쪽 길이 잘못 그려져 있소.", "Look at this map. The road east of {region} is drawn wrong."),
              ("b", "역시! 나도 그 길에서 헤맸소. 같이 고쳐 그립시다.", "I knew it! I got lost there too. Let's redraw it together.")]],
    "fine_clothes": [[("a", "그 옷고름 매듭, 도성 유행이구려.", "That knot on your tie, the latest fashion of the capital."),
                      ("b", "눈썰미가 좋으시오. 그대 비단도 보통이 아닌데.", "Sharp eye. Your silk is no ordinary stuff either.")]],
    "justice": [[("a", "어제 관아에서 억울한 판결을 봤소. 피가 끓더이다.", "Saw an unjust verdict at the office yesterday. My blood boiled."),
                 ("b", "그냥 둘 수 없지. 함께 가서 따져 봅시다.", "We cannot let it lie. Let's go and challenge it together.")]],
    "company": [[("a", "혼자 다니는 길은 너무 쓸쓸하오.", "The road alone is too lonely."),
                 ("b", "그럼 다음 고을까지 같이 갑시다.", "Then let's go together to the next town.")]],
    "moon": [[("a", "오늘 달이 유난히 밝구려.", "The moon is especially bright tonight."),
              ("b", "이런 밤엔 잠들기 아깝지. 한 잔 하겠소?", "A shame to sleep on such a night. A cup?")]],
    "food": [[("a", "{region}에 오면 꼭 먹어야 할 게 뭔지 아시오?", "Know what you must eat in {region}?"),
              ("b", "장터 끝 집 순대국! 그대도 아는구려!", "The blood-sausage soup at the end of the market! You know it too!")]],
    "peace": [[("a", "싸움 없는 날이 오래 갔으면 좋겠소.", "I hope the days without war last long."),
               ("b", "나도 그렇소. 논밭에 사람들 웃음소리가 들리는 게 제일이지.", "As do I. Laughter in the fields is the best sound.")]],
    "markets": [[("a", "이번 장에 남녘 비단이 싸게 들어왔다더이다.", "Southern silk came in cheap this market, I hear."),
                 ("b", "벌써 들었소? 내일 아침 일찍 같이 가 봅시다.", "Heard already? Let's go early tomorrow.")]],
    "horses": [[("a", "그대 말, 다리가 참 곧구려. 어디 혈통이오?", "Your horse has fine straight legs. What line?"),
                ("b", "초원 말이오. 그대 말도 눈빛이 영리해 보이는군.", "Steppe stock. Yours has a clever eye too.")]],
    "fishing": [[("a", "{region} 개울에 쏘가리가 많다던데.", "They say the stream at {region} is full of mandarin fish."),
                 ("b", "새벽에 같이 낚싯대 드리웁시다. 누가 더 잡나 내기하고.", "Let's cast at dawn. A wager on who catches more.")]],
    "stars": [[("a", "저 별 보이시오? 저게 '장수별'이라오.", "See that star? They call it the General's Star."),
                ("b", "그 옆 희미한 게 '길손별'이지. 별 좋아하시는구려!", "And the faint one beside it is the Wayfarer. You love stars too!")]],
    "smiths": [[("a", "대장간 망치 소리만 들으면 가슴이 뛰오.", "My heart races at the sound of a smith's hammer."),
                ("b", "나도요. 쇠가 붉게 달아오르는 걸 보면 시간 가는 줄 모르지.", "Mine too. I lose time watching iron glow red.")]],
    "gossip": [[("a", "{b}, 그 소문 들었소? 글쎄 그 집 둘째가...", "{b}, did you hear? That family's second son..."),
                ("b", "쉿, 목소리 낮추시오. 더 자세히 말해 보시오!", "Shh, keep it down. Tell me everything!")]],
    "omens": [[("a", "오늘 아침에 까치가 세 번 울었소.", "A magpie called three times this morning."),
               ("b", "반가운 손님이 온다는 징조지! 그게 나였나 보오.", "A sign of a welcome guest! It must be me.")]],
    "herbs": [[("a", "이 풀 아시오? 열 내리는 데 그만이오.", "Know this herb? Nothing better for fever."),
               ("b", "알다마다. 저 너머 언덕에 더 좋은 게 많소. 같이 캐러 갑시다.", "Of course. The hill yonder has better. Let's go gather.")]],
    "rivers": [[("a", "강물 소리를 들으면 마음이 씻기는 것 같소.", "The sound of the river washes the heart."),
                ("b", "그래서 나는 늘 물가에 자리를 잡소.", "That's why I always camp by the water.")]],
    "crafts": [[("a", "이 상자 이음새 좀 보시오. 못 하나 안 썼소.", "Look at this box's joints. Not a single nail."),
                ("b", "허, 대단한 솜씨요! 나도 하나 배우고 싶구려.", "Remarkable work! I'd like to learn it.")]],
    "cities": [[("a", "도성의 밤거리 불빛, 본 적 있소?", "Ever seen the capital's streets lit at night?"),
                ("b", "본 적 있지. 그 소란이 그리울 때가 있소.", "I have. Sometimes I miss the bustle.")]],
    "jokes": [[("a", "스님이 주막에 들어갔는데 말이오...", "So a monk walks into an inn..."),
               ("b", "하하하! 끝까지 듣기도 전에 웃음이 나오.", "Hahaha! I'm laughing before you finish.")]],
    "tea": [[("a", "이 찻잎 향 맡아 보시오. 첫물 잎이오.", "Smell these leaves. First flush."),
             ("b", "귀한 걸... 물은 너무 끓이지 맙시다.", "A rare thing... let's not boil the water too hot.")]],
    "cats": [[("a", "어, 그 고양이가 그대를 따라다니는구려.", "Oh, that cat follows you around."),
              ("b", "어젯밤부터 이러오. 그대 무릎에도 앉고 싶은가 보오.", "Since last night. Looks like it wants your lap too.")]],
    "order": [[("a", "짐은 크기 순서대로 싸야 마음이 놓이오.", "I can only rest when the packs are packed by size."),
               ("b", "그렇지! 흐트러진 건 못 참지.", "Exactly! I can't stand disorder.")]],
    "hard_work": [[("a", "땀 흘린 날 먹는 밥이 제일 맛있소.", "Food tastes best after a day of sweat."),
                   ("b", "맞는 말이오. 내일도 일찍 일어납시다.", "True words. Let's rise early again tomorrow.")]],
    "strategy": [[("a", "{region}을 친다면 그대는 어느 길로 가겠소?", "If you were to take {region}, which road would you take?"),
                  ("b", "강을 끼고 돌아 뒤를 치겠소. 그대는?", "Round by the river and hit the rear. You?"),
                  ("a", "...같은 생각이오. 우리 말이 잘 통하는구려.", "...The same. We think alike.")]],
    "children": [[("a", "애들 웃음소리만 들으면 시름이 사라지오.", "Children's laughter chases my worries away."),
                  ("b", "나도요. 오늘 장터에서 엿 한 봉지 사 줬소.", "Mine too. I bought them a bag of taffy today.")]],
    "hunting": [[("a", "이 산에 큰 멧돼지가 산다더이다.", "They say a great boar lives on this mountain."),
                 ("b", "내일 같이 몰아 봅시다. 활은 내가 쏘리다.", "Let's drive it together tomorrow. I'll take the bow.")]],
    "prayer": [[("a", "새벽 기도를 같이 올리시겠소?", "Will you join me for dawn prayer?"),
                ("b", "기꺼이. 함께 비는 소원은 하늘에 더 잘 닿는다 하지요.", "Gladly. Wishes made together reach heaven better.")]],
    "far_lands": [[("a", "바다 건너 땅을 밟아 봤소?", "Have you stood on land across the sea?"),
                   ("b", "아직. 하지만 언젠가는 꼭. 그대는?", "Not yet. But one day surely. You?"),
                   ("a", "나도 꿈만 꾸오. 같이 배를 구해 봅시다.", "Only dreams, for me too. Let's find a ship together.")]],
    "ruins": [[("a", "{region} 북쪽 무너진 성터 아시오? 밤에 불빛이 보인다던데.", "Know the fallen fort north of {region}? They say lights show at night."),
               ("b", "가 봐야겠군! 혼자는 좀 그렇고... 같이 가겠소?", "We must go! Alone is a bit much... will you come?")]],
    "go": [[("a", "한 판 두시겠소?", "A game of go?"),
            ("b", "기다리던 말이오. 흑을 잡으시오.", "Just what I was waiting for. You take black.")]],
    "duels": [[("a", "그대 손목 쓰는 걸 보니 칼 좀 쓰는구려.", "The way you move your wrist, you know a blade."),
               ("b", "알아보는 걸 보니 그대도 그렇구려. 내일 아침 목검으로 한 판?", "It takes one to know. A bout with wooden swords at dawn?")]],
    "sea": [[("a", "바다 냄새가 나니 살 것 같소.", "The smell of the sea and I come alive."),
             ("b", "파도 소리 없이는 잠이 안 오지.", "No sleep without the sound of waves.")]],
    "home": [[("a", "고향 집 앞 감나무가 지금쯤 붉었겠지.", "The persimmon tree at home must be red by now."),
              ("b", "그 말 들으니 나도 고향 생각이 나는구려.", "Hearing that, I think of home too.")]],
}


def condition(spec):
    out = {}
    for facet, rule in spec.items():
        if rule.startswith(">="):
            out = {"facet": facet, "min": int(rule[2:])}
        else:
            out = {"facet": facet, "max": int(rule[2:])}
    return [out] if out else []


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    root = os.path.join(args.content, "core")
    for folder in ("reactions", "habits"):
        directory = os.path.join(root, folder)
        if os.path.isdir(directory):
            for name in os.listdir(directory):
                if name.endswith(".json"):
                    os.remove(os.path.join(directory, name))
    talks = os.path.join(root, "talks")
    if os.path.isdir(talks):
        for name in os.listdir(talks):
            if name.startswith("taste_") and name.endswith(".json"):
                os.remove(os.path.join(talks, name))

    seen = set()
    for (memory, rid, spec, stress, ko, en) in REACTIONS:
        assert rid not in seen, rid
        seen.add(rid)
        write(os.path.join(root, "reactions", f"{rid}.json"), {
            "id": f"core:reaction/{rid}",
            "memory": re.sub(r"(?<!^)([A-Z])", r"_\1", memory).lower(),
            "facets": condition(spec),
            "stress": stress,
            "text": {"ko": ko, "en": en},
        })

    quirks = {n[:-5] for n in os.listdir(os.path.join(root, "quirks")) if n.endswith(".json")}
    assert set(HABITS) <= quirks, set(HABITS) - quirks
    missing = quirks - set(HABITS)
    assert not missing, missing
    for qid, (ko, en, stress, silver, place) in HABITS.items():
        write(os.path.join(root, "habits", f"{qid}.json"), {
            "id": f"core:habit/{qid}",
            "quirk": f"core:quirk/{qid}",
            "text": {"ko": ko, "en": en},
            "stress": stress,
            "silver": silver,
            "place": place,
        })

    count = 0
    for tag, exchanges in TASTES.items():
        for i, lines in enumerate(exchanges):
            count += 1
            write(os.path.join(talks, f"taste_{tag}_{i + 1}.json"), {
                "id": f"core:talk/taste_{tag}_{i + 1}",
                "tone": "taste",
                "likes": [tag],
                "weight": 2,
                "lines": [{"speaker": s, "text": {"ko": ko, "en": en}} for (s, ko, en) in lines],
            })

    print(f"behaviour: {len(REACTIONS)} reactions, {len(HABITS)} habits, {count} taste talks")


if __name__ == "__main__":
    main()
