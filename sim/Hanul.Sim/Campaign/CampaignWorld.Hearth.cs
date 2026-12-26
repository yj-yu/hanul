using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public enum HearthStage { Offered, Road, Gate, Guarding, Levy, Home, Supper, Lit, Broken }
public enum HearthChoice { Depart, Guard, Levy, Cook }

// The quote pins commands to the exact journey, including its stage and its original column.
public readonly record struct HearthJourney(int Battle, int Hero, int Guest, int Army, int Home, int From,
    HearthStage Stage, int Started, int Changed, int Until = 0, int Food = 0, bool Protected = false,
    int Before = 0, int After = 0, int Lost = 0, int Returned = 0, int Levy = 0, int Stored = 0,
    int Invited = -1, int Household = -1)
{
    public bool Ended => Stage is HearthStage.Lit or HearthStage.Broken;
}

public sealed record HearthCommand : SimCommand
{
    public required HearthJourney Journey { get; init; }
    public required HearthChoice Choice { get; init; }
}

public sealed partial class CampaignWorld
{
    private sealed record Neighbour(int Id, string Given, string Family, Sex Sex, int Born, int Brawn,
        int Craft, int Wits, bool Gifted, int Practice);
    private sealed record Fireside(HearthJourney Trip, Neighbour? Away = null);
    private readonly List<Fireside> _firesides = new();
    public const int SupperHours = 2;

    // An old save with the companion already hired needs no migration or synthetic history.
    public HearthJourney? HearthFor(int hero)
    {
        var flight = LastPassCommand(hero);
        for (int i = _firesides.Count - 1; i >= 0; i--)
        {
            var trip = _firesides[i].Trip;
            if (trip.Hero != hero)
                continue;
            if (!trip.Ended || flight is not { Exile: >= 0 } other || other.Battle <= trip.Battle)
                return trip;
            break;
        }
        if (flight is not { Exile: >= 0 } p || ManorAt(p.Region) is not { } estate
            || ArmyById(p.Loser) is not { State: ArmyState.Idle } army || army.Node != p.Shelter
            || army.Faction < 0 || army.Raiding || army.Pursuing >= 0 || _regions[p.Shelter].Owner != army.Faction)
            return null;
        var offer = new HearthJourney(p.Battle, hero, p.Exile, army.Id, p.Region, p.Shelter,
            HearthStage.Offered, p.Started, p.Started, Before: estate.People.Count);
        return TravelsTogether(offer, army) ? offer : null;
    }

    public string? HearthNeighbour(HearthJourney trip, bool family)
    {
        foreach (var story in _firesides)
            if (story.Trip == trip && story.Away is { } person)
                return family ? person.Family : person.Given;
        return null;
    }

    private bool TravelsTogether(HearthJourney h, Army? army) =>
        army is { IsAlive: true, Militia: false, AtSea: false, Delegated: false, Faction: >= 0 }
        && army.General == h.Hero && IsHero(h.Hero) && !IsDazed(army)
        && CharacterById(h.Hero) is { IsAlive: true, HeldBy: < 0 } hero && hero.Army == h.Army
        && hero.Faction == army.Faction && !IsJailed(hero)
        && CharacterById(h.Guest) is { IsAlive: true, Post: CharacterPost.Companion, HeldBy: < 0, TravelTo: < 0 } guest
        && guest.Follows == hero.Id && !IsJailed(guest);

    private bool AtHearth(HearthJourney h, Army? army) =>
        TravelsTogether(h, army) && army!.State == ArmyState.Idle && army.Node == h.Home
        && !army.Raiding && army.Pursuing < 0 && army.Path.Count == 0;

    public bool MayVisitHearth(HearthJourney h, HearthChoice choice)
    {
        if (HearthFor(h.Hero) != h || ArmyById(h.Army) is not { } army
            || !TravelsTogether(h, army) || IsBusy(CharacterById(h.Hero)!) || ManorAt(h.Home) is null)
            return false;
        if (choice == HearthChoice.Depart)
            return h.Stage == HearthStage.Offered && army.Node == h.From && CanResumeMarch(army, [h.Home]);
        if (!AtHearth(h, army))
            return false;
        var region = _regions[h.Home];
        return choice switch
        {
            HearthChoice.Guard => h.Stage == HearthStage.Gate && region.CapturingFaction == army.Faction
                && region.Owner != army.Faction && army.Food >= Fix64.One && army.Strength >= MinCaptureStrength,
            HearthChoice.Levy => h.Stage == HearthStage.Gate && region.Owner != army.Faction,
            HearthChoice.Cook => h.Stage == HearthStage.Home && region.Owner == army.Faction && army.Food >= Fix64.One,
            _ => false,
        };
    }

