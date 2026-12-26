using System;
using System.Collections.Generic;
using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Shared.Talk;

namespace Hanul.Client.Campaign;

/// <summary>Words for the town life: venues, reasons something cannot be done, effects and the lines of the log.</summary>
public static class LifeText
{
    public static string RoadRestStopName(RoadRestStopKind kind) =>
        kind == RoadRestStopKind.PublicWell ? Loc.T("우물가 정자") : Loc.T("찻집 처마 아래");

    public static string RoadRestStopAction(RoadRestStop stop) =>
        Loc.F("{0}에서 쉬기 ({1}시간)", RoadRestStopName(stop.Kind), stop.Hours);

    public static string RoadRestPreview(RoadRestStop stop, RoadRestBenefits benefits)
    {
        var parts = new List<string>(3)
        {
            Loc.F("{0}시간 쉬면 피로 최대 {1} 회복", stop.Hours, stop.Hours * CampaignWorld.RestPerHour),
        };
        if (benefits.Comfort > 0)
            parts.Add(Loc.F("스트레스 최대 {0} 감소", benefits.Comfort));
        if (benefits.Supplies)
            parts.Add(Loc.T("길양식 한 끼"));
        return string.Join(", ", parts);
    }

    public static string RenewTeaWelcomeAction() =>
        Loc.F("찻집에 선대의 이름 전하기 ({0}시간)", CampaignWorld.RenewTeaWelcomeHours);

    public static string RoadRestArrangementText(RoadRestArrangement arrangement) => arrangement switch
    {
        RoadRestArrangement.WellCare or RoadRestArrangement.TeaNotice =>
            Loc.F("{0}일마다 쉬어 갈 수 있다.", CampaignWorld.TendedRestStopReuseDays),
        RoadRestArrangement.WellSupplies => Loc.T("쉬어 갈 때 길양식 한 끼를 받는다."),
        RoadRestArrangement.TeaWelcome => Loc.F("쉬어 갈 때 스트레스가 최대 {0} 줄어든다.", CampaignWorld.TeaWelcomeComfort),
        _ => string.Empty,
    };

    public static string FirstLegExpenses(RoadDepartureQuote quote)
    {
        var parts = new List<string>(3);
        if (quote.BoughtRations > 0)
            parts.Add(Loc.F("길양식 {0}끼에 은 {1}", quote.BoughtRations, quote.RationSilver));
        if (quote.GateSilver > 0)
            parts.Add(Loc.F("길세 은 {0}", quote.GateSilver));
        if (quote.GivenRations > 0)
            parts.Add(GivenRoadMeal(quote));
        if (quote.RouteMarking is { } marking)
            parts.Add(MarkedRoad(marking));
        return parts.Count == 0 ? string.Empty : Loc.F("첫 구간, {0}", string.Join(", ", parts));
    }

    public static string GivenRoadMeal(RoadDepartureQuote quote) => quote.GivenRationSource is { } source
        ? Loc.F("{0}에서 {1}끼", source.Local(), quote.GivenRations)
        : Loc.F("부엌에서 {0}끼", quote.GivenRations);

    public static string MarkedRoad(LocalizedText marking) => Loc.F("‘{0}’ 길표지로 시간 단축", marking.Local());

    public static string Venue(string venue) => venue switch
    {
        "tavern" => Loc.T("주막"),
        "market" => Loc.T("장터"),
        "smithy" => Loc.T("대장간"),
        "temple" => Loc.T("절과 사당"),
        "school" => Loc.T("서당"),
        "yard" => Loc.T("수련장"),
        "alley" => Loc.T("뒷골목"),
        "office" => Loc.T("관아"),
        "harbour" => Loc.T("나루"),
        "barracks" => Loc.T("군영"),
        "wilds" => Loc.T("들판과 산"),
        "road" => Loc.T("길"),
        _ => venue,
    };

