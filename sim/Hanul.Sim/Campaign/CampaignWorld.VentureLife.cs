using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The life of a business: every few days something happens at each venture a played hero keeps (a guest who will
/// not pay, a rival next door, a chance to grow), drawn from the encounters of the venue "venture" that fit its kind,
/// and the owner's answer can win or lose hands, levels and renown for that very business.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The venue of the happenings of a business.</summary>
    public const string VentureVenue = "venture";

    /// <summary>Days between two happenings at the same venture.</summary>
    public const int VentureHappeningDays = 8;

    /// <summary>The first venture of the kind the person keeps, in the order they were founded; null when none.</summary>
    public Venture? VentureOfKind(int person, ContentId kind)
    {
        for (int i = 0; i < _ventures.Count; i++)
        {
            Venture venture = _ventures[i];
            if (venture.Owner == person && VentureList[venture.Def].Id == kind)
            {
                return venture;
            }
        }

        return null;
    }

    /// <summary>
    /// The business a scene or a deed of the person is about: the one their open scene names, else the one they keep in
    /// the town where they stand; null when neither.
    /// </summary>
    public Venture? VentureInQuestion(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (EncounterOf(person.Id) is { Venture: >= 0 } active && VentureById(active.Venture) is { } named && named.Owner == person.Id)
        {
            return named;
        }

        int where = LocationOf(person);
        for (int i = 0; i < _ventures.Count; i++)
        {
            if (_ventures[i].Owner == person.Id && _ventures[i].Region == where)
            {
                return _ventures[i];
            }
        }

        return null;
    }

    private void ApplyVentureEffect(Character person, LifeEffectKind kind, int amount)
    {
        if (VentureInQuestion(person) is not { } venture)
        {
            return;
        }

        VentureDef def = VentureList[venture.Def];
        switch (kind)
        {
            case LifeEffectKind.VentureMembers:
                venture.Members = Math.Clamp(venture.Members + amount, 0, Math.Max(venture.Members, def.MembersPerLevel * venture.Level));
                break;
            case LifeEffectKind.VentureLevel:
                venture.Level = Math.Clamp(venture.Level + amount, 1, def.MaxLevel);
                break;
            case LifeEffectKind.VentureFame:
                person.Fame += amount * venture.Level;
                break;
        }
    }

    /// <summary>Every few days of each venture's life, its played owner (when free to answer) meets one of its happenings.</summary>
    private void VentureHappeningsDaily()
    {
        for (int i = 0; i < _ventures.Count; i++)
        {
            Venture venture = _ventures[i];
            if ((Day - venture.FoundedDay) % VentureHappeningDays != VentureHappeningDays / 2 || !IsHero(venture.Owner))
            {
                continue;
            }

            Character owner = _people[venture.Owner];
            if (!owner.IsAlive || owner.HeldBy >= 0 || IsJailed(owner) || EncounterOf(owner.Id) is not null)
            {
                continue;
            }

            DrawHappening(owner, venture);
        }
    }

    /// <summary>Draws a happening that fits the venture's kind (or any business) and the owner, by weight, and opens it about that venture.</summary>
    internal void DrawHappening(Character owner, Venture venture)
    {
        IReadOnlyList<EncounterDef> defs = EncounterList;
        ContentId kind = VentureList[venture.Def].Id;
        int total = 0;
        var fits = new List<int>();
        for (int i = 0; i < defs.Count; i++)
        {
            EncounterDef def = defs[i];
            if (def.Chained || def.Other is not null || !def.Venues.Contains(VentureVenue)
                || (def.Requires.Venture is { } wanted && wanted != kind) || RequireObstacle(owner, def.Requires) is not null)
            {
                continue;
            }

            fits.Add(i);
            total += def.Weight;
        }

        if (total <= 0)
        {
            return;
        }

        int roll = Random.NextInt(total);
        int pick = fits[^1];
        for (int i = 0; i < fits.Count; i++)
        {
            if (roll < defs[fits[i]].Weight)
            {
                pick = fits[i];
                break;
            }

            roll -= defs[fits[i]].Weight;
        }

        OpenEncounter(owner, pick, venture.Region, -1);
        if (EncounterOf(owner.Id) is { } active)
        {
            active.Venture = venture.Id;
        }
    }
}
