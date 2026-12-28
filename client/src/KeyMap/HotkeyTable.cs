namespace Hanul.Client.KeyMap;

/// <summary>
/// Where a key is answered. Scopes that are live at the same moment form an active set (see
/// <see cref="HotkeyTable.ActiveSets"/>); a key may mean one thing only inside a set. A panel or view that takes the
/// keyboard while open (court, realm, town, field walk) answers its own keys before the map and is its own world.
/// </summary>
public enum HotkeyScope
{
    /// <summary>The campaign map in both ways of playing.</summary>
    Map,

    /// <summary>The map when the player commands a realm's armies.</summary>
    ArmyMap,

    /// <summary>The map when the player walks the world as one hero.</summary>
    HeroMap,

    /// <summary>The call to battle card on the map (fight, auto-resolve).</summary>
    BattleCall,

    /// <summary>Squad orders on the battlefield.</summary>
    Battle,

    /// <summary>The general's own controls on the battlefield (rebindable; these are the defaults).</summary>
    BattleGeneral,
}

/// <summary>
/// The big menus of the map's command dock. Every map command sits under one, so the bottom of the screen shows a
/// handful of menus that open into their commands instead of one long row of buttons. The first six follow the
/// action menu's six groups (교류, 생계, 군사, 내정, 여행, 생활); the last holds the game itself.
/// </summary>
public enum MenuGroup
{
    /// <summary>Not on the dock (battlefield keys).</summary>
    None,

    /// <summary>교류: the court, the people beside you, oaths and service.</summary>
    Talk,

    /// <summary>생계: contracts and ways to earn.</summary>
    Work,

    /// <summary>군사: armies, bands and their orders.</summary>
    War,

    /// <summary>내정: the realm and its manors.</summary>
    Realm,

    /// <summary>여행: towns, fields and the journal of the road.</summary>
    Travel,

    /// <summary>생활: the market and everyday life.</summary>
    Life,

    /// <summary>시스템: time, saving, help and the game menu.</summary>
    System,
}

/// <summary>One key binding: a stable id the code matches on, its key(s), and the words its button shows.</summary>
/// <param name="Id">Stable id the handlers switch on ("map.halt").</param>
/// <param name="Scope">Where the key is answered.</param>
/// <param name="Keys">Key names separated by "/" for alternatives ("Enter/KpEnter"); "Shift+O" needs Shift.</param>
/// <param name="Label">Korean words for the button and help (a translation key).</param>
/// <param name="OnBar">True when the key gets a button on the scope's bottom bar.</param>
/// <param name="Group">The dock menu the command sits under on the map (none on the battlefield).</param>
public sealed record HotkeyDef(string Id, HotkeyScope Scope, string Keys, string Label, bool OnBar = true, MenuGroup Group = MenuGroup.None);