    /// <summary>Why something of the town life cannot be done, by the sim's obstacle code.</summary>
    public static string Obstacle(string? code) => code switch
    {
        null => string.Empty,
        "self" => Loc.T("세상을 떠났다"),
        "state" => Loc.T("지금 처지로는 할 수 없다"),
        "storyActivity" => Loc.T("지금 맡은 이야기 작업이 없다"),
        "jailed" => Loc.T("옥에 갇혀 있다"),
        "army" => Loc.IsEnglish ? "On army duty" : "군 복무 중이다",
        "travel" => Loc.T("길을 가는 중이다"),
        "place" => Loc.T("고을에 있지 않다"),
        "encounter" => Loc.T("눈앞의 일부터"),
        "encounter-away" => Loc.T("만난 곳으로 돌아가야 한다"),
        "encounter-tide" => Loc.T("물때가 맞지 않는다"),
        "busy" => Loc.T("다른 일을 하는 중"),
        "asleep" => Loc.T("잠든 중"),
        "fame" => Loc.T("이름이 모자라다"),
        "heat" => Loc.T("악명 때문에 안 된다"),
        "skill" => Loc.T("솜씨가 모자라다"),
        "ability" => Loc.T("능력이 맞지 않는다"),
        "trait" => Loc.T("성품이 맞지 않는다"),
        "development" => Loc.T("고을 크기가 맞지 않는다"),
        "building" => Loc.T("그런 곳이 없다"),
        "terrain" => Loc.T("땅이 맞지 않는다"),
        "culture" => Loc.T("이 고장의 일이 아니다"),
        "port" => Loc.T("나루가 없다"),
        "land" => Loc.T("땅의 주인이 맞지 않는다"),
        "married" => Loc.T("혼인한 사람만"),
        "silver" => Loc.T("은이 모자라다"),
        "full" => Loc.T("더 들 수 없다"),
        "home" => Loc.T("여기가 이미 집이다"),
        "successor" => Loc.T("이미 뒤를 맡긴 사람이다"),
        "band" => Loc.T("내가 거느린 무리가 없다"),
        "march" => Loc.T("무리가 쉬고 있을 때만"),
        "weary" => Loc.T("너무 지쳤다"),
        "drilled" => Loc.T("오늘은 이미 조련했다"),
        "disciple" => Loc.T("이미 제자다"),
        "master" => Loc.T("다른 스승을 모시는 사람이다"),
        "pupils" => Loc.T("곁에 가르칠 제자가 없다"),
        "taught" => Loc.T("오늘은 이미 가르쳤다"),
        "heir" => Loc.T("뒤를 이을 사람이 없다"),
        "age" => Loc.T("아직 물러날 나이가 아니다 — 뒤를 맡길 사람을 먼저 정하자"),
        "cache" => Loc.T("보물이 묻힌 곳이 아니다"),
        "crime" => Loc.T("제 땅에서 죄를 지을 수는 없다"),
        "target" => Loc.T("상대가 여기 없다"),
        "post" => Loc.T("그런 사람에게는 할 수 없다"),
        "relation" => Loc.T("사이가 맞지 않는다"),
        "cooldown" => Loc.T("얼마 전에 했다"),
        "teach" => Loc.T("배울 것이 없다"),
        "town" => Loc.T("노름판이 없는 마을"),
        "stake" => Loc.T("판돈이 맞지 않는다"),
        "owned" => Loc.T("이미 여기 하나 있다"),
        "venture" => Loc.T("내 사업이 아니다"),
        "top" => Loc.T("더 오를 데가 없다"),
        "calling" => Loc.T("그 직업의 사람만 할 수 있다"),
        "same" => Loc.T("이미 이 직업이다"),
        "repute" => Loc.T("이 고을에서의 평판이 맞지 않는다"),
        "business" => Loc.T("그 사업을 가진 사람만 할 수 있다"),
        "hardship" => Loc.T("이 고을에는 그런 재해가 들지 않았다"),
        _ => code,
    };

    public static string Skill(SkillDef skill) => skill.Names.Local();

    public static string TrainingGains(CampaignWorld world, ActivityDef activity, SkillDef skill)
    {
        var (min, max) = activity.PracticeGain(skill.Id);
        string amount = min == max ? Signed(max) : $"{Signed(min)}~{max}";
        string practice = Loc.F("{0} 숙련 {1}", skill.Names.Local(), amount);
        string other = Effects(world, activity.Success.Where(effect => effect.Kind != LifeEffectKind.Skill || effect.Skill != skill.Id).ToArray());
        return other.Length == 0 ? practice : $"{practice}, {other}";
    }

