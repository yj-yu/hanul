#!/usr/bin/env python3
"""Generate the artifact content of the core pack: crafted item kinds, the patterns artisans make, the titles famous
pieces earn and the artifact events (the rise, the finished work, inspiration, old claims, rivals, thieves, appraisers).

    python3 tools/relics/content.py --content content

Edit this file, not the JSON. Korean is the source text; the English is written to read as English, not as a
translation. Tokens: {subject} {other} {artifact} in events; {region} {maker} {house} {holder} in titles. Korean text
puts only particles that do not change with the last sound (의, 에, 에게, 와 함께는 피한다) right after a token.
"""

import argparse
import json
import os
import re

NS = "core"


def L(ko, en):
    return {"ko": ko, "en": en}


# ---------------------------------------------------------------- crafted item kinds and their patterns

# (key, slot, names, description, stats, craft names, silver, days, ability)
CRAFTS = [
    ("ring_sword", "weapon", L("환두대도", "Ring-Pommel Blade"),
     L("고리 자루에 용을 새긴 긴 칼. 칼날의 물결무늬가 대장장이의 손을 말해 준다.",
       "A long blade with a dragon coiled in its ring pommel; the ripples in the steel are the smith's signature."),
     {"attackPercent": 6, "abilities": {"valour": 2}, "value": 180, "prestige": 2},
     L("환두대도를 벼린다", "Forge a ring-pommel blade"), 120, 18, "valour"),
    ("horn_bow", "weapon", L("각궁", "Horn-Backed Bow"),
     L("물소 뿔과 쇠심줄을 겹겹이 붙여 만든 짧은 활. 당기면 사람의 숨처럼 운다.",
       "A short bow of water-ox horn and sinew, glued layer on layer; drawn, it sighs like a living breath."),
     {"attackPercent": 5, "abilities": {"valour": 1, "command": 1}, "value": 160, "prestige": 2},
     L("각궁을 짓는다", "Build a horn-backed bow"), 110, 24, "valour"),
    ("moon_glaive", "weapon", L("월도", "Moon Glaive"),
     L("초승달처럼 휜 날을 긴 자루에 단 언월도. 휘두르면 달빛이 남는다.",
       "A crescent blade on a long haft; where it swings, a trail of moonlight lingers."),
     {"attackPercent": 7, "hpPercent": 2, "value": 200, "prestige": 2},
     L("월도를 벼린다", "Forge a moon glaive"), 140, 22, "valour"),
    ("lacquer_lamellar", "armour", L("옻칠 찰갑", "Lacquered Lamellar"),
     L("옻칠한 비늘 조각 수백 장을 비단 끈으로 엮은 갑옷.", "Hundreds of lacquered scales laced together with silk cord."),
     {"hpPercent": 8, "defense": 2, "value": 220, "prestige": 2},
     L("찰갑을 엮는다", "Lace a suit of lamellar"), 150, 28, "command"),
    ("gilded_helm", "armour", L("금동 투구", "Gilt-Bronze Helm"),
     L("봉황 깃을 꽂은 금동 투구. 멀리서도 장수가 어디 있는지 알 수 있다.",
       "A gilt-bronze helm crested with phoenix plumes; the whole field can see where its general stands."),
     {"hpPercent": 5, "defense": 1, "abilities": {"charm": 1}, "value": 200, "prestige": 3},
     L("금동 투구를 두드린다", "Beat out a gilt-bronze helm"), 140, 20, "command"),
    ("war_banner", "trinket", L("오방 군기", "Banner of the Five Quarters"),
     L("다섯 방위의 짐승을 수놓은 군기. 펄럭이는 소리에 병사들이 발을 맞춘다.",
       "A war banner sewn with the beasts of the five quarters; soldiers fall into step at the sound of it."),
     {"abilities": {"command": 3}, "value": 150, "prestige": 3},
     L("군기를 수놓는다", "Embroider a war banner"), 100, 16, "command"),
    ("jade_seal", "trinket", L("옥새", "Jade Seal"),
     L("호랑이 손잡이를 깎은 푸른 옥 도장. 찍는 문서마다 무게가 실린다.",
       "A seal of green jade with a tiger-shaped grip; every page it marks carries weight."),
     {"abilities": {"governance": 3}, "value": 170, "prestige": 3},
     L("옥새를 새긴다", "Carve a jade seal"), 110, 20, "governance"),
    ("bronze_mirror", "trinket", L("청동 거울", "Bronze Mirror"),
     L("뒷면에 별자리를 새긴 거울. 앞면은 얼굴을, 뒷면은 앞날을 비춘다고 한다.",
       "A mirror with the stars cast on its back; they say the front shows your face and the back your future."),
     {"abilities": {"wisdom": 2, "charm": 1}, "value": 150, "prestige": 2},
     L("청동 거울을 붓는다", "Cast a bronze mirror"), 90, 18, "wisdom"),
    ("ward_pouch", "trinket", L("부적 주머니", "Warding Pouch"),
     L("이름난 무당이 주문을 수놓은 비단 주머니. 안에 무엇이 들었는지는 아무도 모른다.",
       "A silk pouch stitched with charms by a famous shaman; no one knows what lies inside."),
     {"abilities": {"valour": 1, "wisdom": 1}, "value": 110, "prestige": 1},
     L("부적 주머니를 짓는다", "Stitch a warding pouch"), 70, 12, "wisdom"),
    ("incense_burner", "treasure", L("박산 향로", "Mountain Censer"),
     L("신선이 사는 산을 본뜬 향로. 연기가 봉우리 사이로 구름처럼 흐른다.",
       "A censer cast as the mountain of the immortals; its smoke drifts between the peaks like cloud."),
     {"value": 260, "prestige": 4},
     L("향로를 붓는다", "Cast a mountain censer"), 160, 26, "charm"),
    ("painted_screen", "treasure", L("일월 병풍", "Screen of Sun and Moon"),
     L("해와 달, 다섯 봉우리를 그린 열두 폭 병풍. 왕좌 뒤에 두는 그림이다.",
       "A twelve-panel screen of sun, moon and five peaks, painted to stand behind a throne."),
     {"value": 300, "prestige": 5},
     L("병풍을 그리게 한다", "Have a screen painted"), 180, 30, "charm"),
    ("golden_diadem", "treasure", L("금관", "Golden Diadem"),
     L("사슴뿔과 나뭇가지 모양 장식에 곱은옥을 매단 금관.", "A crown of gold antlers and branches hung with curved jade."),
     {"value": 420, "prestige": 6},
     L("금관을 짓는다", "Craft a golden diadem"), 250, 32, "charm"),
    ("temple_bell", "treasure", L("신종", "Temple Bell"),
     L("한 번 치면 세 고을이 듣는다는 큰 종. 소리 끝에 아이 울음 같은 떨림이 남는다.",
       "A great bell heard in three towns at a single stroke; its last note trembles like a child's cry."),
     {"value": 320, "prestige": 5},
     L("신종을 붓는다", "Cast a temple bell"), 200, 34, "governance"),
    ("star_chart_scroll", "treasure", L("천문 두루마리", "Scroll of the Heavens"),
     L("하늘의 별 천사백을 옮겨 그린 두루마리.", "A scroll that maps fourteen hundred stars of the night sky."),
     {"value": 240, "prestige": 4},
     L("천문도를 그리게 한다", "Commission a star chart"), 150, 26, "wisdom"),
]

