using System.Collections.Generic;
using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>The exact affair and command authority shown by an affairs row or recommendation.</summary>
public readonly record struct NextUpRealmAffair(int Hero, int Player, int Faction, int PendingId,
    int Affair, int Region, int RaisedDay, int DueDay)
{
    public static NextUpRealmAffair? Resolve(PendingAffair? pending, int hero, int player, int faction,
        bool rulesCourt, int day, int owner, bool knownAffair)
    {
        if (pending is null || !rulesCourt || !knownAffair || faction < 0 || player != faction
            || pending.Faction != faction || pending.Id < 0 || pending.Affair < 0 || pending.Region < 0
            || owner != faction || day >= pending.DueDay)
        {
            return null;
        }

        return new NextUpRealmAffair(hero, player, faction, pending.Id, pending.Affair,
            pending.Region, pending.RaisedDay, pending.DueDay);
    }

    public bool Matches(NextUpRealmAffair? current) => current == this;

    public string Identity => $"realm-affair:{Hero}:{Player}:{Faction}:{PendingId}:{Affair}:{Region}:{RaisedDay}:{DueDay}";

    /// <summary>Retain an exact selection through a refresh, or leave it unselected if the affair has gone.</summary>
    public static int IndexOf(IReadOnlyList<NextUpRealmAffair> rows, NextUpRealmAffair shown)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (shown == rows[i])
                return i;
        }

        return -1;
    }
}
