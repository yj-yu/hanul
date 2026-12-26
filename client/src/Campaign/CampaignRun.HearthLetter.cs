using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool MarchingToKitchen(HearthLetter l) => l.AwaitingSeal && Hero is { Army: >= 0 } hero
        && World.ArmyById(hero.Army) is { State: ArmyState.Marching } army
        && (army.Path.Count > 0 ? army.Path[^1] : army.EdgeTo) == l.From;

    internal bool CanMarchToKitchen(HearthLetter l) => l.AwaitingSeal && Hero is { Army: >= 0 } leader
        && StationaryTownOf(leader) == l.Origin && l.From != l.Origin && !World.IsBusy(leader)
        && World.ArmyById(leader.Army) is { IsAlive: true, Delegated: false, State: ArmyState.Idle, Raiding: false } army
        && army.General == HeroId && army.Path.Count == 0 && PendingArmyManeuver(army.Id) is null;

    internal void OpenLetterAfterNews() => NewsTick = -1;

    internal void PostLetter(LetterOffer offer, LetterKind kind)
    {
        if (!CanWatchPay() || World.LetterOfferFor(HeroId) != offer)
            return;
        Time.Pause();
        _simulation.Submit(new SendHearthLetterCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Kind = kind,
        });
        if (!StepOnce() || World.LetterFor(HeroId) is not { } letter)
            return;
        Note(kind == LetterKind.Private
            ? Loc.F("{0}에게 안부를 부쳤다.", PersonName(letter.Guest))
            : Loc.F("{0}에게 구휼 청원을 맡겼다.", PersonName(letter.Guest)));
        if (letter.InTransit && AwaitingBattle is null)
            Time.Resume();
        else
            CheckLetter(false);
    }

    internal void MarchToKitchen(HearthLetter letter)
    {
        if (!CanWatchPay() || World.LetterFor(HeroId) != letter || !CanMarchToKitchen(letter))
            return;
        Time.Pause();
        March(Hero!.Army, World.RegionData(letter.From).Id);
        if (StepOnce() && MarchingToKitchen(letter) && AwaitingBattle is null)
            Time.Resume();
    }

    internal void SealLetter(HearthLetter letter, LetterMeal? meal)
    {
        if (!CanWatchPay() || World.LetterFor(HeroId) != letter || !letter.AwaitingSeal
            || meal.HasValue && World.LetterMealFor(HeroId) != meal)
            return;
        Time.Pause();
        _simulation.Submit(new DecideLetterCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++,
            Letter = letter, Meal = meal, Share = meal.HasValue,
        });
        if (StepOnce())
            CheckLetter(false);
    }

    // The letter never schedules a meeting. Rebuild the local invitation from a real,
    // mutual oath witnessed here, including on the first frame after loading.
    internal bool LetterOathHere(HearthLetter l)
    {
        if (l.InTransit || l.AwaitingSeal || Hero is not { } hero
            || World.CharacterById(l.Carer) is not { } host || !host.IsSwornTo(l.Guest)
            || World.CharacterById(l.Guest) is not { } guest || !guest.IsSwornTo(l.Carer)
            || StationaryTownOf(hero) != l.From || StationaryTownOf(host) != l.From
            || StationaryTownOf(guest) != l.From || World.SoulOf(l.Carer) is not { } soul)
            return false;
        for (int i = soul.Memories.Count - 1; i >= 0; --i)
        {
            var m = soul.Memories[i];
            if (m.Day <= l.Tick / CampaignWorld.TicksPerDay || World.Day - m.Day > 2)
                break;
            if (m.Kind == MemoryKind.SwornKin && m.Other == l.Guest && m.Region == l.From)
                return true;
        }
        return false;
    }

    private void CheckLetter(bool marching, int freshBeforeStep = -1)
    {
        if (!HeroMode || Autoplay || World.LetterFor(HeroId) is not { } letter || letter.InTransit)
            return;
        if (marching && !MarchingToKitchen(letter))
            Time.Pause();
        if (letter.Tick != World.Tick)
        {
            // StepOnce has already moved this tick's events out of the world.
            for (int i = freshBeforeStep; i >= 0 && i < _fresh.Count; i++)
            {
                var e = _fresh[i];
                if (e.Kind == CampaignEventKind.SwornKinship && e.Region == letter.From
                    && (e.CharacterA == letter.Carer && e.CharacterB == letter.Guest
                        || e.CharacterB == letter.Carer && e.CharacterA == letter.Guest)
                    && LetterOathHere(letter))
                {
                    Time.Pause();
                    break;
                }
            }
            return;
        }
        Time.Pause();
        string host = PersonName(letter.Carer), who = PersonName(letter.Guest);
        string news = letter.Stage switch
        {
            LetterStage.Lost => Loc.F("{0}에게 보낸 전갈에 끝내 답이 오지 않았다.", who),
            LetterStage.Expired => Loc.F("{0}의 구휼 허가장이 효력을 잃었다.", host),
            LetterStage.Returned => Loc.F("{0}의 군량을 남기고 허가장을 돌려보냈다.", RegionName(letter.From)),
            LetterStage.Served => Loc.F("{0}의 밥상에 {1}인분을 보탰다. {2}에서 비용을 댔다.", host, letter.Portions, FactionName(letter.Faction)),
            _ when letter.Reply == LetterReply.Help => Loc.F("{0}의 답장과 함께 {1}에게 은 {2}냥이 닿았다.", who, host, letter.Amount),
            _ when letter.Reply == LetterReply.Grant => Loc.F("{0}의 청원에 {1}의 허가장이 돌아왔다.", who, FactionName(letter.Faction)),
            _ when letter.Reply == LetterReply.Denied => Loc.F("{0}에서 {1}의 청원을 물렸다.", FactionName(letter.Faction), who),
            _ => Loc.F("{0}에게서 부탁을 받을 수 없다는 답장이 왔다.", who),
        };
        Note(news);
    }
}