/// <summary>
/// The one table of keyboard commands for the map and the battlefield. Handlers match keys through it
/// (<c>Hotkeys.Match</c>), the bottom bars are built from it, and a test fails when two commands in the same active
/// set share a key. To add a command: add a row here, then a case for its id where the scope's keys are handled.
/// Pure C# (no engine types) so the tests can compile it.
/// </summary>
public static class HotkeyTable
{
    /// <summary>Every binding, in the order the bars show them.</summary>
    public static IReadOnlyList<HotkeyDef> All { get; } = new HotkeyDef[]
    {
        // Hero's road first: these are the hero's main verbs.
        new("hero.sheet", HotkeyScope.HeroMap, "Q", "내 장수", Group: MenuGroup.Life),
        new("hero.town", HotkeyScope.HeroMap, "Enter/KpEnter", "마을로", Group: MenuGroup.Travel),
        new("hero.fields", HotkeyScope.HeroMap, "V", "들판 걷기", Group: MenuGroup.Travel),
        new("hero.town_guide", HotkeyScope.HeroMap, "Shift+V", "마을 길잡이", OnBar: false, Group: MenuGroup.Travel),
        new("hero.focus_view", HotkeyScope.HeroMap, "F8", "여행 화면 보기", Group: MenuGroup.Travel),
        new("hero.journal", HotkeyScope.HeroMap, "U", "여행 일지", Group: MenuGroup.Travel),
        new("hero.books", HotkeyScope.HeroMap, "Shift+U", "서책과 수수께끼", Group: MenuGroup.Life),
        new("hero.market", HotkeyScope.HeroMap, "T", "저잣거리", Group: MenuGroup.Life),
        new("hero.food_market", HotkeyScope.HeroMap, "Shift+J", "장터 식량", OnBar: false, Group: MenuGroup.Life),
        new("hero.recruit", HotkeyScope.HeroMap, "B", "사람 모으기", Group: MenuGroup.War),
        new("hero.camp_provisions", HotkeyScope.HeroMap, "Shift+K", "주민 보급대", Group: MenuGroup.War),
        new("hero.relief_wagon", HotkeyScope.HeroMap, "Shift+Z", "구호 수레 보내기", OnBar: false, Group: MenuGroup.Life),
        new("hero.contract", HotkeyScope.HeroMap, "K", "의뢰", Group: MenuGroup.Work),
        new("hero.serve", HotkeyScope.HeroMap, "J", "입조", Group: MenuGroup.Talk),
        new("hero.leave", HotkeyScope.HeroMap, "L", "퇴조", Group: MenuGroup.Talk),
        new("hero.outlaw", HotkeyScope.HeroMap, "Shift+O", "산적행", Group: MenuGroup.Work),
        new("hero.outlaw_hint", HotkeyScope.HeroMap, "O", "산적행 안내", OnBar: false, Group: MenuGroup.Work),
        new("hero.oath", HotkeyScope.HeroMap, "Y", "서약", Group: MenuGroup.Talk),
        new("hero.oath_swear", HotkeyScope.HeroMap, "Shift+Y", "서약하기", Group: MenuGroup.Talk),
        new("hero.hunt", HotkeyScope.HeroMap, "X", "괴수 사냥", Group: MenuGroup.Work),


        // Both ways of playing. "OnBar" puts a command in its dock menu; the speeds live on the clickable speed chip.
        new("map.act", HotkeyScope.Map, "Slash", "무엇을 할까", Group: MenuGroup.Life),
        new("map.command", HotkeyScope.Map, "`", "무엇이든 찾기", Group: MenuGroup.System),
        new("map.halt", HotkeyScope.Map, "H", "정지", Group: MenuGroup.War),
        new("map.march_target", HotkeyScope.Map, "Ctrl+G", "행군", OnBar: false, Group: MenuGroup.War),
        new("map.march_waypoint", HotkeyScope.Map, "F6", "행군 경유지", Group: MenuGroup.War),
        new("map.raid", HotkeyScope.Map, "R", "약탈", Group: MenuGroup.War),
        new("map.merge", HotkeyScope.Map, "M", "합류", Group: MenuGroup.War),
        new("map.circle", HotkeyScope.Map, "Shift+H", "술사 들이기", Group: MenuGroup.War),
        new("map.beasts", HotkeyScope.Map, "Shift+M", "괴수 들이기", Group: MenuGroup.War),
        new("map.next_army", HotkeyScope.Map, "Tab", "다음 부대", Group: MenuGroup.War),
        new("map.follow", HotkeyScope.Map, "F", "따라가기", Group: MenuGroup.War),
        new("map.court", HotkeyScope.Map, "C", "궁정과 곁의 사람", Group: MenuGroup.Talk),
        new("map.realm", HotkeyScope.Map, "N", "나라", Group: MenuGroup.Realm),
        new("map.council", HotkeyScope.Map, "Shift+C", "조정과 국법", Group: MenuGroup.Realm),
        new("map.delegation", HotkeyScope.Map, "Shift+D", "자동 위임", Group: MenuGroup.System),
        new("map.faith", HotkeyScope.Map, "Shift+F", "신앙과 성지", Group: MenuGroup.Realm),
        new("map.culture", HotkeyScope.Map, "Shift+T", "문화와 전통", Group: MenuGroup.Realm),
        new("map.goals", HotkeyScope.Map, "Shift+G", "숙원과 천추록", Group: MenuGroup.Life),
        new("map.manor", HotkeyScope.Map, "P", "장원", Group: MenuGroup.Realm),
        new("map.city", HotkeyScope.Map, "Shift+N", "고을 살림", Group: MenuGroup.Realm),
        new("map.people", HotkeyScope.Map, "I", "인연과 소문", Group: MenuGroup.Talk),
        new("map.stratagems", HotkeyScope.Map, "Shift+R", "계책과 소문", Group: MenuGroup.Talk),
        new("map.treasury", HotkeyScope.Map, "Shift+B", "보물고와 공방", Group: MenuGroup.Life),
        new("map.found_manor", HotkeyScope.Map, "Shift+P", "장원 세우기", Group: MenuGroup.Realm),

        // The codex of the world's lore and the saga so far.
        new("map.codex", HotkeyScope.Map, "G", "도감", Group: MenuGroup.System),
        new("map.pause", HotkeyScope.Map, "Space", "시간 멈춤과 재개", Group: MenuGroup.System),
        new("map.speed1", HotkeyScope.Map, "1", "느리게", OnBar: false, Group: MenuGroup.System),
        new("map.speed2", HotkeyScope.Map, "2", "보통", OnBar: false, Group: MenuGroup.System),
        new("map.speed3", HotkeyScope.Map, "3", "빠르게", OnBar: false, Group: MenuGroup.System),
        new("map.speed4", HotkeyScope.Map, "4", "빨리감기", OnBar: false, Group: MenuGroup.System),
        new("map.save", HotkeyScope.Map, "F5", "저장", Group: MenuGroup.System),
        new("map.load", HotkeyScope.Map, "F9", "불러오기", Group: MenuGroup.System),
        new("map.chronicle", HotkeyScope.Map, "Z", "연대기", Group: MenuGroup.System),
        new("map.next_up", HotkeyScope.Map, "Period", "다음 할 일", OnBar: false, Group: MenuGroup.System),
        new("map.help", HotkeyScope.Map, "F1", "도움말", Group: MenuGroup.System),
        new("map.home", HotkeyScope.Map, "Home", "지도 처음 보기", Group: MenuGroup.System),
        new("map.zoom_in", HotkeyScope.Map, "Equal/KpAdd", "가까이", OnBar: false, Group: MenuGroup.System),
        new("map.zoom_out", HotkeyScope.Map, "Minus/KpSubtract", "멀리", OnBar: false, Group: MenuGroup.System),
        new("map.menu", HotkeyScope.Map, "Esc", "메뉴", Group: MenuGroup.System),

        new("call.fight", HotkeyScope.BattleCall, "Enter/KpEnter", "직접 싸운다"),
        new("call.defend", HotkeyScope.BattleCall, "Shift+Enter/Shift+KpEnter", "방어선으로 출전"),
        new("call.auto", HotkeyScope.BattleCall, "A", "자동 결판"),
        new("call.pledge", HotkeyScope.BattleCall, "G", "군령장"),
        new("call.technique", HotkeyScope.BattleCall, "S", "출전 무예 바꾸기"),
        new("call.menu", HotkeyScope.BattleCall, "Esc", "메뉴"),

        new("battle.squad1", HotkeyScope.Battle, "1", "1부대", OnBar: false),
        new("battle.squad2", HotkeyScope.Battle, "2", "2부대", OnBar: false),
        new("battle.squad3", HotkeyScope.Battle, "3", "3부대", OnBar: false),
        new("battle.squad4", HotkeyScope.Battle, "4", "4부대", OnBar: false),
        new("battle.squad5", HotkeyScope.Battle, "5", "5부대", OnBar: false),
        new("battle.squad6", HotkeyScope.Battle, "6", "6부대", OnBar: false),
        new("battle.squad7", HotkeyScope.Battle, "7", "7부대", OnBar: false),
        new("battle.squad8", HotkeyScope.Battle, "8", "8부대", OnBar: false),
        new("battle.squad9", HotkeyScope.Battle, "9", "9부대", OnBar: false),
        new("battle.command", HotkeyScope.Battle, "Tab", "지휘 모드"),
        new("battle.help", HotkeyScope.Battle, "F10", "조작", OnBar: false),
        new("battle.all", HotkeyScope.Battle, "Ctrl+A/`", "전체"),
        new("battle.preview", HotkeyScope.Battle, "Ctrl+P", "기술 범위 미리보기", OnBar: false),
        new("battle.pause", HotkeyScope.Battle, "P", "전술 일시정지"),
        new("battle.speed", HotkeyScope.Battle, "O", "속도"),
        new("battle.aide", HotkeyScope.Battle, "K", "부관에게 맡기기"),
        new("battle.aide.all", HotkeyScope.Battle, "Shift+K", "전군 위임과 회수"),
        new("battle.vanguard", HotkeyScope.Battle, "F6", "선봉 시점", OnBar: false),
        // Match the modified chord before its unmodified fallback.
        new("battle.meet_guard", HotkeyScope.Battle, "Ctrl+N", "마중 나가기", OnBar: false),
        new("battle.guard", HotkeyScope.Battle, "N", "호위 부르기", OnBar: false),
        new("battle.camera", HotkeyScope.Battle, "Home", "장수 보기", OnBar: false),
        new("battle.overview", HotkeyScope.Battle, "M", "전장 지도", OnBar: false),
        new("battle.camera_near", HotkeyScope.Battle, "Equal/KpAdd", "확대", OnBar: false),
        new("battle.camera_far", HotkeyScope.Battle, "Minus/KpSubtract", "축소", OnBar: false),
        new("battle.orders", HotkeyScope.Battle, "F7", "예약 명령", OnBar: false),
        new("battle.next_waypoint", HotkeyScope.Battle, "Shift+F7", "다음 경유지", OnBar: false),
        new("battle.camera_angle", HotkeyScope.Battle, "F8", "전장 시점", OnBar: false),
        new("battle.camera_reset", HotkeyScope.Battle, "Shift+F8", "시점 초기화", OnBar: false),
        new("battle.camera_left", HotkeyScope.Battle, "[", "왼쪽으로 회전", OnBar: false),
        new("battle.camera_right", HotkeyScope.Battle, "]", "오른쪽으로 회전", OnBar: false),
        new("battle.camera_lower", HotkeyScope.Battle, "Shift+[", "시점 낮추기", OnBar: false),
        new("battle.camera_raise", HotkeyScope.Battle, "Shift+]", "시점 높이기", OnBar: false),
        new("battle.plan.charge", HotkeyScope.Battle, "F1", "전군 돌격"),
        new("battle.plan.line", HotkeyScope.Battle, "F2", "방어선"),
        new("battle.plan.envelop", HotkeyScope.Battle, "F3", "양익 포위"),
        new("battle.plan.regroup", HotkeyScope.Battle, "F4", "물러나 재정비"),
        new("battle.move", HotkeyScope.Battle, "G", "이동"),
        new("battle.attack", HotkeyScope.Battle, "F", "공격"),
        new("battle.hold", HotkeyScope.Battle, "H/Backspace", "정지"),
        new("battle.retreat", HotkeyScope.Battle, "B", "후퇴"),
        new("battle.extract", HotkeyScope.Battle, "Shift+B", "전장 철수", OnBar: false),
        new("battle.fire", HotkeyScope.Battle, "I", "불화살"),
        new("battle.cast", HotkeyScope.Battle, "J", "술법"),
        new("battle.follow", HotkeyScope.Battle, "L", "깃발을 따르라"),
        new("battle.line", HotkeyScope.Battle, "Z", "횡대"),
        new("battle.column", HotkeyScope.Battle, "X", "종대"),
        new("battle.loose", HotkeyScope.Battle, "C", "산개"),
        new("battle.square", HotkeyScope.Battle, "V", "방진"),
        new("battle.crane", HotkeyScope.Battle, "Y", "학익"),
        new("battle.wedge", HotkeyScope.Battle, "U", "어린"),
        new("battle.menu", HotkeyScope.Battle, "Esc", "메뉴", OnBar: false),
        new("battle.add", HotkeyScope.Battle, "Ctrl", "더해 고르기", OnBar: false),

        new("general.up", HotkeyScope.BattleGeneral, "W", "위로", OnBar: false),
        new("general.left", HotkeyScope.BattleGeneral, "A", "왼쪽으로", OnBar: false),
        new("general.down", HotkeyScope.BattleGeneral, "S", "아래로", OnBar: false),
        new("general.right", HotkeyScope.BattleGeneral, "D", "오른쪽으로", OnBar: false),
        new("general.attack", HotkeyScope.BattleGeneral, "Space", "공격", OnBar: false),
        new("general.dash", HotkeyScope.BattleGeneral, "Shift", "돌진", OnBar: false),
        new("general.rally", HotkeyScope.BattleGeneral, "Q", "집결", OnBar: false),
        new("general.skill1", HotkeyScope.BattleGeneral, "E", "장수 기술 1", OnBar: false),
        new("general.skill2", HotkeyScope.BattleGeneral, "R", "장수 기술 2", OnBar: false),
        new("general.duel", HotkeyScope.BattleGeneral, "T", "일기토", OnBar: false),
    };

