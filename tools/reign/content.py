#!/usr/bin/env python3
"""Writes the rulers' dilemmas (content/<pack>/events/dilemma_*.json) and ambitions (content/<pack>/ambitions).

A dilemma is a court event that only a ruler meets, on its own schedule, when their season of life, their nature and
the state of their realm fit (CK3-style decisions). Each answer leans on facets (the AI picks by them), may go against
the ruler's nature (stress), reshapes the ruler a little (drift) and moves the realm's character (ethos).

    python3 tools/reign/content.py --content content
"""

import argparse
import glob
import json
import os


def t(ko, en):
    return {"ko": ko, "en": en}


def fv(pairs):
    return [{"facet": k, "value": v} for k, v in pairs.items()]


def bound(spec):
    # "courage>=30" / "compassion<=-20"
    out = []
    for item in spec:
        if ">=" in item:
            name, value = item.split(">=")
            out.append({"facet": name, "min": int(value)})
        else:
            name, value = item.split("<=")
            out.append({"facet": name, "max": int(value)})
    return out


def eff(**kw):
    """treasury=-100, stress=-10, prestige=5, fame=5, authority=10, order=3, nobles=6 (approval) ..."""
    blocs = {"nobles", "literati", "merchants", "commoners", "soldiers"}
    out = []
    for key, amount in kw.items():
        if key in blocs:
            out.append({"kind": "approval", "bloc": key, "amount": amount})
        elif key in ("valour", "wisdom", "command", "governance", "charm"):
            out.append({"kind": "ability", "ability": key, "amount": amount})
        else:
            out.append({"kind": key, "amount": amount})
    return out


def opt(ko, en, effects=None, leans=None, drift=None, ethos=None, against=None, traits=None):
    o = {"names": t(ko, en), "effects": effects or []}
    if traits:
        o["traits"] = traits
    if leans:
        o["leans"] = fv(leans)
    if drift:
        o["drift"] = fv(drift)
    if ethos:
        o["ethos"] = fv(ethos)
    if against:
        o["againstNature"] = bound(against)
    return o


