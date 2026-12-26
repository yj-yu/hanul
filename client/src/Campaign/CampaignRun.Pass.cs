using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal void WaitForPassOrder(PassCommand p)
    {
        if (Time.Running || AwaitingBattle is not null || FightingElsewhere || AutoResolvingBattle is not null
            || p.Order != PassOrder.Deciding || World.PassCommandAgainst(HeroId) != p
            || World.FieldKitchenFor(HeroId) is not null)
            return;

        // Advance the real campaign by one tick. Only a court AI may order the enemy.
        StepOnce();
    }

    internal int? PassTurnLead(PassCommand p)
    {
        if (p.Order != PassOrder.Hold || p.Finish != PassFinish.None || World.PassCommandAgainst(HeroId) != p
            || AwaitingBattle is not null || FightingElsewhere || AutoResolvingBattle is not null
            || PendingArmyManeuver(p.Loser) is not null
            || World.ArmyById(p.Loser) is not { State: ArmyState.Marching } ours || !Commands(ours)
            || ours.General != HeroId || ours.EdgeFrom != p.Region || ours.EdgeTo != p.Refuge
            || World.Regions[p.Region].Owner != ours.Faction || World.IsDazed(ours)
            || World.ArmyById(p.Winner) is not { State: ArmyState.Marching } enemy || enemy.EdgeTo != p.Region
            || World.ForecastMarch(ours, [p.Region], newOrder: true) is not { } home
            || World.ForecastMarch(enemy, []) is not { } invader)
            return null;
        return invader.ArrivalTick - home.ArrivalTick;
    }

    internal void DefendPass(PassCommand p)
    {
        if (PassTurnLead(p) is null)
            return;
        March(p.Loser, World.RegionData(p.Region).Id);
        _watchReminder = null;
        Time.Resume();
    }

    internal int WaitingForPassExile { get; private set; } = -1;

    internal void TogglePassArrival(int person)
    {
        if (WaitingForPassExile == person)
        {
            WaitingForPassExile = -1;
            return;
        }
        if (AwaitingBattle is not null || FightingElsewhere || AutoResolvingBattle is not null
            || World.LastPassCommand(HeroId) is not { } p || p.Exile != person
            || World.CharacterById(person) is not { IsAlive: true } traveller || traveller.TravelTo != p.Shelter)
            return;
        WaitingForPassExile = person;
        Time.Resume();
    }

    private void CheckPassArrival(int departing)
    {
        if (!HeroMode || Autoplay)
            return;
        if (_passTalkEnds >= 0 && World.Tick >= _passTalkEnds)
        {
            _passTalkEnds = -1;
            Time.Pause();
        }
        var current = World.LastPassCommand(HeroId);
        if (current is { Exile: >= 0 } p && p.Exile != departing)
        {
            Time.Pause();
            Note(Loc.F("{0} 장원을 떠난 {1}의 피난길이 {2}로 이어졌다.", RegionName(p.Region), PersonName(p.Exile),
                RegionName(p.Shelter)));
        }
        if (WaitingForPassExile >= 0 && (current?.Exile != WaitingForPassExile
            || World.CharacterById(WaitingForPassExile) is not { IsAlive: true } person || person.TravelTo != current.Value.Shelter))
        {
            WaitingForPassExile = -1;
            Time.Pause();
        }
    }

    private int _passTalkEnds = -1;

    internal void TalkToPassExile(int id, InteractionDef action)
    {
        if (Hero is not { } hero || AwaitingBattle is not null || AutoResolvingBattle is not null
            || FightingElsewhere || World.LastPassCommand(HeroId)?.Exile != id
            || World.CharacterById(id) is not { } guest || World.InteractionObstacle(hero, guest, action) is not null)
            return;
        Time.Pause();
        Interact(id, action.Id);
        if (StepOnce() && World.LifeOf(HeroId) is { } life && life.BusyUntil > World.Tick
            && AwaitingBattle is null && AutoResolvingBattle is null)
        {
            _passTalkEnds = life.BusyUntil;
            Time.Resume();
        }
    }

    internal void InvitePassExile(int person, int fee, int chance, int wage)
    {
        if (Hero is not { } hero || World.IsBusy(hero) || AwaitingBattle is not null || FightingElsewhere || AutoResolvingBattle is not null
            || World.LastPassCommand(HeroId)?.Exile != person || World.CharacterById(person) is not { } exile
            || World.CompanionObstacle(hero, exile) is not null || World.HireFee(hero, exile) != fee
            || World.CompanionChance(hero, exile) != chance || World.WageOf(hero, exile) != wage)
            return;
        Time.Pause();
        HireCompanion(person);
        StepOnce();
    }
}
