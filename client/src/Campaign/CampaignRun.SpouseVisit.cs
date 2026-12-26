using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal void OfferWatch(VisitOffer offer, int host)
    {
        if (!CanWatchPay() || World.VisitOfferFor(HeroId) != offer)
            return;
        Time.Pause();
        _simulation.Submit(new StandWatchCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Host = host,
        });
        if (StepOnce()) CheckWatch();
    }

    internal bool MayLeaveWatch(SpouseVisit v) => v.Stage == VisitStage.Outbound && v.Cover == HeroId
        && CanWatchPay() && World.SpouseVisitFor(HeroId) == v
        && Hero is { Army: >= 0 } leader && StationaryTownOf(leader) == v.To
        && World.ArmyById(leader.Army) is { IsAlive: true, Delegated: false, State: ArmyState.Idle, Raiding: false } army
        && army.General == HeroId && army.Path.Count == 0 && PendingArmyManeuver(army.Id) is null;

    internal void LeaveWatch(SpouseVisit v)
    {
        if (!MayLeaveWatch(v)) return;
        Time.Pause();
        March(Hero!.Army, World.RegionData(v.From).Id);
        if (StepOnce() && World.SpouseVisitFor(HeroId) is { Broken: true } left)
            Note(Loc.F("출정하며 {0}에게 당번을 넘겼다.", PersonName(left.Friend)));
    }

    // A broken watch can bring the general to the far end of the crossing before
    // the first visitor comes home. Meet the two actual courtiers there for one day.
    internal bool AtMissedCrossing(SpouseVisit v)
    {
        if (v is not { Broken: true, Stage: VisitStage.Home, Met: true }
            || World.Tick - v.Tick >= CampaignWorld.TicksPerDay || Hero is not { } hero
            || StationaryTownOf(hero) != v.From)
            return false;
        return AtGate(v.OtherVisitor, v.Friend) && AtGate(v.Visitor, v.Host);

        bool AtGate(int id, int spouse) =>
            World.CharacterById(id) is { Post: CharacterPost.Courtier, Follows: < 0, Army: < 0 } p
            && !World.IsHero(id) && !World.IsOfficer(p) && StationaryTownOf(p) == v.From
            && p.Spouse == spouse && World.CharacterById(spouse) is { IsAlive: true } partner
            && partner.Spouse == id && StationaryTownOf(partner) == v.To
            && !World.IsWorkingMarketShift(p) && !World.IsBusy(p);
    }

    private void CheckWatch(int freshBeforeStep = -1)
    {
        if (!HeroMode || Autoplay || Hero is not { } leader) return;
        if (World.SpouseVisitFor(HeroId) is not { } v)
        {
            if (freshBeforeStep < 0 || World.LetterFor(HeroId) is null) return;
            for (int i = freshBeforeStep; i < _fresh.Count; i++)
                if (_fresh[i].Kind == CampaignEventKind.Marriage && World.VisitOfferFor(HeroId).HasValue)
                {
                    Time.Pause();
                    break;
                }
            return;
        }
        if (v.Tick != World.Tick) return;
        if (AtMissedCrossing(v))
        {
            Time.Pause();
            Note(Loc.F("{0} 귀가했다. {1} 끝내 배를 타지 못했다.", PeopleText.Subject(PersonName(v.Visitor)),
                PeopleText.Topic(PersonName(v.OtherVisitor))));
            return;
        }
        if (StationaryTownOf(leader) != v.To)
            return;
        Time.Pause();
        string host = PersonName(v.Host), visitor = PersonName(v.Visitor);
        string town = RegionName(v.To);
        Note(v.Stage switch
        {
            VisitStage.Outbound => Loc.F("{0} 대신 {1} 당번. {2} 출발.", host, PersonName(v.Cover), visitor),
            VisitStage.Together => Loc.F("{0}에서 부부가 다시 만났다. {1}, {2}", town, host, visitor),
            VisitStage.Returning when v.Met => Loc.F("{0}에서 배웅을 마쳤다. {1}의 귀갓길이 시작됐다.", town, visitor),
            VisitStage.Returning => Loc.F("{0}, 만나지 못하고 발길을 돌렸다.", visitor),
            VisitStage.Home when v.Round == 2 => Loc.F("{0}의 두 집이 번갈아 당번을 섰다. 두 번째 손님도 집에 닿았다.", town),
            VisitStage.Home => Loc.F("{0}, 첫 휴가를 마치고 집에 닿았다.", visitor),
            VisitStage.Stranded => Loc.F("{0}의 귀갓길이 막혔다.", visitor),
            _ => Loc.F("{0}의 방문 일정이 중단됐다.", visitor),
        });
    }
}
