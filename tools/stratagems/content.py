#!/usr/bin/env python3
"""Generate the stratagems (계책) and the twists a rumour picks up as it travels.

Stratagems go to content/core/stratagems/, one per kind the sim knows (StratagemKind): the four rumour ploys
(planted at once, then carried by the roads) and the five covert plots (암계) that take days to ripen.
Rumour twists go to content/core/rumourtwists/: the words a teller adds when a story has come a long way, by how
far it has swollen (level 1-3) and whether it is good or bad news.

    python3 tools/stratagems/content.py --content content
"""

import argparse
import json
import os

# (kind, ko name, en name, ko description, en description, cost, days, cunning needed, reach)
STRATAGEMS = [
    ("slander", "헐뜯기", "Slander",
     "주막과 장터에 그 사람의 추문을 흘린다. 소문이 닿는 고을마다 이름이 깎이고, 들킨 쪽은 원한을 산다.",
     "Let a scandal about someone loose in the inns and markets. Their name sinks in every town the talk reaches; "
     "if it is traced back, they will not forget.",
     20, 0, 25, 3),
    ("praise", "이름 높이기", "Spread a Name",
     "이야기꾼과 떠돌이 악사에게 은을 쥐여 주고 그 사람의 무용담을 노래하게 한다. 명성이 오르고 고을마다 반긴다.",
     "Put silver in the hands of storytellers and wandering singers to sing someone's deeds. Their fame grows and "
     "towns welcome them.",
     25, 0, 15, 3),
    ("provoke", "전쟁 부추기기", "Stir Up War",
     "한 나라의 군주가 다른 나라를 모욕했다는 거짓말을 퍼뜨린다. 소문이 그 나라 땅을 돌수록 두 조정 사이가 틀어진다.",
     "Spread the lie that one realm's ruler has insulted another. The further it runs through the insulted realm, "
     "the worse the two courts get on, and wars have started over less.",
     40, 0, 40, 4),
    ("unrest", "민심 흔들기", "Sow Unrest",
     "세금이 오르고 곳간이 비었다는 말을 퍼뜨려 한 나라의 고을을 들쑤신다. 소문이 닿는 그 나라 고을마다 질서가 흔들린다.",
     "Whisper that taxes are rising and the granaries are empty. Order slips in every town of that realm the talk reaches.",
     30, 0, 35, 3),
    ("discord", "이간계", "Sow Discord",
     "장수와 그 주군 사이에 의심을 심는다. 성공하면 둘의 정이 식고 충성이 크게 떨어진다. 충성이 바닥나면 장수는 떠난다.",
     "Plant doubt between a general and their lord. If it works, the bond cools and loyalty drops hard; "
     "a general with no loyalty left walks out.",
     30, 14, 35, 0),
    ("defect", "내응 공작", "Win a Defector",
     "다른 나라의 충성이 흔들리는 사람에게 밀사를 보내 우리 편으로 넘어오게 한다. 충직한 자는 넘어오지 않는다.",
     "Send a go-between to someone of another realm whose loyalty is wavering and bring them over. The loyal will not come.",
     60, 24, 45, 0),
    ("sabotage", "화공", "Fire the Supplies",
     "가까이 있는 적군의 군량 수레에 불을 놓는다. 성공하면 군량이 반으로 줄고 사기가 꺾인다.",
     "Set fire to the supply wagons of an enemy army nearby. If it works, they lose half their food and their spirit sags.",
     25, 6, 30, 0),
    ("false_orders", "거짓 명령", "False Orders",
     "적 장수의 필체를 흉내 낸 명령서를 보낸다. 속은 적군은 며칠 동안 제자리에 멈춰 서서 새 명령을 기다린다.",
     "Send orders in a forged hand to an enemy general. The deceived army halts where it stands for days, "
     "waiting for word that never comes.",
     35, 4, 50, 0),
    ("ambush", "매복계", "Lay an Ambush",
     "우리 군이 있는 고을이나 그 옆 고을 길목에 군사를 숨겨 둔다. 그곳에서 벌어지는 다음 싸움에서 적은 기습을 당한다. "
     "숲과 언덕에서 더 잘 먹힌다.",
     "Hide soldiers along the road in a region where our army stands, or the next one over. The next battle fought "
     "there catches the enemy by surprise. Woods and hills suit it best.",
     20, 3, 25, 0),
]

