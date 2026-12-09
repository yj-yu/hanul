using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A refuge for a withdrawing army, with the current stores and the forecast for reaching it.</summary>
public readonly record struct ArmyWithdrawalRefuge(int Region, ArmyMarchForecast March, int Walls, Fix64 Stores,
    int LegsPastRally, int UnprotectedTicks);

internal readonly record struct ArmyWithdrawal(int Battlefield, int Rally);

public sealed partial class CampaignWorld
{
    private const uint ArmyWithdrawalTag = 0x44544857; // WHTD
    private readonly SortedDictionary<int, ArmyWithdrawal> _armyWithdrawals = new();

    internal ArmyWithdrawal? WithdrawalOf(Army army) =>
        _armyWithdrawals.TryGetValue(army.Id, out ArmyWithdrawal route) && CanRedirectWithdrawal(army, route.Rally)
            ? route : null;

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
        MarchTable approach = MarchTable(army, from);
        if (approach.PathTo(rally) is not { } toRally)
            yield break;

        if (RefugeAt(rally, []) is { } first)
            yield return first;

        MarchTable onward = from == rally ? approach : MarchTable(army, rally);
        int[] neighbors = LinksOf(rally).Where(SafeRoad).ToArray();
        foreach (int destination in neighbors.Concat(neighbors.SelectMany(LinksOf)).Distinct())
        {
            if (destination == rally || !SafeRoad(destination) || CityAt(destination) is null
                || onward.PathTo(destination) is not { Count: 1 or 2 } route || !route.All(SafeRoad))
                continue;

            if (RefugeAt(destination, route) is { } refuge)
                yield return refuge;
        }

        bool SafeRoad(int region) => region != battlefield && (region == rally || region != from)
            && !IsSea(region) && Regions[region].Owner == army.Faction && CityAt(region) is not { Peril: >= 2 };

        ArmyWithdrawalRefuge? RefugeAt(int destination, IReadOnlyList<int> onwardRoad)
        {
            int[] path = [.. toRally, .. onwardRoad];
            if (MarchTurnsBack(army, path)
                || toRally.Any(stop => stop != rally && !SafeRoad(stop))
                || ForecastMarch(army, path, newOrder: true) is not { } march)
                return null;

            Fix64 stores = SupplyAtArmyCamp(army, destination) is { IsLocal: true } supply ? supply.RationsAvailable : Fix64.Zero;
            int unprotected = Math.Max(0, march.ArrivalTick - Tick - army.GraceTicks);
            return new ArmyWithdrawalRefuge(destination, march, WallsOf(destination), stores, onwardRoad.Count, unprotected);
        }
    }

    private void HashArmyWithdrawals(StateHasher hasher)
    {
        if (_armyWithdrawals.Count == 0)
            return;

        hasher.Add(ArmyWithdrawalTag);
        hasher.Add(_armyWithdrawals.Count);
        foreach (var (army, route) in _armyWithdrawals)
        {
            hasher.Add(army);
            hasher.Add(route.Battlefield);
            hasher.Add(route.Rally);
        }
    }

    private void SaveArmyWithdrawals(SimWriter writer)
    {
        if (_armyWithdrawals.Count == 0)
            return;

        writer.WriteUInt32(ArmyWithdrawalTag);
        writer.WriteInt32(_armyWithdrawals.Count);
        foreach (var (army, route) in _armyWithdrawals)
        {
            writer.WriteInt32(army);
            writer.WriteInt32(route.Battlefield);
            writer.WriteInt32(route.Rally);
        }
    }

    private void LoadArmyWithdrawals(SimReader reader)
    {
        _armyWithdrawals.Clear();
        if (!reader.TryReadTag(ArmyWithdrawalTag))
            return;

        int count = reader.ReadInt32();
        if (count < 1 || count > _armies.Count)
            throw new InvalidDataException("Invalid campaign withdrawal count.");

        for (int entry = 0; entry < count; entry++)
        {
            int id = reader.ReadInt32();
            int battlefield = reader.ReadInt32();
            int rally = reader.ReadInt32();
            if (ArmyById(id) is not { IsAlive: true, GraceTicks: > 0 } || (uint)battlefield >= (uint)RegionCount
                || (uint)rally >= (uint)RegionCount || IsSea(rally)
                || !_armyWithdrawals.TryAdd(id, new ArmyWithdrawal(battlefield, rally)))
                throw new InvalidDataException("Invalid campaign withdrawal.");
        }
    }
}