    /// <summary>The effects in a few words: "은 +3~5, 시름 -6~-10, 요리 +2".</summary>
    public static string Effects(CampaignWorld world, IReadOnlyList<LifeEffect> effects)
    {
        var parts = new List<string>();
        foreach (LifeEffect effect in effects)
        {
            string amount = effect.Max is { } max ? $"{Signed(effect.Amount)}~{max}" : Signed(effect.Amount);
            string? part = effect.Kind switch
            {
                LifeEffectKind.Silver => Loc.F("은 {0}", amount),
                LifeEffectKind.Fame => Loc.F("명성 {0}", amount),
                LifeEffectKind.Stress => Loc.F("시름 {0}", amount),
                LifeEffectKind.Ability => $"{AbilityName(effect.Ability)} {amount}",
                LifeEffectKind.Skill => Loc.F("{0} 숙련 {1}", SkillName(world, effect.Skill), amount),
                LifeEffectKind.Heat => Loc.F("악명 {0}", amount),
                LifeEffectKind.Repute => Loc.F("고을 평판 {0}", amount),
                LifeEffectKind.VentureMembers => Loc.F("사업 식구 {0}", amount),
                LifeEffectKind.VentureLevel => Loc.F("사업 규모 {0}", amount),
                LifeEffectKind.VentureFame => Loc.F("사업 명성 {0} (규모만큼)", amount),
                LifeEffectKind.Relation => Loc.F("사이 {0}", amount),
                LifeEffectKind.Prestige => Loc.F("가문 위세 {0}", amount),
                LifeEffectKind.Item => Loc.F("물건: {0}", ItemName(world, effect.Item)),
                LifeEffectKind.Busy => Loc.F("{0}시간 더 걸림", effect.Amount),
                LifeEffectKind.Jail => Loc.F("옥살이 {0}일", effect.Amount),
                LifeEffectKind.Encounter => Loc.T("다른 일이 벌어진다"),
                LifeEffectKind.Rumor => Loc.T("소문"),
                LifeEffectKind.Bribe => Loc.F("뇌물 {0}", effect.Amount),
                LifeEffectKind.Companion => Loc.T("길벗이 됨"),
                LifeEffectKind.OtherSilver => Loc.F("상대 은 {0}", amount),
                LifeEffectKind.OtherStress => Loc.F("상대 시름 {0}", amount),
                LifeEffectKind.OtherFame => Loc.F("상대 명성 {0}", amount),
                LifeEffectKind.RelationRuler => Loc.F("군주와의 사이 {0}", amount),
                LifeEffectKind.Cache => effect.Amount < 0 ? Loc.T("보물 자리를 비움") : Loc.T("보물 소문"),
                LifeEffectKind.Order => Loc.F("고을 질서 {0}", amount),
                LifeEffectKind.Relief => Loc.F("재해 {0}일 단축", effect.Amount),
                LifeEffectKind.Cure => Loc.T("병이 낫는다"),
                LifeEffectKind.SellWares => Loc.F("남는 물건을 값의 {0}%에 판다", effect.Amount),
                LifeEffectKind.Lore => Loc.T("옛이야기를 듣는다"),
                _ => null,
            };
            if (part is not null)
            {
                parts.Add(part);
            }
        }

        return string.Join(", ", parts);
    }

