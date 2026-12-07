namespace Hanul.Client.KeyMap;

/// <summary>
/// What each map command is for, in plain words of both languages, so the command bar finds a screen by what the
/// player wants ("who are my vassals", "I want to save") rather than by its short label. Search text only: never shown.
/// Pure C# so the tests can check every listed map command has words here.
/// </summary>
public static class HotkeyMeanings
{
    /// <summary>Sentences per hotkey id: Korean first, then English.</summary>
    public static IReadOnlyDictionary<string, string[]> Of { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["hero.sheet"] = new[] { "내 장수의 능력치와 소지품, 이번 달 할 일을 본다", "my hero's stats, gear, skills and this month's plans" },
        ["hero.town_guide"] = new[] { "마을 안에서 장터나 다른 시설의 실제 문으로 걷는다", "find and walk to the market or another public door in town" },
        ["hero.town"] = new[] { "지금 있는 고을 안으로 걸어 들어간다", "walk into the town I am in" },
        ["hero.fields"] = new[] { "고을 밖 들판과 길을 걸어 다닌다", "walk the open fields and roads outside town" },
        ["hero.focus_view"] = new[] { "여행 화면을 넓게 보거나 기본 배치로 돌아간다", "expand the exploration view or restore the standard layout" },
        ["hero.journal"] = new[] { "지금까지 다닌 곳과 발견한 것을 적은 여행 일지", "travel journal of places visited and discoveries" },
        ["hero.market"] = new[] { "저잣거리에서 물건을 사고팔고 일을 한다", "the market: buy, sell and find work in town" },
        ["hero.food_market"] = new[] { "남는 식량을 망태에 사 담고 부족한 장터에 먹을 것을 보탠다", "buy surplus food for your satchel or bring food to a market in need" },
        ["hero.relief_wagon"] = new[] { "전쟁으로 막힌 접경 고을에 식량 구호 수레를 보낸다", "send a food relief wagon to a market across the wartime border" },
        ["hero.recruit"] = new[] { "병사와 동료를 모아 무리를 키운다", "recruit soldiers and companions into my band" },
        ["hero.camp_provisions"] = new[] { "우방 주민에게 야영지로 나를 군량 주문", "request grain for my camp from friendly townsfolk" },
        ["hero.contract"] = new[] { "돈을 받고 맡는 의뢰와 일감", "contracts and paid jobs to take" },
        ["hero.serve"] = new[] { "영주를 섬기러 궁정에 들어간다", "enter a lord's service at court" },
        ["hero.leave"] = new[] { "섬기던 주군을 떠난다", "leave the lord I serve" },
        ["hero.outlaw"] = new[] { "산적이 되어 길을 턴다", "turn outlaw and rob the roads" },
        ["hero.outlaw_hint"] = new[] { "산적이 되는 법을 알려 준다", "how to become an outlaw" },
        ["hero.oath"] = new[] { "맹세와 서약을 살펴본다", "look at oaths and vows" },
        ["hero.oath_swear"] = new[] { "평생의 맹세를 한다", "swear a lifelong oath" },
        ["hero.books"] = new[] { "모은 책을 읽고 수수께끼를 푼다", "가지고 있는 서책과 글", "read the books I carry and solve their riddles" },
        ["hero.hunt"] = new[] { "괴물과 괴수를 사냥하러 간다", "hunt monsters and beasts" },
        ["map.act"] = new[] { "무엇을 할지 고르는 행동 메뉴", "the action menu: choose what to do" },
        ["map.halt"] = new[] { "부대를 멈춰 세운다", "halt the army" },
        ["map.march_target"] = new[] { "고른 부대가 행군할 목적지를 지도에서 고른다", "choose a march destination on the world map for the selected army" },
        ["map.march_waypoint"] = new[] { "군대가 특정 고을을 거쳐 목적지로 가도록 행군 경로를 잡는다", "plan an army march through a selected waypoint before the destination" },
        ["map.raid"] = new[] { "적의 땅을 약탈한다", "raid and plunder enemy land" },
        ["map.merge"] = new[] { "두 부대를 하나로 합친다", "merge two armies into one" },
        ["map.circle"] = new[] { "마법을 쓰는 술사를 군에 들인다", "hire mages and sorcerers for the army" },
        ["map.beasts"] = new[] { "길들인 괴수를 군에 들인다", "add tamed beasts to the army" },
        ["map.next_army"] = new[] { "다음 부대를 고른다", "select the next army" },
        ["map.follow"] = new[] { "고른 부대를 화면이 따라간다", "camera follows the selected army" },
        ["map.court"] = new[] { "궁정의 신하와 가족, 곁의 사람들", "my court: family, vassals, courtiers and companions" },
        ["map.realm"] = new[] { "나라의 세금과 건물, 칙령, 내정", "세금을 걷고 국고와 나라 살림을 다스린다", "the realm: taxes, buildings, edicts and domestic affairs" },
        ["map.delegation"] = new[] { "자동 위임, 부관과 보좌관에게 맡기기", "군 운영과 내정, 외교, 전투, 일과를 대신 맡기거나 회수한다", "delegate or reclaim army operations, domestic affairs, diplomacy, battles and routine" },
        ["map.council"] = new[] { "조정의 자리와 국법을 고친다", "나라의 법을 바꾸거나 새 법을 정한다", "the council seats and the laws of the realm" },
        ["map.faith"] = new[] { "신앙과 교리, 성지와 순례", "faith, religion, holy sites and pilgrimage" },
        ["map.culture"] = new[] { "문화와 전통, 시대", "culture, traditions and ages" },
        ["map.goals"] = new[] { "숙원을 정하고 천추록을 펼친다", "choose a life goal and read the book of lives" },
        ["map.manor"] = new[] { "내 장원의 건물과 일꾼", "my manor estate: buildings and workers" },
        ["map.city"] = new[] { "고을의 살림과 시장, 구역", "the town's economy, market and districts" },
        ["map.people"] = new[] { "인연과 소문, 친구와 원수", "relationships and rumours: friends and enemies" },
        ["map.treasury"] = new[] { "보물과 유물을 보관하고 만든다", "treasury and workshop: relics and artifacts" },
        ["map.found_manor"] = new[] { "새 장원을 세운다", "found a new manor" },
        ["map.stratagems"] = new[] { "계책을 꾸미고 적에게 소문을 퍼뜨린다", "적을 속이고 흔드는 꾀", "plan stratagems and spread rumours against the enemy" },
        ["map.codex"] = new[] { "세상의 설화와 역사, 인물을 적은 도감", "옛날이야기와 전설, 역사책을 읽는다", "the codex: lore, legends and history of the world" },
        ["map.pause"] = new[] { "시간을 멈춘다", "pause time" },
        ["map.speed1"] = new[] { "시간을 느리게 흐르게 한다", "slow game speed" },
        ["map.speed2"] = new[] { "시간을 보통 빠르기로", "normal game speed" },
        ["map.speed3"] = new[] { "시간을 빠르게 흐르게 한다", "fast game speed" },
        ["map.speed4"] = new[] { "시간을 아주 빠르게 빨리 감는다", "fast-forward time at top speed" },
        ["map.save"] = new[] { "게임을 저장한다", "지금까지 해 온 진행을 기록해 남겨 둔다", "save the game and keep my progress" },
        ["map.load"] = new[] { "저장한 게임을 불러온다", "load a saved game" },
        ["map.chronicle"] = new[] { "지금까지 일어난 일의 연대기", "the chronicle of what has happened" },
        ["map.next_up"] = new[] { "지금 해야 할 다음 일로 간다", "go to the next thing that needs doing" },
        ["map.help"] = new[] { "도움말과 조작법", "help and controls" },
        ["map.home"] = new[] { "지도를 처음 보던 곳으로 되돌린다", "reset the map view" },
        ["map.zoom_in"] = new[] { "지도를 가까이 본다", "zoom in on the map" },
        ["map.zoom_out"] = new[] { "지도를 멀리 본다", "zoom out of the map" },
        ["map.menu"] = new[] { "설정과 게임 메뉴, 끝내기", "settings, game menu and quit" },
        ["map.command"] = new[] { "무엇이든 말로 찾아 여는 명령 창", "command bar: find anything by typing" },
    };
}
