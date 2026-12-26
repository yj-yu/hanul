using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A salter's offer, then the portion still hanging. Owner is the town's faction when paid.</summary>
public readonly record struct FishRack(int Hero, int Region, int Owner, int Day, int Units)
{
    public int ReadyTick => (Day + 1) * CampaignWorld.TicksPerDay + CampaignWorld.FishRackHour * CampaignWorld.TicksPerHour;
}

public sealed record DryFishCommand : SimCommand
{
    public required FishRack Offer { get; init; }
}

public sealed record CollectFishCommand : SimCommand
{
    public required FishRack Rack { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int FishRackFee = 1;
    public const int FishRackCapacity = MaxRations;
    public const int FishRackHour = 6;
    private const int LastFishRackDay = (int.MaxValue - FishRackHour * TicksPerHour) / TicksPerDay - 1;
    private static readonly ContentId SaltCommodity = ContentId.Parse("core:commodity/salt");
    private readonly SortedDictionary<int, FishRack> _fishRacks = new();

    /// <summary>The traveller's one outstanding batch, visible even while away.</summary>
    public FishRack? FishRackOf(int hero) => _fishRacks.TryGetValue(hero, out var rack) ? rack : null;

    private bool AtSalter(Character hero, int region)
    {
        if (!IsHero(hero.Id) || DailyOf(hero.Id) == null || hero.Follows >= 0 || hero.Region != region
            || DailyObstacle(hero) != null || CityAt(region) is not { Peril: < 2 }) return false;
        int owner = _regions[region].Owner;
        int service = ServiceOf(hero);
        return owner >= 0 && (service < 0 || !AtWar(service, owner));
    }

    public FishRack? FishRackFor(Character hero)
    {
        if (Day > LastFishRackDay || _fishRacks.ContainsKey(hero.Id) || hero.Silver < FishRackFee
            || WayfarerOf(hero.Id) is not { } bag || !AtSalter(hero, hero.Region)) return null;
        int fish = CommodityIndexOf(FishCommodity);
        int salt = CommodityIndexOf(SaltCommodity);
        if (fish < 0 || bag.Satchel[fish] <= 0 || salt < 0 || CityAt(hero.Region)!.Stock[salt] < 1000) return null;
        return new(hero.Id, hero.Region, _regions[hero.Region].Owner, Day, Math.Min(bag.Satchel[fish], FishRackCapacity));
    }

    private bool DryFish(DryFishCommand command)
    {
        FishRack rack = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || FishRackFor(hero) != rack) return false;

        City city = CityAt(rack.Region)!;
        WayfarerOf(hero.Id)!.Satchel[CommodityIndexOf(FishCommodity)] -= rack.Units;
        hero.Silver -= FishRackFee;
        city.Coffer += FishRackFee * 100L;
        city.Stock[CommodityIndexOf(SaltCommodity)] -= 1000L;
        _cityDirty = true;
        _fishRacks.Add(hero.Id, rack);
        return true;
    }

    /// <summary>Meals that fit in the pack now. The rest keep at the salter's until a later visit.</summary>
    public int FishRackPickup(Character hero)
    {
        if (FishRackOf(hero.Id) is not { } rack || Tick < rack.ReadyTick || !AtSalter(hero, rack.Region)) return 0;
        return Math.Clamp(MaxRations - DailyOf(hero.Id)!.Rations, 0, rack.Units);
    }

    private bool CollectFish(CollectFishCommand command)
    {
        FishRack rack = command.Rack;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || FishRackOf(hero.Id) != rack) return false;
        int meals = FishRackPickup(hero);
        if (meals == 0) return false;
        DailyOf(hero.Id)!.Rations += meals;
        if (meals == rack.Units) _fishRacks.Remove(hero.Id);
        else _fishRacks[hero.Id] = rack with { Units = rack.Units - meals };
        return true;
    }

    // Optional v37 tail. An empty rack leaves both bytes and hash untouched.
    private const uint FishRackTag = 0x31485346; // FSH1
    private SimWriter? FishRackBlock()
    {
        if (_fishRacks.Count == 0) return null;
        var w = new SimWriter();
        foreach (var rack in _fishRacks.Values)
        {
            w.WriteInt32(rack.Hero);
            w.WriteInt32(rack.Region);
            w.WriteInt32(rack.Owner);
            w.WriteInt32(rack.Day);
            w.WriteInt32(rack.Units);
        }
        return w;
    }

    private void LoadFishRacks(SimReader reader)
    {
        _fishRacks.Clear();
        if (!reader.TryReadTag(FishRackTag)) return;
        byte[] bytes = reader.ReadBytes();
        if (bytes.Length == 0 || bytes.Length % 20 != 0 || bytes.Length / 20 > _people.Count)
            throw new InvalidDataException("Invalid fish rack count.");
        var r = new SimReader(bytes);
        int previous = -1;
        while (!r.EndOfData)
        {
            var rack = new FishRack(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            // A former hero can have retired or died, and the town can have changed hands.
            if (rack.Hero <= previous || CharacterById(rack.Hero) == null || CityAt(rack.Region) == null
                || (uint)rack.Owner >= (uint)_factions.Length || rack.Day is < 0 or > LastFishRackDay || rack.Day > Day
                || rack.Units is < 1 or > FishRackCapacity)
                throw new InvalidDataException("Invalid fish rack.");
            _fishRacks.Add(rack.Hero, rack);
            previous = rack.Hero;
        }
    }
}