# (name, ko title, en title, ko text, en text, conditions, options)
# conditions: stages, facets, realm, weight, cooldown, other, tone, minStress
DILEMMAS = [
    # ---------------------------------------------------------------- youth
    ("greybeards", "원로들의 의심", "The greybeards' doubts",
     "선대부터 조정을 지켜 온 원로들이 젊은 {subject}의 판단을 대놓고 의심합니다. 어전의 공기가 무겁습니다.",
     "The old ministers who served the last reign openly doubt young {subject}'s judgement. The audience hall has gone cold.",
     dict(stages=["youth"], tone="trouble"),
     [opt("원로들의 말을 따른다", "Defer to their counsel", eff(authority=-15, nobles=6, stress=5), {"temperance": 3, "honor": 2}, {"temperance": 3}),
      opt("물러나게 하고 젊은 신하를 세운다", "Retire them and raise younger men", eff(authority=20, nobles=-10), {"ambition": 3, "courage": 2}, {"ambition": 2}, {"ambition": 2}),
      opt("잔치를 열어 마음을 산다", "Win them over at a feast", eff(treasury=-80, nobles=5, stress=-5), {"sociability": 4}, {"sociability": 2})]),
    ("crown_to_earn", "얻어야 할 왕관", "A crown to be earned",
     "{subject}의 이름은 아직 아버지의 그림자 속에 있습니다. 변경의 사냥터와 장부 더미가 똑같이 {subject}를 기다립니다.",
     "{subject}'s name still lives in a parent's shadow. The border hunting grounds and the stacked ledgers wait alike.",
     dict(stages=["youth"], realm=["at_peace"]),
     [opt("변경으로 말을 몬다", "Ride out to the border", eff(fame=12, soldiers=6, stress=-10), {"courage": 4, "curiosity": 1}, {"courage": 3}, {"courage": 2}),
      opt("장부를 붙들고 앉는다", "Sit down with the ledgers", eff(governance=1, merchants=3, stress=5), {"temperance": 4}, {"temperance": 3}, {"temperance": 2})]),
    ("unguarded_heart", "다스리지 못한 마음", "An unguarded heart",
     "궁의 누군가가 {subject}의 마음을 흔들어 놓았습니다. 소문은 이미 문밖을 나섰습니다.",
     "Someone at the palace has stolen {subject}'s heart, and the rumour is already out of the gate.",
     dict(stages=["youth", "prime"], facets=["temperance<=10"]),
     [opt("마음 가는 대로 한다", "Follow the heart", eff(stress=-15, prestige=-10), {"temperance": -4, "sociability": 2}, {"temperance": -3}, None, ["honor>=50"]),
      opt("마음을 다잡는다", "Master yourself", eff(stress=10, prestige=3), {"temperance": 4, "honor": 2}, {"temperance": 4})]),

    # ---------------------------------------------------------------- prime
    ("wider_than_the_map", "지도보다 넓은 꿈", "Wider than the map",
     "군량은 넉넉하고 장수들은 칼집을 두드립니다. {subject}의 눈길이 지도의 가장자리 너머로 향합니다.",
     "The granaries are full and the generals rattle their scabbards. {subject}'s eye strays past the edge of the map.",
     dict(stages=["prime"], facets=["ambition>=30"], realm=["strong"]),
     [opt("더 멀리 뻗어 나간다", "Reach further", eff(soldiers=8, commoners=-6, fame=10), {"ambition": 4, "courage": 2}, {"ambition": 2}, {"ambition": 4, "courage": 2}),
      opt("얻은 땅을 다진다", "Hold what is won", eff(order=5, commoners=4, stress=-5), {"temperance": 4, "compassion": 1}, {"temperance": 2}, {"temperance": 3})]),
    ("lean_year", "흉년", "The lean year",
     "고을마다 곳간이 비었습니다. 세를 거두면 굶는 이가 나오고, 거두지 않으면 나라 곳간이 빕니다.",
     "Every county's storehouse is empty. Take the dues and people starve; spare them and the crown's coffers run dry.",
     dict(realm=["poor"], tone="trouble"),
     [opt("나라 곳간을 연다", "Open the royal granaries", eff(treasury=-60, order=6, commoners=10), {"compassion": 5}, {"compassion": 3}, {"compassion": 4}),
      opt("세는 세대로 거둔다", "The dues are the dues", eff(treasury=80, order=-4, commoners=-10), {"compassion": -3, "honor": 1}, {"compassion": -2}, {"compassion": -3}, ["compassion>=40"]),
      opt("상단에 손을 벌린다", "Lean on the merchant houses", eff(treasury=100, merchants=-12), {"ambition": 2, "sociability": 1}, None, {"sociability": -2})]),
    ("honest_memorial", "곧은 상소", "An honest memorial",
     "한 젊은 선비가 {subject}의 잘못을 조목조목 적어 올렸습니다. 조정이 숨을 죽이고 답을 기다립니다.",
     "A young scholar has set down {subject}'s faults point by point and sent them up. The court holds its breath.",
     dict(stages=["youth", "prime", "elder"]),
     [opt("곧은 말에 상을 내린다", "Reward the candour", eff(prestige=-5, literati=10, stress=5), {"honor": 3, "curiosity": 2, "temperance": 2}, {"honor": 2}, {"honor": 3, "curiosity": 2}),
      opt("불경을 벌한다", "Punish the insolence", eff(authority=15, literati=-12), {"honor": -2, "temperance": -2, "compassion": -2}, {"compassion": -2}, {"curiosity": -3}, ["honor>=50"]),
      opt("못 본 척 넘긴다", "Let it pass unanswered", eff(literati=-4), {"temperance": 2, "courage": -2})]),
    ("banners_call", "깃발이 부른다", "The banners call",
     "전장에서 전갈이 왔습니다. 군사들은 {subject}가 몸소 앞장서기를 바랍니다.",
     "Word comes from the front: the soldiers want {subject} at their head.",
     dict(realm=["at_war"], stages=["youth", "prime", "elder"]),
     [opt("몸소 선봉에 선다", "Lead the charge in person", eff(fame=20, soldiers=10, valour=1, stress=-5), {"courage": 5, "ambition": 1}, {"courage": 3}, {"courage": 3}, ["courage<=-40"]),
      opt("장수들을 믿고 맡긴다", "Trust the generals", eff(soldiers=-4, stress=-5), {"courage": -3, "temperance": 2}, {"courage": -1})]),
    ("widows_at_the_gate", "성문 앞의 과부들", "Widows at the gate",
     "전사한 군사들의 아내들이 성문 앞에 모였습니다. 그들은 싸움을 끝내 달라고 외칩니다.",
     "The widows of the fallen have gathered at the gate, crying for the war to end.",
     dict(realm=["at_war"], tone="trouble"),
     [opt("싸움은 계속된다", "The war goes on", eff(soldiers=6, commoners=-8, stress=5), {"courage": 2, "compassion": -3}, {"compassion": -2}, {"courage": 2}, ["compassion>=50"]),
      opt("과부들에게 녹을 내린다", "Grant the widows a pension", eff(treasury=-120, commoners=10, order=3), {"compassion": 5}, {"compassion": 3}, {"compassion": 3})]),
    ("words_from_a_rival", "원수의 전갈", "Words from a rival",
     "오랜 원수가 사신 편에 {subject}를 조롱하는 시를 보내왔습니다. 온 조정이 그 시를 압니다.",
     "An old enemy has sent an envoy with a poem mocking {subject}, and the whole court knows it by heart.",
     dict(realm=["rival"]),
     [opt("반드시 갚아 준다고 맹세한다", "Swear it will be repaid", eff(fame=10, soldiers=5, stress=-10), {"courage": 3, "honor": 2, "temperance": -2}, {"temperance": -2}, {"courage": 2}),
      opt("못 들은 척 삼킨다", "Swallow it", eff(prestige=-10, stress=10), {"temperance": 4, "courage": -2}, {"temperance": 2}, None, ["courage>=50"]),
      opt("더 날카로운 시로 답한다", "Answer with a sharper verse", eff(prestige=8, literati=5), {"sociability": 3, "curiosity": 2}, {"sociability": 2}, {"curiosity": 2})]),
    ("charter_for_gold", "금으로 산 특권", "A charter for gold",
     "큰 상단이 금궤를 들고 와 소금과 비단의 전매권을 청합니다.",
     "A great merchant house arrives with chests of gold, asking for the sole right to trade salt and silk.",
     dict(stages=["prime", "elder"]),
     [opt("전매권을 판다", "Sell the charter", eff(treasury=150, merchants=10, commoners=-8), {"ambition": 3, "honor": -2}, {"honor": -2}, {"sociability": 2, "honor": -2}, ["honor>=60"]),
      opt("백성의 장터를 지킨다", "Keep the markets open to all", eff(merchants=-6, commoners=6), {"compassion": 2, "honor": 2}, {"honor": 1}, {"honor": 2})]),
    ("shrines_due", "사당의 몫", "The shrines ask their due",
     "사당과 절의 어른들이 땅과 은을 더 내려 달라 청합니다. 곳간지기는 고개를 젓습니다.",
     "The keepers of the shrines and temples ask for more land and silver. The treasurer shakes his head.",
     dict(stages=["prime", "elder", "twilight"]),
     [opt("사당에 넉넉히 내린다", "Endow them richly", eff(treasury=-100, order=4, literati=5, stress=-5), {"piety": 5}, {"piety": 3}, {"piety": 4}),
      opt("오히려 사당에 세를 매긴다", "Tax the shrines instead", eff(treasury=100, order=-4, literati=-8), {"piety": -4, "ambition": 2}, {"piety": -2}, {"piety": -4}, ["piety>=40"])]),
    ("smoke_over_the_market", "장터의 연기", "Smoke over the market",
     "도성 장터에 불길이 올랐습니다. 성난 백성들이 관아를 에워쌌습니다.",
     "Smoke rises over the capital's market. An angry crowd surrounds the magistrate's hall.",
     dict(realm=["unrest"], tone="trouble"),
     [opt("군사를 풀어 흩어 버린다", "Send in the soldiers", eff(order=8, commoners=-12, soldiers=4), {"compassion": -4, "courage": 2}, {"compassion": -3}, {"compassion": -3}, ["compassion>=40"]),
      opt("하소연을 듣는다", "Hear their grievances", eff(authority=-20, commoners=10, order=4), {"compassion": 4, "sociability": 2}, {"compassion": 2}, {"compassion": 2}),
      opt("저절로 꺼지기를 기다린다", "Let it burn itself out", eff(order=-3, stress=5), {"temperance": 2, "courage": -2})]),
    ("quiet_season", "고요한 계절", "A quiet season",
     "전쟁도 흉년도 없는 해입니다. {subject}의 신하들이 이 평온을 어디에 쓸지 묻습니다.",
     "No war, no famine. {subject}'s ministers ask what this quiet year should be spent on.",
     dict(realm=["calm", "at_peace"], tone="relief"),
     [opt("길이 남을 큰 역사를 일으킨다", "Raise a great work", eff(treasury=-150, prestige=25), {"ambition": 3, "curiosity": 2}, {"ambition": 1}, {"ambition": 2}),
      opt("온 나라에 잔치를 연다", "Hold a festival for the realm", eff(treasury=-80, commoners=8, stress=-20), {"sociability": 4, "compassion": 1}, {"sociability": 2}, {"sociability": 3}),
      opt("곳간에 쌓아 둔다", "Put the silver by", eff(merchants=3, treasury=40), {"temperance": 4}, {"temperance": 2}, {"temperance": 3})]),
    ("two_houses", "문 앞의 두 가문", "Two houses at the door",
     "{other}가 오랫동안 충성해 온 가문과 땅을 두고 다툽니다. 둘 다 {subject}의 판결을 기다립니다.",
     "{other} is feuding with a long-loyal house over land, and both wait on {subject}'s judgement.",
     dict(other="rival", stages=["prime", "elder", "twilight"]),
     [opt("{other}를 엄히 꾸짖는다", "Rebuke {other} sharply", eff(relation_other=-20, authority=10, nobles=-3), {"honor": 3, "courage": 2}, {"honor": 1}),
      opt("둘을 불러 화해시킨다", "Call them both and make peace", eff(relation_other=10, stress=5, nobles=4), {"sociability": 3, "compassion": 2}, {"sociability": 2}, {"honor": 1}),
      opt("알아서 하게 둔다", "Let them settle it", eff(court_loyalty=-2), {"temperance": 1, "courage": -2})]),
    ("favourites_request", "총애하는 이의 청", "A favourite's request",
     "{subject}가 아끼는 {other}가 높은 벼슬을 청합니다. 다른 신하들의 눈길이 따갑습니다.",
     "{other}, dear to {subject}, asks for high office. The rest of the court glares.",
     dict(other="friend"),
     [opt("벼슬을 내린다", "Grant the post", eff(relation_other=20, nobles=-6, literati=-4), {"sociability": 2, "honor": -1, "compassion": 2}, {"sociability": 1}),
      opt("공정하게 물리친다", "Refuse, fairly", eff(relation_other=-10, nobles=3, literati=4), {"honor": 3, "temperance": 2}, {"honor": 2}, {"honor": 2})]),
    ("old_ways", "옛 법도", "The old ways",
     "선왕 때의 법도가 몸에 밴 사람들이 {subject}의 방식을 낯설어합니다. '예전엔 이러지 않으셨다'는 말이 궁을 맴돕니다.",
     "Those raised under the last reign find {subject}'s ways strange. 'It was never done like this' echoes through the palace.",
     dict(realm=["ethos_clash"], cooldown=900, tone="trouble"),
     [opt("나라의 법도에 맞춘다", "Bend to custom", eff(authority=-20, nobles=8, stress=-15), {"temperance": 3, "honor": 2}, {"temperance": 3}),
      opt("나라를 새로 빚는다", "Remake the realm", eff(authority=20, nobles=-10, commoners=-4, stress=10), {"ambition": 4, "courage": 2}, {"ambition": 2})]),
    ("estates_grumble", "웅성이는 세력들", "The estates grumble",
     "몇몇 세력이 {subject}의 다스림을 두고 대놓고 불평합니다. 이대로 두면 일이 커질 것입니다.",
     "Some of the estates complain of {subject}'s rule out loud. Left alone, it will grow.",
     dict(realm=["bloc_angry"], tone="trouble"),
     [opt("양보하여 달랜다", "Make concessions", eff(authority=-30, nobles=6, commoners=6, merchants=6), {"compassion": 2, "temperance": 2, "courage": -1}),
      opt("물러서지 않는다", "Hold firm", eff(authority=10, stress=10), {"courage": 3, "ambition": 2}, {"courage": 1}, {"courage": 2}),
      opt("서로를 갈라놓는다", "Set them against each other", eff(merchants=8, nobles=-8, authority=5), {"ambition": 3, "honor": -3}, {"honor": -2}, None, ["honor>=50"])]),

    # ---------------------------------------------------------------- elder and twilight
    ("restless_heir", "조급한 후계", "The restless heir",
     "장성한 후계가 아버지 곁에서 기다리는 데 지쳤습니다. 후계를 따르는 젊은 무리가 생겨납니다.",
     "The grown heir is tired of waiting at {subject}'s side, and a circle of the young is gathering around them.",
     dict(stages=["elder", "twilight"], realm=["heir_grown"]),
     [opt("권한을 나누어 준다", "Share the power", eff(authority=-20, nobles=5, stress=-10), {"compassion": 2, "temperance": 2, "ambition": -3}, {"ambition": -2}),
      opt("고삐를 놓지 않는다", "Keep a firm grip on the reins", eff(authority=10, stress=10), {"ambition": 4, "courage": 1}, {"ambition": 1}, None, ["temperance>=60"]),
      opt("변경의 군을 맡겨 시험한다", "Test the heir with a frontier command", eff(soldiers=5, fame=5), {"courage": 2, "curiosity": 2}, None, {"courage": 1})]),
    ("what_is_remembered", "남겨질 이름", "What will be remembered",
     "{subject}는 요즘 자주 지난날을 돌아봅니다. 무엇으로 기억될 것인가.",
     "{subject} looks back often these days. What will they be remembered for?",
     dict(stages=["elder", "twilight"], cooldown=3000),
     [opt("하늘에 닿을 탑을 세운다", "Raise a tower to the sky", eff(treasury=-200, prestige=40), {"ambition": 3, "piety": 2}, None, {"ambition": 2, "piety": 2}),
      opt("법전을 엮는다", "Compile a code of law", eff(authority=-40, order=6, literati=10), {"honor": 3, "curiosity": 2, "temperance": 2}, {"honor": 2}, {"honor": 4}),
      opt("마지막 원정에 나선다", "One last campaign", eff(soldiers=10, commoners=-6, fame=20), {"courage": 4, "ambition": 2}, {"courage": 2}, {"courage": 4})]),
    ("empty_cradle", "빈 요람", "An empty cradle",
     "{subject}에게는 뒤를 이을 자식이 없습니다. 신하들이 수군거리기 시작했습니다.",
     "{subject} has no child to follow them, and the court has begun to whisper.",
     dict(stages=["prime", "elder", "twilight"], realm=["no_heir"], tone="trouble"),
     [opt("가문의 아이를 거둔다", "Take in a ward of the house", eff(prestige=-5, stress=-15, nobles=4), {"compassion": 3, "temperance": 1}, {"compassion": 2}),
      opt("사당에 빌러 간다", "Go and pray at the shrines", eff(treasury=-60, stress=-10, literati=3), {"piety": 5}, {"piety": 3}, {"piety": 2}),
      opt("조정에서 가장 뛰어난 이를 세운다", "Name the ablest at court", eff(nobles=-8, literati=6, authority=-10), {"honor": 2, "curiosity": 2, "ambition": -2}, None, {"honor": 2})]),
    ("old_sins", "묵은 죄", "Old sins",
     "젊은 날의 일 하나가 {subject}를 밤마다 깨웁니다. 아는 이는 이제 몇 남지 않았습니다.",
     "Something done in youth wakes {subject} every night. Few who knew of it are left alive.",
     dict(stages=["elder", "twilight"], minStress=30),
     [opt("공공연히 고백한다", "Confess it openly", eff(prestige=-15, stress=-30), {"honor": 4, "piety": 2, "courage": 1}, {"honor": 4}, {"honor": 2}),
      opt("더 깊이 묻는다", "Bury it deeper", eff(authority=10, stress=10), {"honor": -3, "ambition": 2}, {"honor": -2}, None, ["honor>=50"]),
      opt("조용히 갚는다", "Make amends quietly", eff(treasury=-100, stress=-15), {"compassion": 3, "temperance": 2}, {"compassion": 2})]),
    ("physicians_silence", "의원의 침묵", "The physician's silence",
     "어의는 {subject}의 맥을 짚고 오래 말이 없었습니다.",
     "The court physician took {subject}'s pulse and said nothing for a long time.",
     dict(stages=["twilight"], cooldown=1800),
     [opt("뒷일을 정리한다", "Set affairs in order", eff(stress=-10, order=3, nobles=3), {"temperance": 3, "honor": 2}, {"temperance": 2}),
      opt("불로의 약을 구한다", "Seek an elixir", eff(treasury=-120, stress=-10), {"curiosity": 3, "ambition": 2, "piety": -1}, {"curiosity": 1}),
      opt("늘 하던 대로 산다", "Carry on as ever", eff(stress=5, fame=5), {"courage": 4}, {"courage": 1})]),
    ("weight_of_the_seal", "옥새의 무게", "The weight of the seal",
     "옥새가 해마다 무거워집니다. 장성한 후계와 신하들이 {subject}의 결정을 기다립니다.",
     "The seal grows heavier every year. The grown heir and the council wait on {subject}'s word.",
     dict(stages=["twilight"], realm=["heir_grown"]),
     [opt("정사는 신하들에게 맡기고 물러앉는다", "Leave the work to the council", eff(authority=-30, stress=-30, literati=4), {"piety": 2, "temperance": 3, "ambition": -4}, {"piety": 3, "ambition": -3}),
      opt("마지막까지 쥐고 있는다", "Hold on to the last", eff(authority=10, stress=15), {"ambition": 4, "courage": 1}, None, None, ["temperance>=60"])]),
    ("long_afternoon", "긴 오후", "The long afternoon",
     "{subject}의 치세가 길어지면서 조정은 익숙한 얼굴들로만 채워졌습니다. 새 바람이 들지 않습니다.",
     "After so long a reign the court is all familiar faces, and no fresh air comes in.",
     dict(realm=["long_reign"]),
     [opt("조정을 새로 짠다", "Renew the court", eff(authority=-20, nobles=-6, literati=8, order=2), {"curiosity": 3, "ambition": 2}, {"curiosity": 2}, {"curiosity": 3}),
      opt("오랜 벗들을 믿는다", "Trust old friends", eff(nobles=6, stress=-10, order=-2), {"honor": 2, "sociability": 2, "curiosity": -2}, {"honor": 1}, {"honor": 2})]),

    # ---------------------------------------------------------------- a new reign
    ("old_council", "선왕의 신하들", "The old council",
     "{subject}가 자리에 오르자 선왕의 신하들이 자리를 지킬지, 내놓을지 눈치를 봅니다.",
     "With {subject} newly crowned, the old ruler's ministers wonder whether to keep their seats or give them up.",
     dict(realm=["new_reign"], cooldown=20000),
     [opt("모두 그대로 둔다", "Keep them all", eff(nobles=8, authority=-10), {"honor": 3, "temperance": 2}, {"honor": 1}, {"honor": 2}),
      opt("내 사람들로 바꾼다", "Bring in your own people", eff(authority=20, nobles=-10, court_loyalty=-3), {"ambition": 4, "courage": 1}, {"ambition": 2})]),
    ("shadow_of_the_throne", "옥좌의 그림자", "The shadow of the throne",
     "백성들은 아직 선왕의 이름을 부릅니다. {subject}는 그 그림자 아래 설지, 밖으로 나설지 정해야 합니다.",
     "The people still say the old ruler's name. {subject} must choose to stand in that shadow or step out of it.",
     dict(realm=["new_reign"], cooldown=20000),
     [opt("선왕을 기려 제를 올린다", "Honour your predecessor", eff(prestige=10, nobles=4, stress=-5), {"honor": 3, "piety": 3}, {"piety": 1}, {"piety": 2}),
      opt("지난 시대와 선을 긋는다", "Break with the past", eff(authority=20, nobles=-6, commoners=4), {"ambition": 3, "curiosity": 2}, {"ambition": 2}, {"curiosity": 2})]),
    ("coronation_amnesty", "즉위 사면", "A coronation amnesty",
     "즉위를 맞아 옥에 갇힌 이들의 식구가 궐 앞에 엎드려 사면을 빕니다.",
     "For the coronation, the families of the imprisoned kneel before the palace and beg a pardon.",
     dict(realm=["new_reign"], cooldown=20000),
     [opt("크게 사면한다", "Pardon them freely", eff(order=-2, commoners=8, stress=-5), {"compassion": 4, "sociability": 1}, {"compassion": 2}, {"compassion": 3}),
      opt("본보기를 보인다", "Make examples of them", eff(order=4, commoners=-6, authority=10), {"compassion": -3, "ambition": 2}, {"compassion": -2}, {"compassion": -2}, ["compassion>=50"])]),

    # ---------------------------------------------------------------- the ruler's own nature
    ("strange_maps", "낯선 지도", "A traveller with strange maps",
     "먼 바다를 건너왔다는 나그네가 처음 보는 땅이 그려진 지도를 내밉니다.",
     "A traveller who claims to have crossed the far sea unrolls maps of lands no one here has seen.",
     dict(facets=["curiosity>=30"], tone="relief"),
     [opt("탐험대를 꾸려 준다", "Fund an expedition", eff(treasury=-100, fame=10, literati=4), {"curiosity": 5}, {"curiosity": 3}, {"curiosity": 4}),
      opt("거짓말쟁이로 돌려보낸다", "Send the liar away", eff(stress=-3), {"curiosity": -3, "temperance": 2}, {"curiosity": -1})]),
    ("counting_house", "셈하는 방", "The counting-house",
     "군량 장부에 셈이 맞지 않는 곳이 있습니다. 그 차이를 {subject}의 곳간으로 옮길 수도 있습니다.",
     "The army's grain ledgers don't add up, and the difference could quietly flow into {subject}'s own coffers.",
     dict(facets=["ambition>=20", "honor<=20"]),
     [opt("조용히 챙긴다", "Pocket it quietly", eff(treasury=150, soldiers=-8), {"ambition": 3, "honor": -4}, {"honor": -3}, {"honor": -3}, ["honor>=40"]),
      opt("장부를 바로잡는다", "Set the ledgers right", eff(soldiers=4, governance=1), {"honor": 3, "temperance": 2}, {"honor": 2}, {"honor": 2})]),
    ("knows_too_much", "너무 많이 아는 포로", "A prisoner who knows too much",
     "옥에 갇힌 한 사내가 {subject}의 옛 비밀을 안다고 떠듭니다.",
     "A man in the cells keeps babbling that he knows an old secret of {subject}'s.",
     dict(facets=["compassion<=-10"]),
     [opt("조용히 입을 막는다", "Have him silenced", eff(authority=10, stress=-5), {"compassion": -4, "honor": -2}, {"compassion": -3}, {"compassion": -3}, ["compassion>=20"]),
      opt("옥에 그대로 둔다", "Leave him in his cell", eff(stress=5), {"temperance": 2}),
      opt("풀어 주고 입을 다물게 한다", "Release him on his word", eff(prestige=3, stress=5), {"honor": 3, "compassion": 2}, {"honor": 2}, {"honor": 2})]),
    ("dream_at_dawn", "새벽의 꿈", "A dream at dawn",
     "{subject}는 새벽녘 꿈에서 산신을 보았습니다. 산신은 북쪽 봉우리를 가리켰습니다.",
     "At dawn {subject} dreamed of the mountain spirit, who pointed to the northern peak.",
     dict(facets=["piety>=30"], tone="relief"),
     [opt("꿈속 봉우리에 사당을 세운다", "Raise a shrine on that peak", eff(treasury=-100, order=4, stress=-10), {"piety": 5}, {"piety": 3}, {"piety": 4}),
      opt("한낱 꿈으로 여긴다", "Call it a dream and nothing more", eff(literati=3), {"piety": -3, "curiosity": 2}, {"piety": -1})]),
    ("feasting_hall", "잔치의 전당", "The feasting hall",
     "지난달 잔치의 술값이 아직 다 치러지지 않았는데, {subject}는 벌써 다음 잔치를 떠올립니다.",
     "Last month's wine is still unpaid for, and {subject} is already thinking of the next feast.",
     dict(facets=["sociability>=40", "temperance<=10"]),
     [opt("또 연다, 더 크게", "Hold another, grander", eff(treasury=-120, nobles=6, stress=-20), {"sociability": 4, "temperance": -3}, {"temperance": -2}, {"sociability": 2, "temperance": -2}),
      opt("이번엔 그만둔다", "Call a halt this time", eff(stress=5, merchants=2), {"temperance": 4}, {"temperance": 3})]),
    ("fires_on_the_frontier", "변경의 봉화", "Fires on the frontier",
     "변경의 봉화가 사흘째 꺼지지 않습니다. 군사들은 {subject}가 직접 오기를 바랍니다.",
     "The frontier beacons have burned three days running, and the soldiers want {subject} there in person.",
     dict(facets=["courage<=-20"], realm=["at_war"]),
     [opt("두려움을 누르고 간다", "Master the fear and go", eff(stress=20, soldiers=10, fame=10), {"courage": 2, "honor": 3}, {"courage": 5}, {"courage": 2}),
      opt("병마대신을 보낸다", "Send the marshal", eff(soldiers=-4, stress=-5), {"courage": -4}, {"courage": -1})]),
    ("inconvenient_promise", "번거로운 약속", "An inconvenient promise",
     "예전에 한 약조를 지키자니 손해가 크고, 어기자니 이름이 더럽혀집니다.",
     "Keeping an old promise would cost dearly; breaking it would stain {subject}'s name.",
     dict(facets=["honor>=20"]),
     [opt("약속은 약속이다", "A promise is a promise", eff(treasury=-80, prestige=10, nobles=4), {"honor": 5}, {"honor": 2}, {"honor": 3}),
      opt("형편이 바뀌었다", "Circumstances have changed", eff(treasury=80, prestige=-15), {"honor": -3, "ambition": 3}, {"honor": -3}, {"honor": -3}, ["honor>=30"])]),
    ("neighbours_offer", "강한 이웃의 제안", "A powerful neighbour's offer",
     "강한 이웃 나라가 보호를 내세워 {subject}에게 조공을 권합니다.",
     "A powerful neighbour offers its protection, if {subject} will send tribute.",
     dict(realm=["weak"], tone="trouble"),
     [opt("받아들인다", "Accept their protection", eff(prestige=-15, stress=-10, treasury=-60, merchants=4), {"courage": -3, "temperance": 2}, {"courage": -1}),
      opt("당당히 거절한다", "Refuse them proudly", eff(prestige=10, stress=10, soldiers=6), {"courage": 4, "honor": 2}, {"courage": 2}, {"courage": 3})]),
    ("hot_temper", "끓어오르는 분노", "A temper boiling over",
     "한 신하의 말 한마디에 {subject}의 얼굴이 붉어졌습니다. 어전의 모두가 다음 말을 기다립니다.",
     "One minister's word has turned {subject}'s face red. The whole hall waits for what comes next.",
     dict(facets=["temperance<=-30"], minStress=20),
     [opt("분노를 터뜨린다", "Let the anger out", eff(stress=-20, nobles=-6, authority=5), {"temperance": -4, "courage": 1}, {"temperance": -2}, {"temperance": -2}),
      opt("숨을 고르고 넘긴다", "Breathe, and let it go", eff(stress=10), {"temperance": 3}, {"temperance": 4})]),
    ("gift_from_the_people", "백성의 선물", "A gift from the people",
     "한 고을 사람들이 첫 수확한 쌀을 지고 와 {subject}께 바칩니다.",
     "The people of one county have carried up their first rice of the harvest as a gift for {subject}.",
     dict(realm=["bloc_pleased"], tone="relief"),
     [opt("고을에 세를 덜어 준다", "Lighten that county's dues", eff(treasury=-40, commoners=8, order=3), {"compassion": 4}, {"compassion": 2}, {"compassion": 2}),
      opt("고맙게 받고 잔치를 연다", "Accept it and throw a feast", eff(stress=-15, commoners=4), {"sociability": 3}, {"sociability": 1})]),
]


