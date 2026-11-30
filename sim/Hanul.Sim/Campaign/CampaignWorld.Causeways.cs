using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Tide causeways: land links that lie under the sea except in the great ebb at the start of their season, when armies,
/// bands and heroes may walk across. An army still on the stones when the sea comes back loses men to the flood but
/// struggles on to the far shore. Everything here follows from the day, so it adds nothing to the hash or the save.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days at the start of its season a tide causeway lies dry.</summary>
    public const int EbbDays = 6;

    /// <summary>Men in a hundred the returning flood sweeps from an army caught on a causeway.</summary>
    public const int EbbFloodLoss = 15;

    private bool _anyTide;

    /// <summary>Whether the map has any tide causeway.</summary>
    public bool HasTides => _anyTide;

    /// <summary>The season whose ebb bares the link from <paramref name="from"/> to <paramref name="to"/>, or null for an ordinary link.</summary>
    public string? TideOf(int from, int to)
    {
        int[] links = _links[from];
        for (int k = 0; k < links.Length; k++)
        {
            if (links[k] == to)
            {
                return _tides[from][k];
            }
        }

        return null;
    }

    /// <summary>Whether the link can be crossed today: always for an ordinary link, only in its ebb for a tide causeway.</summary>
    public bool TideOpen(int from, int to)
    {
        if (!_anyTide)
        {
            return true;
        }

        string? tide = TideOf(from, to);
        return tide is null || EbbOn(tide);
    }

    /// <summary>Whether the great ebb of the season <paramref name="season"/> is running today.</summary>
    public bool EbbOn(string season) => EbbOnDay(season, Day);

    /// <summary>Whether the great ebb of the season <paramref name="season"/> runs on day <paramref name="day"/>.</summary>
    public bool EbbOnDay(string season, int day)
    {
        (Season? on, int dayOfSeason) = SeasonOf(day);
        return on is not null && on.Id == season && dayOfSeason < EbbDays;
    }

    /// <summary>Days until the causeway from <paramref name="from"/> to <paramref name="to"/> is next dry (0 while it is), or -1 for an ordinary link.</summary>
    public int DaysToEbb(int from, int to)
    {
        string? tide = TideOf(from, to);
        if (tide is null)
        {
            return -1;
        }

        for (int d = 0; d < 400; d++)
        {
            if (EbbOnDay(tide, Day + d))
            {
                return d;
            }
        }

        return -1;
    }

    /// <summary>Announces the ebb and the flood on the causeways and lets the flood take its toll of those still on them.</summary>
    private void TidesDaily()
    {
        if (!_anyTide)
        {
            return;
        }

        // Daily upkeep runs on the last tick of the day, so the tide it announces is tomorrow's.
        for (int from = 0; from < _links.Length; from++)
        {
            int[] links = _links[from];
            for (int k = 0; k < links.Length; k++)
            {
                string? tide = _tides[from][k];
                int to = links[k];
                if (tide is null || to < from)
                {
                    continue;
                }

                bool dryNow = EbbOn(tide);
                bool dryNext = EbbOnDay(tide, Day + 1);
                if (!dryNow && dryNext)
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.EbbBegan, from, -1, -1, -1, Value: to, Amount: EbbDays));
                }
                else if (dryNow && !dryNext)
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.EbbEnded, from, -1, -1, -1, Value: to));
                    Flood(from, to);
                }
            }
        }
    }

    private void Flood(int a, int b)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Node >= 0 || army.State == ArmyState.InBattle)
            {
                continue;
            }

            if ((army.EdgeFrom == a && army.EdgeTo == b) || (army.EdgeFrom == b && army.EdgeTo == a))
            {
                int lost = Sink(army, EbbFloodLoss);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.EbbCaught, army.EdgeFrom, army.Id, -1, army.Faction, Value: army.EdgeTo, Amount: lost));
            }
        }
    }
}
