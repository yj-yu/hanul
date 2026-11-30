"""Kinds of spreading legend (퍼지는 전설): what a hero or a ruler may pay to have told about themselves. {subject},
{house} and {place} are filled in when the legend is shown."""
from common import LEGENDS, loc


def G(name, ko, en, tko, ten, theme, cost, strength, spread, regions, ability="charm", fame=0, fame_every=0,
      prestige_every=0, complete_fame=0, complete_prestige=0):
    d = {"id": f"core:legend/{name}", "names": loc(ko, en), "text": loc(tko, ten), "theme": theme, "cost": cost,
         "minFame": fame, "strength": strength, "ability": ability, "spreadDays": spread, "regions": regions}
    if fame_every: d["fameEvery"] = fame_every
    if prestige_every: d["prestigeEvery"] = prestige_every
    if complete_fame: d["completeFame"] = complete_fame
    if complete_prestige: d["completePrestige"] = complete_prestige
    LEGENDS.append(d)


# ---------------------------------------------------------------- deeds of arms
G("lone_bridge", "홀로 다리를 지킨 이", "The One Who Held the Bridge",
  "{place}의 좁은 다리에서 {subject}이(가) 해 질 녘까지 홀로 버텼다고 한다. 다리 밑 물이 사흘 동안 붉었다고 덧붙이는 이도 있다.",
  "They say {subject} held the narrow bridge at {place} alone until sundown. Some add that the water below ran red for three days.",
  "valour", 160, 30, 8, 10, ability="valour", fame=20, fame_every=3, complete_fame=15)
G("hundred_arrows", "백 개의 화살을 맞고도", "A Hundred Arrows and Still Standing",
  "{subject}은(는) 등에 화살 백 개를 꽂은 채 깃발을 놓지 않았다. 장터 아이들은 그 흉내를 내며 논다.",
  "{subject} kept hold of the banner with a hundred arrows in their back. Market children play at it now.",
  "valour", 220, 36, 9, 12, ability="valour", fame=40, fame_every=3, complete_fame=20, complete_prestige=10)
G("tiger_bare_hands", "맨손으로 범을 누른 날", "The Day of the Tiger",
  "{place} 고갯마루에서 {subject}이(가) 맨손으로 범을 눌러 앉혔다. 범은 그 뒤로 사람을 해치지 않았다고 한다.",
  "On the pass above {place}, {subject} pinned a tiger with bare hands. They say it never harmed anyone again.",
  "valour", 120, 26, 7, 8, ability="valour", fame=10, fame_every=3, complete_fame=12)
G("night_of_banners", "깃발이 백 개였던 밤", "The Night of a Hundred Banners",
  "적은 {subject}의 진에 깃발이 백 개라 여기고 물러갔다. 실은 열 명이 밤새 깃발을 옮겨 꽂았을 뿐이었다.",
  "The enemy saw a hundred banners over {subject}'s camp and withdrew. In truth ten soldiers moved the same flags all night.",
  "valour", 180, 30, 8, 10, ability="command", fame=25, fame_every=3, complete_fame=16, complete_prestige=6)

# ---------------------------------------------------------------- origins of a house
G("star_fallen_cradle", "요람에 떨어진 별", "The Star in the Cradle",
  "{house} 가문의 첫 아이가 태어난 밤, 별 하나가 요람 곁에 떨어졌다. 그 별돌은 아직 가문 사당에 있다고 한다.",
  "The night the first child of House {house} was born, a star fell beside the cradle. They say the star-stone still sits in the house shrine.",
  "lineage", 200, 28, 10, 12, prestige_every=2, complete_prestige=40)
G("river_dragon_bride", "강룡의 신부", "The River Dragon's Bride",
  "{house} 가문의 시조 할머니는 강룡의 딸이었다. 그래서 그 집안 사람은 물에 빠져 죽지 않는다고들 한다.",
  "The foremother of House {house} was a river dragon's daughter, so folk say none of that blood will ever drown.",
  "lineage", 240, 32, 10, 14, prestige_every=2, complete_prestige=50)
