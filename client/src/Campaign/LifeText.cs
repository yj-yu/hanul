using System;
using System.Collections.Generic;
using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Words for the town life: venues, reasons something cannot be done, effects and the lines of the log.</summary>
public static class LifeText
{
    public static string Venue(string venue) => venue switch
    {
        "tavern" => "주막",
        "market" => "장터",
        "smithy" => "대장간",
        "temple" => "절·사당",
        "school" => "서당",
        "yard" => "수련장",
        "alley" => "뒷골목",
        "office" => "관아",
        "harbour" => "나루",
        "wilds" => "들·산",
        "road" => "길",
        _ => venue,
    };

    /// <summary>Why something of the town life cannot be done, by the sim's obstacle code.</summary>
    public static string Obstacle(string? code) => code switch
    {
        null => string.Empty,
        "self" => "세상을 떠났다",
        "state" => "지금 처지로는 할 수 없다",
        "jailed" => "옥에 갇혀 있다",
        "travel" => "길을 가는 중이다",
        "place" => "고을에 있지 않다",
        "encounter" => "눈앞의 일부터",
        "busy" => "다른 일을 하는 중",
        "fame" => "이름이 모자라다",
        "heat" => "악명 때문에 안 된다",
        "skill" => "솜씨가 모자라다",
        "ability" => "능력이 맞지 않는다",
        "trait" => "성품이 맞지 않는다",
        "development" => "고을 크기가 맞지 않는다",
        "building" => "그런 곳이 없다",
        "terrain" => "땅이 맞지 않는다",
        "culture" => "이 고장의 일이 아니다",
        "port" => "나루가 없다",
        "land" => "땅의 주인이 맞지 않는다",
        "married" => "혼인한 사람만",
        "silver" => "은이 모자라다",
        "cache" => "보물이 묻힌 곳이 아니다",
        "crime" => "제 땅에서 죄를 지을 수는 없다",
        "target" => "상대가 여기 없다",
        "post" => "그런 사람에게는 할 수 없다",
        "relation" => "사이가 맞지 않는다",
        "cooldown" => "얼마 전에 했다",
        "teach" => "배울 것이 없다",
        "town" => "노름판이 없는 마을",
        "stake" => "판돈이 맞지 않는다",
        "owned" => "이미 여기 하나 있다",
        "venture" => "내 사업이 아니다",
        "top" => "더 오를 데가 없다",
        "calling" => "그 직업의 사람만 할 수 있다",
        "same" => "이미 이 직업이다",
        _ => code,
    };

    public static string Skill(SkillDef skill) => skill.Names.Ko;

    /// <summary>The effects in a few words: "은 +3~5 · 시름 -6~-10 · 요리 +2".</summary>
    public static string Effects(CampaignWorld world, IReadOnlyList<LifeEffect> effects)
    {
        var parts = new List<string>();
        foreach (LifeEffect effect in effects)
        {
            string amount = effect.Max is { } max ? $"{Signed(effect.Amount)}~{max}" : Signed(effect.Amount);
            string? part = effect.Kind switch
            {
                LifeEffectKind.Silver => $"은 {amount}",
                LifeEffectKind.Fame => $"명성 {amount}",
                LifeEffectKind.Stress => $"시름 {amount}",
                LifeEffectKind.Ability => $"{AbilityName(effect.Ability)} {amount}",
                LifeEffectKind.Skill => $"{SkillName(world, effect.Skill)} 숙련 {amount}",
                LifeEffectKind.Heat => $"악명 {amount}",
                LifeEffectKind.Relation => $"사이 {amount}",
                LifeEffectKind.Prestige => $"가문 위세 {amount}",
                LifeEffectKind.Item => $"물건: {ItemName(world, effect.Item)}",
                LifeEffectKind.Busy => $"{effect.Amount}시간 더 걸림",
                LifeEffectKind.Jail => $"옥살이 {effect.Amount}일",
                LifeEffectKind.Encounter => "다른 일이 벌어진다",
                LifeEffectKind.Rumor => "소문",
                LifeEffectKind.Bribe => $"뇌물 {effect.Amount}",
                LifeEffectKind.Companion => "길벗이 됨",
                LifeEffectKind.OtherSilver => $"상대 은 {amount}",
                LifeEffectKind.OtherStress => $"상대 시름 {amount}",
                LifeEffectKind.OtherFame => $"상대 명성 {amount}",
                LifeEffectKind.RelationRuler => $"군주와의 사이 {amount}",
                LifeEffectKind.Cache => effect.Amount < 0 ? "보물 자리를 비움" : "보물 소문",
                LifeEffectKind.Order => $"고을 질서 {amount}",
                LifeEffectKind.Cure => "병이 낫는다",
                LifeEffectKind.SellWares => $"남는 물건을 값의 {effect.Amount}%에 판다",
                _ => null,
            };
            if (part is not null)
            {
                parts.Add(part);
            }
        }

        return string.Join(" · ", parts);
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
            parts.Add($"명성 {r.MinFame}+");
        }