    private void VisitHearth(HearthCommand c)
    {
        var h = c.Journey;
        if (HeroOf(c.PlayerId) != h.Hero || !MayVisitHearth(h, c.Choice))
            return;
        Army army = ArmyById(h.Army)!;
        if (c.Choice == HearthChoice.Depart)
        {
            // Reuse the ordinary order, terrain, marching, supply and encounter rules.
            Apply(new ArmyMoveCommand { Tick = Tick, PlayerId = c.PlayerId, Sequence = c.Sequence,
                ArmyId = army.Id, Target = RegionData(h.Home).Id, FixedPath = [h.Home] });
            if (army.State == ArmyState.Marching)
                _firesides.Add(new Fireside(h with { Stage = HearthStage.Road, Changed = Tick }));
            return;
        }
        int i = _firesides.FindIndex(story => story.Trip == h);
        if (i < 0)
            return;
        var next = c.Choice switch
        {
            HearthChoice.Guard => h with { Stage = HearthStage.Guarding, Food = h.Food + 1 },
            HearthChoice.Cook => h with { Stage = HearthStage.Supper, Food = h.Food + 1, Until = Tick + SupperHours * TicksPerHour },
            _ => h with { Stage = HearthStage.Levy },
        };
        if (next.Food != h.Food)
            army.Food -= Fix64.One;
        _firesides[i] = _firesides[i] with { Trip = next with { Changed = Tick } };
    }

    public int HearthAtRisk(int region) => ManorAt(region) is { } manor ? (manor.People.Count - SoldiersOf(manor)) / 4 : 0;

    // Checked at the transfer itself. A promise by a column which left or switched sides
    // cannot spare a town taken later by another force.
    private bool UnderHearthGuard(int region, int captor)
    {
        foreach (var story in _firesides)
        {
            var h = story.Trip;
            if (h.Stage == HearthStage.Guarding && h.Home == region
                && ArmyById(h.Army) is { } army && army.Faction == captor && AtHearth(h, army)
                && army.Strength >= MinCaptureStrength)
                return true;
        }
        return false;
    }

    // Called while the old owner still holds the town. Only the actual recapture can
    // supply an evicted family. There is no way to invent families from old snapshots.
    private void RecordHearthCapture(int region, int captor)
    {
        if (_firesides.Count == 0 || ManorAt(region) is not { } manor)
            return;
        bool safe = UnderHearthGuard(region, captor);
        int civilians = manor.People.Count - SoldiersOf(manor);
        int lost = safe ? 0 : HearthAtRisk(region);
        int silver = CityAt(region) is { } market ? (int)Math.Min(int.MaxValue / 4,
            Math.Max(0L, market.Coffer) * SackCofferPercent / 100 / 100) : 0;
        for (int i = 0; i < _firesides.Count; ++i)
        {
            var h = _firesides[i].Trip;
            if (h.Home != region || h.Stage is not (HearthStage.Gate or HearthStage.Guarding or HearthStage.Levy)
                || ArmyById(h.Army) is not { } army || army.Faction != captor || !AtHearth(h, army))
                continue;
            Neighbour? away = null;
            if (lost != 0 && manor.People.LastOrDefault(c => c.Job != CommonerJob.Soldier) is { } c)
                away = new Neighbour(c.Id, c.GivenName, c.FamilyName, c.Sex, c.BirthDay,
                    c.Brawn, c.Craft, c.Wits, c.Gifted, c.Practice);
            _firesides[i] = new Fireside(h with { Stage = HearthStage.Home, Changed = Tick + 1, Before = civilians,
                After = civilians - lost, Lost = lost, Levy = silver, Protected = safe, Invited = away?.Id ?? -1 }, away);
        }
    }

