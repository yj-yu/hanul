using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Only the played hero's successful WildGathered events reach the chronicle.
    // A completed job cannot identify a later halt on the same stretch of road.
    internal int? HaltedGather(int way)
    {
        if ((uint)way >= (uint)World.Ways.Count || Hero is not { IsAlive: true, TravelTo: >= 0 } hero
            || World.WayOfTraveller(hero) != way || World.IsAsleep(hero) || World.RoadHaltStamp(hero) is not { } stop
            || World.WayfarerOf(hero.Id) is not { Gathers: > 0 } bag
            || World.LifeOf(hero.Id)?.BusyUntil is not int until || until <= World.Tick)
            return null;

        var wild = World.WildOf(World.Ways[way]);
        var from = World.RegionData(hero.Region).Names;
        var to = World.RegionData(hero.TravelTo).Names;
        int? match = null;
        for (int slot = wild.Remains == null ? 0 : -1; slot < wild.Gathers.Count; slot++)
        {
            WildGatherDef? gather = slot < 0 ? null : wild.Gathers[slot];
            int item = World.CommodityIndexOf(gather?.Commodity ?? wild.Remains!.Commodity);
            int start = until - (gather?.Hours ?? wild.Remains!.Hours) * CampaignWorld.TicksPerHour;
            if (item < 0 || bag.Satchel[item] <= 0 || start < stop.Departure + stop.Walked || start >= World.Tick)
                continue;

            // Saves keep the displayed text, including its original language and optional repeat count.
            var (season, day) = World.SeasonAt(start);
            int hour = start % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
            string koDay = season == null ? $"{start / CampaignWorld.TicksPerDay + 1}일" : $"{season.Names.Ko} {day + 1}일";
            string enDay = season == null ? $"Day {start / CampaignWorld.TicksPerDay + 1}" : $"{season.Names.En} day {day + 1}";
            string koWay = $"{from.Ko}→{to.Ko} {wild.Names.Ko}";
            string enWay = $"{from.En}→{to.En} {wild.Names.En}";
            string ko = gather == null ? $"{koWay}의 싸움터를 뒤져 쓸 만한 병장기를 챙겼다" : $"{koWay}에서 {gather.Names.Ko}";
            string en = gather == null ? $"Picked over the battlefield on the {enWay} for arms still worth carrying" : $"On the {enWay}: {gather.Names.En}";
            string savedKo = $"{koDay} {hour:00}시 {ko}";
            string savedEn = $"{enDay}, {hour:00}:00 {en}";
            if (!_chronicle.Entries.Any(entry => entry.Region == hero.Region && (entry.Tick < 0
                    ? Matches(entry.Text, savedKo) || Matches(entry.Text, savedEn)
                    : entry.Tick == start && (entry.Text == ko || entry.Text == en))))
                continue;

            if (match.HasValue) return null;
            match = slot;
        }
        return match;

        static bool Matches(string line, string expected) =>
            line == expected || line.StartsWith(expected + " ×", StringComparison.Ordinal);
    }
}
