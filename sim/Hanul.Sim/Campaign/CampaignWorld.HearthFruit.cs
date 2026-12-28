using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum FruitStage { Road, Delivered, Lost }

public readonly record struct FruitOffer(int Battle, int Hero, int Guest, int Army, int Carer, int Home,
    int To, int Tick, int Amount, int Fee, int Price);

public sealed record CarryHearthFruitCommand : SimCommand
{
    public required FruitOffer Offer { get; init; }
}

public readonly record struct FruitJourney(int Battle, int Hero, int Guest, int Army, int Carer, int Home, int To,
    int Tick, int Amount, int Fee, int Price, bool Alone, FruitStage Stage, int Departed, int Faction);

public sealed partial class CampaignWorld
{
    private const uint FruitTag = 0x31545246; // FRT1
    private static readonly ContentId OrchardFruit = ContentId.Parse("core:ware/fruit");
    private readonly List<FruitJourney> _fruitRuns = new();
    public const int FruitOfferHours = 6;

    public FruitJourney? FruitFor(int hero)
    {
        for (int i = _fruitRuns.Count - 1; i >= 0; i--)
            if (_fruitRuns[i].Hero == hero)
                return _fruitRuns[i];
        return null;
    }

    private bool CarerHere(int id, int town) =>
        CharacterById(id) is { IsAlive: true, HeldBy: < 0, Follows: < 0, TravelTo: < 0, Army: < 0 } person
        && person.Region == town && person.Post != CharacterPost.Prisoner && !IsJailed(person);

    // The watch itself has expired. Use both sides of the same memory, not today's governor.
    private int RememberedCarer(HearthJourney h)
    {
        if (SoulOf(h.Hero) is not { } soul)
            return -1;
        for (int i = soul.Memories.Count - 1; i >= 0; --i)
        {
            var note = soul.Memories[i];
            if (note.Kind == MemoryKind.KitchenWatchReceived && note.Value == h.From
                && note.Other != h.Guest && CarerHere(note.Other, h.From)
                && SoulOf(note.Other)?.Memories.Contains(new Memory(note.Day, MemoryKind.KitchenWatchKept,
                    h.Hero, note.Region, note.Value)) == true)
                return note.Other;
        }
        return -1;
    }

    public FruitOffer? FruitOfferFor(int hero) =>
        WageFor(hero) is { Reason: HearthReason.Neighbours } wage ? QuoteFruit(wage, false) : null;

    private FruitOffer? QuoteFruit(HearthWage w, bool alone)
    {
        if (Tick - w.Tick >= FruitOfferHours * TicksPerHour || _fruitRuns.Exists(f => f.Battle == w.Battle)
            || HearthFor(w.Hero) is not { Stage: HearthStage.Lit } h || w.Battle != h.Battle
            || CharacterById(h.Guest) is not { IsAlive: true, Post: CharacterPost.Drifter, Follows: < 0,
                HeldBy: < 0, TravelTo: < 0, Army: < 0 } guest || guest.Region != h.Home || IsJailed(guest)
            || IsBusy(guest) || MissionOf(guest.Id) is not null || IsHero(guest.Id)
            || CharacterById(h.Hero) is not { IsAlive: true, Faction: >= 0 } hero
            || _regions[h.Home].Owner != hero.Faction || _regions[h.From].Owner != hero.Faction
            || _regions[h.Home].CapturingFaction >= 0 || _regions[h.From].CapturingFaction >= 0
            || CityAt(h.Home) is { Peril: >= 2 } || CityAt(h.From) is { Peril: >= 2 }
            || HearthResident(h) is not { Job: CommonerJob.Worker, Home: >= 0 } worker
            || ManorAt(h.Home) is not { Ration: not Ration.None } manor
            || manor.BuildingById(worker.Work) is not { Standing: true } site
            || _estateDefs[site.Estate].Recipe is not { } recipe || !recipe.Outputs.Any(o => o.Ware == OrchardFruit))
            return null;
        if (alone)
        {
            if (!HasOwnWill(guest) || TravelObstacle(guest, h.From) is not null
                || !MarketHomeEdgeOpen(h.Home, h.From, Tick))
                return null;
        }
        else if (hero.Army < 0 || hero.HeldBy >= 0 || IsBusy(hero) || IsJailed(hero) || hero.TravelTo >= 0
            || ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle, Delegated: false, AtSea: false,
                Militia: false, Raiding: false, Pursuing: < 0 } army || army.Node != h.Home || army.General != w.Hero
            || army.Faction != hero.Faction || army.Path.Count > 0 || !CanResumeMarch(army, [h.From]))
            return null;

