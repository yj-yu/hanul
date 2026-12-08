using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

/// <summary>A refuge for a withdrawing army, with the current stores and the forecast for reaching it.</summary>
public readonly record struct ArmyWithdrawalRefuge(int Region, ArmyMarchForecast March, int Walls, Fix64 Stores);

public sealed partial class CampaignWorld
{
    public bool CanRedirectWithdrawal(Army army, int rally)
    {
        if (army is not { IsAlive: true, Militia: false, Outlaw: false, Faction: >= 0, GraceTicks: > 0,
            State: ArmyState.Idle or ArmyState.Marching } || IsDazed(army) || (uint)rally >= (uint)RegionCount || IsSea(rally))
            return false;

        return army.Node >= 0 ? army.Node == rally || army.Path.FirstOrDefault(-1) == rally : army.EdgeTo == rally;
    }

    public IEnumerable<ArmyWithdrawalRefuge> WithdrawalRefuges(Army army, int rally, int battlefield)
    {
        if (!CanRedirectWithdrawal(army, rally))
            yield break;

        int from = army.Node >= 0 ? army.Node : army.EdgeTo;
        if (RefugeAt(rally) is { } first)
            yield return first;

        foreach (int next in LinksOf(rally))
        {
            if (next != battlefield && next != from && !IsSea(next) && Regions[next].Owner == army.Faction
                && CityAt(next) is { Peril: < 2 } && RefugeAt(next) is { } alternative)
                yield return alternative;
        }

        ArmyWithdrawalRefuge? RefugeAt(int destination)
        {
            var route = MarchThrough(army, from, rally, destination);
            if (route is not { } plan || MarchTurnsBack(army, plan.Path)
                || plan.Path.Any(stop => stop != rally && (stop == battlefield || Regions[stop].Owner != army.Faction))
                || ForecastMarch(army, plan.Path, newOrder: true) is not { } march)
                return null;

            Fix64 stores = SupplyAtArmyCamp(army, destination) is { IsLocal: true } supply ? supply.RationsAvailable : Fix64.Zero;
            return new ArmyWithdrawalRefuge(destination, march, WallsOf(destination), stores);
        }
    }
}