# ---------------------------------------------------------------- rulers' ambitions
# (name, kind, amount, days, weight, min regions, leans {facet: weight per 50}, prestige, fame, authority, stress,
#  ko name, en name, ko vow, en vow). {ruler} and {target} stand for the ruler and the rival court.
AMBITIONS = [
    ("border_march", "conquest", 1, 720, 4, 0, {"ambition": 3, "courage": 2}, 30, 10, 20, 15,
     "국경을 넓히리라", "Push back the border",
     "{ruler:이} 선조의 땅을 한 뼘이라도 넓히겠다고 맹세했다.", "{ruler} has sworn to push the border out, if only by a hand's width."),
    ("great_realm", "conquest", 3, 1440, 2, 4, {"ambition": 5, "courage": 2, "compassion": -1}, 80, 25, 40, 25,
     "천하를 아우르리라", "Gather the lands under one banner",
     "{ruler:이} 이웃 나라들을 하나의 깃발 아래 모으겠다고 선포했다.", "{ruler} has proclaimed that the neighbouring lands will stand under one banner."),
    ("blood_debt", "vengeance", 1, 1080, 3, 0, {"courage": 2, "honor": 1, "compassion": -2, "temperance": -2}, 50, 20, 20, 25,
     "원한을 갚으리라", "Pay back the old grudge",
     "{ruler:이} {target}에 진 빚을 피로 갚겠다고 맹세했다.", "{ruler} has sworn to repay {target} in blood."),
    ("full_coffers", "wealth", 600, 720, 4, 0, {"temperance": 3, "ambition": 1, "sociability": 1}, 20, 0, 10, 15,
     "곳간을 채우리라", "Fill the coffers",
     "{ruler:이} 비어 가는 곳간을 다시 채우겠다고 신하들에게 일렀다.", "{ruler} has told the council the treasury will be full again."),
    ("golden_hoard", "wealth", 1500, 1440, 2, 3, {"ambition": 3, "temperance": 2, "compassion": -1}, 40, 5, 20, 20,
     "황금의 나라", "A realm of gold",
     "{ruler:이} 온 천하가 부러워할 금고를 쌓겠다고 했다.", "{ruler} means to build a treasury the whole world will envy."),
    ("quiet_roads", "order", 65, 720, 4, 0, {"compassion": 2, "temperance": 2, "honor": 1}, 25, 5, 20, 15,
     "길에 도적이 없게 하리라", "Roads without bandits",
     "{ruler:이} 어느 고을 길에도 도적이 없게 하겠다고 약속했다.", "{ruler} has promised that no road in the realm will know a bandit."),
    ("heavens_peace", "order", 80, 1440, 2, 3, {"compassion": 3, "piety": 2, "temperance": 2}, 60, 10, 30, 25,
     "태평성대", "An age of great peace",
     "{ruler:이} 백성이 대문을 열어 두고 자는 태평성대를 열겠다고 했다.", "{ruler} vows an age of peace in which folk sleep with their doors open."),
    ("name_in_stone", "glory", 60, 960, 4, 0, {"ambition": 3, "sociability": 1, "piety": 1}, 0, 20, 20, 20,
     "이름을 돌에 새기리라", "A name carved in stone",
     "{ruler:이} 천 년 뒤에도 사람들이 기억할 이름을 남기겠다고 했다.", "{ruler} means to leave a name that will be remembered a thousand years on."),
    ("hall_of_sages", "learning", 1, 960, 3, 0, {"curiosity": 5, "temperance": 1}, 30, 5, 20, 15,
     "현인의 전당", "A hall of sages",
     "{ruler:이} 천하의 학자들을 불러 모아 새 학문을 세우겠다고 했다.", "{ruler} will gather the scholars of the world and found new learning."),
    ("new_learning", "learning", 2, 1440, 2, 0, {"curiosity": 4, "ambition": 2, "piety": -1}, 50, 10, 30, 20,
     "옛 법을 넘어서", "Beyond the old ways",
     "{ruler:이} 옛 법도에 머물지 않고 새로운 앎으로 나라를 바꾸겠다고 했다.", "{ruler} will not stop at the old ways: new knowledge will remake the realm."),
    ("full_house", "dynasty", 1, 960, 3, 0, {"sociability": 2, "compassion": 2, "honor": 1}, 30, 0, 10, 20,
     "가문을 잇게 하리라", "A house that carries on",
     "{ruler:이} 가문의 대를 튼튼히 잇겠다고 조상 앞에 고했다.", "{ruler} has told the ancestors that the house will carry on strong."),
    ("all_estates", "harmony", 55, 960, 3, 0, {"sociability": 3, "honor": 2, "compassion": 1, "ambition": -1}, 40, 5, 30, 20,
     "모두가 따르는 군주", "A ruler all the estates follow",
     "{ruler:이} 귀족도 선비도 상인도 백성도 모두 따르는 군주가 되겠다고 했다.", "{ruler} means to be a ruler nobles, scholars, merchants and commoners all follow."),
]


