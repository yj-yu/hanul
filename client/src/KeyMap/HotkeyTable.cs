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

/// <summary>One key binding: a stable id the code matches on, its key(s), and the words its button shows.</summary>
/// <param name="Id">Stable id the handlers switch on ("map.halt").</param>
/// <param name="Scope">Where the key is answered.</param>
/// <param name="Keys">Key names separated by "/" for alternatives ("Enter/KpEnter"); "Shift+O" needs Shift.</param>
/// <param name="Label">Korean words for the button and help (a translation key).</param>
/// <param name="OnBar">True when the key gets a button on the scope's bottom bar.</param>
public sealed record HotkeyDef(string Id, HotkeyScope Scope, string Keys, string Label, bool OnBar = true);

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
        new("hero.sheet", HotkeyScope.HeroMap, "Q", "내 장수"),
        new("hero.town", HotkeyScope.HeroMap, "Enter/KpEnter", "마을로"),
        new("hero.fields", HotkeyScope.HeroMap, "V", "들판 걷기"),
        new("hero.journal", HotkeyScope.HeroMap, "U", "여행 일지"),
        new("hero.market", HotkeyScope.HeroMap, "T", "저잣거리"),
        new("hero.recruit", HotkeyScope.HeroMap, "B", "사람 모으기"),
        new("hero.contract", HotkeyScope.HeroMap, "K", "의뢰"),
        new("hero.serve", HotkeyScope.HeroMap, "J", "입조"),
        new("hero.leave", HotkeyScope.HeroMap, "L", "퇴조"),
        new("hero.outlaw", HotkeyScope.HeroMap, "Shift+O", "산적행"),
        new("hero.outlaw_hint", HotkeyScope.HeroMap, "O", "산적행 안내", OnBar: false),
        new("hero.oath", HotkeyScope.HeroMap, "Y", "서약"),
        new("hero.oath_swear", HotkeyScope.HeroMap, "Shift+Y", "서약하기", OnBar: false),
        new("hero.hunt", HotkeyScope.HeroMap, "X", "괴수 사냥"),
        new("hero.story", HotkeyScope.HeroMap, "Z", "동료의 사연"),
        new("hero.story_spurn", HotkeyScope.HeroMap, "Shift+Z", "사연 외면", OnBar: false),
        new("hero.cards", HotkeyScope.HeroMap, "I", "패 놀이"),
        new("hero.cards_tactic", HotkeyScope.HeroMap, "Shift+I", "패 놀이 작전 바꾸기", OnBar: false),


        // Both ways of playing. Pause and the speeds live on the clickable speed chip at the top instead of the bar.
        new("map.halt", HotkeyScope.Map, "H", "정지"),
        new("map.raid", HotkeyScope.Map, "R", "약탈"),
        new("map.merge", HotkeyScope.Map, "M", "합류"),
        new("map.next_army", HotkeyScope.Map, "Tab", "다음 부대"),
        new("map.follow", HotkeyScope.Map, "F", "따라가기"),
        new("map.court", HotkeyScope.Map, "C", "궁정·곁의 사람"),
        new("map.realm", HotkeyScope.Map, "N", "나라"),
        new("map.manor", HotkeyScope.Map, "P", "장원"),
        new("map.found_manor", HotkeyScope.Map, "Shift+P", "장원 세우기", OnBar: false),

        // Reserved for the codex of the world's lore and people.
        new("map.codex", HotkeyScope.Map, "G", "사전", OnBar: false),
        new("map.pause", HotkeyScope.Map, "Space", "멈춤", OnBar: false),
        new("map.speed1", HotkeyScope.Map, "1", "느리게", OnBar: false),
        new("map.speed2", HotkeyScope.Map, "2", "보통", OnBar: false),
        new("map.speed3", HotkeyScope.Map, "3", "빠르게", OnBar: false),
        new("map.save", HotkeyScope.Map, "F5", "저장"),
        new("map.load", HotkeyScope.Map, "F9", "불러오기", OnBar: false),
        new("map.help", HotkeyScope.Map, "F1", "도움말"),
        new("map.home", HotkeyScope.Map, "Home", "지도 처음 보기", OnBar: false),
        new("map.zoom_in", HotkeyScope.Map, "Equal/KpAdd", "가까이", OnBar: false),
        new("map.zoom_out", HotkeyScope.Map, "Minus/KpSubtract", "멀리", OnBar: false),
        new("map.menu", HotkeyScope.Map, "Esc", "메뉴"),

        new("call.fight", HotkeyScope.BattleCall, "Enter/KpEnter", "직접 싸운다"),
        new("call.auto", HotkeyScope.BattleCall, "A", "자동 결판"),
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
        new("battle.all", HotkeyScope.Battle, "Tab", "전체"),
        new("battle.move", HotkeyScope.Battle, "G", "이동"),
        new("battle.attack", HotkeyScope.Battle, "F", "공격"),
        new("battle.hold", HotkeyScope.Battle, "H", "정지"),
        new("battle.retreat", HotkeyScope.Battle, "B", "후퇴"),
        new("battle.fire", HotkeyScope.Battle, "I", "불화살"),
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
        new("general.skill1", HotkeyScope.BattleGeneral, "E", "문화 기술 1", OnBar: false),
        new("general.skill2", HotkeyScope.BattleGeneral, "R", "문화 기술 2", OnBar: false),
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