    public static string Requirement(CampaignWorld world, LifeRequire r)
    {
        var parts = new List<string>();
        if (r.Calling is { } calling)
        {
            parts.Add(CallingRequirement(world, calling, r.CallingRank));
        }

        if (r.MinFame > 0)
        {
            parts.Add(Loc.F("명성 {0}+", r.MinFame));
        }

        if (r.Skill is { } skill)
        {
            parts.Add(Loc.F("{0} {1}단+", SkillName(world, skill), r.SkillLevel));
        }

        if (r.Ability is { } ability)
        {
            parts.Add(r.AbilityMax > 0 ? Loc.F("{0} {1} 이하", AbilityName(ability), r.AbilityMax) : $"{AbilityName(ability)} {r.AbilityMin}+");
        }

        if (r.MinDevelopment > 0)
        {
            parts.Add(Loc.F("고을 {0}단+", r.MinDevelopment));
        }

        if (r.MinHeat > 0)
        {
            parts.Add(Loc.F("악명 {0}+", r.MinHeat));
        }

        if (r.MaxHeat < 100)
        {
            parts.Add(Loc.F("악명 {0} 이하", r.MaxHeat));
        }

        if (r.Venture is { } kind)
        {
            parts.Add(Loc.F("{0} 주인", world.VentureList.FirstOrDefault(v => v.Id == kind)?.Names.Local() ?? kind.Value));
        }

        if (r.Hardship is { } hard)
        {
            parts.Add(Loc.F("{0} 든 고을", world.HardshipList.FirstOrDefault(h => h.Id == hard)?.Names.Local() ?? hard.Value));
        }

        if (r.MinRepute is { } least)
        {
            parts.Add(Loc.F("고을 평판 {0}+", least));
        }

        if (r.MaxRepute is { } most)
        {
            parts.Add(Loc.F("고을 평판 {0} 이하", most));
        }

        if (r.Port)
        {
            parts.Add(Loc.T("나루"));
        }

        if (r.Cache)
        {
            parts.Add(Loc.T("보물 자리"));
        }

        if (r.Land == "held")
        {
            parts.Add(Loc.T("다스리는 땅"));
        }
        else if (r.Land == "wild")
        {
            parts.Add(Loc.T("주인 없는 땅"));
        }

        if (r.Terrains.Count > 0)
        {
            parts.Add(string.Join("/", r.Terrains));
        }

        return string.Join(", ", parts);
    }

    public static string AbilityName(string? ability) => ability switch
    {
        "valour" => Loc.T("무"),
        "wisdom" => Loc.T("지"),
        "command" => Loc.T("통"),
        "governance" => Loc.T("정"),
        "charm" => Loc.T("매"),
        _ => ability ?? string.Empty,
    };

    public static string AbilityName(Ability ability) => ability switch
    {
        Ability.Valour => Loc.T("무"),
        Ability.Wisdom => Loc.T("지"),
        Ability.Command => Loc.T("통"),
        Ability.Governance => Loc.T("정"),
        _ => Loc.T("매"),
    };

    public static string SkillName(CampaignWorld world, ContentId? id)
    {
        if (id is not { } skill)
        {
            return string.Empty;
        }

        int index = world.SkillIndex(skill);
        return index >= 0 ? world.SkillList[index].Names.Local() : skill.Value;
    }

    public static string ItemName(CampaignWorld world, ContentId? id)
    {
        foreach (ItemDef def in world.Content.Items)
        {
            if (def.Id == id)
            {
                return def.Names.Local();
            }
        }

        return id?.Value ?? string.Empty;
    }

    /// <summary>Fills the placeholders of a text of the town life.</summary>
    public static string Fill(CampaignRun run, string text, int other, int region)
    {
        CampaignWorld world = run.World;
        int holder = region >= 0 ? world.Regions[region].Owner : -1;
        return text
            .Replace("{hero}", run.Hero?.Shown() ?? Loc.T("나그네"), StringComparison.Ordinal)
            .Replace("{other}", world.CharacterById(other)?.Shown() ?? Loc.T("그 사람"), StringComparison.Ordinal)
            .Replace("{region}", run.RegionName(region), StringComparison.Ordinal)
            .Replace("{court}", run.FactionName(holder), StringComparison.Ordinal);
    }

