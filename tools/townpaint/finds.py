#!/usr/bin/env python3
"""Writes the finds of the towns' hidden spots: encounters of venue "hidden" (content/core/encounters/hidden_*.json)
that open when the hero searches a dead-end lane, a riverside step or a corner under the wall. Many of them are small
doors into the folktales of the codex. Edit the table here and re-run, or edit the JSON directly.

    python3 tools/townpaint/finds.py --content content
"""
import argparse
import json
import pathlib


def L(ko, en):
    return {"ko": ko, "en": en}


def opt(ko, en, effects=None, text=None, check=None, fail=None, fail_text=None, cost=None, requires=None):
    o = {"names": L(ko, en)}
    if requires:
        o["requires"] = requires
    if cost:
        o["cost"] = cost
    if check:
        o["check"] = check
    if effects:
        o["effects"] = effects
    if text:
        o["text"] = L(*text)
    if fail:
        o["failEffects"] = fail
    if fail_text:
        o["failText"] = L(*fail_text)
    return o


def silver(a, b=None):
    e = {"kind": "silver", "amount": a}
    if b is not None:
        e["max"] = b
    return e


def eff(kind, amount=None, **kw):
    e = {"kind": kind}
    if amount is not None:
        e["amount"] = amount
    e.update(kw)
    return e


def lore(name):
    return {"kind": "lore", "lore": f"core:lore/{name}"}