    /// <summary>Scopes that answer keys at the same moment; a key must be unique inside each set.</summary>
    public static IReadOnlyList<HotkeyScope[]> ActiveSets { get; } = new[]
    {
        new[] { HotkeyScope.Map, HotkeyScope.ArmyMap },
        new[] { HotkeyScope.Map, HotkeyScope.HeroMap },
        new[] { HotkeyScope.BattleCall },
        new[] { HotkeyScope.Battle, HotkeyScope.BattleGeneral },
    };

    /// <summary>The bindings of the given scopes, in table order.</summary>
    public static IEnumerable<HotkeyDef> In(params HotkeyScope[] scopes) => All.Where(d => Array.IndexOf(scopes, d.Scope) >= 0);

    /// <summary>The key names of a binding ("Enter/KpEnter" gives Enter and KpEnter).</summary>
    public static string[] KeysOf(HotkeyDef def) => def.Keys.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The binding with this id, or null.</summary>
    public static HotkeyDef? Find(string id) => All.FirstOrDefault(d => d.Id == id);

    /// <summary>Every clash: a key given to two commands in one active set, or an id used twice. Empty when sound.</summary>
    public static IReadOnlyList<string> Conflicts() => Conflicts(All);

    /// <summary>The clashes in any list of bindings (the tests feed it a table with a planted clash).</summary>
    public static IReadOnlyList<string> Conflicts(IReadOnlyList<HotkeyDef> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var problems = new List<string>();
        foreach (IGrouping<string, HotkeyDef> twice in table.GroupBy(d => d.Id).Where(g => g.Count() > 1))
        {
            problems.Add($"id '{twice.Key}' is used {twice.Count()} times");
        }

        foreach (HotkeyScope[] set in ActiveSets)
        {
            var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (HotkeyDef def in table.Where(d => Array.IndexOf(set, d.Scope) >= 0))
            {
                foreach (string key in KeysOf(def))
                {
                    if (owner.TryGetValue(key, out string? other))
                    {
                        problems.Add($"{key} is both '{other}' and '{def.Id}' in [{string.Join(", ", set)}]");
                    }
                    else
                    {
                        owner[key] = def.Id;
                    }
                }
            }
        }

        return problems;
    }
}
