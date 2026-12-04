using System.Collections.Generic;
using Hanul.Client.Story;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The run's side of the world saga: what the viewer has read, and the chronicle lines of beats and lore.</summary>
public sealed partial class CampaignRun
{
    private readonly Dictionary<(int, bool), string> _sagaText = new();
    private (int Tick, int Hero) _visitSnapshot = (-1, -1);
    private IReadOnlyList<SagaVisit> _storyVisits = Array.Empty<SagaVisit>();

    /// <summary>Whether the opening prologue has played for this run (once, on a new game).</summary>
    public bool PrologueShown { get; set; }

    /// <summary>Lore entries the player has opened in the codex; the rest of what they know carries a "new" mark.</summary>
    public HashSet<int> ReadLore { get; } = new();

    /// <summary>How far into the saga log the viewer's cards have been shown.</summary>
    public int SagaShown { get; set; }

    /// <summary>How far into the world's companion stories the viewer's story cards have been shown.</summary>
    public int StoriesShown { get; set; }

    /// <summary>Whether a saga beat belongs to what the viewer sees: the world's, their court's, or their own hero's.</summary>
    public bool Concerns(SagaEntry entry)
    {
        SagaBeatDef beat = World.SagaBeats[entry.Beat];
        return beat.Scope switch
        {
            SagaScope.World => true,
            SagaScope.Court => entry.Court >= 0 && entry.Court == ViewFaction,
            _ => HeroMode && entry.Hero == HeroId,
        };
    }

    /// <summary>Whether the viewer knows the lore entry: their court's knowledge and their hero's own.</summary>
    public bool KnowsLore(int lore) => World.KnowsLore(lore, ViewFaction, HeroMode ? HeroId : -1);

    /// <summary>The text of a beat in the saga log, with its names filled in when it first comes to be read.</summary>
    public string SagaText(int logIndex)
    {
        (int, bool) key = (logIndex, Loc.IsEnglish);
        if (!_sagaText.TryGetValue(key, out string? text))
        {
            text = Story.SagaText.Fill(this, logIndex);
            _sagaText[key] = text;
        }

        return text;
    }

    public IReadOnlyList<SagaVisit> StoryVisits()
    {
        var snapshot = (World.Tick, HeroId);
        if (_visitSnapshot != snapshot)
        {
            _visitSnapshot = snapshot;
            _storyVisits = World.PromisedSagaVisits(HeroId).OrderBy(visit => visit.EarliestDay).ToArray();
        }

        return _storyVisits;
    }

    public string SagaVisitText(SagaVisit visit)
    {
        string destination = RegionName(visit.Region);
        if (visit.Wrestling)
        {
            return World.Day == visit.EarliestDay
                ? Loc.F("오늘 {0} 씨름판에서 겨룬다.", destination)
                : Loc.F("{0}, {1} 장날 씨름판에서 겨룬다.", SagaVisitDate(visit.EarliestDay), destination);
        }

        if (visit.Activity is { } activity && World.Content.TryGetActivity(activity, out var work) && work is not null)
        {
            string task = World.Day < visit.EarliestDay
                ? Loc.F("{0}부터 {1}에서 {2} ({3}시간)", SagaVisitDate(visit.EarliestDay), destination, work.Names.Local(), work.Hours)
                : Loc.F("{0}에서 {1} ({2}시간)", destination, work.Names.Local(), work.Hours);
            return work.Cost > 0 ? Loc.F("{0}, 소지금 {1}푼", task, work.Cost) : task;
        }

        if (visit.Site >= 0)
        {
            return Loc.F("{0}에서 {1}에 들른다.", destination, SiteName(visit.Site));
        }

        if (visit.Tide is { } tide)
        {
            return tide == "low"
                ? Loc.F("{0}에서 썰물에 해안을 탐색한다.", destination)
                : Loc.F("{0}에서 밀물에 해안을 탐색한다.", destination);
        }

        if (visit.DepartAtNight)
        {
            string directions = Loc.F("{0}에서 {1}로 곧장 간다. 출발은 {2:00}:00부터 {3:00}:00 전까지.",
                RegionName(visit.FromRegion), destination, CampaignWorld.NightBegins, CampaignWorld.NightEnds);
            return World.Day < visit.EarliestDay ? Loc.F("{0}부터, {1}", SagaVisitDate(visit.EarliestDay), directions) : directions;
        }

        string? sea = visit.ViaRegion >= 0 ? PeopleText.Object(RegionName(visit.ViaRegion)) : null;
        if (visit.Festival < 0 && World.Day >= visit.EarliestDay)
        {
            if (sea is not null)
            {
                return Loc.F("{0}에서 배를 타고 {1} 지나 {2}에 닿는다.", RegionName(visit.FromRegion), sea, destination);
            }
            return visit.FromRegion >= 0
                ? IceRoadNote(Loc.F("{0}에서 출발해 {1}까지 곧장 가면 만날 수 있다.", RegionName(visit.FromRegion), destination))
                : Loc.F("{0}에 가면 약속한 사람을 만날 수 있다.", destination);
        }

        string date = SagaVisitDate(visit.EarliestDay);
        if (visit.FromRegion >= 0)
        {
            return sea is not null
                ? Loc.F("{0}부터 {1}에서 배를 타고 {2} 지나 {3}에 닿는다.", date, RegionName(visit.FromRegion), sea, destination)
                : IceRoadNote(Loc.F("{0}부터 {1}에서 {2}로 곧장 가면 된다.", date, RegionName(visit.FromRegion), destination));
        }
        return visit.Festival >= 0
            ? Loc.F("{0} {1}에서 {2} 의식이 예정돼 있다.", date, destination, World.FestivalDefs[visit.Festival].Names.Local())
            : Loc.F("{0}부터 {1}에서 다시 만날 수 있다.", date, destination);

        string IceRoadNote(string directions) => World.IsIceRoad(visit.FromRegion, visit.Region)
            ? Loc.F("{0} 얼음길은 겨울 초에만 열린다.", directions)
            : directions;
    }