        int fruit = WareIndexOf(OrchardFruit);
        int carer = RememberedCarer(h);
        if (fruit < 0 || carer < 0)
            return null;
        int daily = Math.Max(FoodNeedOf(manor), (manor.People.Count * (int)Ration.Normal + 3) / 4);
        int fee = alone ? 0 : w.Due;
        int price = SellPrice(manor, fruit);
        // Keep three full days at home and enough for the buyer's own next meal.
        int amount = Math.Min(Math.Min(3, manor.Stores[fruit]), Math.Min(FoodStoredOf(manor) - 3 * daily,
            (guest.Silver - fee - MealPrice) / price));
        if (amount <= 0 || PurseOf(manor) > int.MaxValue - amount * price)
            return null;
        return new FruitOffer(w.Battle, w.Hero, w.Guest, alone ? h.Army : hero.Army, carer, h.Home, h.From, Tick, amount, fee, amount * price);
    }

    private void CarryHearthFruit(CarryHearthFruitCommand command)
    {
        var o = command.Offer;
        if (HeroOf(command.PlayerId) != o.Hero || FruitOfferFor(o.Hero) != o)
            return;
        Apply(new ArmyMoveCommand { Tick = Tick, PlayerId = command.PlayerId, Sequence = command.Sequence,
            ArmyId = o.Army, Target = RegionData(o.To).Id, FixedPath = [o.To] });
        if (ArmyById(o.Army) is { State: ArmyState.Marching })
            PackFruit(o, false);
    }

    private void PackFruit(FruitOffer o, bool alone)
    {
        var guest = CharacterById(o.Guest)!;
        if (alone)
            StartMarketJourney(guest, o.To);
        // Private sale. Market trade would also create this fruit on the town's stalls.
        var manor = ManorAt(o.Home)!;
        manor.Stores[WareIndexOf(OrchardFruit)] -= o.Amount;
        Pay(manor, o.Price);
        guest.Silver -= o.Price + o.Fee;
        _fruitRuns.Add(new FruitJourney(o.Battle, o.Hero, o.Guest, o.Army, o.Carer, o.Home, o.To,
            Tick + 1, o.Amount, o.Fee, o.Price, alone, FruitStage.Road, Tick + 1, _regions[o.Home].Owner));
    }

    private void StepHearthFruit()
    {
        if (_hearthWages.Count == 0)
            return;
        // Every offer follows midnight payroll. A private journey needs no player command or open UI.
        if ((Tick + 1) % TicksPerDay == FruitOfferHours * TicksPerHour)
            foreach (var wage in _hearthWages.Values)
                if (wage.Reason == HearthReason.Neighbours && Tick + 1 - wage.Tick == FruitOfferHours * TicksPerHour
                    && QuoteFruit(wage, true) is { } offer)
                    PackFruit(offer, true);

        for (int i = 0; i < _fruitRuns.Count; ++i)
        {
            var f = _fruitRuns[i];
            if (f.Stage != FruitStage.Road)
                continue;
            bool valid = Tick + 1 - f.Departed < 2 * TicksPerDay && _regions[f.To].Owner == f.Faction
                && CarerHere(f.Carer, f.To);
            bool arrived = false;
            var guest = CharacterById(f.Guest)!;
            var hero = CharacterById(f.Hero)!;
            if (f.Alone)
            {
                valid &= (WayBetween(f.Home, f.To) is not (>= 0 and var way) || _ways[way].Camp == 0)
                    && guest.IsAlive && guest.HeldBy < 0 && guest.Follows < 0 && guest.Army < 0
                    && (guest.TravelTo == f.To || (guest.TravelTo < 0 && guest.Region == f.To));
                arrived = guest.TravelTo < 0 && guest.Region == f.To;
            }
            else if (ArmyById(f.Army) is { IsAlive: true } army)
            {
                valid &= hero.IsAlive && hero.HeldBy < 0 && hero.Army == army.Id && army.General == hero.Id
                    && army.Faction == f.Faction && hero.Faction == f.Faction && !army.Raiding
                    && (army.Node == f.To || (army.Node < 0 && army.EdgeFrom == f.Home && army.EdgeTo == f.To
                        && army.State is ArmyState.Marching or ArmyState.InBattle));
                arrived = army.Node == f.To && army.State == ArmyState.Idle && army.Path.Count == 0;
            }
            else
                valid = false;
            if (valid && !arrived)
                continue;

            // The freight fee is in escrow. Failed deliveries spoil, and the carrier never gets paid.
            bool success = valid && arrived && hero.Silver <= int.MaxValue - f.Fee;
            if (success)
            {
                hero.Silver += f.Fee;
                var carer = CharacterById(f.Carer)!;
                carer.ChangeRelation(f.Guest, f.Amount);
                guest.ChangeRelation(f.Carer, f.Amount);
                AddStress(carer, -f.Amount);
            }
            else
                guest.Silver = (int)Math.Min(int.MaxValue, (long)guest.Silver + f.Fee);
            _fruitRuns[i] = f with { Stage = success ? FruitStage.Delivered : FruitStage.Lost, Tick = Tick + 1 };
        }
    }

    private SimWriter? FruitBlock()
    {
        if (_fruitRuns.Count == 0)
            return null;
        var data = new SimWriter();
        foreach (var f in _fruitRuns)
        {
            data.WriteInt32(f.Battle);
            data.WriteInt32(f.Carer);
            data.WriteInt32(f.Tick);
            data.WriteInt32(f.Amount);
            data.WriteInt32(f.Fee);
            data.WriteInt32(f.Price);
            data.WriteInt32(f.Alone ? 1 : 0);
            data.WriteInt32((int)f.Stage);
            data.WriteInt32(f.Departed);
            data.WriteInt32(f.Faction);
            data.WriteInt32(f.Army);
        }
        return data;
    }

    private void LoadFruit(SimReader reader)
    {
        _fruitRuns.Clear();
        if (!reader.TryReadTag(FruitTag))
            return;
        var data = new SimReader(reader.ReadBytes());
        if (data.EndOfData)
            throw new InvalidDataException("Empty fruit shipment.");
        var seen = new HashSet<int>();
        while (!data.EndOfData)
        {
            int battle = data.ReadInt32(), carer = data.ReadInt32(), tick = data.ReadInt32();
            int amount = data.ReadInt32(), fee = data.ReadInt32(), price = data.ReadInt32(), alone = data.ReadInt32();
            var stage = (FruitStage)data.ReadInt32();
            int departed = data.ReadInt32(), faction = data.ReadInt32(), army = data.ReadInt32();
            if (!seen.Add(battle) || !_hearthWages.TryGetValue(battle, out var wage) || wage.Reason != HearthReason.Neighbours
                || _firesides.Find(s => s.Trip.Battle == battle)?.Trip is not { } h
                || CharacterById(carer) is null || carer == h.Guest || carer == h.Hero || !Enum.IsDefined(stage)
                || (uint)faction >= _factions.Length || amount is < 1 or > 3 || price < amount
                || WareIndexOf(OrchardFruit) is not (>= 0 and var fruit) || price % amount != 0
                || price > amount * 2 * SellPrice(fruit) || alone is not (0 or 1)
                || ArmyById(army) is null || (alone == 1 && army != h.Army)
                || fee != (alone == 1 ? 0 : wage.Due) || tick > Tick || departed <= wage.Tick || tick < departed
                || departed - wage.Tick > FruitOfferHours * TicksPerHour
                || (alone == 1 && departed - wage.Tick != FruitOfferHours * TicksPerHour)
                || tick - departed > 2 * TicksPerDay
                || (stage == FruitStage.Road && (tick != departed || Tick - departed >= 2 * TicksPerDay))
                || (stage == FruitStage.Delivered && tick == departed))
                throw new InvalidDataException("Invalid fruit shipment.");
            _fruitRuns.Add(new FruitJourney(battle, h.Hero, h.Guest, army, carer, h.Home, h.From,
                tick, amount, fee, price, alone == 1, stage, departed, faction));
        }
    }
}