# (level, tone, ko, en): what the teller adds once the story has come far. tone: good, bad or any.
TWISTS = [
    (1, "any", "…라고들 하더군.", "…or so they say."),
    (1, "any", "내가 들은 건 그 정도야.", "That's how I heard it, anyway."),
    (1, "any", "건너 들은 얘기지만.", "Mind you, I had it secondhand."),
    (1, "good", "다들 잔을 들어 축하했다나.", "They say folk raised their cups to it."),
    (1, "bad", "다들 쉬쉬하는 눈치야.", "Folk keep their voices down about it."),
    (1, "good", "그 근방 사람들은 아직도 그 얘기뿐이래.", "They still talk of nothing else around there."),
    (1, "bad", "그 근방은 분위기가 흉흉하다지.", "They say the mood there has turned ugly."),
    (2, "any", "그런데 말이 오면서 두 배는 커졌을걸.", "Though it's doubled in size on the way here, I'd bet."),
    (2, "any", "장꾼 셋한테 들었는데 셋 다 말이 달랐어.", "Three peddlers told me, and no two told it the same."),
    (2, "good", "듣자 하니 하룻밤 새 벌어진 일이래.", "And all in a single night, they say."),
    (2, "good", "그 이름만 들어도 도적들이 길을 비킨다더라.", "They say bandits step off the road at the very name."),
    (2, "bad", "듣기로는 죽은 사람이 열은 넘는다던데.", "I heard it cost more than ten lives."),
    (2, "bad", "하늘이 노했다는 말까지 돌아.", "Some even say heaven itself is angry."),
    (2, "any", "주막마다 이야기가 조금씩 달라.", "Every inn tells it a little differently."),
    (3, "any", "아니, 사람들 말로는 하늘이 갈라졌다던데!", "No, people swear the sky split open!"),
    (3, "any", "이쯤 되면 진짜가 뭔지 아무도 몰라.", "By now nobody knows what's true any more."),
    (3, "good", "용이 내려와 도왔다는 사람까지 있어.", "Some even say a dragon came down to help."),
    (3, "good", "벌써 노래로 지어 부르는 아이들이 있더군.", "The children already have a song about it."),
    (3, "bad", "피가 강을 이뤘다는 말까지 나와.", "There's talk the rivers ran red."),
    (3, "bad", "귀신이 씌었다는 말까지 돌더군.", "Some say there's a ghost behind it all."),
    (3, "any", "전해 준 놈도 제 눈으로 본 건 아니래.", "And whoever told me never saw it with their own eyes."),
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
    for folder in ("stratagems", "rumourtwists"):
        target = os.path.join(core, folder)
        if os.path.isdir(target):
            for name in os.listdir(target):
                if name.endswith(".json"):
                    os.remove(os.path.join(target, name))

    for (kind, ko, en, dko, den, cost, days, cunning, reach) in STRATAGEMS:
        data = {
            "id": f"core:stratagem/{kind}",
            "kind": kind,
            "names": {"ko": ko, "en": en},
            "description": {"ko": dko, "en": den},
            "cost": cost,
            "days": days,
            "cunning": cunning,
        }
        if reach:
            data["reach"] = reach
        write(os.path.join(core, "stratagems", f"{kind}.json"), data)

    counts = {}
    for (level, tone, ko, en) in TWISTS:
        counts[(level, tone)] = counts.get((level, tone), 0) + 1
        tid = f"{tone}_{level}_{counts[(level, tone)]}"
        write(os.path.join(core, "rumourtwists", f"{tid}.json"), {
            "id": f"core:rumourtwist/{tid}",
            "level": level,
            "tone": tone,
            "text": {"ko": ko, "en": en},
        })

    print(f"stratagems: {len(STRATAGEMS)} stratagems, {len(TWISTS)} rumour twists")


if __name__ == "__main__":
    main()
