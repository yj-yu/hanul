#!/usr/bin/env python3
"""Writes the street talk of the towns (content/core/chatter): what townsfolk say when the hero stops them, and the
short words passers-by let fall. Edit the table here and re-run, or edit the JSON directly.

Each entry has a topic (when it is said), optional roles (the folk looks of content/core/sprites/folk.json that say it;
empty for anyone), optional cultures, `bark` for one-liners said in passing, and one or more lines said in turn.
Placeholders the town screen fills: {town} the town (a Korean particle after a word is written {town:은}, as in the rumour lines), {hero} the hero's name, {lord} who holds the town, {place} a
building in town and {way} which way it lies, {festival} the festival, {rumour} a piece of news heard here,
{legend} the name of an old tale and {tale} its telling.

    python3 tools/townpaint/chatter.py --content content
"""
import argparse
import json
import pathlib

ELDERS = ["elder", "monk", "scholar"]
WORKERS = ["farmer", "farmwife", "porter"]
TRADERS = ["merchant"]
YOUNG = ["youth", "maid"]

# id, topic, roles, bark, lines [(ko, en), ...], extra
CHATTER = [
    # Greetings and partings.
    ("greet_plain", "greeting", [], False, [("어서 오시오. {town:은} 처음이시오?", "Welcome. First time in {town}?")]),
    ("greet_busy", "greeting", WORKERS, False, [("바쁘니 짧게 하시오. 해 지기 전에 일을 끝내야 하니.", "Keep it short. I have to finish before the sun goes down.")]),
    ("greet_trader", "greeting", TRADERS, False, [("손님이시오? 아니면 구경꾼이시오? 둘 다 환영이오.", "A customer? Or just looking? Both are welcome.")]),
    ("greet_scholar", "greeting", ["scholar"], False, [("허허, 길손이시구먼. 길에서 본 것 중 기이한 게 있으면 들려주시게.", "Ah, a traveller. If you saw anything strange on the road, do tell.")]),
    ("greet_monk", "greeting", ["monk"], False, [("나무… 먼 길 오셨소. 발이 무거우면 마음도 무거운 법이오.", "Peace. You've come far. Heavy feet make a heavy heart.")]),
    ("greet_youth", "greeting", YOUNG, False, [("어, 칼 찼네요? 진짜 싸워 본 적 있어요?", "Oh, you carry a sword? Have you really fought?")]),
    ("greet_lady", "greeting", ["lady"], False, [("길을 막으시면 곤란합니다. 무슨 일이신지요?", "You're in my way. What is it?")]),
    ("bye_plain", "farewell", [], False, [("그럼 살펴 가시오.", "Go carefully, then.")]),
    ("bye_monk", "farewell", ["monk"], False, [("가는 길에 복이 따르길.", "May fortune walk with you.")]),
    ("bye_done", "farewell", [], False, [("할 말은 다 했소. 다른 사람한테도 물어보시오.", "That's all I know. Ask someone else.")]),

    # The hour.
    ("morning_bread", "morning", [], True, [("아침 장작 냄새가 좋구먼.", "Smell that morning woodsmoke.")]),
    ("morning_well", "morning", ["farmwife", "maid"], True, [("우물가 줄이 벌써 이렇게 길어?", "The well line is this long already?")]),
    ("morning_field", "morning", ["farmer"], False, [("해 뜨기 전에 논에 물을 대고 왔지. 이제야 한숨 돌리오.", "Watered the paddies before sunrise. Only now can I breathe.")]),
    ("day_heat", "day", [], True, [("해가 중천이니 그늘이 금값이오.", "Sun's high. Shade is worth gold.")]),
    ("day_sell", "day", TRADERS, True, [("싸요 싸! 오늘만 이 값이오!", "Cheap, cheap! This price today only!")]),
    ("day_sell2", "day", TRADERS, True, [("비단 한 필에 은 두 냥! 보고나 가시오!", "A bolt of silk for two silver! Have a look!")]),
    ("day_carry", "day", ["porter"], True, [("비켜요, 비켜! 짐 지나가오!", "Make way, make way! Load coming through!")]),
    ("day_gossip", "day", ["farmwife", "maid", "lady"], False, [("저기 대장간 집 아들이 서당 훈장 딸한테 장가간대요.", "The smith's boy is marrying the schoolmaster's daughter, they say."), ("쉿, 크게 말하면 안 돼요.", "Hush, not so loud.")]),
    ("day_study", "day", ["scholar"], False, [("시험이 석 달 남았소. 글 한 줄이 칼 한 자루보다 무겁지.", "Three months to the exam. One line of writing weighs more than a sword.")]),
    ("evening_home", "evening", [], True, [("해 넘어간다, 들어가자.", "Sun's going down. Let's head in.")]),
    ("evening_tavern", "evening", WORKERS + ["youth"], True, [("일 끝났으니 주막에서 한 잔!", "Work's done. One cup at the tavern!")]),
    ("evening_tavern2", "evening", [], False, [("주막 아궁이에 불 들어갔구먼. 오늘 국밥이 기막히다더이다.", "The tavern's fire is lit. They say tonight's soup is something else.")]),
    ("night_watch", "night", [], True, [("불조심! 문단속!", "Mind your fires! Bar your doors!")], dict(watch=True)),
    ("night_watch2", "night", [], False, [("이 밤중에 어딜 가시오? …아, 길손이구먼. 조심히 다니시오.", "Where to at this hour? …Ah, a traveller. Walk carefully."), ("요즘 밤길에 도둑이 들끓소.", "Thieves are thick on the night roads lately.")], dict(watch=True)),
    ("night_late", "night", [], True, [("이 밤에 왜 아직 안 자고…", "Why still awake at this hour…")]),
    ("night_stars", "night", ELDERS, False, [("저 별 보이오? 북쪽 끝에 붙박인 별. 길 잃으면 저것만 보고 걸으시오.", "See that star? The one nailed to the north. Lost, walk toward it and nothing else.")]),

    # The season and weather.
    ("spring_blossom", "spring", [], True, [("꽃 피니 마음도 들뜨네.", "Blossoms out, and the heart lifts.")]),
    ("spring_sow", "spring", ["farmer", "farmwife"], False, [("볍씨를 담갔소. 올해는 비가 제때 와야 할 텐데.", "I've soaked the seed. Pray the rain comes on time this year.")]),
    ("summer_heat", "summer", [], True, [("아이고 더워라.", "Oof, the heat.")]),
    ("summer_river", "summer", YOUNG, False, [("밤에 냇가에 가면 반딧불이가 쏟아져요. 같이 갈래요?", "At night the creek is full of fireflies. Want to come?")]),
    ("autumn_harvest", "autumn", ["farmer", "farmwife"], True, [("올해 벼가 잘 여물었소!", "The rice ripened well this year!")]),
    ("autumn_tax", "autumn", WORKERS, False, [("거둬들이기 무섭게 세금이 오른다오.", "Taxes rise as fast as the harvest comes in.")]),
    ("winter_cold", "winter", [], True, [("손이 다 얼었네.", "My hands are frozen.")]),
    ("winter_food", "winter", ELDERS, False, [("겨울은 곳간 바닥을 보는 철이오. 사람 속도 그렇고.", "Winter is when you see the bottom of the granary. And of people too.")]),
    ("rain_grumble", "rain", [], True, [("또 비야…", "Rain again…")]),
    ("rain_roof", "rain", ["farmer", "porter"], False, [("지붕이 새서 밤새 대야를 받쳤소.", "Roof leaks. I held a basin under it all night.")]),
    ("snow_play", "snow", YOUNG, True, [("눈이다! 눈싸움하자!", "Snow! Snowball fight!")]),
    ("snow_quiet", "snow", ELDERS, False, [("눈 오는 날은 발자국이 거짓말을 못 하지.", "On a snowy day, footprints cannot lie.")]),

    # Festivals.
    ("festival_joy", "festival", [], True, [("오늘은 {festival}! 실컷 놀자!", "It's {festival}! Let's make merry!")]),
    ("festival_food", "festival", ["farmwife", "maid"], True, [("떡 한 접시 드시고 가시오!", "Have a plate of rice cake!")]),
    ("festival_contest", "festival", ["youth", "porter"], False, [("{festival}에 겨루기가 열린대요. 장사 나리도 나가 보시지요?", "They hold a contest at {festival}. Won't you enter, sir?")]),
    ("festival_old", "festival", ELDERS, False, [("{festival:은} 우리 할아버지의 할아버지 때부터 지켜 온 날이오.", "We've kept {festival} since my grandfather's grandfather."), ("조상님들도 오늘 밤엔 등불 따라 내려오신다지.", "They say the ancestors come down tonight, following the lanterns.")]),
    ("eve_prepare", "eve", [], True, [("내일이 {festival}이라 바쁘다 바빠!", "{festival} tomorrow. So much to do!")]),
    ("eve_lantern", "eve", ["farmwife", "maid", "youth"], False, [("등을 다 달았어요. 내일 밤 불 켜면 장관일 거예요.", "All the lanterns are hung. Tomorrow night, when they're lit, it'll be a sight.")]),

    # The hero's name in town.
    ("famous_whisper", "famous", [], True, [("저분이 {hero}래!", "That's {hero}!")]),
    ("famous_ask", "famous", YOUNG, False, [("혹시 {hero} 님이세요? 이야기 많이 들었어요!", "Are you {hero}? I've heard so much about you!"), ("나중에 저도 데려가 주세요!", "Take me with you someday!")]),
    ("famous_elder", "famous", ELDERS, False, [("{hero}… 이름값이 무거울 게요. 이름은 칼보다 오래 남으니 함부로 쓰지 마시오.", "{hero}… a heavy name to carry. A name outlives a sword; don't spend it lightly.")]),
    ("stranger_eye", "stranger", [], True, [("못 보던 얼굴인데…", "Never seen that face before…")]),
    ("stranger_warn", "stranger", WORKERS, False, [("떠돌이시구먼. 여기선 관아 눈에 띄지 않는 게 좋소.", "A wanderer, eh. Best not to catch the magistrate's eye here.")]),

    # The town and its holder.
    ("lord_good", "lord", [], False, [("{lord} 나리가 다스린 뒤로 길에 도둑이 줄었소.", "Since {lord} took the town, there are fewer thieves on the road.")]),
    ("lord_tax", "lord", WORKERS, False, [("{lord:은} 세금은 잘 걷는데 다리는 언제 고쳐 주려나.", "{lord} collects taxes well enough. When will the bridge get fixed?")]),
    ("war_fear", "war", [], True, [("또 싸움이 난다는데…", "They say there'll be fighting again…")]),
    ("war_sons", "war", ["farmwife", "elder"], False, [("아들 녀석이 징집돼 갔소. 소식이 없으니 속이 타들어 가오.", "My boy was called up. No word yet; it eats me inside.")]),

    # Directions: point at a building in town.
    ("direct_place", "directions", [], False, [("{place:을} 찾으시오? {way:으로} 가 보시오.", "Looking for the {place}? Head {way}.")]),
    ("direct_place2", "directions", ["porter", "youth"], False, [("{place}요? 제가 하루에 열 번은 지나가요. {way}이에요.", "The {place}? I pass it ten times a day. It's {way}.")]),

    # News: a rumour heard in this town.
    ("rumour_heard", "rumour", [], False, [("들었소? {rumour}", "Have you heard? {rumour}")]),
    ("rumour_tavern", "rumour", WORKERS + TRADERS, False, [("주막에서 들은 얘긴데, {rumour}", "Heard it at the tavern: {rumour}"), ("믿거나 말거나요.", "Believe it or not.")]),
    ("rumour_whisper", "rumour", ["maid", "lady", "farmwife"], False, [("이건 비밀인데요… {rumour}", "This is a secret, but… {rumour}")]),

    # Old tales: the elders tell legends from the lore.
    ("legend_tell", "legend", ELDERS, False, [("옛이야기 하나 해 주리까? '{legend}'라는 이야기요.", "Shall I tell you an old tale? It's called '{legend}'."), ("{tale}", "{tale}"), ("믿든 말든 그건 듣는 사람 몫이오.", "Whether to believe it is up to the listener.")]),
    ("legend_child", "legend", YOUNG, False, [("할머니가 '{legend}' 얘기를 해 줬는데요, 진짜일까요?", "Grandma told me the tale of '{legend}'. Do you think it's true?"), ("{tale}", "{tale}")]),

    # Trades.
    ("trade_farmer", "trade", ["farmer"], False, [("땅은 거짓말을 안 하오. 사람이 하지.", "The land never lies. People do.")]),
    ("trade_merchant", "trade", TRADERS, False, [("물건은 싸게 사서 먼 데 판다. 장사는 그게 다요. 길이 막히면 굶는 거고.", "Buy cheap, sell far. That's all trade is. When the road closes, you starve.")]),
    ("trade_porter", "trade", ["porter"], False, [("내 등에 실린 소금 가마니가 저 성벽 돌보다 많을 거요.", "My back has carried more sacks of salt than there are stones in that wall.")]),
    ("trade_scholar", "trade", ["scholar"], False, [("붓은 칼보다 느리지만 더 멀리 가오.", "The brush is slower than the sword, but it goes further.")]),
    ("trade_monk", "trade", ["monk"], False, [("절에 시주하시면 등불 하나 더 켜겠소.", "Give to the temple and we'll light one more lamp.")]),
    ("trade_maid", "trade", ["maid"], False, [("대갓집 심부름이 하루 스무 번이에요. 발바닥에 불이 나요.", "Twenty errands a day for the big house. My soles are on fire.")]),
    ("trade_lady", "trade", ["lady"], False, [("저희 집안이 이 고을에서 제일 오래됐답니다. 문 앞 은행나무가 증거지요.", "My family is the oldest in this town. The ginkgo by our gate is proof.")]),
    ("trade_elder", "trade", ["elder"], False, [("이 고을 우물이 마른 적은 딱 한 번뿐이오. 그해 일은 말하지 않겠소.", "This town's well ran dry only once. I won't speak of that year.")]),
    ("trade_youth", "trade", ["youth"], False, [("저도 언젠가 큰 장수가 될 거예요. 지금은 나무 칼이지만요.", "I'll be a great general someday. It's a wooden sword for now.")]),
]

SCHEMA_TOPICS = sorted({row[1] for row in CHATTER})


def entry(row):
    key, topic, roles, bark, lines = row[:5]
    extra = row[5] if len(row) > 5 else {}
    data = {
        "id": f"core:chatter/{key}",
        "topic": topic,
    }
    if roles:
        data["roles"] = roles
    if bark:
        data["bark"] = True
    if extra.get("watch"):
        data["watch"] = True
    data["lines"] = [{"ko": ko, "en": en} for ko, en in lines]
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    out = pathlib.Path(args.content) / "core" / "chatter"
    out.mkdir(parents=True, exist_ok=True)
    keep = set()
    for row in CHATTER:
        data = entry(row)
        name = row[0] + ".json"
        keep.add(name)
        (out / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for old in out.glob("*.json"):
        if old.name not in keep:
            old.unlink()
    print(f"chatter: wrote {len(CHATTER)} entries, topics {', '.join(SCHEMA_TOPICS)}")


if __name__ == "__main__":
    main()
