namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // Civilian post travels over land. A war elsewhere does not close the local road.
    internal bool LetterStopOpen(int region) =>
        region >= 0 && region < RegionCount && !_sea[region] && _regions[region].CapturingFaction < 0
        && CityAt(region) is not { Peril: >= 2 } && !WarIn(region);

    // Check again on arrival. A seasonal window only needs to cover the actual ride,
    // not a hypothetical second crossing starting at the moment of arrival.
    internal bool LetterRoadOpen(int from, int to) =>
        LetterStopOpen(from) && (from == to || (LetterStopOpen(to) && Adjacent(from, to) && RefugePassageOpen(from, to)));

    // Return one leg, so the next relay can react to a siege, a new camp or a change of ruler.
    // The address is a place. The addressee's whereabouts and allegiance are not routing inputs.
    internal (int Next, int Duration) LetterHop(int from, int to, int? departure = null)
    {
        // StepLetters hands over at the end of the tick. Forecast the next leg from
        // that instant, especially on the last tick of a seasonal opening.
        int start = departure ?? Tick;
        if (start < Tick || !LetterStopOpen(from) || !LetterStopOpen(to))
            return (-1, 0);
        if (from == to)
            return (from, 0);

        var arrival = new int[RegionCount];
        Array.Fill(arrival, int.MaxValue);
        arrival[from] = start;
        // Resolve equal arrival times by region id, independent of heap insertion order.
        var queue = new PriorityQueue<int, (int Tick, int Region)>();
        queue.Enqueue(from, (start, from));
        var first = new int[RegionCount];
        while (queue.TryDequeue(out int here, out var time))
        {
            if (time.Tick != arrival[here])
                continue;
            if (here == to)
                return (first[to], arrival[first[to]] - start);

            foreach (int next in TravelLinksOf(here))
            {
                if (arrival[next] <= time.Tick || !LetterStopOpen(next) || !RefugePassageOpen(here, next))
                    continue;
                int duration = TravelTicksAt(here, next, time.Tick);
                long end = (long)time.Tick + duration;
                if (end >= arrival[next] || !CanCompleteSeasonalCrossing(here, next, time.Tick, duration))
                    continue;
                arrival[next] = (int)end;
                first[next] = here == from ? next : first[here];
                queue.Enqueue(next, ((int)end, next));
            }
        }
        return (-1, 0);
    }
}