# ---------------------------------------------------------------- titles

WEAPON_ARMS = ["weapon", "armour", "mount", "trinket"]
TITLES = [
    # (key, when, ko, en, slots)
    ("breaker_of", "victory", "{region}의 파쇄자", "Breaker of {region}", ["weapon"]),
    ("red_wind", "victory", "{region}의 붉은 바람", "The Red Wind of {region}", ["weapon"]),
    ("thunder_over", "victory", "{region} 하늘의 천둥", "Thunder over {region}", ["weapon", "trinket"]),
    ("last_light", "victory", "{region}의 마지막 빛", "Last Light at {region}", []),
    ("unbroken_wall", "victory", "{region}의 무너지지 않는 벽", "The Unbroken Wall of {region}", ["armour"]),
    ("hooves", "victory", "{region}을 건넌 발굽", "The Hooves That Crossed {region}", ["mount"]),
    ("victor", "victory", "{region} 싸움의 증인", "Witness of {region}", []),
    ("masterwork", "crafted", "{maker}의 걸작", "{maker}'s Masterwork", []),
    ("dream", "crafted", "{maker}의 꿈", "The Dream of {maker}", []),
    ("song_of_hands", "crafted", "{maker} 손끝의 노래", "Song of {maker}'s Hands", []),
    ("last_flame", "crafted", "{maker}의 마지막 불꽃", "{maker}'s Last Flame", ["weapon", "armour"]),
    ("frost_quench", "crafted", "{maker}의 서리 담금질", "{maker}'s Frost-Quench", ["weapon"]),
    ("vow", "crafted", "{maker}의 맹세", "The Vow of {maker}", []),
    ("ward_of_house", "heirloom", "{house} 가문의 수호", "Ward of House {house}", []),
    ("legacy", "heirloom", "{house}의 유산", "The Legacy of {house}", []),
    ("soul_of_house", "heirloom", "{house}의 혼", "The Soul of {house}", []),
    ("through_ages", "heirloom", "{house} 대대로", "{house} Through the Ages", ["treasure", "trinket"]),
    ("shadow", "renown", "{holder}의 그림자", "{holder}'s Shadow", WEAPON_ARMS),
    ("star", "renown", "{holder}의 별", "The Star of {holder}", []),
    ("old_friend", "renown", "{holder}의 오랜 벗", "{holder}'s Old Friend", WEAPON_ARMS),
    ("pride", "renown", "{holder}의 자랑", "Pride of {holder}", ["treasure"]),
    ("namesake", "renown", "{holder}의 이름", "Namesake of {holder}", []),
]

# ---------------------------------------------------------------- events


def eff(kind, amount=None, ability=None):
    e = {"kind": kind}
    if amount is not None:
        e["amount"] = amount
    if ability:
        e["ability"] = ability
    return e


def opt(ko, en, effects=(), traits=None, against=None, check=None, failure=None, success_text=None, failure_text=None, next_=None):
    o = {"names": L(ko, en)}
    if effects:
        o["effects"] = list(effects)
    if traits:
        o["traits"] = traits
    if against:
        o["against"] = against
    if check:
        o["check"] = check
    if failure:
        o["failure"] = list(failure)
    if success_text:
        o["successText"] = L(*success_text)
    if failure_text:
        o["failureText"] = L(*failure_text)
    if next_:
        o["next"] = next_
    return o