    /// <summary>What a line of the log says, with the numbers that changed.</summary>
    public static string Note(CampaignRun run, LifeNote note)
    {
        CampaignWorld world = run.World;
        string body = note.Kind switch
        {
            LifeNoteKind.Activity when note.Def >= 0 && note.Def < world.ActivityList.Count => ActivityLine(run, world.ActivityList[note.Def], note),
            LifeNoteKind.Encounter when note.Def >= 0 && note.Def < world.EncounterList.Count => EncounterLine(run, note),
            LifeNoteKind.Interaction when note.Def >= 0 && note.Def < world.InteractionList.Count => InteractionLine(run, world.InteractionList[note.Def], note),
            LifeNoteKind.TeaHouseLesson when note.Def >= 0 && note.Def < world.SkillList.Count =>
                Loc.F("{0}에게 찻집 수업을 들었다, 은 {1} 지불, {2} 숙련 +{3}", run.PersonName(note.Other), -note.Silver, world.SkillList[note.Def].Names.Local(), note.Detail),
            LifeNoteKind.Gamble => GambleLine(note),
            LifeNoteKind.Venture when note.Def >= 0 && note.Def < world.VentureList.Count => VentureLine(world.VentureList[note.Def], note),
            LifeNoteKind.Rumor => Rumor(run, note),
            LifeNoteKind.Calling when note.Def >= 0 && note.Def < world.CallingList.Count => CallingLine(world.CallingList[note.Def], note),
            LifeNoteKind.Hardship when note.Def >= 0 && note.Def < world.HardshipList.Count => HardshipLine(run, world.HardshipList[note.Def], note),
            LifeNoteKind.Remembered when note.Def >= 0 && note.Def < world.HardshipList.Count => RememberedLine(run, world.HardshipList[note.Def], note),
            LifeNoteKind.MarketMovement => note.Success
                ? Loc.T("식량이 다시 들어오자 고향에 돌아왔다.")
                : Loc.F("식량이 모자라 {0}으로 피란길에 올랐다.", run.RegionName(note.Detail)),
            LifeNoteKind.Arrest => note.Def > 0 ? Loc.F("포졸에게 붙잡혀 옥에 {0}일 갇혔다", note.Def) : Loc.F("포졸에게 붙잡혀 벌금 {0}냥을 물었다", -note.Silver),
            _ => string.Empty,
        };
        string numbers = Deltas(note);
        return numbers.Length == 0 ? body : $"{body} ({numbers})";
    }

    public static string Deltas(LifeNote note)
    {
        var parts = new List<string>();
        Add(parts, Loc.C("col", "은"), note.Silver);
        Add(parts, Loc.T("명성"), note.Fame);
        Add(parts, Loc.T("시름"), note.Stress);
        Add(parts, Loc.T("악명"), note.Heat);
        return string.Join(" ", parts);
    }

    private static void Add(List<string> parts, string what, int delta)
    {
        if (delta != 0)
        {
            parts.Add($"{what} {Signed(delta)}");
        }
    }

    public static string Signed(int value) => value > 0 ? "+" + value : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string ActivityLine(CampaignRun run, ActivityDef def, LifeNote note)
    {
        if (def.Id == CampaignWorld.MarketShiftActivity && run.World.CharacterById(note.Other) is { } partner)
        {
            string who = PeopleText.With(partner.Shown());
            return note.Detail == 1 ? Loc.F("{0} 함께 장터에서 다시 일했다", who) : Loc.F("{0} 함께 장터에서 일했다", who);
        }

        LocalizedText? said = note.Success ? def.SuccessText : def.FailureText;
        string head = def.Names.Local() + (def.Check is null ? string.Empty : note.Success ? Loc.T(", 성공") : Loc.T(", 실패"));
        return said is null ? head : $"{head}: {Fill(run, said.Local(), note.Other, note.Region)}";
    }

    private static string EncounterLine(CampaignRun run, LifeNote note)
    {
        CampaignWorld world = run.World;
        EncounterDef def = world.EncounterList[note.Def];
        if (note.Detail < 0 || note.Detail >= def.Scenes.Count || note.Option < 0 || note.Option >= def.Scenes[note.Detail].Options.Count)
        {
            return def.Names.Local();
        }

        EncounterOption option = def.Scenes[note.Detail].Options[note.Option];
        LocalizedText? said = note.Success ? option.Text : option.FailText ?? option.Text;
        string head = $"{def.Names.Local()}, {option.Names.Local()}" + (option.Check is null ? string.Empty : note.Success ? Loc.T(", 성공") : Loc.T(", 실패"));
        return said is null ? head : $"{head}: {Fill(run, said.Local(), note.Other, note.Region)}";
    }

