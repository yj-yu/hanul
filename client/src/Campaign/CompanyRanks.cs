using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal static class CompanyRanks
{
    // Each place holds a squad index or -1. Positions depend on the full
    // roster, so taking on recruits only fills gaps in their own ranks.
    internal static int Fill(Army army, Span<int> slots)
    {
        slots.Fill(-1);
        if (!army.IsAlive || slots.IsEmpty) return 0;
        int full = army.FullStrength;
        if (full <= 0) return 0;

        int capacity = Math.Min(full, slots.Length);
        int blocks = 0;
        foreach (ArmySquad squad in army.Squads)
            if (squad.Full > 0) blocks++;

        // Where possible, reserve one position for every squad. Apportion
        // the rest over the remaining establishment, excluding those men.
        int guarantee = blocks <= capacity ? 1 : 0;
        int shared = capacity - guarantee * blocks;
        int pool = full - guarantee * blocks;
        int start = 0, total = 0, reserved = 0, shown = 0;
        int largest = -1, first = 0;
        for (int i = 0; i < army.Squads.Count; i++)
        {
            ArmySquad squad = army.Squads[i];
            if (squad.Full <= 0) continue;
            total += squad.Full - guarantee;
            reserved += guarantee;
            int end = reserved + (pool == 0 ? 0 : (int)(((long)total * shared + pool / 2) / pool));
            if (squad.Count > 0)
            {
                if (largest < 0 || squad.Count > army.Squads[largest].Count)
                    (largest, first) = (i, start);
                int places = end - start;
                int present = Math.Min(squad.Count, squad.Full);
                int here = (int)(((long)present * places + squad.Full / 2) / squad.Full);
                // In a narrow lane several squads may have just one place
                // each. Stagger their thresholds so a half-strength column
                // does not look full or disappear all at once.
                if (places == 1 && blocks >= capacity)
                    here = 2L * present * capacity >= (2L * start + 1) * squad.Full ? 1 : 0;
                slots.Slice(start, here).Fill(i);
                shown += here;
            }
            start = end;
        }

        // Even a single returning survivor must be able to carry the banner.
        if (shown > 0 || largest < 0) return shown;
        slots[Math.Min(first, capacity - 1)] = largest;
        return 1;
    }
}