def nxt_art(key, days=6):
    return {"event": f"{NS}:event/{key}", "days": days, "odds": 100}


def check(ability, difficulty, traits=None):
    c = {"ability": ability, "difficulty": difficulty}
    if traits:
        c["traits"] = traits
    return c


EVENTS = [
    # ---- fired by the system
    dict(key="artifact_rises", subject="anyone", tone="relief", art="hall",
         names=L("이름이 퍼지다", "A Name Spreads"),
         text=L("저잣거리 이야기꾼들이 {artifact} 이야기를 하기 시작했습니다. 이제 사람들은 그 물건을 보면 {subject}의 이름을 떠올립니다. 이 명성을 어떻게 기리겠습니까?",
                "Storytellers in the market have begun to speak of {artifact}. People who see it now think of {subject}. How will you honour its growing name?"),
         options=[
             opt("이름 짓는 잔치를 연다", "Hold a naming feast",
                 [eff("treasury", -60), eff("prestige", 6), eff("artifact_title"), eff("artifact_renown", 5)],
                 traits={"ambitious": 3, "charming": 2}, against=["greedy"],
                 success_text=("술잔이 돌고, 시인들이 새 이름을 노래했습니다.", "Cups went round and the poets sang its new name.")),
             opt("사당에 올려 조상께 고한다", "Present it at the ancestral shrine",
                 [eff("stress", -6), eff("artifact_renown", 10), eff("fame", 2)],
                 traits={"pious": 4, "loyal": 2},
                 success_text=("향 연기 속에서 물건이 한층 무거워진 듯했습니다.", "In the incense smoke the piece seemed to grow heavier, as if it had been heard.")),
             opt("떠들썩하게 굴지 않는다", "Let the stories tell themselves",
                 [eff("stress", -2)], traits={"cautious": 3, "kind": 1}),
         ]),
    dict(key="artifact_finished", subject="anyone", tone="relief", art="forge", other="friend",
         names=L("완성된 작품", "The Finished Work"),
         text=L("공방에서 기별이 왔습니다. 맡긴 작품 {artifact}이 마침내 완성되어 {subject} 앞에 놓였습니다. 만든 이가 숨을 죽이고 반응을 기다립니다.",
                "Word comes from the workshop: {artifact} is finished at last and laid before {subject}. Its maker holds their breath, waiting."),
         options=[
             opt("대전에 내걸고 모두에게 보인다", "Display it in the great hall",
                 [eff("prestige", 5), eff("artifact_renown", 6)], traits={"ambitious": 3, "charming": 2}),
             opt("만든 이에게 상을 내린다", "Reward the maker richly",
                 [eff("silver", -40), eff("relation_other", 15), eff("artifact_renown", 3)], traits={"kind": 4, "loyal": 2}, against=["greedy"]),
             opt("흠을 찾아 다시 손보게 한다", "Find the flaw and send it back",
                 [eff("relation_other", -8), eff("artifact_renown", 12), eff("stress", 2)], traits={"stubborn": 3, "cruel": 2},
                 check=check("wisdom", 45, {"scholarly": 15}),
                 failure=[eff("relation_other", -15), eff("stress", 4)],
                 success_text=("과연 숨은 흠이 있었고, 고쳐진 작품은 전보다 빛났습니다.", "There was a hidden flaw after all, and the mended work shines brighter than before."),
                 failure_text=("흠은 없었습니다. 장인은 모욕을 받았다며 이를 갈았습니다.", "There was no flaw. The artisan takes it as an insult and does not forget.")),
         ]),
    dict(key="artifact_inspired", subject="ruler", tone="neutral", art="forge", other="friend",
         names=L("장인의 영감", "An Artisan's Inspiration"),
         text=L("{other}이 밤새 그린 도안을 들고 찾아왔습니다. 꿈에서 본 것을 만들고 싶다며, 재료와 시간을 내려 달라고 {subject}에게 청합니다.",
                "{other} arrives clutching drawings made through the night. They have seen something in a dream and beg {subject} for the materials and time to make it real."),
         options=[
             opt("아낌없이 내린다", "Spare no expense",
                 [eff("treasury", -240), eff("commission", 2), eff("relation_other", 12)], traits={"ambitious": 3, "charming": 1}, against=["greedy"]),
             opt("넉넉히 내린다", "Grant a generous sum",
                 [eff("treasury", -120), eff("commission", 1), eff("relation_other", 6)], traits={"kind": 2, "scholarly": 2}),
             opt("작게 시작해 보라고 한다", "Let them start small",
                 [eff("treasury", -50), eff("commission", 0)], traits={"cautious": 3}),
             opt("헛된 꿈이라며 돌려보낸다", "Dismiss it as an idle dream",
                 [eff("relation_other", -12), eff("stress", -1)], traits={"greedy": 4, "stubborn": 2}),
         ]),
    dict(key="artifact_old_claim", subject="anyone", tone="trouble", art="hall", other="rival",
         names=L("옛 주인의 요구", "The Old Owner's Demand"),
         text=L("{other}이 사람을 보내왔습니다. {artifact}은 본래 자기 가문의 것이니 돌려달라는 전갈입니다. 거절하면 원한이 남을 것입니다.",
                "{other} has sent an envoy. {artifact}, they say, belonged to their house long before it came to {subject}, and they want it back. A refusal will not be forgotten."),
         options=[
             opt("돌려준다", "Return it",
                 [eff("artifact_give"), eff("relation_other", 30), eff("prestige", -4)], traits={"kind": 4, "loyal": 2, "pious": 1}, against=["greedy", "ambitious"]),
             opt("값을 치르고 지킨다", "Pay them for their claim",
                 [eff("silver", -80), eff("relation_other", 5)], traits={"cautious": 3, "charming": 1},
                 check=check("charm", 50, {"charming": 15}),
                 failure=[eff("silver", -80), eff("relation_other", -10)],
                 success_text=("상대는 은을 받고 물러갔습니다. 한동안은 조용할 것입니다.", "They took the silver and withdrew. It will be quiet for a while."),
                 failure_text=("은은 받아 갔지만, 그 집안 사람들은 여전히 뒤에서 수군댑니다.", "They took the silver, and still they mutter behind your back.")),
             opt("단호히 거절한다", "Refuse outright",
                 [eff("relation_other", -25), eff("prestige", 2)], traits={"stubborn": 4, "ambitious": 2, "brave": 1}),
         ]),
    # ---- drawn by a court
    dict(key="artifact_coveted", subject="anyone", tone="trouble", art="hall", other="rival",
         names=L("탐내는 눈길", "A Covetous Eye"),
         text=L("연회에서 {other}의 눈이 줄곧 {artifact}에 머물렀습니다. 이윽고 {other}이 다가와, 그만한 물건은 자기 같은 사람에게 어울린다고 웃으며 말합니다.",
                "All through the banquet {other}'s eyes kept drifting to {artifact}. At last they lean in and remark, with a smile, that such a thing would suit someone like them far better."),
         options=[
             opt("선물로 내어 준다", "Give it to them",
                 [eff("artifact_give"), eff("relation_other", 35), eff("stress", 3)], traits={"kind": 4, "charming": 1}, against=["greedy"]),
             opt("농담으로 받아넘긴다", "Laugh it off",
                 [eff("relation_other", 2)], traits={"charming": 3, "cautious": 1},
                 check=check("charm", 45, {"charming": 15}),
                 failure=[eff("relation_other", -10), eff("stress", 2)],
                 success_text=("좌중이 웃었고, {other}도 따라 웃을 수밖에 없었습니다.", "The hall laughed, and {other} had no choice but to laugh along."),
                 failure_text=("농담이 어설펐습니다. {other}의 얼굴이 굳었습니다.", "The jest fell flat. {other}'s face hardened.")),
             opt("감히 탐내느냐고 꾸짖는다", "Rebuke their presumption",
                 [eff("relation_other", -20), eff("prestige", 2)], traits={"cruel": 3, "stubborn": 2, "ambitious": 1}),
         ]),
    dict(key="artifact_night_thief", subject="anyone", tone="trouble", art="night",
         names=L("밤손님", "A Thief in the Night"),
         text=L("깊은 밤, 보물고 쪽에서 기와 밟는 소리가 들립니다. 누군가 {artifact}을 노리고 있습니다.",
                "Deep in the night comes the creak of a foot on roof tiles above the vault. Someone has come for {artifact}."),
         options=[
             opt("직접 칼을 들고 뛰쳐나간다", "Seize a blade and rush out",
                 [eff("fame", 4), eff("artifact_renown", 6)], traits={"brave": 5},
                 check=check("valour", 50, {"brave": 10}),
                 failure=[eff("artifact_lose"), eff("stress", 8)],
                 success_text=("도둑은 담장을 넘다 붙잡혔습니다. 이 일로 물건의 이름이 더 퍼졌습니다.", "The thief was caught halfway over the wall, and the tale only adds to the piece's fame."),
                 failure_text=("그림자는 지붕 너머로 사라졌고, 물건도 함께 사라졌습니다.", "The shadow vanished over the rooftops, and the piece went with it.")),
             opt("경비를 깨워 길목을 막게 한다", "Rouse the guards to seal the gates",
                 [eff("treasury", -20)], traits={"cautious": 4, "loyal": 1},
                 check=check("command", 40),
                 failure=[eff("artifact_lose"), eff("stress", 5)],
                 success_text=("문을 모두 막자 도둑은 빈손으로 달아났습니다.", "With every gate shut, the thief fled empty-handed."),
                 failure_text=("경비가 우왕좌왕하는 사이 도둑은 유유히 빠져나갔습니다.", "While the guards blundered about, the thief slipped quietly away.")),
             opt("잠든 척하고 함정을 놓는다", "Feign sleep and spring a trap",
                 [eff("stress", -2), eff("artifact_renown", 4)], traits={"scholarly": 2, "cruel": 2},
                 check=check("wisdom", 55, {"scholarly": 10}),
                 failure=[eff("artifact_lose"), eff("stress", 6)],
                 success_text=("도둑은 가짜 상자를 안고 함정에 빠졌습니다.", "The thief walked straight into the trap, hugging a decoy chest."),
                 failure_text=("도둑은 함정을 꿰뚫어 보고 진짜를 가져갔습니다.", "The thief saw through the trap and took the real thing.")),
         ]),
    dict(key="artifact_appraiser", subject="anyone", tone="neutral", art="hall",
         names=L("떠돌이 감정사", "The Wandering Appraiser"),
         text=L("천하의 보물을 보고 다닌다는 늙은 감정사가 {artifact}을 보게 해 달라고 청합니다. 그의 말 한마디에 값이 오르기도 내리기도 한다고 합니다.",
                "An old appraiser who claims to have seen every treasure under heaven asks to examine {artifact}. They say a single word from him can make or break a piece's name."),
         options=[
             opt("후히 대접하고 보여 준다", "Host him well and let him look",
                 [eff("silver", -30), eff("artifact_renown", 15)], traits={"charming": 2, "scholarly": 3}, against=["greedy"],
                 success_text=("감정사는 물건을 한참 들여다보더니, 이런 것은 백 년에 하나라고 말했습니다.", "He studied it a long while, then declared that such a piece comes once in a hundred years.")),
             opt("그의 안목을 시험한다", "Test his eye first",
                 [eff("artifact_renown", 20), eff("fame", 2)], traits={"stubborn": 2, "scholarly": 2},
                 check=check("wisdom", 55, {"scholarly": 15}),
                 failure=[eff("artifact_renown", -8), eff("stress", 3)],
                 success_text=("감정사는 시험을 알아채고 껄껄 웃더니, 물건과 주인을 함께 칭송했습니다.", "He saw through the test, laughed, and praised both the piece and its owner."),
                 failure_text=("감정사는 기분이 상해 떠나며, 별것 아닌 물건이라고 소문을 냈습니다.", "Offended, he left and told everyone the thing was nothing special.")),
             opt("들이지 않는다", "Turn him away",
                 [], traits={"cautious": 3, "greedy": 1}),
         ]),
    dict(key="artifact_poet", subject="anyone", tone="relief", art="hall",
         names=L("시인의 노래", "A Poet's Song"),
         text=L("이름난 시인이 {artifact}을 두고 노래를 짓고 싶다고 합니다. 노래가 퍼지면 물건도 {subject}도 오래 기억될 것입니다.",
                "A celebrated poet wishes to write a song about {artifact}. If it catches on, both the piece and {subject} will be remembered for a long time."),
         options=[
             opt("후원하고 노래를 퍼뜨리게 한다", "Be the poet's patron",
                 [eff("silver", -50), eff("artifact_renown", 18), eff("prestige", 3)], traits={"charming": 3, "ambitious": 2}, against=["greedy"]),
             opt("함께 시를 짓는다", "Compose the verses together",
                 [eff("artifact_renown", 12), eff("stress", -4)], traits={"scholarly": 4, "charming": 1},
                 check=check("charm", 50, {"scholarly": 10, "charming": 10}),
                 failure=[eff("stress", 4), eff("fame", -2)],
                 success_text=("두 사람이 지은 노래는 그해 가을 저잣거리마다 불렸습니다.", "The song you made together was sung in every market that autumn."),
                 failure_text=("{subject}이 보탠 구절이 웃음거리가 되었습니다.", "The lines {subject} added became a joke in the taverns.")),
             opt("노래는 사양한다", "Decline the honour", [eff("stress", -1)], traits={"cautious": 2, "stubborn": 1}),
         ]),
    dict(key="artifact_cracked", subject="anyone", tone="trouble", art="forge",
         names=L("가느다란 금", "A Hairline Crack"),
         text=L("아침 햇빛 아래에서 {artifact}에 가느다란 금이 간 것이 보입니다. 불길한 징조라고 수군대는 이들도 있습니다.",
                "In the morning light a hairline crack shows on {artifact}. Some at court are already whispering that it is an ill omen."),
         options=[
             opt("최고의 장인을 불러 고친다", "Summon the finest restorer",
                 [eff("silver", -60), eff("artifact_renown", 4)], traits={"cautious": 3, "greedy": -2},
                 success_text=("금은 감쪽같이 사라졌고, 고친 자국마저 무늬처럼 보였습니다.", "The crack vanished; even the mend looks like part of the design.")),
             opt("직접 살펴 고칠 길을 찾는다", "Study it yourself",
                 [eff("artifact_renown", 8), eff("ability", 1, "wisdom")], traits={"scholarly": 4, "stubborn": 2},
                 check=check("wisdom", 55, {"scholarly": 15}),
                 failure=[eff("artifact_renown", -15), eff("stress", 5)],
                 success_text=("옛 기록에서 같은 금이 간 보물을 고친 법을 찾아냈습니다.", "In an old record you find how a treasure with the same crack was once restored."),
                 failure_text=("손을 대자 금이 더 길게 번졌습니다.", "At your touch the crack runs longer.")),
             opt("상서로운 징조라고 선포한다", "Proclaim it a lucky sign",
                 [eff("prestige", 2)], traits={"charming": 3, "ambitious": 2},
                 check=check("charm", 50, {"charming": 15, "pious": 5}),
                 failure=[eff("prestige", -4), eff("stress", 3)],
                 success_text=("하늘이 물건에 표식을 남겼다는 말이 퍼졌습니다.", "Word spreads that heaven itself has marked the piece."),
                 failure_text=("아무도 믿지 않았고, 수군거림만 커졌습니다.", "Nobody believes it, and the whispers only grow louder.")),
         ]),
    dict(key="artifact_dream", subject="anyone", tone="neutral", art="shrine",
         names=L("물건이 꾸게 한 꿈", "A Dream of the Piece"),
         text=L("{subject}은 밤마다 같은 꿈을 꿉니다. 꿈속에서 {artifact}이 낯선 목소리로 무언가를 청합니다.",
                "Night after night {subject} dreams the same dream: {artifact} speaks in a stranger's voice and asks for something."),
         options=[
             opt("산속 사당에 바쳐 잠재운다", "Lay it before a mountain shrine for a night",
                 [eff("stress", -8), eff("artifact_renown", 10)], traits={"pious": 5, "cautious": 1}),
             opt("꿈이 시키는 대로 길을 나선다", "Follow where the dream leads",
                 [eff("fame", 3), eff("artifact_renown", 14)], traits={"wanderer": 5, "brave": 2},
                 check=check("valour", 45, {"brave": 10, "wanderer": 10}),
                 failure=[eff("stress", 6), eff("silver", -20)],
                 success_text=("꿈에서 본 고갯마루에서 오래된 비석을 찾았습니다. 거기 물건의 옛 이름이 새겨져 있었습니다.", "At the pass from your dream you find an old stele carved with the piece's forgotten name."),
                 failure_text=("길을 잃고 헤매다 빈손으로 돌아왔습니다.", "You lose your way and come home with nothing but sore feet.")),
             opt("한낱 꿈이라 여긴다", "It is only a dream", [eff("stress", 3)], traits={"stubborn": 3, "scholarly": 1}),
         ]),
    # ---- the road
    dict(key="road_artifact_bandits", subject="road", tone="trouble", art="road",
         names=L("물건을 노린 패거리", "Bandits Who Know What You Carry"),
         text=L("길목에서 무리가 앞을 막습니다. 두목이 {artifact}을 가리키며, 그것만 내놓으면 목숨은 살려 주겠다고 합니다.",
                "A gang blocks the road ahead. Their leader points at {artifact}: hand it over, and you may keep your life."),
         options=[
             opt("칼을 뽑는다", "Draw steel",
                 [eff("fame", 5), eff("artifact_renown", 10)], traits={"brave": 5, "cruel": 1},
                 check=check("valour", 55, {"brave": 10}),
                 failure=[eff("artifact_lose"), eff("stress", 10)],
                 success_text=("두목이 쓰러지자 무리는 흩어졌습니다. 이 싸움 이야기가 다음 고을에 먼저 닿았습니다.", "Their leader fell and the rest scattered. The tale reached the next town before you did."),
                 failure_text=("정신을 차려 보니 물건은 사라지고 없었습니다.", "When you come to, the piece is gone.")),
             opt("말로 구슬린다", "Talk your way through",
                 [eff("stress", -2)], traits={"charming": 4, "cautious": 1},
                 check=check("charm", 50, {"charming": 15}),
                 failure=[eff("silver", -40), eff("stress", 4)],
                 success_text=("두목은 결국 껄껄 웃으며 길을 내주었습니다.", "In the end their leader roared with laughter and stepped aside."),
                 failure_text=("물건은 지켰지만 주머니는 털렸습니다.", "You keep the piece, but they empty your purse.")),
             opt("내어 주고 살길을 찾는다", "Hand it over", [eff("artifact_lose"), eff("stress", 6)], traits={"cautious": 3}, against=["brave", "stubborn"]),
         ]),
    dict(key="road_artifact_shrine", subject="road", tone="relief", art="shrine",
         names=L("길가 사당의 노파", "The Old Woman at the Wayside Shrine"),
         text=L("길가 사당을 지키는 노파가 {artifact}을 알아봅니다. 예전에 그 물건이 이 길을 지나간 적이 있다며, 잠시 사당에 두고 가라고 합니다.",
                "The old woman who keeps a wayside shrine recognises {artifact}. It passed this way once before, she says, and asks you to leave it at the altar for one night."),
         options=[
             opt("하룻밤 맡긴다", "Leave it for the night",
                 [eff("stress", -6), eff("artifact_renown", 12)], traits={"pious": 4, "kind": 2},
                 success_text=("아침에 돌려받은 물건은 은은한 향을 품고 있었습니다.", "In the morning it came back to you smelling faintly of incense.")),
             opt("옛이야기만 듣는다", "Only ask for the old story",
                 [eff("artifact_renown", 6), eff("ability", 1, "wisdom")], traits={"scholarly": 3, "wanderer": 2}),
             opt("의심하고 지나친다", "Walk on, suspicious", [], traits={"cautious": 3, "stubborn": 1}),
         ]),
    # ---- the hunt for a lost piece (recovery): fired when the subject has lost a piece that lies unclaimed in the land
    dict(key="artifact_trail_pawnshop", subject="anyone", tone="neutral", art="market", recovery=True,
         names=L("전당포의 소문", "Word from a Pawnshop"),
         text=L("떠돌이 방물장수가 아뢰기를, 먼 고을 전당포 뒷방에서 {artifact}과 꼭 닮은 물건을 보았다고 합니다. 주인은 그 값을 모른다고 합니다.",
                "A wandering peddler reports that in the back room of a pawnshop in a distant town he saw a piece exactly like {artifact}. The owner has no idea what it is worth."),
         options=[
             opt("믿을 만한 사람을 보내 되찾아 온다", "Send someone you trust to bring it back",
                 [eff("artifact_recover"), eff("treasury", -40), eff("stress", -6)], traits={"cautious": 3, "loyal": 2},
                 check=check("command", 45),
                 failure=[eff("treasury", -40), eff("stress", 6)],
                 success_text=("보낸 이가 먼지 쌓인 보자기를 풀자, 틀림없는 그 물건이 나왔습니다.", "Your envoy untied a dusty bundle, and there it was, unmistakably."),
                 failure_text=("도착했을 때는 이미 누군가 그 물건을 사 간 뒤였습니다.", "By the time your envoy arrived, someone else had already bought it.")),
             opt("현상금을 걸고 소문을 낸다", "Post a reward and spread the word",
                 [eff("treasury", -30)], traits={"ambitious": 2, "charming": 2},
                 next_=nxt_art("artifact_trail_broker", 8)),
             opt("잃은 것은 잃은 것이다", "What is lost is lost",
                 [eff("stress", -4)], traits={"pious": 3, "kind": 1}, against=["ambitious", "greedy"]),
         ]),
    dict(key="artifact_trail_broker", subject="anyone", tone="trouble", art="night", recovery=True, chainOnly=True,
         names=L("복면 쓴 거간꾼", "The Masked Go-Between"),
         text=L("현상금 소문을 듣고 복면 쓴 거간꾼이 찾아왔습니다. {artifact}을 돌려주겠으나, 걸린 현상금의 세 배를 내라고 합니다.",
                "Drawn by the reward, a masked go-between has come. He will return {artifact}, but only for three times the bounty."),
         options=[
             opt("값을 치른다", "Pay his price",
                 [eff("artifact_recover"), eff("treasury", -150)], traits={"cautious": 3, "kind": 1}, against=["greedy"]),
             opt("거래하는 척 덫을 놓는다", "Pretend to deal and spring a trap",
                 [eff("artifact_recover"), eff("prestige", 3), eff("artifact_renown", 5)], traits={"cruel": 2, "scholarly": 2, "brave": 2},
                 check=check("wisdom", 55, {"scholarly": 10}),
                 failure=[eff("stress", 10)],
                 success_text=("포졸들이 거간꾼을 덮쳤고, 그는 보자기를 내던지며 엎드렸습니다.", "Your men fell on him; he flung down the bundle and begged for mercy."),
                 failure_text=("거간꾼은 덫 냄새를 맡고 물건과 함께 사라졌습니다.", "He smelled the trap and vanished, piece and all.")),
             opt("값을 깎는다", "Haggle him down",
                 [eff("artifact_recover"), eff("treasury", -70)], traits={"greedy": 3, "charming": 3},
                 check=check("charm", 55, {"charming": 10}),
                 failure=[eff("stress", 6)],
                 success_text=("한참 실랑이 끝에 거간꾼이 혀를 차며 물건을 내놓았습니다.", "After a long wrangle he clicked his tongue and handed it over."),
                 failure_text=("'흥정할 물건이 아니오.' 거간꾼은 등을 돌렸습니다.", "'This is not a thing to haggle over.' He turned his back.")),
         ]),
    dict(key="artifact_trail_dream", subject="anyone", tone="relief", art="shrine", recovery=True,
         names=L("꿈에 본 자리", "The Place in the Dream"),
         text=L("사흘 밤 내리 같은 꿈을 꾸었습니다. 이끼 낀 바위 아래, 흙 속에서 {artifact}이 빛을 내며 {subject}를 부릅니다.",
                "Three nights running, the same dream: beneath a mossy rock, buried in earth, {artifact} glows and calls {subject} by name."),
         options=[
             opt("꿈속의 바위를 찾아 나선다", "Go looking for the rock from the dream",
                 [eff("artifact_recover"), eff("stress", -8), eff("artifact_renown", 8)], traits={"pious": 3, "wanderer": 4},
                 check=check("wisdom", 50, {"pious": 10, "wanderer": 10}),
                 failure=[eff("stress", 5)],
                 success_text=("바위 밑 흙을 헤치자, 꿈에서 본 그대로 그 물건이 나왔습니다. 사람들은 물건이 주인을 불렀다고 수군댑니다.", "You dug beneath the rock and there it lay, just as in the dream. People whisper that the piece called its master home.")),
             opt("무당에게 꿈풀이를 맡긴다", "Ask a shaman to read the dream",
                 [eff("silver", -15), eff("stress", -4)], traits={"pious": 4, "cautious": 2},
                 next_=nxt_art("artifact_trail_shaman", 5)),
             opt("헛꿈이라 여긴다", "Dismiss it as a dream", [eff("stress", 2)], traits={"stubborn": 3, "scholarly": 2}),
         ]),
    dict(key="artifact_trail_shaman", subject="anyone", tone="relief", art="shrine", recovery=True, chainOnly=True,
         names=L("무당의 풀이", "The Shaman's Reading"),
         text=L("무당이 방울을 흔들다 멈추고 말합니다. '물이 둘로 갈라지는 곳, 늙은 느티나무 동쪽 세 걸음. {artifact}은 거기서 주인을 기다리고 있소.'",
                "The shaman's bells fall silent. 'Where the water splits in two, three paces east of the old zelkova. {artifact} waits there for its master.'"),
         options=[
             opt("직접 가서 파 본다", "Go and dig there yourself",
                 [eff("artifact_recover"), eff("stress", -6), eff("artifact_renown", 6)], traits={"pious": 3, "brave": 2},
                 success_text=("느티나무 동쪽 세 걸음, 흙 속에서 그 물건이 나왔습니다.", "Three paces east of the zelkova, it came up out of the earth.")),
             opt("하인을 보내 파 오게 한다", "Send a servant to dig",
                 [eff("artifact_recover"), eff("silver", -10)], traits={"cautious": 3},
                 check=check("command", 40),
                 failure=[eff("stress", 4)],
                 success_text=("하인이 흙투성이가 되어 보자기를 안고 돌아왔습니다.", "The servant came back filthy, clutching a bundle."),
                 failure_text=("하인은 엉뚱한 나무 밑만 파다 돌아왔습니다.", "The servant dug under the wrong tree and came back empty-handed.")),
             opt("무당 말을 믿지 않는다", "You do not believe a word of it", [eff("stress", 2)], traits={"stubborn": 3, "scholarly": 2}),
         ]),
    dict(key="artifact_trail_bandits", subject="road", tone="trouble", art="road", recovery=True,
         names=L("산채의 전리품", "The Bandits' Trophy"),
         text=L("주막에서 술 취한 산적이 떠벌립니다. 우두머리가 요즘 {artifact}을 허리에 차고 다닌다고. 산채는 고개 너머에 있습니다.",
                "At an inn a drunken bandit boasts that his chief has taken to wearing {artifact} at his belt. The hideout lies over the next pass."),
         options=[
             opt("산채로 쳐들어간다", "Storm the hideout",
                 [eff("artifact_recover"), eff("fame", 8), eff("artifact_renown", 6)], traits={"brave": 5, "stubborn": 2},
                 check=check("valour", 60, {"brave": 5}),
                 failure=[eff("stress", 14), eff("fame", -3)],
                 success_text=("우두머리의 칼이 땅에 떨어졌고, 그대는 허리띠에서 그 물건을 끌러 냈습니다.", "The chief's blade hit the dirt, and you unbuckled the piece from his belt yourself."),
                 failure_text=("산채는 생각보다 단단했습니다. 겨우 목숨만 건져 내려왔습니다.", "The hideout was stronger than you thought. You came down with your life and little else.")),
             opt("술값을 대 주며 길을 캐낸다", "Buy his drinks and learn the secret path",
                 [eff("artifact_recover"), eff("silver", -40)], traits={"charming": 4, "cautious": 2},
                 check=check("charm", 50),
                 failure=[eff("silver", -40), eff("stress", 4)],
                 success_text=("뒷길로 숨어든 그대는 잠든 우두머리 곁에서 물건을 되찾았습니다.", "You crept in by the back path and lifted it from beside the sleeping chief."),
                 failure_text=("산적은 술만 얻어먹고 곯아떨어졌습니다.", "He drank your silver and passed out.")),
             opt("되사겠다고 기별을 보낸다", "Send word that you will buy it back",
                 [eff("artifact_recover"), eff("silver", -120)], traits={"cautious": 4, "greedy": 1}),
         ]),
]