    private static string InteractionLine(CampaignRun run, InteractionDef def, LifeNote note)
    {
        LocalizedText? said = note.Success ? def.SuccessText : def.FailureText;
        string who = run.World.CharacterById(note.Other)?.Shown() ?? Loc.T("누군가");
        if (def.Special == InteractionSpecial.AcceptFavorProvisions)
            return Loc.F("{0}에게 길양식 {1}끼를 받았다.", who, note.Detail);

        if (def.Special is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport)
        {
            string answer = Reply(run, def, note);
            return answer.Length > 0 ? answer : Loc.F("{0}의 말을 들었다.", who);
        }

        string head = Loc.F("{0}에게 {1}", who, def.Names.Local()) + (def.Ability is null && def.Special == InteractionSpecial.None ? string.Empty : note.Success ? Loc.T(", 성공") : Loc.T(", 실패"));
        if (def.Special == InteractionSpecial.Teach && note.Success && note.Detail >= 0)
        {
            head += Loc.F(", {0}이(가) 올랐다", AbilityName((Ability)note.Detail));
        }

        string line = said is null ? head : $"{head}: {Fill(run, said.Local(), note.Other, note.Region)}";
        string reply = Reply(run, def, note);
        return reply.Length > 0 ? $"{line} \u201C{reply}\u201D" : line;
    }

    /// <summary>What the other person said back, picked by their voice, temperament, feeling for the hero and the moment; empty when nothing fits.</summary>
    public static string Reply(CampaignRun run, InteractionDef def, LifeNote note)
    {
        CampaignWorld world = run.World;
        if (world.CharacterById(note.Other) is not { } speaker || world.CharacterById(note.Person) is not { } hero)
        {
            return string.Empty;
        }

        bool support = def.Special is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport
            or InteractionSpecial.AcceptFavorProvisions;
        if (Replies.PickWithMemory(world, def.Id.Name, note.Success, speaker, hero, note.Tick, strict: support) is not { } pick)
        {
            return string.Empty;
        }

        int region = note.Region >= 0 ? note.Region : world.LocationOf(speaker);
        return Said(run, pick.Line, pick.Memory, speaker, hero, region);
    }

    /// <summary>A reply line with its names filled: the hero, the speaker, the place, the court, a recalled memory, and the speaker's own life (aim, spouse, lord, faith, way).</summary>
    public static string Said(CampaignRun run, LocalizedText said, Memory? memory, Character speaker, Character hero, int region)
    {
        CampaignWorld world = run.World;
        int holder = region >= 0 ? world.Regions[region].Owner : speaker.Faction;
        Soul? soul = world.SoulOf(speaker.Id);
        return SoulText.Fill(said.Local(), key => key switch
        {
            "hero" => hero.Shown(),
            "me" => speaker.Shown(),
            "region" => run.RegionName(region),
            "court" => run.FactionName(holder),
            "them" => memory is { Other: >= 0 } m && world.CharacterById(m.Other) is { } them ? them.Shown() : Loc.T("그 사람"),
            "where" => memory is { Region: >= 0 } w ? run.RegionName(w.Region) : Loc.T("거기"),
            "road_destination" => memory is { Kind: MemoryKind.CaptiveAdviceGiven, Value: >= 0 } road
                && road.Value < world.RegionCount ? run.RegionName(road.Value) : Loc.T("그곳"),
            "home_refuge" => memory is { Kind: MemoryKind.ShownMarketHomeRoad, Value: >= 0 } refuge
                && refuge.Value < world.RegionCount ? run.RegionName(refuge.Value) : Loc.T("그곳"),
            "shift_pay" => memory is { Kind: MemoryKind.SharedMarketShift, Value: >= 0 } shift
                ? shift.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            "lesson" => memory is { Kind: MemoryKind.IndependentLessonGiven or MemoryKind.LearnedAtIndependentSchool } lesson
                && Enum.IsDefined((Ability)lesson.Value) ? PeopleText.Ability((Ability)lesson.Value) : null,
            "aim" => world.AimOf(speaker)?.Names.Local() ?? Loc.T("뜻"),
            "target" => soul is { TargetPerson: >= 0 } && world.CharacterById(soul.TargetPerson) is { } sought ? sought.Shown()
                : soul is { Target: >= 0 } ? run.RegionName(soul.Target)
                : soul is { TargetFaction: >= 0 } ? run.FactionName(soul.TargetFaction)
                : Loc.T("그곳"),
            "spouse" => world.CharacterById(speaker.Spouse)?.Shown() ?? Loc.T("짝"),
            "liege" => speaker.Faction >= 0 && world.RulerOf(speaker.Faction) is { } liege ? liege.Shown() : Loc.T("주군"),
            "faith" => world.FaithOf(speaker) is var f and >= 0 ? run.FaithName(f) : Loc.T("하늘"),
            "way" => world.LifestyleOf(speaker.Id) is var l and >= 0 ? run.LifestyleName(l) : Loc.T("제 일"),
            _ => null,
        });
    }

