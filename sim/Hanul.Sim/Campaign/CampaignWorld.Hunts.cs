using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 왕실 사냥: every <see cref="HuntInterval"/> days, on a day of its own, a court whose ruler sits in the seat with
/// silver to spare rides out after a quarry its culture hunts. The riders are the same company a feast would seat (the
/// grown courtiers in the seat and guests from courts at peace, a wandering hero too). Each rider's score is their valour
/// plus a fixed luck of who they are and the day; the best takes the quarry if their score reaches its difficulty and is
/// given the host's silver and renown (and the host's regard), while the worst rider of a dangerous hunt comes off with
/// a fright. Hunts keep no state and draw no dice.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between one court's hunts.</summary>
    public const int HuntInterval = 40;

    /// <summary>No court hunts before this day of the war.</summary>
    public const int FirstHuntDay = 16;

    /// <summary>What a hunt costs the court.</summary>
    public const int HuntCost = 25;

    /// <summary>Highest bonus the day's luck adds to a rider.</summary>
    public const int RideOutLuck = 40;

    private QuarryDef[]? _quarryDefs;

    /// <summary>The quarries of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<QuarryDef> QuarryDefs => _quarryDefs ??= Content.Quarries.ToArray();

    /// <summary>True when the day is one on which the court would hunt (if it can pay and its ruler is home).</summary>
    public bool IsHuntDay(int faction, int day) =>
        faction >= 0 && day >= FirstHuntDay && (day + (faction * 13)) % HuntInterval == 0;

    /// <summary>The next day from the given one on which the court would hunt.</summary>
    public int NextHuntDay(int faction, int fromDay)
    {
        int start = Math.Max(fromDay, FirstHuntDay);
        for (int day = start; day < start + HuntInterval; day++)
        {
            if (IsHuntDay(faction, day))
            {
                return day;
            }
        }

        return -1;
    }

    /// <summary>The quarry the court hunts on the day, or -1 when its culture hunts none.</summary>
    public int QuarryFor(int faction, int day)
    {
        if (!ValidFaction(faction))
        {
            return -1;
        }

        var hunted = new List<int>();
        for (int i = 0; i < QuarryDefs.Count; i++)
        {
            if (QuarryDefs[i].Cultures.Count == 0 || QuarryDefs[i].Cultures.Contains(_factions[faction].Culture))
            {
                hunted.Add(i);
            }
        }

        return hunted.Count == 0 ? -1 : hunted[((day / HuntInterval) + (faction * 3)) % hunted.Count];
    }

    /// <summary>A rider's score on the day: valour and a fixed luck of who they are and the day.</summary>
    public int HuntScore(Character rider, int day)
    {
        ArgumentNullException.ThrowIfNull(rider);
        return EffectiveAbility(rider, Ability.Valour) + ((((rider.Id * 11) + (day * 17)) % (RideOutLuck + 1)) + (RideOutLuck + 1)) % (RideOutLuck + 1);
    }

    private void HuntsDaily(int day)
    {
        if (QuarryDefs.Count == 0)
        {
            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            if (IsHuntDay(f, day))
            {
                RideOut(f, day);
            }
        }
    }

    /// <summary>The court rides out now if it can (the daily turn and tests use it).</summary>
    internal void RideOut(int f, int day)
    {
        int kind = QuarryFor(f, day);
        Character? host = RulerOf(f);
        int seat = CapitalOf(f);
        if (kind < 0 || host is null || !host.IsAlive || seat < 0 || LocationOf(host) != seat || _factions[f].Silver < HuntCost + FeastReserve)
        {
            return;
        }

        List<Character> riders = FeastGuests(f, day);
        if (riders.Count == 0)
        {
            return;
        }

        QuarryDef quarry = QuarryDefs[kind];
        _factions[f].Silver -= HuntCost;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoyalHuntHeld, seat, -1, -1, f, host.Id, Value: kind, Amount: riders.Count));

        Character? best = null;
        Character? worst = null;
        foreach (Character rider in riders)
        {
            int score = HuntScore(rider, day);
            if (best is null || score > HuntScore(best, day))
            {
                best = rider;
            }

            if (worst is null || score < HuntScore(worst, day))
            {
                worst = rider;
            }
        }

        if (best is not null && HuntScore(best, day) >= quarry.Difficulty)
        {
            int silver = Math.Min(quarry.Silver, Math.Max(0, _factions[f].Silver));
            _factions[f].Silver -= silver;
            best.Silver += silver;
            best.Fame += quarry.Fame;
            AddStress(best, -3);
            host.ChangeRelation(best.Id, 5);
            if (best.Faction == f)
            {
                best.Loyalty = Math.Min(Character.MaxLoyalty, best.Loyalty + 3);
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HuntQuarryTaken, seat, -1, -1, f, best.Id, host.Id, Value: kind, Amount: silver));
        }

        if (quarry.Danger > 0 && worst is not null && riders.Count > 1 && worst != best)
        {
            AddStress(worst, quarry.Danger);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HuntAccident, seat, -1, -1, f, worst.Id, host.Id, Value: kind, Amount: quarry.Danger));
        }
    }
}