FINDS = [
    ("old_pouch", L("돌 밑의 낡은 주머니", "The pouch under the stone"), 12, {}, L(
        "골목 끝 헐거운 돌 밑에 낡은 가죽 주머니가 끼어 있다. 쩔렁, 엽전 소리가 난다.",
        "Under a loose stone at the end of the lane, an old leather pouch is wedged. It clinks."), [
        opt("챙긴다", "Keep it", [silver(6, 18)], ("주머니가 제법 묵직하다. 누가 숨겨 둔 비상금이었을까.", "It's heavier than it looked. Someone's rainy-day money.")),
        opt("주인을 수소문한다", "Ask around for the owner", [eff("repute", 2), eff("fame", 1)], ("국밥집 노파가 눈물을 글썽이며 고맙다고 했다. 죽은 영감이 숨겨 둔 돈이란다.", "An old woman at the soup house wept her thanks: her late husband's hidden savings.")),
    ]),
    ("buried_jar", L("묻힌 항아리", "The buried jar"), 9, {}, L(
        "담 모퉁이 흙이 유난히 무르다. 파 보니 주둥이를 기름종이로 봉한 작은 항아리가 나온다.",
        "The earth at the corner of the wall is oddly soft. Digging, you find a small jar sealed with oiled paper."), [
        opt("봉한 종이를 뜯는다", "Break the seal", [silver(10, 30)], ("옛 엽전이 가득하다. 난리 때 누가 묻어 두고 돌아오지 못한 모양이다.", "Full of old coins. Someone buried it in a war and never came back."),
            check={"ability": "valour", "difficulty": 35}, fail=[eff("stress", 8)], fail_text=("항아리 속에서 독사가 고개를 들었다! 간신히 피했다.", "A viper rose from the jar! You barely got clear.")),
        opt("도로 묻어 둔다", "Bury it again", [eff("stress", -4)], ("남의 사연은 남의 것. 흙을 덮고 나니 마음이 가볍다.", "Another's story is theirs. Covering it back, you feel lighter.")),
    ]),
    ("goblin_club", L("도깨비가 두고 간 것", "What the goblin left"), 6, {"hourFrom": 19, "hourTo": 23}, L(
        "어두운 골목 끝에 시퍼런 불이 두어 번 깜빡이더니, 혹 달린 방망이 하나가 덩그러니 남았다. 어디선가 '금 나와라 뚝딱' 하는 소리가 들린 것 같다.",
        "At the dark end of the lane a blue fire blinked twice, and a knobbed club was left lying there. Somewhere, someone seemed to say 'gold, come out!'"), [
        opt("방망이를 줍는다", "Pick up the club", [{"kind": "item", "item": "core:item/goblin_club"}, lore("goblin_club")], ("방망이가 손에 착 붙는다. 혹부리 영감 이야기가 떠오른다.", "The club fits your hand. You remember the tale of the old man with the lump.")),
        opt("그냥 둔다. 도깨비 물건은 탈이 난다", "Leave it; goblin things bring trouble", [lore("goblin_club"), eff("stress", -3)], ("뒤에서 껄껄 웃는 소리가 났다. 도깨비도 사람을 시험하는 모양이다.", "Laughter behind you. Even goblins test people, it seems.")),
    ]),
    ("swallow", L("다리 다친 제비", "The swallow with a broken leg"), 8, {"seasons": ["spring", "summer"]}, L(
        "처마 밑 담장 아래, 다리가 부러진 제비 새끼가 파닥거린다.",
        "Under the eaves by the wall, a swallow chick with a broken leg flutters."), [
        opt("부목을 대어 준다", "Splint its leg", [lore("swallow_gourd"), eff("fame", 1), eff("skill", 1, skill="core:skill/medicine")], ("제비가 손등을 콕 쪼고 날아갔다. 내년 봄엔 박씨를 물어 올지도.", "It pecked your hand and flew. Next spring it may bring a gourd seed."),
            check={"ability": "wisdom", "skill": "core:skill/medicine", "difficulty": 30}, fail=[eff("stress", 3)], fail_text=("손이 서툴러 제비가 더 놀랐다. 그래도 둥지엔 돌려놓았다.", "Clumsy hands only frightened it more, but you put it back in the nest.")),
        opt("둥지에 올려만 준다", "Just lift it to the nest", [eff("stress", -2)], ("어미가 돌아와 새끼를 감쌌다.", "The mother came back and covered it.")),
    ]),
    ("snail", L("우물가의 큰 우렁이", "The great snail by the well"), 6, {}, L(
        "물가 돌계단에 사발만 한 우렁이가 붙어 있다. 들어 올리니 껍데기 안에서 은은한 빛이 난다.",
        "On the stone steps by the water clings a snail as big as a bowl. Lifting it, a soft glow shows inside the shell."), [
        opt("집에 데려가 물독에 넣어 둔다", "Take it home to the water jar", [lore("snail_bride"), eff("stress", -6)], ("그날 밤, 누군가 차려 놓은 따뜻한 밥상이 있었다… 꿈이었을까.", "That night a warm meal was laid out for you… or was it a dream?")),
        opt("물에 돌려보낸다", "Return it to the water", [eff("repute", 1), lore("snail_bride")], ("우렁이가 물살을 타고 사라졌다. 어디선가 고맙다는 목소리가 들린 듯하다.", "It slid away on the current. A voice seemed to thank you.")),
    ]),
    ("sealed_letter", L("봉한 편지", "The sealed letter"), 10, {}, L(
        "막다른 골목 담 틈에 밀랍으로 봉한 편지가 꽂혀 있다. 겉봉에는 '보는 이에게'라고만 적혀 있다.",
        "Wedged in a crack at the dead end is a letter sealed with wax, addressed only 'To whoever finds this'."), [
        opt("뜯어 읽는다", "Open and read it", [eff("reveal", 1), eff("skill", 1, skill="core:skill/letters")], ("옛 지도 한 조각이 들어 있었다. 가까운 곳에 무언가 숨겨진 곳이 표시되어 있다!", "A scrap of an old map: it marks something hidden nearby!"),
            check={"ability": "wisdom", "skill": "core:skill/letters", "difficulty": 40}, fail=[eff("stress", 2)], fail_text=("글자가 너무 낡아 알아볼 수 없다.", "The writing is too worn to read.")),
        opt("관아에 가져다준다", "Take it to the magistrate", [eff("fame", 2), eff("relation_ruler", 3)], ("관아에서 반색했다. 오래 찾던 밀서였단다.", "The office was delighted: a secret letter they had long sought.")),
    ]),
    ("cat_trail", L("고양이가 이끄는 곳", "Where the cat leads"), 9, {}, L(
        "얼룩 고양이가 자꾸 뒤를 돌아보며 담 밑으로 이끈다. 따라가 보니 쥐구멍 옆에 반짝이는 게 있다.",
        "A tabby keeps looking back, leading you under the wall. Beside a rat hole, something glints."), [
        opt("손을 넣어 꺼낸다", "Reach in for it", [{"kind": "item", "item": "core:item/iris_hairpin"}], ("붓꽃을 새긴 비녀다. 누가 잃어버렸을까.", "A hairpin carved with irises. Who lost it?"),
            check={"ability": "valour", "difficulty": 20}, fail=[eff("stress", 4)], fail_text=("쥐에게 손가락을 물렸다! 고양이가 한심하다는 듯 쳐다본다.", "A rat bit your finger! The cat looks at you with contempt.")),
        opt("고양이에게 먹을 걸 나눠 준다", "Share some food with the cat", [eff("stress", -5)], ("고양이가 무릎에 올라와 골골거린다. 이것도 보물이다.", "It climbs on your knee and purrs. That's treasure too.")),
    ]),
    ("smuggler_cache", L("밀수꾼의 은닉처", "The smugglers' cache"), 7, {}, L(
        "강가 계단 밑, 거적을 들추니 소금과 비단 꾸러미가 쌓여 있다. 세금을 피한 밀수품이 분명하다.",
        "Under the riverside steps, beneath a mat, sacks of salt and bolts of silk. Untaxed goods, surely."), [
        opt("한 꾸러미 챙긴다", "Take a bundle", [silver(20, 40), eff("heat", 10)], ("팔면 제법 되겠다. 다만 누가 봤을지도.", "It will fetch a good price. Someone may have seen, though.")),
        opt("관아에 고한다", "Report it", [silver(5, 10), eff("repute", 3), eff("relation_ruler", 2)], ("포졸들이 들이닥쳤다. 포상금이 조금 나왔다.", "Constables swooped in; a small reward came your way.")),
        opt("못 본 척한다", "Pretend you saw nothing", [], ("누군가 뒤에서 고개를 끄덕였다. 밀수꾼에게도 인정은 있다.", "Someone behind you nodded. Even smugglers know a favour.")),
    ]),
    ("wall_words", L("성벽에 새긴 글", "Words carved in the wall"), 7, {}, L(
        "성벽 아래 이끼를 걷어 내니 오래된 글귀가 드러난다. 성을 쌓다 죽은 사람들의 이름인 듯하다.",
        "Scraping the moss under the wall bares old words: names, it seems, of those who died building it."), [
        opt("글을 읽고 넋을 기린다", "Read them and honour the dead", [lore("tears_wall"), eff("skill", 1, skill="core:skill/letters"), eff("stress", -3)], ("한 여인이 남편을 찾아 울다 성벽이 무너졌다는 옛이야기가 떠오른다.", "You recall the tale of the wife whose tears brought a wall down.")),
        opt("탁본을 떠서 판다", "Take a rubbing to sell", [silver(4, 12)], ("호사가가 값을 쳐 주었다.", "A collector paid for it.")),
    ]),
    ("beggar_sage", L("막다른 골목의 거지", "The beggar at the dead end"), 8, {}, L(
        "막다른 골목에 누더기를 걸친 노인이 앉아 있다. 눈빛만은 이상하리만치 맑다. '한 닢만 주게, 대신 쓸 만한 말을 하나 주지.'",
        "A ragged old man sits at the dead end, eyes strangely clear. 'Spare a coin, and I'll give you a word worth keeping.'"), [
        opt("엽전을 건넨다", "Give him a coin", [lore("foolish_old_man"), eff("stress", -4), eff("ability", 1, ability="wisdom")], ("'산을 옮기는 건 삽이 아니라 날마다 하는 일일세.' 노인은 어느새 사라졌다.", "'It isn't the shovel that moves the mountain, but the daily work.' Then he was gone."), cost=2),
        opt("지나친다", "Walk on", [], ("뒤에서 노인이 껄껄 웃었다.", "The old man laughed behind you.")),
    ]),
    ("crane", L("물가의 다친 학", "The wounded crane by the water"), 6, {}, L(
        "강가 갈대 사이에 날개를 다친 학 한 마리가 쓰러져 있다. 사냥꾼의 화살이 박혀 있다.",
        "Among the riverside reeds a crane lies with a wounded wing, a hunter's arrow in it."), [
        opt("화살을 뽑고 보살핀다", "Draw the arrow and tend it", [lore("crane_weaver"), eff("fame", 1), eff("stress", -3)], ("학이 세 번 울고 날아갔다. 언젠가 은혜를 갚으러 올지도 모른다.", "It cried three times and flew. Perhaps it will come to repay you one day.")),
        opt("사냥꾼에게 넘긴다", "Hand it to the hunter", [silver(3, 8)], ("사냥꾼이 몇 닢 쥐여 주었다. 학의 눈이 오래 남는다.", "The hunter pressed a few coins on you. The crane's eyes stay with you.")),
    ]),
    ("quiet_corner", L("고요한 구석", "A quiet corner"), 10, {}, L(
        "아무도 오지 않는 담 모퉁이. 바람 소리와 멀리서 들리는 장터 소리뿐이다.",
        "A corner nobody comes to: only the wind and the far-off noise of the market."), [
        opt("잠시 쉬어 간다", "Rest a moment", [eff("stress", -6)], ("숨을 고르니 마음이 맑아진다.", "Catching your breath, your mind clears.")),
        opt("구석구석 더 뒤진다", "Search every nook", [silver(1, 6)], ("먼지 속에서 엽전 몇 닢이 나왔다.", "A few coins turn up in the dust."),
            check={"ability": "wisdom", "skill": "core:skill/thievery", "difficulty": 25}, fail=[], fail_text=("먼지만 뒤집어썼다.", "Only dust for your trouble.")),
    ]),
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    out = pathlib.Path(args.content) / "core" / "encounters"
    keep = set()
    for key, names, weight, requires, text, options in FINDS:
        data = {"id": f"core:encounter/hidden_{key}", "names": names, "venues": ["hidden"], "weight": weight}
        if requires:
            data["requires"] = requires
        data["scenes"] = [{"id": "start", "text": text, "options": options}]
        name = f"hidden_{key}.json"
        keep.add(name)
        (out / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for old in out.glob("hidden_*.json"):
        if old.name not in keep:
            old.unlink()
    print(f"finds: wrote {len(FINDS)} hidden-spot encounters")


if __name__ == "__main__":
    main()