    /// <summary>"대장장이 병장기장 이상": the calling and the least rank something needs.</summary>
    public static string CallingRequirement(CampaignWorld world, ContentId calling, int rank)
    {
        foreach (CallingDef def in world.CallingList)
        {
            if (def.Id == calling)
            {
                return rank <= 0 ? def.Names.Local() : Loc.F("{0} {1} 이상", def.Names.Local(), def.Ranks[Math.Min(rank, def.Ranks.Count - 1)].Names.Local());
            }
        }

        return calling.Value;
    }

    private static string CallingLine(CallingDef def, LifeNote note)
    {
        string title = note.Detail >= 0 && note.Detail < def.Ranks.Count ? def.Ranks[note.Detail].Names.Local() : string.Empty;
        return note.Detail2 switch
        {
            0 => Loc.F("{0}의 길에 들어섰다, {1}", def.Names.Local(), title),
            1 when note.Success => Loc.F("{0} 시험에 붙었다, 이제 {1}", def.Names.Local(), title),
            1 => Loc.F("{0} 시험에 떨어졌다, 열흘 뒤에 다시", def.Names.Local()),
            _ => Loc.F("{0}의 길을 그만두었다", def.Names.Local()),
        };
    }

    public static string GameName(GambleGame game) => game switch
    {
        GambleGame.OddEven => Loc.T("홀짝"),
        GambleGame.HighLow => Loc.T("대소"),
        _ => Loc.T("투전"),
    };

    private static string GambleLine(LifeNote note)
    {
        var game = (GambleGame)note.Def;
        int mine = note.Detail / 256;
        int house = note.Detail % 256;
        string roll = game == GambleGame.Cards ? Loc.F("내 패 {0} 대 판 {1}", mine, house) : Loc.F("주사위 {0}, {1} (합 {2})", mine, house, mine + house);
        string outcome = note.Detail2 == 2 ? Loc.T("속임수가 들켰다!") : note.Success ? Loc.T("땄다") : Loc.T("잃었다");
        return $"{GameName(game)}, {roll}, {outcome}";
    }

    private static string VentureLine(VentureDef def, LifeNote note) =>
        note.Success ? (note.Detail2 <= 1 ? Loc.F("{0}을(를) 열었다", def.Names.Local()) : Loc.F("{0}을(를) {1}단으로 키웠다", def.Names.Local(), note.Detail2)) : Loc.F("{0}을(를) 팔았다", def.Names.Local());

    private static string HardshipLine(CampaignRun run, HardshipDef def, LifeNote note) =>
        note.Success ? Loc.F("{0}에 {1}이(가) 들었다", run.RegionName(note.Region), def.Names.Local())
        : def.Boon ? Loc.F("{0}의 {1}이(가) 지나갔다", run.RegionName(note.Region), def.Names.Local())
        : Loc.F("{0}의 {1}이(가) 걷혔다", run.RegionName(note.Region), def.Names.Local());

    private static string RememberedLine(CampaignRun run, HardshipDef def, LifeNote note) =>
        note.Success ? Loc.F("{0} 사람들은 {1} 때 곳간을 연 {2}의 은혜를 잊지 않는다", run.RegionName(note.Region), def.Names.Local(), run.FactionName(note.Detail))
        : Loc.F("{0} 사람들은 {1} 때 등을 돌린 {2}을(를) 원망한다", run.RegionName(note.Region), def.Names.Local(), run.FactionName(note.Detail));