G("borrowed_sword", "하늘에서 빌린 칼", "The Sword Borrowed from Heaven",
  "{house} 가문의 시조는 하늘에서 칼 한 자루를 빌려 나라를 세웠다. 언젠가 그 칼을 돌려주는 날이 온다고 한다.",
  "The founder of House {house} borrowed a sword from heaven to found a realm. One day, they say, it must be returned.",
  "lineage", 300, 38, 11, 16, ability="command", fame=30, prestige_every=2, complete_prestige=70, complete_fame=10)
G("well_of_ancestors", "조상의 우물", "The Well of the Ancestors",
  "{house} 가문 옛 집터의 우물은 가뭄에도 마르지 않았다. 마을 사람들은 그 우물을 지금도 {house}의 우물이라 부른다.",
  "The well at the old seat of House {house} never ran dry, even in drought. The village still calls it {house}'s well.",
  "lineage", 140, 22, 9, 9, ability="governance", prestige_every=2, complete_prestige=25)

# ---------------------------------------------------------------- folk tales
G("rice_cake_debt", "떡 한 덩이의 빚", "A Debt of One Rice Cake",
  "배고픈 날 떡 한 덩이를 얻어먹은 {subject}이(가) 십 년 뒤 그 집에 소 한 마리를 몰고 왔다고 한다.",
  "Fed one rice cake on a hungry day, {subject} came back ten years later leading an ox to that house.",
  "folk", 50, 14, 5, 7, fame_every=4, complete_fame=6)
G("lost_shoe", "잃어버린 신 한 짝", "The Lost Shoe",
  "{place} 장터에서 {subject}이(가) 흘린 신 한 짝을 신은 사람마다 운이 트였다. 지금은 그 신을 찾는 사람이 더 많다.",
  "Everyone who wore the shoe {subject} dropped in the market at {place} found good luck. Now more people look for the shoe than for {subject}.",
  "folk", 60, 16, 5, 8, fame_every=4, complete_fame=8)
G("crow_messenger", "까마귀 심부름꾼", "The Crow Messenger",
  "{subject}은(는) 까마귀와 말이 통해 먼 고을 소식을 하루 만에 들었다고 한다. 그래서 그 앞에서는 까마귀를 쫓지 않는다.",
  "{subject} could talk with crows and heard news from far towns within a day, they say. No one chases crows away near them.",
  "folk", 80, 18, 6, 9, ability="wisdom", fame_every=3, complete_fame=8)

# ---------------------------------------------------------------- wisdom and judgement
G("two_mothers", "두 어미의 재판", "The Judgement of Two Mothers",
  "아이 하나를 두고 다투는 두 어미 앞에서 {subject}은(는) 아이를 놓고 줄다리기를 시켰다. 먼저 손을 놓은 쪽에 아이를 주었다.",
  "When two mothers fought over one child, {subject} had them pull the child between them, and gave the child to the one who let go first.",
  "wisdom", 140, 26, 8, 10, ability="wisdom", fame=15, fame_every=3, complete_fame=14, complete_prestige=8)
G("measured_rain", "비를 되로 잰 원님", "Rain Measured by the Bushel",
  "{subject}은(는) 흉년에 하늘에 내린 비를 되로 재어 세금을 깎아 주었다. 백성은 그해 처음으로 세금 내는 날 웃었다.",
  "In a lean year {subject} measured the rain by the bushel and cut the tax to match. People laughed on tax day for the first time.",
  "wisdom", 170, 28, 9, 11, ability="governance", fame=15, fame_every=3, complete_fame=12, complete_prestige=12)
G("riddle_at_gate", "성문의 수수께끼", "The Riddle at the Gate",
  "{place} 성문을 막아선 괴인의 수수께끼를 {subject}이(가) 셋 다 풀었다. 괴인은 웃으며 돌이 되었고, 그 돌은 지금 길손의 의자가 되었다.",
  "{subject} answered all three riddles of the stranger who barred the gate at {place}. The stranger laughed and turned to stone, and the stone is a seat for travellers now.",
  "wisdom", 110, 22, 7, 9, ability="wisdom", fame=5, fame_every=3, complete_fame=10)