def write_ambitions(content, pack):
    folder = os.path.join(content, pack, "ambitions")
    os.makedirs(folder, exist_ok=True)
    for old in glob.glob(os.path.join(folder, "*.json")):
        os.remove(old)
    for (name, kind, amount, days, weight, min_regions, leans, prestige, fame, authority, stress, ko, en, vow_ko, vow_en) in AMBITIONS:
        data = {
            "id": f"{pack}:ambition/{name}", "names": t(ko, en), "vow": t(vow_ko, vow_en), "kind": kind,
            "amount": amount, "days": days, "weight": weight, "leans": [{"facet": k, "weight": v} for k, v in leans.items()],
            "prestige": prestige, "fame": fame, "authority": authority, "stress": stress,
        }
        if min_regions:
            data["minRegions"] = min_regions
        with open(os.path.join(folder, f"{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")

    facet = {"enum": ["courage", "compassion", "ambition", "honor", "curiosity", "temperance", "sociability", "piety"]}
    localized = {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                 "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}
    schema = {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "Hanul ruler's ambition",
        "description": "A long goal a ruler vows by their nature; the court's AI leans toward it and it is rewarded when kept. Generated by tools/reign/content.py.",
        "type": "object", "required": ["id", "names", "vow", "kind"], "additionalProperties": False,
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:ambition/[a-z][a-z0-9_-]*$"},
            "names": localized, "vow": localized,
            "kind": {"enum": ["conquest", "vengeance", "wealth", "order", "glory", "learning", "dynasty", "harmony"]},
            "amount": {"type": "integer", "minimum": 0}, "days": {"type": "integer", "minimum": 30},
            "weight": {"type": "integer", "minimum": 0}, "minRegions": {"type": "integer", "minimum": 0},
            "leans": {"type": "array", "items": {"type": "object", "required": ["facet", "weight"], "additionalProperties": False,
                                                  "properties": {"facet": facet, "weight": {"type": "integer", "minimum": -10, "maximum": 10}}}},
            "prestige": {"type": "integer"}, "fame": {"type": "integer"}, "authority": {"type": "integer"}, "stress": {"type": "integer", "minimum": 0},
        },
    }
    schema_path = os.path.join(content, "schema", "ambition.schema.json")
    with open(schema_path, "w", encoding="utf-8") as fh:
        json.dump(schema, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    return len(AMBITIONS)


# ---------------------------------------------------------------- lifestyles (CK3's lifestyles, our own paths)
# A grown person walks one path at a time; experience comes with the days (more for the able), and each step unlocks
# the next perk in order. Perk effects: ability (raised once), realm (a ruler's realm stat), calm (stress lifted each
# month), renown (fame each month), dread (feared once more).
def perk(key, ko, en, dko, den, *effects):
    return {"key": key, "names": t(ko, en), "description": t(dko, den), "effects": list(effects)}


def ab(name, n=1):
    return {"kind": "ability", "ability": name, "amount": n}


def rs(stat, n):
    return {"kind": "realm", "stat": stat, "amount": n}


def kind(k, n):
    return {"kind": k, "amount": n}


LIFESTYLES = [
    ("martial", "command", "병법의 길", "The Way of War", "군을 읽고 싸움을 짠다.", "Reading armies and planning battles.",
     {"courage": 3, "ambition": 1},
     [perk("formations", "진법 공부", "Study of formations", "옛 진법을 외고 또 외운다.", "Old formations, learned by heart.", ab("command")),
      perk("drillyard", "연병장", "The drill yard", "날마다 군사를 조련한다.", "Soldiers drilled every day.", rs("recruits", 5)),
      perk("blade", "칼끝의 단련", "The edge of the blade", "장수도 칼을 놓지 않는다.", "A general never lays down the sword.", ab("valour")),
      perk("iron_will", "강철 같은 뜻", "A will of iron", "패배 앞에서도 눈빛이 흔들리지 않는다.", "Defeat does not shake that gaze.", kind("calm", 2)),
      perk("famed_general", "이름난 장수", "A famed general", "적진에서도 그 이름을 안다.", "Even the enemy camp knows the name.", kind("renown", 2), ab("command")),
      perk("warlord", "만인의 적", "Bane of ten thousand", "그 깃발만 보아도 적이 물러선다.", "The enemy falls back at the sight of that banner.", kind("dread", 10), rs("rest", 2))]),
    ("stewardship", "governance", "치국의 길", "The Way of Rule", "곳간과 장부, 고을과 길을 돌본다.", "Granaries and ledgers, counties and roads.",
     {"temperance": 3, "honor": 1},
     [perk("ledgers", "장부 정리", "Clean ledgers", "새는 은을 막는다.", "No silver leaks away.", rs("income", 5)),
      perk("granaries", "곳간 관리", "Keeper of granaries", "흉년을 대비한다.", "Ready for the lean years.", rs("food", 10)),
      perk("good_minister", "어진 재상", "A wise minister", "다스림의 이치를 깨친다.", "Grasps the art of governing.", ab("governance")),
      perk("waterworks", "치수", "Waterworks", "물길을 다스려 들을 넓힌다.", "Tames the rivers and widens the fields.", rs("growth", 1)),
      perk("rule_by_virtue", "덕치", "Rule by virtue", "백성이 스스로 따른다.", "The people follow of their own accord.", rs("order", 2)),
      perk("sage_ruler", "성군의 길", "The sage ruler's road", "다스림이 몸에 배었다.", "Rule has become second nature.", ab("governance"), kind("calm", 2))]),
    ("diplomacy", "charm", "교제의 길", "The Way of Company", "사람을 얻고 말로 일을 이룬다.", "Winning people, getting things done with words.",
     {"sociability": 4, "compassion": 1},
     [perk("silver_tongue", "은빛 혀", "A silver tongue", "말 한마디가 천 냥 빚을 갚는다.", "A single word settles a thousand debts.", ab("charm")),
      perk("host", "연회의 주인", "Master of the feast", "잔치가 마음을 푼다.", "Feasts loosen every heart.", kind("calm", 2)),
      perk("known_face", "아는 얼굴", "A known face", "어느 고을에 가도 아는 이가 있다.", "Someone knows them in every town.", kind("renown", 1)),
      perk("peacemaker", "화해의 손", "The peacemaker's hand", "다툼을 말로 푼다.", "Quarrels end in words, not blood.", rs("order", 1)),
      perk("charisma", "사람을 끄는 힘", "Magnetism", "모두가 곁에 있고 싶어 한다.", "Everyone wants to be near them.", ab("charm")),
      perk("beloved", "사랑받는 이", "Beloved", "그 이름에 사람들이 웃는다.", "People smile at the name.", kind("renown", 2), kind("calm", 1))]),
    ("intrigue", "wisdom", "모략의 길", "The Way of Shadows", "비밀을 모으고 사람을 꿰뚫는다.", "Gathering secrets, seeing through people.",
     {"ambition": 2, "honor": -2, "curiosity": 1},
     [perk("listening", "엿듣는 귀", "Listening ears", "벽에도 귀가 있다.", "The walls have ears, and they are theirs.", ab("wisdom")),
      perk("cold_eyes", "차가운 눈", "Cold eyes", "그 눈빛 앞에서 거짓말이 어렵다.", "It is hard to lie under that gaze.", kind("dread", 5)),
      perk("web", "거미줄", "The web", "궁궐 곳곳에 사람을 심는다.", "People planted in every corner of the palace.", rs("order", 1)),
      perk("poise", "흔들리지 않는 얼굴", "An unreadable face", "속내를 내보이지 않는다.", "Never shows a thing.", kind("calm", 2)),
      perk("schemer", "모사꾼", "The schemer", "한 수 앞을 본다.", "Always a move ahead.", ab("wisdom")),
      perk("feared", "두려움의 그림자", "A shadow of fear", "이름만 들어도 몸을 사린다.", "Folk flinch at the name.", kind("dread", 10))]),
    ("learning", "wisdom", "학문의 길", "The Way of Learning", "책과 별과 사람의 이치를 묻는다.", "Questioning books, stars and the ways of people.",
     {"curiosity": 4, "temperance": 1},
     [perk("classics", "경전 공부", "The classics", "옛 성현의 말을 읽는다.", "Reads the words of the old sages.", ab("wisdom")),
      perk("academy", "학당", "The academy", "젊은 선비를 길러 낸다.", "Raises young scholars.", rs("learning", 2)),
      perk("meditation", "명상", "Meditation", "마음을 고요히 한다.", "Stills the mind.", kind("calm", 3)),
      perk("physician", "의술", "Medicine", "몸의 이치를 안다.", "Knows the body's ways.", kind("calm", 1), rs("growth", 1)),
      perk("scholar", "대학자", "Great scholar", "천하의 선비가 찾아온다.", "Scholars come from all over the world.", ab("wisdom"), kind("renown", 1)),
      perk("sage", "현자", "The sage", "그 말이 곧 책이 된다.", "Their words become books.", rs("learning", 2), kind("renown", 2))]),
    ("mysticism", "wisdom", "도술의 길", "The Way of the Mystic", "기를 다스리고 하늘과 땅의 소리를 듣는다.", "Mastering the breath and listening to heaven and earth.",
     {"piety": 4, "curiosity": 2},
     [perk("breath", "기 수련", "Breathwork", "숨을 고르면 마음이 따른다.", "Steady the breath and the mind follows.", kind("calm", 3)),
      perk("talismans", "부적", "Talismans", "문마다 붙은 부적이 사람들을 안심시킨다.", "Talismans on every door put folk at ease.", rs("order", 1)),
      perk("star_reading", "별 읽기", "Reading the stars", "별자리로 때를 안다.", "Knows the season by the stars.", rs("food", 5), ab("wisdom")),
      perk("iron_body", "금강신", "Body of iron", "기가 몸을 단단하게 한다.", "Breath hardens the body.", ab("valour")),
      perk("exorcist", "축귀", "The exorcist", "귀신도 그 앞에서 물러난다.", "Even ghosts give way before them.", kind("dread", 5), kind("renown", 1)),
      perk("immortal_path", "선인의 길", "The immortal's path", "세속의 근심이 닿지 않는다.", "Worldly cares no longer reach them.", kind("calm", 4), kind("renown", 1))]),
]


def write_lifestyles(content, pack):
    folder = os.path.join(content, pack, "lifestyles")
    os.makedirs(folder, exist_ok=True)
    for old in glob.glob(os.path.join(folder, "*.json")):
        os.remove(old)
    for order, (name, ability, ko, en, dko, den, leans, perks) in enumerate(LIFESTYLES):
        data = {"id": f"{pack}:lifestyle/{name}", "names": t(ko, en), "description": t(dko, den), "order": order,
                "ability": ability, "leans": [{"facet": k, "weight": v} for k, v in leans.items()], "perks": perks}
        with open(os.path.join(folder, f"{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")

    localized = {"type": "object", "required": ["ko", "en"], "additionalProperties": False,
                 "properties": {"ko": {"type": "string", "minLength": 1}, "en": {"type": "string", "minLength": 1}}}
    facet = {"enum": ["courage", "compassion", "ambition", "honor", "curiosity", "temperance", "sociability", "piety"]}
    schema = {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "Hanul lifestyle",
        "description": "A path a grown person walks for years (CK3-style lifestyle): experience comes with the days and unlocks its perks in order. Generated by tools/reign/content.py.",
        "type": "object", "required": ["id", "names", "ability", "perks"], "additionalProperties": False,
        "properties": {
            "id": {"type": "string", "pattern": "^[a-z][a-z0-9_]*:lifestyle/[a-z][a-z0-9_-]*$"},
            "names": localized, "description": localized, "order": {"type": "integer"},
            "ability": {"enum": ["valour", "wisdom", "command", "governance", "charm"]},
            "leans": {"type": "array", "items": {"type": "object", "required": ["facet", "weight"], "additionalProperties": False,
                                                  "properties": {"facet": facet, "weight": {"type": "integer", "minimum": -10, "maximum": 10}}}},
            "perks": {"type": "array", "minItems": 1, "maxItems": 16, "items": {
                "type": "object", "required": ["key", "names", "effects"], "additionalProperties": False,
                "properties": {
                    "key": {"type": "string", "pattern": "^[a-z][a-z0-9_]*$"}, "names": localized, "description": localized,
                    "effects": {"type": "array", "items": {"type": "object", "required": ["kind", "amount"], "additionalProperties": False, "properties": {
                        "kind": {"enum": ["ability", "realm", "calm", "renown", "dread"]},
                        "ability": {"enum": ["valour", "wisdom", "command", "governance", "charm"]},
                        "stat": {"enum": ["income", "silver", "order", "growth", "learning", "recruits", "food", "walls", "rest"]},
                        "amount": {"type": "integer", "minimum": -20, "maximum": 20}}}}}}},
        },
    }
    with open(os.path.join(content, "schema", "lifestyle.schema.json"), "w", encoding="utf-8") as fh:
        json.dump(schema, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    return len(LIFESTYLES)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--content", default="content")
    parser.add_argument("--pack", default="core")
    args = parser.parse_args()
    folder = os.path.join(args.content, args.pack, "events")
    for old in glob.glob(os.path.join(folder, "dilemma_*.json")):
        os.remove(old)

    for name, ko_title, en_title, ko_text, en_text, cond, options in DILEMMAS:
        data = {
            "id": f"{args.pack}:event/dilemma_{name}",
            "names": t(ko_title, en_title),
            "text": t(ko_text, en_text),
            "subject": "ruler",
            "dilemma": True,
            "weight": cond.get("weight", 10),
        }
        if cond.get("tone"):
            data["tone"] = cond["tone"]
        if cond.get("minStress"):
            data["minStress"] = cond["minStress"]
        if cond.get("other"):
            data["other"] = cond["other"]
        if cond.get("stages"):
            data["stages"] = cond["stages"]
        if cond.get("facets"):
            data["facets"] = bound(cond["facets"])
        if cond.get("realm"):
            data["realm"] = [r for r in cond["realm"]]
        data["cooldown"] = cond.get("cooldown", 1440)
        data["options"] = options
        with open(os.path.join(folder, f"dilemma_{name}.json"), "w", encoding="utf-8") as fh:
            json.dump(data, fh, ensure_ascii=False, indent=2)
            fh.write("\n")

    count = write_ambitions(args.content, args.pack)
    paths = write_lifestyles(args.content, args.pack)
    print(f"reign: wrote {len(DILEMMAS)} dilemmas, {count} ambitions and {paths} lifestyles")


if __name__ == "__main__":
    main()
