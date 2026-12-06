using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Stratagems for the screens: trying one as the player's schemer, what the chronicle says when talk is planted or a
/// plot works, and which of those are other people's business.
/// </summary>
public sealed partial class CampaignRun
{
    /// <summary>The court whose treasury pays for the player's stratagems, or -1 when the hero pays from the purse.</summary>
    public int StratagemPurse => HeroMode ? -1 : PlayerFaction;

    public void TryStratagem(int ownerId, WileKind kind, int target, int other = -1) =>
        _simulation.Submit(new StratagemCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, OwnerId = ownerId, Kind = kind, Target = target, Other = other });

    public void InquireRumour(int rumourId, RumourInquiryAction action, int witnessRegion = -1)
    {
        if (HeroId >= 0)
        {
            _simulation.Submit(new RumourInquiryCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId),
                Sequence = _sequence++, RumourId = rumourId, Action = action, WitnessRegion = witnessRegion });
        }
    }

    public void AbandonPlot(int plotId) =>
        _simulation.Submit(new AbandonPlotCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, PlotId = plotId });

    /// <summary>The stratagem's name in the player's language.</summary>
    public string WileName(WileKind kind) => World.StratagemOf(kind)?.Names.Local() ?? kind.ToString();

    /// <summary>Who or what a stratagem event names as its target, for the chronicle.</summary>
    private string WileTarget(CampaignEvent e)
    {
        if (e.CharacterB >= 0)
        {
            return PersonName(e.CharacterB);
        }

        if (e.ArmyB >= 0)
        {
            return ArmyName(e.ArmyB);
        }

        return (WileKind)e.Value is WileKind.Provoke or WileKind.Unrest && e.Amount >= 0 ? FactionName(e.Amount) : RegionName(e.Region);
    }

    private string? DescribeStratagem(CampaignEvent e, string when)
    {
        string where = RegionName(e.Region);
        string wile = WileName((WileKind)e.Value);
        return e.Kind switch
        {
            CampaignEventKind.RumourPlanted => Loc.F("{0} {1} {2}에서 소문을 퍼뜨렸다: {3} ({4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, wile, WileTarget(e)),
            CampaignEventKind.StratagemStarted => Loc.F("{0} {1} 계책을 꾸미기 시작했다: {2} ({3})", when, PeopleText.Subject(PersonName(e.CharacterA)), wile, WileTarget(e)),
            CampaignEventKind.StratagemSucceeded => Loc.F("{0} {1}의 계책이 먹혔다: {2} ({3})", when, PersonName(e.CharacterA), wile, WileTarget(e)),
            CampaignEventKind.StratagemFailed => Loc.F("{0} {1}의 계책이 빗나갔다: {2} ({3})", when, PersonName(e.CharacterA), wile, WileTarget(e)),
            CampaignEventKind.StratagemExposed => Loc.F("{0} {1}의 계책이 들통났다: {2} ({3})", when, PersonName(e.CharacterA), wile, WileTarget(e)),
            CampaignEventKind.RumourCorrectedByHero when e.CharacterB >= 0 =>
                Loc.F("{0} {1} {2}에서 소문을 정정하고 꾸민 이 {3}의 이름을 밝혔다.", when,
                    PeopleText.Subject(PersonName(e.CharacterA)), where, PersonName(e.CharacterB)),
            CampaignEventKind.RumourCorrectedByHero =>
                Loc.F("{0} {1} {2}에서 꾸며진 소문을 정정했다.", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.RumourCorrectedByWitness when e.CharacterB >= 0 =>
                Loc.F("{0} {1} {2}에 관한 거짓말을 바로잡고 {3}의 이름을 밝혔다.", when,
                    PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.Value), PersonName(e.CharacterB)),
            CampaignEventKind.RumourCorrectedByWitness =>
                Loc.F("{0} {1} {2}에 관한 거짓말을 조용히 바로잡았다.", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.Value)),
            CampaignEventKind.RumourAftermathDiscussed when e.RumourAftermath is { } offer =>
                Loc.F("{0} {1}의 말, {2}", when, PersonName(offer.Person), RumourAftermathReply(offer)),
            CampaignEventKind.RumourDebunked => Loc.F("{0} {1} 사람들이 {2}에 관한 거짓 소문을 간파했다 ({3})", when, where, PersonName(e.CharacterB), wile),
            CampaignEventKind.AmbushSprung => Loc.F("{0} {1}의 군대가 {2}에서 {3}의 복병에 걸렸다", when, PersonName(e.CharacterB), where, PersonName(e.CharacterA)),
            CampaignEventKind.Defected => Loc.F("{0} {1} {2}을(를) 버리고 {3}에 투항했다 ({4}의 공작)", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Amount), FactionName(e.Faction), PersonName(e.CharacterB)),
            _ => null,
        };
    }

    /// <summary>Whether the chronicle keeps quiet about a stratagem event: other people's plots are news only when they touch us.</summary>
    private bool HiddenStratagem(CampaignEvent e)
    {
        int me = Schemer?.Id ?? -1;
        int view = ViewFaction;
        bool ours(int faction) => view >= 0 && faction == view;
        bool armyOurs(int army) => army >= 0 && World.ArmyById(army) is { } a && ours(a.Faction);
        return e.Kind switch
        {
            CampaignEventKind.RumourPlanted or CampaignEventKind.StratagemStarted or CampaignEventKind.StratagemFailed => e.CharacterA != me,
            CampaignEventKind.StratagemSucceeded => e.CharacterA != me && e.CharacterB != me && !armyOurs(e.ArmyB) && !ours(World.CharacterById(e.CharacterB)?.Faction ?? -1),
            CampaignEventKind.StratagemExposed or CampaignEventKind.RumourDebunked => e.CharacterA != me && e.CharacterB != me && !ours(e.Amount) && !ours(e.Faction),
            CampaignEventKind.RumourAftermathDiscussed => e.CharacterA != HeroId,
            CampaignEventKind.RumourCorrectedByWitness => !HereOrOurs(e.Region) && !Near(e.Value) && !ours(e.Faction),
            CampaignEventKind.AmbushSprung => !ours(e.Faction) && !armyOurs(e.ArmyA) && !Near(e.CharacterA) && !Near(e.CharacterB),
            CampaignEventKind.Defected => !ours(e.Faction) && !ours(e.Amount) && e.CharacterA != me && e.CharacterB != me,
            _ => false,
        };
    }
}
