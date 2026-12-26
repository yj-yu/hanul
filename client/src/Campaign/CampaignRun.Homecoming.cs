using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

// The two posts are samples of one watch. Mustered villagers have already
// left the reserve pool. After disbanding only the survivors belong to it.
internal readonly record struct GateDuty(int Recruits, Army? Militia, Army? Garrison,
    bool Contested, ContentId? ReserveUnit)
{
    internal Army? Company => Militia ?? Garrison;
    internal bool IsLevy => Militia != null;

    internal bool Posted(int side) => Company is { } company
        ? company.Strength >= (side > 0 ? 1 : 2)
        : Recruits > 0 && (side > 0 || Recruits >= CampaignWorld.MilitiaMinimum / 2);

    // Keep the same first and last surviving squads as the command map.
    // A filled post without a unit is a local in everyday clothes.
    internal ContentId? UnitAt(int side)
    {
        if (!Posted(side)) return null;
        if (Company is not { } company) return ReserveUnit;
        var squads = company.Squads;
        for (int i = 0; i < squads.Count; i++)
        {
            var squad = squads[side > 0 ? squads.Count - 1 - i : i];
            if (squad.Count > 0) return squad.Unit;
        }
        return null;
    }
}

public sealed partial class CampaignRun
{
    private (int Owner, ContentId? Unit)? _localWatch;

    internal GateDuty DutyAt(int region)
    {
        if ((uint)region >= (uint)World.RegionCount || World.IsSea(region)) return default;
        if (Explorer is { } explorer && ((uint)region >= (uint)explorer.Regions.Length
            || explorer.Regions[region] == RegionKnowledge.Unknown))
            return default;
        var town = World.Regions[region];
        if (town.Owner < 0) return default;
        var reserve = WatchAtGate(region);
        // Foreign doors retain their anonymous guards. Do not expose a
        // foreign general, precise head count or battle through the roster.
        if (town.Owner != ViewFaction)
            return town.Recruits < CampaignWorld.MilitiaMinimum ? default
                : new GateDuty(CampaignWorld.MilitiaMinimum, null, null, false, reserve);

        Army? militia = null, garrison = null;
        bool contested = town.CapturingFaction >= 0;
        var armies = World.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            var army = armies[i];
            if (army.Node != region || army.AtSea || army.State is not (ArmyState.Idle or ArmyState.InBattle)
                || army.Strength <= 0) continue;
            if (World.SideOf(army) != town.Owner)
            {
                contested |= World.HostileTo(army, town.Owner);
                continue;
            }
            contested |= army.State == ArmyState.InBattle;
            // The hero's own ranks already occupy the muster yard.
            if (HeroId >= 0 && army.General == HeroId) continue;
            if (army.Militia)
                militia = Pick(militia, army);
            else
                garrison = Pick(garrison, army);
        }
        return new GateDuty(town.Recruits, militia, garrison, contested, reserve);

        static Army Pick(Army? current, Army next)
        {
            if (current == null) return next;
            if (current.State != next.State) return next.State == ArmyState.InBattle ? next : current;
            if (current.Strength != next.Strength) return next.Strength > current.Strength ? next : current;
            return next.Id < current.Id ? next : current;
        }
    }

    // RaiseMilitia uses the owning court's troops, even in a conquered town.
    // Only cache the uniform. The pool can change during a visit.
    internal ContentId? WatchAtGate(int region)
    {
        var town = World.Regions[region];
        if (town.Owner < 0 || town.Recruits < CampaignWorld.MilitiaMinimum) return null;
        if (_localWatch is { } last && last.Owner == town.Owner) return last.Unit;
        var ranks = World.Content.UnitsOf(World.Factions[town.Owner].Culture);
        var unit = (ranks.FirstOrDefault(u => u.Role == UnitRole.Spear)
            ?? ranks.FirstOrDefault(u => u.Role == UnitRole.Infantry) ?? ranks.FirstOrDefault())?.Id;
        _localWatch = (town.Owner, unit);
        return unit;
    }

    internal HomecomingOffer? HomecomingAt(int army, int town, bool guard) =>
        CanLeaveBarracks && !Sleeping ? World.QuoteHomecoming(army, town, HeroPlayer, guard) : null;

    // The keeper quotes the live roster. Do not transfer a different squad if the
    // player lingered in the room or a pending order moved the company.
    internal bool TryMusterAtHome(int army, int town, int strength, int recruits, bool guard, HomecomingOffer offer)
    {
        if (HomecomingAt(army, town, guard) != offer || World.ArmyById(army) is not { } led
            || led.Strength != strength || World.Regions[town].Recruits != recruits) return false;

        Time.Pause();
        _simulation.Submit(new HomecomingCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++,
            ArmyId = army, Region = town, GuardTown = guard, Unit = offer.Unit,
            ExpectedStrength = strength, ExpectedRecruits = recruits,
        });
        return StepOnce() && led.Strength == strength + (guard ? -offer.Count : offer.Count);
    }
}