    /// <summary>What the region remembers of its holder's hard times in a few words ("은혜 40일", "원망 12일"), empty when nothing.</summary>
    public static string MemoryOf(CampaignWorld world, int region) => world.MemoryOf(region) switch
    {
        { Grateful: true } held => Loc.F("은혜 {0}일", held.Until - world.Day),
        { } held => Loc.F("원망 {0}일", held.Until - world.Day),
        _ => string.Empty,
    };

    /// <summary>The region's hard (or, with <paramref name="boons"/>, good; null for both) times in a few words ("기근 12일, 역병 5일"), empty when none.</summary>
    public static string HardshipsOf(CampaignWorld world, int region, bool? boons = null)
    {
        var parts = new List<string>();
        foreach (Hardship hard in world.HardshipsIn(region))
        {
            HardshipDef def = world.HardshipList[hard.Def];
            if (boons is null || def.Boon == boons)
            {
                parts.Add(Loc.F("{0} {1}일", def.Names.Local(), Math.Max(0, hard.Until - world.Day)));
            }
        }

        return string.Join(", ", parts);
    }

    public static string Rumor(CampaignRun run, LifeNote note)
    {
        CampaignWorld world = run.World;
        string where = run.RegionName(note.Region);
        return (RumorKind)note.Def switch
        {
            RumorKind.Outlaws => Loc.F("소문: {0}에 도적 떼가 들끓는다", where) + (world.CharacterById(note.Other) is { } chief ? Loc.F(", 두목은 {0}", chief.Shown()) : string.Empty) + Loc.F(", 현상금 {0}냥", note.Detail2),
            RumorKind.Talent => world.CharacterById(note.Other) is { } talent ? Loc.F("소문: {0}에 {1}이라는 범상치 않은 인물이 머문다", where, talent.Shown()) : Loc.T("소문: 인물이 났다더라"),
            RumorKind.Treasure => Loc.F("소문: {0} 어딘가에 {1}이(가) 주인 없이 놓여 있다", where, ItemName(world, world.ItemById(note.Detail)?.Def)),
            RumorKind.War => Loc.F("소문: {0}와(과) {1}이(가) 싸우고 있다", run.FactionName(note.Detail), run.FactionName(note.Detail2)),
            RumorKind.Cache => Loc.F("소문: {0} 어딘가에 보물이 묻혀 있다 (들판이나 산에서 '숨은 보물 찾기')", where),
            RumorKind.Hardship when note.Detail >= 0 && note.Detail < world.HardshipList.Count => Loc.F("소문: {0}에 {1}이(가) 들어 {2}일은 더 간다더라", where, world.HardshipList[note.Detail].Names.Local(), note.Detail2),
            RumorKind.Wealth => Loc.F("소문: 이 근방에서 가장 부유한 고을은 {0}, 하루 {1}냥을 번다", where, note.Detail),
            _ => Loc.T("소문: 별다른 이야기는 없었다"),
        };
    }

    /// <summary>The person's skills worth showing: level and practice toward the next.</summary>
    public static string SkillsLine(CampaignWorld world, int person)
    {
        var text = new StringBuilder();
        LifeRecord? record = world.LifeOf(person);
        IReadOnlyList<SkillDef> skills = world.SkillList;
        for (int i = 0; i < skills.Count; i++)
        {
            int practice = record is not null && i < record.Practice.Length ? record.Practice[i] : 0;
            if (practice <= 0)
            {
                continue;
            }

            int level = LifeRecord.LevelOf(practice);
            text.Append(text.Length == 0 ? string.Empty : ", ").Append(skills[i].Names.Local()).Append(' ').Append(level).Append('단');
        }

        return text.Length == 0 ? Loc.T("익힌 솜씨가 아직 없다") : text.ToString();
    }

    /// <summary>The word for a step of a town's good name (<see cref="CampaignWorld.ReputeStep"/>).</summary>
    public static string ReputeWord(int repute) => CampaignWorld.ReputeStep(repute) switch
    {
        -3 => Loc.T("기피 인물"),
        -2 => Loc.T("미움받는 이"),
        -1 => Loc.T("수상한 이"),
        0 => Loc.T("낯선 이"),
        1 => Loc.T("아는 얼굴"),
        2 => Loc.T("좋은 이웃"),
        _ => Loc.T("고을의 은인"),
    };
}
