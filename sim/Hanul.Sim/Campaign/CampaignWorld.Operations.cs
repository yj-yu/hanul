using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

/// <summary>Intelligence at the time an order is drawn. The enemy may still move before the army gets there.</summary>
public sealed record MarchBriefing(int Region, int[] Path, int Arrival, int RationHours, int Fatigue, int? Shortfall,
    int Defenders, int Levy, int FirstEnemy, int CaptureHours, int Support, bool Hostile, bool CanOccupy, int Via);

public sealed partial class CampaignWorld
{
    /// <summary>Preview the real movement order, including an unfinished link and an optional waypoint.</summary>
    public MarchBriefing? PlanMarch(Army army, int target, int via = -1, bool directReturn = false) =>
        PlanMarch(army, target, via, null, directReturn);

    private MarchBriefing? PlanMarch(Army army, int target, int via, MarchTable? routes, bool directReturn = false)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.State is not (ArmyState.Idle or ArmyState.Marching) || army.Militia || IsDazed(army)
            || (uint)target >= _regions.Length || army.Node == target || via < -1 || via >= RegionCount)
        {
            return null;
        }

        int start = army.Node >= 0 ? army.Node : army.EdgeTo;
        if ((uint)start >= _regions.Length)
        {
            return null;
        }

        // Only a fixed turn-back command overrides the shortest route on a slow land edge.
        List<int>? path = directReturn && via < 0 && target == army.EdgeFrom && CanTurnMarchBack(army)
            ? [target] : via < 0 ? (routes ?? MarchTable(army, start)).PathTo(target)
            : MarchThrough(army, start, via, target)?.Path;
        if (path is null || ForecastMarch(army, path, newOrder: true) is not { } forecast)
        {
            return null;
        }

        int defenders = 0, support = 0, first = -1;
        bool occupied = false;
        int owner = _regions[target].Owner;
        int side = SideOf(army);
        foreach (Army other in _armies)
        {
            if (other == army || !other.IsAlive || other.Node != target)
            {
                continue;
            }

            int faction = SideOf(other);
            occupied |= faction == owner;
            if (Hostile(army, other))
            {
                defenders += other.Strength;
            }
            else if (faction == side)
            {
                support += other.Strength;
            }
        }

        // Reversing halfway does not visit the far gate. In particular, it should not report
        // a false encounter with an enemy waiting at that gate.
        int[] legs = army.Node < 0 && !MarchTurnsBack(army, path) && (path.Count == 0 || path[0] != start)
            ? [start, .. path] : [.. path];
        foreach (int r in legs)
        {
            int holder = _regions[r].Owner;
            if ((holder >= 0 && Hostile(side, holder)) || _armies.Any(x => x.IsAlive && x.Node == r && Hostile(army, x)))
            {
                first = r;
                break;
            }
        }

        bool hostile = owner >= 0 && Hostile(side, owner);
        int recruits = _regions[target].Recruits;
        bool canOccupy = !_sea[target] && army.Strength >= MinCaptureStrength && (hostile || owner < 0);
        int levy = hostile && canOccupy && !occupied && recruits >= MilitiaMinimum ? recruits : 0;
        return new MarchBriefing(target, legs, forecast.ArrivalTick, (forecast.RationsNeeded * Fix64.FromInt(24)).RoundToInt(),
            forecast.ArrivalFatigue.FloorToInt(), forecast.FirstShortfallTick, defenders, levy, first,
            canOccupy ? CaptureTicksRequired(target) / TicksPerHour : 0, support, hostile, canOccupy, via);
    }

    /// <summary>One route search for all reachable destinations of a selected army.</summary>
    public IEnumerable<MarchBriefing> MarchOptions(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        int start = army.Node >= 0 ? army.Node : army.EdgeTo;
        if ((uint)start >= _regions.Length || !army.IsAlive || army.Militia)
        {
            yield break;
        }

        MarchTable table = MarchTable(army, start);
        for (int i = 0; i < _regions.Length; i++)
        {
            if (PlanMarch(army, i, -1, table) is { } plan)
            {
                yield return plan;
            }
        }
    }
}