    private bool SparedThisCapture(int region)
    {
        foreach (var story in _firesides)
            if (story.Trip is { Protected: true, Stage: HearthStage.Home } h
                && h.Home == region && h.Changed == Tick + 1)
                return true;
        return false;
    }

    private void StepHearthJourneys()
    {
        for (int i = _firesides.Count - 1; i >= 0; --i)
        {
            var story = _firesides[i];
            var h = story.Trip;
            if (h.Ended)
                continue;
            var army = ArmyById(h.Army);
            var manor = ManorAt(h.Home);
            bool together = TravelsTogether(h, army) && manor is not null;
            // The army's reported location changes halfway across an edge. Its node
            // alone confirms arrival. A battle at the gate can delay that arrival.
            if (together && h.Stage == HearthStage.Road && army!.Node < 0 && army.EdgeFrom == h.From
                && army.EdgeTo == h.Home && army.State is ArmyState.Marching or ArmyState.InBattle)
                continue;
            if (together && army!.State == ArmyState.InBattle && army.Node == h.Home
                && h.Stage is HearthStage.Road or HearthStage.Gate or HearthStage.Guarding or HearthStage.Levy)
                continue;
            bool ours = army is not null && _regions[h.Home].Owner == army.Faction;
            if (!together || !AtHearth(h, army) || (h.Stage is HearthStage.Home or HearthStage.Supper && !ours))
            {
                _firesides[i] = story with { Trip = h with { Stage = HearthStage.Broken, Changed = Tick + 1, Until = 0 } };
                continue;
            }
            if (h.Stage == HearthStage.Road || (ours && h.Stage is HearthStage.Gate or HearthStage.Guarding or HearthStage.Levy))
            {
                int families = manor!.People.Count - SoldiersOf(manor);
                _firesides[i] = story with { Trip = h with { Stage = ours ? HearthStage.Home : HearthStage.Gate,
                    Changed = Tick + 1, Before = families, After = families } };
            }
            else if (h.Stage == HearthStage.Supper && Tick + 1 >= h.Until)
                _firesides[i] = FinishHearthSupper(story, manor!, army!);
        }
    }

    private Fireside FinishHearthSupper(Fireside story, Manor manor, Army army)
    {
        var h = story.Trip;
        // The field kitchen leaves rice cakes in the actual granary. A manor household
        // represents five people. Its next daily meal consumes the normal inventory.
        int cakes = WareIndexOf(ContentId.Parse("core:ware/bread"));
        int space = Math.Max(0, StoreCapOf(manor, WareStore.Food) - StoredIn(manor, WareStore.Food));
        int gift = cakes < 0 ? 0 : Math.Min(space, Math.Min(army.Strength / 5, Math.Max(1, FoodNeedOf(manor))));
        if (gift > 0)
            manor.Stores[cakes] += gift;
        int returned = -1;
        if (story.Away is { } guest && manor.CommonerById(guest.Id) is null
            && !_firesides.Exists(other => other.Trip.Home == h.Home && other.Trip.Invited == guest.Id && other.Trip.Returned > 0)
            && manor.People.Count < Math.Min(HousingOf(manor), MaxManorPeople)
            && manor.Ration != Ration.None && FoodStoredOf(manor) >= FoodNeedOf(manor) + 1)
        {
            // A manor id is never reused. Keep the person's biographical details and skills.
            var arrival = new Commoner(manor.NextCommoner++, guest.Given, guest.Family, guest.Sex, guest.Born)
            {
                Brawn = guest.Brawn, Craft = guest.Craft, Wits = guest.Wits, Gifted = guest.Gifted,
                Practice = guest.Practice, ArrivedDay = Day,
            };
            manor.People.Add(arrival);
            Rehouse(manor);
            returned = arrival.Id;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommonerArrived, manor.Region, -1, -1,
                army.Faction, manor.Lord, Value: manor.Id, Amount: arrival.Id));
        }
        return story with { Trip = h with { Stage = HearthStage.Lit, Until = 0, Changed = Tick + 1,
            Returned = returned < 0 ? 0 : 1, Household = returned, Stored = gift } };
    }
}
