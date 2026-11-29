using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 궁정 연회: every <see cref="FeastInterval"/> days, on a day of its own, a court whose ruler sits in a seat with silver
/// to spare throws a feast of a kind its culture keeps. The guests are the grown courtiers in the seat and whoever else
/// stands there that day from a court at peace (a wandering hero too). The court's guest with the most merit takes the
/// seat of honour, a more famous courtier passed over sulks, the host raises a toast tested on one ability, and one
/// guest meets an incident. Feasts keep no state and draw no dice: the day, the court and the people settle everything.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between one court's feasts.</summary>
    public const int FeastInterval = 45;

    /// <summary>No court feasts before this day of the war.</summary>
    public const int FirstFeastDay = 12;

    /// <summary>Silver a court keeps back; it feasts only with the cost on top of this.</summary>
    public const int FeastReserve = 100;

    /// <summary>Highest bonus the night's luck adds to the host's toast.</summary>
    public const int ToastLuck = 30;

    private FeastDef[]? _feastDefs;
    private FeastIncidentDef[]? _feastIncidentDefs;

    /// <summary>The feasts of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<FeastDef> FeastDefs => _feastDefs ??= Content.Feasts.ToArray();

    /// <summary>The feast incidents of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<FeastIncidentDef> FeastIncidentDefs => _feastIncidentDefs ??= Content.FeastIncidents.ToArray();

    /// <summary>True when the day is one on which the court would throw a feast (if it can pay and its ruler is home).</summary>
    public bool IsFeastDay(int faction, int day) =>
        faction >= 0 && day >= FirstFeastDay && (day + faction * 7) % FeastInterval == 0;

    /// <summary>The next day from the given one on which the court would feast.</summary>
    public int NextFeastDay(int faction, int fromDay)
    {
        for (int day = Math.Max(fromDay, FirstFeastDay); day < Math.Max(fromDay, FirstFeastDay) + FeastInterval; day++)
        {
            if (IsFeastDay(faction, day))
            {
                return day;
            }
        }

        return -1;
    }

    /// <summary>The feast the court throws on the day, or -1 when its culture keeps none.</summary>
    public int FeastKindFor(int faction, int day)
    {
        if (faction < 0 || faction >= _factions.Length)
        {
            return -1;
        }

        var kept = new List<int>();
        for (int i = 0; i < FeastDefs.Count; i++)
        {
            if (FeastDefs[i].Cultures.Count == 0 || FeastDefs[i].Cultures.Contains(_factions[faction].Culture))
            {
                kept.Add(i);
            }
        }

        return kept.Count == 0 ? -1 : kept[((day / FeastInterval) + faction) % kept.Count];
    }

    /// <summary>The host's toast score: their ability plus the night's luck, a fixed mix of who they are and the day.</summary>
    public int ToastScore(Character host, FeastDef def, int day) =>
        EffectiveAbility(host, AbilityOf(def.ToastAbility)) + (((host.Id * 7) + (day * 13)) % (ToastLuck + 1));

    /// <summary>The guests of the court's feast on the day, in id order: grown and free, standing in the seat, not the host, not from a court at war with it.</summary>
    public List<Character> FeastGuests(int faction, int day)
    {
        var guests = new List<Character>();
        int seat = CapitalOf(faction);
        Character? host = RulerOf(faction);
        if (seat < 0 || host is null)
        {
            return guests;
        }

        for (int p = 0; p < _people.Count; p++)
        {
            Character person = _people[p];
            if (!person.IsAlive || person.Id == host.Id || !person.IsAdultAt(day, DaysPerYear) || person.Post is CharacterPost.Prisoner or CharacterPost.Child
                || LocationOf(person) != seat || (person.Faction >= 0 && person.Faction != faction && AtWar(person.Faction, faction)))
            {
                continue;
            }

            guests.Add(person);
        }

        guests.Sort((a, b) => a.Id.CompareTo(b.Id));
        return guests;
    }

    private void FeastsDaily(int day)
    {
        if (FeastDefs.Count == 0)
        {
            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            if (IsFeastDay(f, day))
            {
                ThrowFeast(f, day);
            }
        }
    }

    private void ThrowFeast(int f, int day)
    {
        int kind = FeastKindFor(f, day);
        Character? host = RulerOf(f);
        int seat = CapitalOf(f);
        if (kind < 0 || host is null || !host.IsAlive || seat < 0 || LocationOf(host) != seat)
        {
            return;
        }

        FeastDef def = FeastDefs[kind];
        if (_factions[f].Silver < def.Cost + FeastReserve)
        {
            return;
        }

        List<Character> guests = FeastGuests(f, day);
        if (guests.Count == 0)
        {
            return;
        }

        _factions[f].Silver -= def.Cost;
        host.Fame += def.Fame;
        foreach (Character guest in guests)
        {
            AddStress(guest, -def.Calm);
        }

        // The seat of honour: the court's own guest with the most merit; a more famous courtier passed over sulks.
        Character? honoured = null;
        Character? passed = null;
        foreach (Character guest in guests)
        {
            if (guest.Faction != f)
            {
                continue;
            }

            if (honoured is null || guest.Merit > honoured.Merit)
            {
                passed = honoured;
                honoured = guest;
            }
            else if (passed is null || guest.Merit > passed.Merit)
            {
                passed = guest;
            }
        }

        if (honoured is not null)
        {
            honoured.Loyalty = Math.Min(Character.MaxLoyalty, honoured.Loyalty + def.Honour);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FeastHeld, seat, -1, -1, f, host.Id, honoured?.Id ?? -1, Value: kind, Amount: def.Cost));
        if (honoured is not null && passed is not null && passed.Fame > honoured.Fame && def.Snub > 0)
        {
            passed.Loyalty = Math.Max(0, passed.Loyalty - def.Snub);
            AddStress(passed, def.Snub);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FeastSnubbed, seat, -1, -1, f, passed.Id, honoured.Id, Value: kind, Amount: def.Snub));
        }

        bool landed = ToastScore(host, def, day) >= def.ToastDifficulty;
        if (landed)
        {
            foreach (Character guest in guests)
            {
                if (guest.Faction == f)
                {
                    guest.Loyalty = Math.Min(Character.MaxLoyalty, guest.Loyalty + def.ToastLoyalty);
                }
            }
        }
        else
        {
            AddStress(host, def.ToastStress);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FeastToast, seat, -1, -1, f, host.Id, Value: kind, Amount: landed ? 1 : 0));

        if (FeastIncidentDefs.Count > 0)
        {
            int incident = ((day * 31) + (f * 7)) % FeastIncidentDefs.Count;
            Character guest = guests[((day * 17) + f) % guests.Count];
            FeastIncidentDef what = FeastIncidentDefs[incident];
            guest.Fame = Math.Max(0, guest.Fame + what.Fame);
            if (what.Stress != 0)
            {
                AddStress(guest, what.Stress);
            }

            if (guest.Faction == f && what.Loyalty != 0)
            {
                guest.Loyalty = Math.Clamp(guest.Loyalty + what.Loyalty, 0, Character.MaxLoyalty);
            }

            int silver = Math.Max(what.Silver, -guest.Silver);
            guest.Silver += silver;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FeastIncident, seat, -1, -1, f, guest.Id, host.Id, Value: incident, Amount: silver));
        }
    }
}
