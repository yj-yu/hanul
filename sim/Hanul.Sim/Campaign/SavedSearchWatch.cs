using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>The neighbour actually seen searching. This never grants goods, moves a character
/// in the simulation or overrides a later assignment. X16 and Y16 are town pixels, 16 per tile.</summary>
public sealed record SavedSearchWatch(int Hero, int Town, int Day, int Way, int Resident, int Left, int Due,
    int X16 = -1, int Y16 = -1, int ToX = -1, int ToY = -1, bool Finished = false)
{
    public bool Fits(CampaignWorld world, int hero)
    {
        if (hero != Hero || Resident == Hero || !world.IsHero(hero)
            || world.CharacterById(hero) is not { IsAlive: true } rider
            || (uint)Town >= world.Regions.Count || !world.HasTown(Town)
            || Day < 0 || world.Day - Day is < 0 or > 1
            || world.RallyAt(Town) is not { Won: false } report || (!report.Local && report.Offer.Hero != Hero)
            || report.Offer.Day != Day || report.Offer.Way != Way || (uint)Way >= world.Ways.Count
            || world.Ways[Way].Remains >= CampaignWorld.SpentStock
            || Left < 0 || Left > world.Tick || Left / CampaignWorld.TicksPerDay < Day
            || Due < Left || Due - Left > 2 * CampaignWorld.TicksPerDay) return false;

        if (!SearchNeighbour.TryRead(Resident, out _)
            && (world.CharacterById(Resident) is not { IsAlive: true, TravelTo: < 0, Army: < 0, Follows: < 0 } person
                || person.Region != Town || person.HeldBy >= 0 || world.IsJailed(person))) return false;

        bool onRoad = rider.TravelTo >= 0;
        if (onRoad ? world.WayOfTraveller(rider) != Way : world.LocationOf(rider) != Town) return false;
        if (X16 == -1 && Y16 == -1 && ToX == -1 && ToY == -1) return !Finished || !onRoad && world.Tick >= Due;
        if (Finished || onRoad || world.Tick < Due || X16 < 0 || Y16 < 0) return false;
        var plan = world.TownPlanOf(Town);
        return plan.InBounds(X16 / 16, Y16 / 16) && plan.InBounds(ToX, ToY);
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Hero);
        writer.WriteInt32(Town);
        writer.WriteInt32(Day);
        writer.WriteInt32(Way);
        writer.WriteInt32(Resident);
        writer.WriteInt32(Left);
        writer.WriteInt32(Due);
        writer.WriteInt32(X16);
        writer.WriteInt32(Y16);
        writer.WriteInt32(ToX);
        writer.WriteInt32(ToY);
        writer.WriteBool(Finished);
    }

    internal static SavedSearchWatch Read(SimReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBool());
}
