using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 투계 혈통 잇기: a hero who keeps two birds that have each won at least <see cref="BreedWins"/> fights may pair them
/// for a chick, once every <see cref="BreedEvery"/> days for each parent, while a pen is free. The chick takes the
/// line of the parent with the higher cap and a cap of its own: the parents' mean, plus a step for each generation of
/// winners behind them (at most <see cref="LineageBonusMax"/>), plus a nudge of -1 to +2 fixed by the parents and the
/// day, never past <see cref="BreedCapLimit"/>. It hatches at its line's bought strength and must be fed up like any
/// other bird, so a champion line costs time and silver, and the pit's champion stays beatable but never certain.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Wins each parent needs before it may breed.</summary>
    public const int BreedWins = 2;

    /// <summary>Days between broods for one bird.</summary>
    public const int BreedEvery = 16;

    /// <summary>Most cap a chick gains from the generations of winners behind it.</summary>
    public const int LineageBonusMax = 4;

    /// <summary>No chick's cap rises past this.</summary>
    public const int BreedCapLimit = 90;

    /// <summary>The cap a chick of the two birds would have on the day.</summary>
    public int ChickCap(Rooster a, Rooster b, int day)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        int lineage = Math.Min(LineageBonusMax, Math.Max(a.Lineage, b.Lineage) + 1);
        int nudge = (int)((((long)a.Id * 7) + ((long)b.Id * 3) + day) % 4) - 1;
        int line = ChickLine(a, b);
        int cap = ((a.Cap + b.Cap) / 2) + lineage + nudge;
        return Math.Clamp(cap, FowlDefs[line].Power + 1, BreedCapLimit);
    }

    /// <summary>The line a chick of the two birds takes: the parent's with the higher cap (the lower id on a tie).</summary>
    public int ChickLine(Rooster a, Rooster b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Cap != b.Cap)
        {
            return a.Cap > b.Cap ? a.Fowl : b.Fowl;
        }

        return a.Id < b.Id ? a.Fowl : b.Fowl;
    }

    /// <summary>
    /// Why the hero cannot pair birds <paramref name="a"/> and <paramref name="b"/> now ("dead", "none", "same",
    /// "green", "rest", "full"), or null when they can.
    /// </summary>
    public string? BreedRoostersObstacle(Character hero, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        Rooster? first = RoosterById(a);
        Rooster? second = RoosterById(b);
        if (first is null || second is null || first.Owner != hero.Id || second.Owner != hero.Id)
        {
            return "none";
        }

        if (a == b)
        {
            return "same";
        }

        if (first.Wins < BreedWins || second.Wins < BreedWins)
        {
            return "green";
        }

        if ((first.BredDay >= 0 && Day - first.BredDay < BreedEvery) || (second.BredDay >= 0 && Day - second.BredDay < BreedEvery))
        {
            return "rest";
        }

        return RoostersOf(hero.Id).Count >= MaxRoosters ? "full" : null;
    }

    private void BreedRoostersCommanded(BreedRoostersCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && BreedRoostersObstacle(hero, command.A, command.B) is null)
        {
            BreedRoosters(hero, RoosterById(command.A)!, RoosterById(command.B)!);
        }
    }

    /// <summary>The hero pairs the birds for a chick (call only when <see cref="BreedRoostersObstacle"/> is null).</summary>
    internal Rooster BreedRoosters(Character hero, Rooster a, Rooster b)
    {
        int line = ChickLine(a, b);
        var chick = new Rooster
        {
            Id = _nextRoosterId++,
            Owner = hero.Id,
            Fowl = line,
            Power = FowlDefs[line].Power,
            Cap = ChickCap(a, b, Day),
            Lineage = Math.Min(LineageBonusMax, Math.Max(a.Lineage, b.Lineage) + 1),
        };
        a.BredDay = Day;
        b.BredDay = Day;
        _roosters.Add(chick);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoosterHatched, LocationOf(hero), chick.Id, chick.Cap, hero.Faction, hero.Id, Value: line, Amount: chick.Lineage));
        return chick;
    }
}