JOSA = re.compile(r"\{(subject|other|artifact)\}(이|가|을|를|은|는|와|과)(?=[\s,.!?])")


def josa(value):
    """Writes particles after tokens as {token:이} so the client picks the right one for the name."""
    if isinstance(value, dict):
        return {k: (JOSA.sub(r"{\1:\2}", v) if k == "ko" and isinstance(v, str) else josa(v)) for k, v in value.items()}
    if isinstance(value, list):
        return [josa(v) for v in value]
    return value


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    pack = os.path.join(args.content, NS)

    for d in ("crafts", "relictitles"):
        folder = os.path.join(pack, d)
        if os.path.isdir(folder):
            for name in os.listdir(folder):
                if name.endswith(".json"):
                    os.remove(os.path.join(folder, name))

    for key, slot, names, desc, stats, craft_names, silver, days, ability in CRAFTS:
        item = {"id": f"{NS}:item/crafted_{key}", "names": names, "description": desc, "slot": slot, "tier": 2}
        item.update({k: v for k, v in stats.items()})
        item["crafted"] = True
        write(os.path.join(pack, "items", f"crafted_{key}.json"), item)
        write(os.path.join(pack, "crafts", f"{key}.json"), {
            "id": f"{NS}:craft/{key}", "names": craft_names, "description": desc, "item": f"{NS}:item/crafted_{key}",
            "silver": silver, "days": days, "ability": ability,
        })

    for key, when, ko, en, slots in TITLES:
        title = {"id": f"{NS}:relictitle/{key}", "names": L(ko, en), "when": when}
        if slots:
            title["slots"] = slots
        write(os.path.join(pack, "relictitles", f"{key}.json"), title)

    for e in EVENTS:
        data = {"id": f"{NS}:event/{e['key']}", "names": e["names"], "text": e["text"], "subject": e["subject"], "tone": e["tone"],
                "weight": 1, "artifact": True, "art": e["art"]}
        if e.get("other"):
            data["other"] = e["other"]
        for flag in ("recovery", "chainOnly"):
            if e.get(flag):
                data[flag] = True
        data["options"] = e["options"]
        data = josa(data)
        write(os.path.join(pack, "events", f"{e['key']}.json"), data)

    print(f"artifacts: {len(CRAFTS)} crafts, {len(TITLES)} titles, {len(EVENTS)} events")


if __name__ == "__main__":
    main()
