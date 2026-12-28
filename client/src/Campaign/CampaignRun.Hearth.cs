using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool CanChooseHearth(HearthJourney h, HearthChoice choice) =>
        HeroMode && !Autoplay && h.Hero == HeroId && AwaitingBattle is null && !FightingElsewhere
        && AutoResolvingBattle is null && PendingArmyManeuver(h.Army) is null && World.MayVisitHearth(h, choice);

    internal void ChooseHearth(HearthJourney h, HearthChoice choice)
    {
        if (!CanChooseHearth(h, choice))
            return;
        Time.Pause();
        if (choice == HearthChoice.Depart)
            TakeBackMarch(h.Army);
        _simulation.Submit(new HearthCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Journey = h, Choice = choice,
        });
        if (StepOnce() && AwaitingBattle is null && AutoResolvingBattle is null
            && World.HearthFor(HeroId) is { } now && now.Battle == h.Battle
            && now.Stage is HearthStage.Road or HearthStage.Guarding or HearthStage.Levy or HearthStage.Supper)
            Time.Resume();
    }

    internal int? HearthLedgerDue { get; private set; }

    internal int? HearthWorkSite { get; private set; }
    internal int HearthWaitStarted { get; private set; }

    internal bool ReadingAtHome(HearthJourney h) => h.Stage == HearthStage.Lit
        && Hero is { IsAlive: true, Faction: >= 0 } hero && StationaryTownOf(hero) == h.Home
        && World.Regions[h.Home].Owner == hero.Faction && World.ManorAt(h.Home) is not null;

    internal void WaitForHearthLedger(HearthJourney h)
    {
        if (World.HearthFor(HeroId) != h || !ReadingAtHome(h) || AwaitingBattle is not null || Autoplay
            || FightingElsewhere || AutoResolvingBattle is not null || World.Day != h.Changed / CampaignWorld.TicksPerDay)
            return;
        HearthWaitStarted = World.Tick;
        HearthLedgerDue = (World.Day + 1) * CampaignWorld.TicksPerDay;
        Time.Resume();
    }

    internal void WatchHearthWork(HearthJourney h, int site)
    {
        if (World.HearthFor(HeroId) != h || !ReadingAtHome(h) || AwaitingBattle is not null || Autoplay
            || FightingElsewhere || AutoResolvingBattle is not null
            || World.HearthOpening(h) is not { } offer || offer.Id != site)
            return;
        HearthWorkSite = site;
        HearthWaitStarted = World.Tick;
        HearthLedgerDue = (World.Day + offer.BuildDays) * CampaignWorld.TicksPerDay;
        Time.Resume();
    }

    private void CheckHearthArrival()
    {
        if (HearthLedgerDue is int due && (World.Tick >= due
            || World.HearthFor(HeroId) is not { } meal || !ReadingAtHome(meal)
            || (HearthWorkSite is int site && World.HearthOpening(meal)?.Id != site)))
        {
            if (HearthWorkSite is int expected && World.HearthFor(HeroId) is { } journey)
            {
                Note(World.HearthResident(journey)?.Work == expected
                    ? Loc.F("{0}의 첫 출근을 지켜봤다.", HearthFamily(journey))
                    : Loc.T("사정이 바뀌어 일터를 더 기다리지 않는다."));
            }
            HearthWorkSite = null;
            HearthLedgerDue = null;
            Time.Pause();
        }
        if (!HeroMode || Autoplay || World.HearthFor(HeroId) is not { } h || h.Changed != World.Tick)
            return;
        string? news = h.Stage switch
        {
            HearthStage.Gate => Loc.F("{0} 성문 앞에서 {1}이 발걸음을 멈췄다.", RegionName(h.Home), PersonName(h.Guest)),
            HearthStage.Home when h.Protected => Loc.F("{0}의 곳간과 장터를 지켰다.", RegionName(h.Home)),
            HearthStage.Home when h.Lost > 0 => Loc.F("{0} 수복 때 {1}가구가 달아났다.", RegionName(h.Home), h.Lost),
            HearthStage.Home => Loc.F("{0}으로 돌아왔다.", RegionName(h.Home)),
            HearthStage.Lit => Loc.F("{0}의 부엌에 다시 불을 지폈다.", RegionName(h.Home)),
            HearthStage.Broken => Loc.T("길벗과의 귀향길이 끊어졌다."),
            _ => null,
        };
        if (news is null)
            return;
        Note(news);
        Time.Pause();
    }

    internal string HearthFamily(HearthJourney h) =>
        Loc.Name(World.HearthNeighbour(h, true)) + (Loc.IsEnglish ? " " : "") + Loc.Name(World.HearthNeighbour(h, false));
}