        if (r.Skill is { } skill)
        {
            parts.Add($"{SkillName(world, skill)} {r.SkillLevel}단+");
        }

        if (r.Ability is { } ability)
        {
            parts.Add(r.AbilityMax > 0 ? $"{AbilityName(ability)} {r.AbilityMax} 이하" : $"{AbilityName(ability)} {r.AbilityMin}+");
        }

        if (r.MinDevelopment > 0)
        {
            parts.Add($"고을 {r.MinDevelopment}단+");
        }

        if (r.MinHeat > 0)
        {
            parts.Add($"악명 {r.MinHeat}+");
        }

        if (r.MaxHeat < 100)
        {
            parts.Add($"악명 {r.MaxHeat} 이하");
        }

        if (r.Port)
        {
            parts.Add("나루");
        }

        if (r.Cache)
        {
            parts.Add("보물 자리");
        }

        if (r.Land == "held")
        {
            parts.Add("다스리는 땅");
        }
        else if (r.Land == "wild")
        {
            parts.Add("주인 없는 땅");
        }

        if (r.Terrains.Count > 0)
        {
            parts.Add(string.Join("/", r.Terrains));
        }

        return string.Join(" · ", parts);
    }

    public static string AbilityName(string? ability) => ability switch
    {
        "valour" => "무",
        "wisdom" => "지",
        "command" => "통",
        "governance" => "정",
        "charm" => "매",
        _ => ability ?? string.Empty,
    };

    public static string AbilityName(Ability ability) => ability switch
    {
        Ability.Valour => "무",
        Ability.Wisdom => "지",
        Ability.Command => "통",
        Ability.Governance => "정",
        _ => "매",
    };

    public static string SkillName(CampaignWorld world, ContentId? id)
    {
        if (id is not { } skill)
        {
            return string.Empty;
        }

        int index = world.SkillIndex(skill);
        return index >= 0 ? world.SkillList[index].Names.Ko : skill.Value;
    }

    public static string ItemName(CampaignWorld world, ContentId? id)
    {
        foreach (ItemDef def in world.Content.Items)
        {
            if (def.Id == id)
            {
                return def.Names.Ko;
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
            .Replace("{hero}", run.Hero?.Name ?? "나그네", StringComparison.Ordinal)
            .Replace("{other}", world.CharacterById(other)?.Name ?? "그 사람", StringComparison.Ordinal)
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
            LifeNoteKind.Gamble => GambleLine(note),
            LifeNoteKind.Venture when note.Def >= 0 && note.Def < world.VentureList.Count => VentureLine(world.VentureList[note.Def], note),
            LifeNoteKind.Rumor => Rumor(run, note),
            LifeNoteKind.Calling when note.Def >= 0 && note.Def < world.CallingList.Count => CallingLine(world.CallingList[note.Def], note),
            LifeNoteKind.Arrest => note.Def > 0 ? $"포졸에게 붙잡혀 옥에 {note.Def}일 갇혔다" : $"포졸에게 붙잡혀 벌금 {-note.Silver}냥을 물었다",
            _ => string.Empty,
        };
        string numbers = Deltas(note);
        return numbers.Length == 0 ? body : $"{body} ({numbers})";
    }

    public static string Deltas(LifeNote note)
    {
        var parts = new List<string>();
        Add(parts, "은", note.Silver);
        Add(parts, "명성", note.Fame);
        Add(parts, "시름", note.Stress);
        Add(parts, "악명", note.Heat);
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
        LocalizedText? said = note.Success ? def.SuccessText : def.FailureText;
        string head = def.Names.Ko + (def.Check is null ? string.Empty : note.Success ? " · 성공" : " · 실패");
        return said is null ? head : $"{head}: {Fill(run, said.Ko, note.Other, note.Region)}";
    }

    private static string EncounterLine(CampaignRun run, LifeNote note)
    {
        CampaignWorld world = run.World;
        EncounterDef def = world.EncounterList[note.Def];
        if (note.Detail < 0 || note.Detail >= def.Scenes.Count || note.Option < 0 || note.Option >= def.Scenes[note.Detail].Options.Count)
        {
            return def.Names.Ko;
        }

        EncounterOption option = def.Scenes[note.Detail].Options[note.Option];
        LocalizedText? said = note.Success ? option.Text : option.FailText ?? option.Text;
        string head = $"{def.Names.Ko} · {option.Names.Ko}" + (option.Check is null ? string.Empty : note.Success ? " · 성공" : " · 실패");
        return said is null ? head : $"{head}: {Fill(run, said.Ko, note.Other, note.Region)}";
    }

    private static string InteractionLine(CampaignRun run, InteractionDef def, LifeNote note)
    {
        LocalizedText? said = note.Success ? def.SuccessText : def.FailureText;
        string who = run.World.CharacterById(note.Other)?.Name ?? "누군가";
        string head = $"{who}에게 {def.Names.Ko}" + (def.Ability is null && def.Special == InteractionSpecial.None ? string.Empty : note.Success ? " · 성공" : " · 실패");
        if (def.Special == InteractionSpecial.Teach && note.Success && note.Detail >= 0)
        {
            head += $" · {AbilityName((Ability)note.Detail)}이(가) 올랐다";
        }

        return said is null ? head : $"{head}: {Fill(run, said.Ko, note.Other, note.Region)}";
    }

    /// <summary>"대장장이 2단(병장기장)+": the calling and the least rank something needs.</summary>
    public static string CallingRequirement(CampaignWorld world, ContentId calling, int rank)
    {
        foreach (CallingDef def in world.CallingList)
        {
            if (def.Id == calling)
            {
                return rank <= 0 ? def.Names.Ko : $"{def.Names.Ko} {def.Ranks[Math.Min(rank, def.Ranks.Count - 1)].Names.Ko} 이상";
            }
        }

        return calling.Value;
    }

    private static string CallingLine(CallingDef def, LifeNote note)
    {
        string title = note.Detail >= 0 && note.Detail < def.Ranks.Count ? def.Ranks[note.Detail].Names.Ko : string.Empty;
        return note.Detail2 switch
        {
            0 => $"{def.Names.Ko}의 길에 들어섰다 · {title}",
            1 when note.Success => $"{def.Names.Ko} 시험에 붙었다 · 이제 {title}",
            1 => $"{def.Names.Ko} 시험에 떨어졌다 · 열흘 뒤에 다시",
            _ => $"{def.Names.Ko}의 길을 그만두었다",
        };
    }

    public static string GameName(GambleGame game) => game switch
    {
        GambleGame.OddEven => "홀짝",
        GambleGame.HighLow => "대소",
        _ => "투전",
    };

    private static string GambleLine(LifeNote note)
    {
        var game = (GambleGame)note.Def;
        int mine = note.Detail / 256;
        int house = note.Detail % 256;
        string roll = game == GambleGame.Cards ? $"내 패 {mine} 대 판 {house}" : $"주사위 {mine}·{house} (합 {mine + house})";
        string outcome = note.Detail2 == 2 ? "속임수가 들켰다!" : note.Success ? "땄다" : "잃었다";
        return $"{GameName(game)} · {roll} · {outcome}";
    }

    private static string VentureLine(VentureDef def, LifeNote note) =>
        note.Success ? (note.Detail2 <= 1 ? $"{def.Names.Ko}을(를) 열었다" : $"{def.Names.Ko}을(를) {note.Detail2}단으로 키웠다") : $"{def.Names.Ko}을(를) 팔았다";

    public static string Rumor(CampaignRun run, LifeNote note)
    {
        CampaignWorld world = run.World;
        string where = run.RegionName(note.Region);
        return (RumorKind)note.Def switch
        {
            RumorKind.Outlaws => $"소문: {where}에 도적 떼가 들끓는다" + (world.CharacterById(note.Other) is { } chief ? $", 두목은 {chief.Name}" : string.Empty) + $" · 현상금 {note.Detail2}냥",
            RumorKind.Talent => world.CharacterById(note.Other) is { } talent ? $"소문: {where}에 {talent.Name}이라는 범상치 않은 인물이 머문다" : "소문: 인물이 났다더라",
            RumorKind.Treasure => $"소문: {where} 어딘가에 {ItemName(world, world.ItemById(note.Detail)?.Def)}이(가) 주인 없이 놓여 있다",
            RumorKind.War => $"소문: {run.FactionName(note.Detail)}와(과) {run.FactionName(note.Detail2)}이(가) 싸우고 있다",
            RumorKind.Cache => $"소문: {where} 어딘가에 보물이 묻혀 있다 (들·산에서 '숨은 보물 찾기')",
            RumorKind.Wealth => $"소문: 이 근방에서 가장 부유한 고을은 {where}, 하루 {note.Detail}냥을 번다",
            _ => "소문: 별다른 이야기는 없었다",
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
            text.Append(text.Length == 0 ? string.Empty : " · ").Append(skills[i].Names.Ko).Append(' ').Append(level).Append('단');
        }

        return text.Length == 0 ? "익힌 솜씨가 아직 없다" : text.ToString();
    }
}
