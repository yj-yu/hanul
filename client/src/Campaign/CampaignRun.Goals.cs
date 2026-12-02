using System;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The life's works (숙원) of a campaign run: taking one up or setting it aside, and the words for them.</summary>
public sealed partial class CampaignRun
{
    /// <summary>The person whose life's work the goals screen shows: the hero, or the played court's ruler.</summary>
    public Character? GoalHolder => LegendPatron;

    /// <summary>Takes up the life's work (an index of the life's works) for the person, or sets theirs aside with -1.</summary>
    public void TakeAspiration(int characterId, int aspiration)
    {
        _simulation.Submit(new TakeAspirationCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, Aspiration = aspiration });
        if (!Time.Running)
        {
            StepOnce(wait: false);
        }
    }

    public string AspirationName(int aspiration) =>
        aspiration >= 0 && aspiration < World.AspirationDefs.Count ? World.AspirationDefs[aspiration].Names.Local() : "?";

    /// <summary>The title of a stage (0-based) of a life's work.</summary>
    public string StageTitle(int aspiration, int stage) =>
        aspiration >= 0 && aspiration < World.AspirationDefs.Count && stage >= 0 && stage < World.AspirationDefs[aspiration].Stages.Count
            ? World.AspirationDefs[aspiration].Stages[stage].Title.Local() : "?";

    /// <summary>The title the person is known by for the newest life's work they fulfilled, or an empty string.</summary>
    public string HonourTitle(int characterId)
    {
        int a = World.HonourOf(characterId);
        return a < 0 ? string.Empty : StageTitle(a, World.AspirationDefs[a].Stages.Count - 1);
    }

    /// <summary>A life's work's oath or epilogue with the person named.</summary>
    public string AspirationText(LocalizedText text, int characterId) =>
        SoulText.Fill(text.Local(), key => key == "who" ? PersonName(characterId) : null);

    /// <summary>The words for what a goal counts.</summary>
    public static string GoalWord(AspirationGoal goal) => goal.Measure switch
    {
        AspirationMeasure.Silver => Loc.T("은"),
        AspirationMeasure.Treasury => Loc.T("나라 곳간"),
        AspirationMeasure.Ventures => Loc.T("가게"),
        AspirationMeasure.Fame => Loc.T("명성"),
        AspirationMeasure.Piety => Loc.T("신심"),
        AspirationMeasure.Prestige => Loc.T("가문 위세"),
        AspirationMeasure.Descendants => Loc.T("자손"),
        AspirationMeasure.BestSkill => Loc.T("가장 높은 솜씨"),
        AspirationMeasure.Skilled => Loc.T("5단 넘는 솜씨"),
        AspirationMeasure.Perks => Loc.T("익힌 재주"),
        AspirationMeasure.Relics => Loc.T("이름난 보물"),
        AspirationMeasure.Visited => Loc.T("밟은 고을"),
        AspirationMeasure.Continents => Loc.T("밟은 대륙"),
        AspirationMeasure.Feats => Loc.T("탐험 공적"),
        AspirationMeasure.Repute => Loc.T("고을 평판"),
        AspirationMeasure.Regions => Loc.T("다스리는 고을"),
        AspirationMeasure.Doctrines => Loc.T("익힌 교리"),
        AspirationMeasure.Prosperity => Loc.T("나라의 번영"),
        AspirationMeasure.Order => Loc.T("평균 치안"),
        AspirationMeasure.Allies => Loc.T("동맹"),
        AspirationMeasure.Disciples => Loc.T("제자와 길벗"),
        AspirationMeasure.Sworn => Loc.T("의형제"),
        AspirationMeasure.Rank => Loc.T("품계"),
        AspirationMeasure.Ability => Enum.TryParse(goal.Ability, ignoreCase: true, out Ability ability) ? PeopleText.Ability(ability) : "?",
        AspirationMeasure.Tournaments => Loc.T("무예 대회 우승"),
        AspirationMeasure.Duels => Loc.T("결투와 도장 겨루기 승리"),
        AspirationMeasure.Landmarks => Loc.T("찾아낸 명소"),
        AspirationMeasure.Delves => Loc.T("파헤친 유적"),
        AspirationMeasure.Outlaws => Loc.T("무찌른 도적떼"),
        AspirationMeasure.Errands => Loc.T("해낸 나랏일"),
        AspirationMeasure.Battles => Loc.T("이긴 싸움"),
        AspirationMeasure.Conquests => Loc.T("얻은 고을"),
        AspirationMeasure.Schemes => Loc.T("이룬 계략"),
        _ => Loc.T("전쟁 없는 날"),
    };

    /// <summary>Who may take the life's work up, in a word.</summary>
    public static string ForWord(AspirationFor who) => who switch
    {
        AspirationFor.Ruler => Loc.T("군주의 길"),
        AspirationFor.Subject => Loc.T("백성의 길"),
        _ => Loc.T("누구나"),
    };

    /// <summary>Why the person may not take the life's work up, in words.</summary>
    public static string AspirationWhy(string why) => why switch
    {
        "age" => Loc.T("아직 어리다"),
        "ruler" => Loc.T("군주만 걸을 수 있는 길"),
        "subject" => Loc.T("군주는 걸을 수 없는 길"),
        "held" => Loc.T("이미 걷고 있는 길"),
        "dead" => Loc.T("지금은 뜻을 세울 수 없다"),
        _ => Loc.T("알 수 없는 길"),
    };

    /// <summary>The chronicle's line for a life's work event, or null when it is not one.</summary>
    private string? AspirationLine(CampaignEvent e, string when) => e.Kind switch
    {
        CampaignEventKind.AspirationTaken => Loc.F("{0} {1} 숙원은 '{2}'이다.", when, AspirationText(World.AspirationDefs[Math.Clamp(e.Value, 0, World.AspirationDefs.Count - 1)].Oath, e.CharacterA), AspirationName(e.Value)),
        CampaignEventKind.AspirationRose => Loc.F("{0} {1} 숙원의 {3}/{4} 단계를 이뤘다. 새 칭호는 '{2}'이다.", when, PeopleText.Subject(PersonName(e.CharacterA)), StageTitle(e.Value, e.Amount - 1), e.Amount, e.Value >= 0 && e.Value < World.AspirationDefs.Count ? World.AspirationDefs[e.Value].Stages.Count : 0),
        CampaignEventKind.AspirationFulfilled => Loc.F("{0} {1} 숙원을 모두 이뤘다. 새 칭호는 '{2}'이다.", when, PeopleText.Subject(PersonName(e.CharacterA)), StageTitle(e.Value, e.Amount - 1)),
        CampaignEventKind.AspirationForsaken => e.Amount == 1
            ? Loc.F("{0} {1} 자리를 잃어 숙원을 내려놓았다. 이전 숙원은 '{2}'이었다.", when, PeopleText.Subject(PersonName(e.CharacterA)), AspirationName(e.Value))
            : Loc.F("{0} {1} 숙원을 내려놓았다. 이전 숙원은 '{2}'이었다.", when, PeopleText.Subject(PersonName(e.CharacterA)), AspirationName(e.Value)),
        _ => null,
    };

    /// <summary>Whether a life's work event is someone else's quiet business: only ours, those near and the famous make news.</summary>
    private bool AspirationHidden(CampaignEvent e)
    {
        if (Mine(e.CharacterA) || Near(e.CharacterA))
        {
            return false;
        }

        return e.Kind != CampaignEventKind.AspirationFulfilled
            || (e.Faction != ViewFaction && (World.CharacterById(e.CharacterA)?.Fame ?? 0) < CampaignWorld.RenownLevels[3]);
    }
}
