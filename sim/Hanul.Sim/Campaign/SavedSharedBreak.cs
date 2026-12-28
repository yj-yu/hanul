using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A local worker who shared a midday break with the hero, remembered through the following day.</summary>
public sealed record SavedSharedBreak(int Hero, int Region, ulong Layout, int Tick, int Serial, int Look,
    BowlHome? Home, BowlHome Work, BowlHome Inn, string Trade)
{
    public const int Limit = 8;
    public int Contact { get; init; } = -1;
    public int MeetingTick { get; init; } = -1;

    public bool Fits(CampaignWorld world, int heroId)
    {
        if (Hero != heroId || !world.IsHero(Hero) || world.CharacterById(Hero) is not { IsAlive: true }
            || !world.HasTown(Region) || Tick < 0 || Tick > world.Tick
            || Tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour != 12
            || world.Day - Tick / CampaignWorld.TicksPerDay > 1
            || Serial is < 0 or > ushort.MaxValue || Look is < 0 or > ushort.MaxValue
            || Work == Inn || SavedShiftWalk.TradeCode(Trade) == null)
            return false;

        // The hero may have left town. Match the worker and actual doors against the layout on a return visit.
        TownPlan plan = world.TownPlanOf(Region);
        return plan.InBounds(Work.X, Work.Y) && plan.InBounds(Inn.X, Inn.Y)
            && (Home is not { } home || plan.InBounds(home.X, home.Y));
    }

    private SavedSharedBreak WithoutMeeting() =>
        Contact == -1 && MeetingTick == -1 ? this : this with { Contact = -1, MeetingTick = -1 };

    private bool InWindow(int person, int until) =>
        person >= 0 && person != Hero && Tick >= 0 && until > Tick
        && until / CampaignWorld.TicksPerDay <= Tick / CampaignWorld.TicksPerDay + 1;

    // A time already reached is still useful for finding the pair until midnight.
    // The street checks whether the named person can actually come and meet us.
    private bool HasMeetingToday(CampaignWorld world) =>
        InWindow(Contact, MeetingTick) && MeetingTick / CampaignWorld.TicksPerDay == world.Day
        && world.CharacterById(Contact) is { IsAlive: true } person
        && (MeetingTick <= world.Tick || world.RecentMarketDelivery(person, Region) is { Working: true } shift
            && shift.Until == MeetingTick);

    /// <summary>Keep the latest lunch per worker, oldest first. A confirmed meeting reserves one of the eight seats.</summary>
    public static IReadOnlyList<SavedSharedBreak> Normalize(CampaignWorld world, int heroId,
        IReadOnlyList<SavedSharedBreak>? entries)
    {
        if (entries is not { Count: > 0 }) return [];
        var latest = entries.Where(item => item != null && item.Fits(world, heroId))
            .OrderBy(item => item.Tick).Reverse()
            .DistinctBy(item => (item.Region, item.Layout, item.Serial));
        var result = new List<SavedSharedBreak>(Limit);
        bool booked = false;
        foreach (var item in latest)
        {
            if (!booked && item.HasMeetingToday(world))
            {
                booked = true;
                if (result.Count == Limit) result.RemoveAt(Limit - 1);
                result.Add(item);
            }
            else if (result.Count < Limit)
            {
                result.Add(item.WithoutMeeting());
            }
            if (booked && result.Count == Limit) break;
        }
        result.Reverse();
        return result.ToArray();
    }

    /// <summary>Adding the same encounter again must not move it ahead of another worker met at that tick.</summary>
    public static IReadOnlyList<SavedSharedBreak> Remember(CampaignWorld world, int heroId,
        IReadOnlyList<SavedSharedBreak> entries, SavedSharedBreak meeting)
    {
        var lunch = meeting.WithoutMeeting();
        foreach (var previous in entries)
        {
            if (previous == null) continue;
            var earlier = previous.WithoutMeeting();
            if (earlier == lunch) return Normalize(world, heroId, entries);
            // A second bowl with the same worker must not cancel a promise
            // they made this morning. Never transfer it to a replacement.
            if (previous.Tick < lunch.Tick && previous.MeetingTick > lunch.Tick
                && (earlier with { Tick = lunch.Tick }) == lunch)
                lunch = lunch with { Contact = previous.Contact, MeetingTick = previous.MeetingTick };
        }
        return Normalize(world, heroId, [.. entries, lunch]);
    }

    /// <summary>Replace the single accepted introduction. Passing (-1, -1) cancels only this lunch's meeting.</summary>
    public static IReadOnlyList<SavedSharedBreak> Arrange(IReadOnlyList<SavedSharedBreak> entries,
        SavedSharedBreak meal, int person, int until)
    {
        bool cancel = person == -1 && until == -1;
        if (!cancel && !meal.InWindow(person, until)) return entries;
        var lunch = meal.WithoutMeeting();
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].WithoutMeeting() != lunch) continue;
            var result = entries.ToArray();
            if (!cancel)
            {
                for (int j = 0; j < result.Length; j++) result[j] = result[j].WithoutMeeting();
            }
            result[i] = lunch with { Contact = person, MeetingTick = until };
            return result;
        }
        return entries;
    }

    internal void Write(SimWriter writer)
    {
        byte trade = SavedShiftWalk.TradeCode(Trade) ?? throw new InvalidDataException("Unknown shared break trade.");
        writer.WriteInt32(Hero);
        writer.WriteInt32(Region);
        writer.WriteUInt64(Layout);
        writer.WriteInt32(Tick);
        writer.WriteInt32(Serial);
        writer.WriteInt32(Look);
        writer.WriteBool(Home.HasValue);
        if (Home is { } home) WriteDoor(home);
        WriteDoor(Work);
        WriteDoor(Inn);
        writer.WriteInt32(Contact);
        writer.WriteInt32(MeetingTick);
        writer.WriteByte(trade);

        void WriteDoor(BowlHome door)
        {
            writer.WriteInt32(door.X);
            writer.WriteInt32(door.Y);
        }
    }

    internal static SavedSharedBreak? Read(SimReader reader)
    {
        int hero = reader.ReadInt32(), region = reader.ReadInt32();
        ulong layout = reader.ReadUInt64();
        int tick = reader.ReadInt32(), serial = reader.ReadInt32(), look = reader.ReadInt32();
        BowlHome? home = reader.ReadByte() switch
        {
            0 => null,
            1 => ReadDoor(),
            _ => throw new InvalidDataException("Invalid home flag for a shared break."),
        };
        BowlHome work = ReadDoor(), inn = ReadDoor();
        int contact = reader.ReadInt32(), meetingTick = reader.ReadInt32();
        return SavedShiftWalk.TradeAt(reader.ReadByte()) is { } trade
            ? new(hero, region, layout, tick, serial, look, home, work, inn, trade)
            {
                Contact = contact,
                MeetingTick = meetingTick,
            }
            : null;

        BowlHome ReadDoor() => new(reader.ReadInt32(), reader.ReadInt32());
    }
}