    private string SagaVisitDate(int day)
    {
        (Season? season, int inSeason) = World.SeasonOf(day);
        return season is null ? DayText(day)
            : Loc.F("{0} {1} {2}일", Story.SagaText.Year(World, day), season.Names.Local(), inSeason + 1);
    }

    internal string SagaSurveyStatus(SagaVisit visit)
    {
        if (World.CanSurveySagaVisit(HeroId, visit))
        {
            return Loc.T("지금 조사 가능");
        }

        return visit.Tide == "low" ? Loc.T("썰물에 탐색") : Loc.T("밀물에 탐색");
    }

    /// <summary>Whether an autoplayed run still puts the saga's questions to the viewer (screenshot tooling); otherwise the AI answers them.</summary>
    public bool AnswersSaga { get; set; }

    /// <summary>Whether the viewer is the one a waiting question of the saga asks: their hero for a hero beat, their court otherwise.</summary>
    public bool CanAnswer(int logIndex)
    {
        if ((Autoplay && !AnswersSaga) || logIndex < 0 || logIndex >= World.SagaLog.Count || !World.SagaWaits(logIndex))
        {
            return false;
        }

        SagaEntry entry = World.SagaLog[logIndex];
        return World.SagaBeats[entry.Beat].Scope == SagaScope.Hero
            ? HeroMode && entry.Hero == HeroId
            : entry.Court >= 0 && entry.Court == PlayerId;
    }

    /// <summary>Gives the viewer's answer to a waiting question of the saga.</summary>
    public void AnswerSaga(int logIndex, int option)
    {
        if (!CanAnswer(logIndex))
        {
            return;
        }

        SagaEntry entry = World.SagaLog[logIndex];
        SagaBeatDef beat = World.SagaBeats[entry.Beat];
        if ((uint)option >= (uint)beat.Options.Count || World.SagaChoiceObstacle(entry, beat.Options[option]) is not null)
        {
            return;
        }

        bool hero = beat.Scope == SagaScope.Hero;
        _simulation.Submit(new ChooseSagaCommand
        {
            Tick = World.Tick, PlayerId = hero ? CampaignWorld.HeroPlayerId(HeroId) : PlayerId, Sequence = _sequence++, Entry = logIndex, Option = option,
        });
    }

    private bool HiddenSaga(CampaignEvent e) => e.Kind switch
    {
        CampaignEventKind.SagaBeat or CampaignEventKind.SagaChosen => !ConcernsBeat(e),
        CampaignEventKind.LoreFound => !(e.CharacterA >= 0 ? HeroMode && e.CharacterA == HeroId : e.Faction >= 0 && e.Faction == ViewFaction),
        CampaignEventKind.BookRead or CampaignEventKind.BookSetAnswered => !(HeroMode && e.CharacterA == HeroId),
        _ => false,
    };

    private bool ConcernsBeat(CampaignEvent e)
    {
        SagaBeatDef beat = World.SagaBeats[e.Value];
        return beat.Scope switch
        {
            SagaScope.World => true,
            SagaScope.Court => e.Faction >= 0 && e.Faction == ViewFaction,
            _ => HeroMode && e.CharacterA == HeroId,
        };
    }

    private string? DescribeSaga(CampaignEvent e, string when) => e.Kind switch
    {
        CampaignEventKind.SagaBeat => $"{when}, {Story.SagaText.Act(World.SagaBeats[e.Value].Act)}, {World.SagaBeats[e.Value].Names.Local()}",
        CampaignEventKind.LoreFound => Loc.F("{0} 도감에 새 이야기: {1} ({2})", when, World.LoreDefs[e.Value].Names.Local(), RegionName(e.Region)),
        CampaignEventKind.BookRead => Loc.F("{0} {1}, 『{2}』 ({3})", when,
            (BookWay)e.Amount switch { BookWay.Bought => Loc.T("책을 샀다"), BookWay.Found => Loc.T("깊은 곳에서 책을 찾았다"), _ => Loc.T("책을 읽었다") },
            World.BookList[e.Value].Names.Local(), RegionName(e.Region)),
        CampaignEventKind.BookSetAnswered => Loc.F("{0} 수수께끼가 풀렸다: 「{1}」, {2}", when, World.BookSetList[e.Value].Names.Local(), BookScreen.Gift(World, World.BookSetList[e.Value])),
        CampaignEventKind.SagaChosen => $"{when}, {World.SagaBeats[e.Value].Names.Local()}: {World.SagaBeats[e.Value].Options[e.Amount].Names.Local()}",
        _ => null,
    };
}
