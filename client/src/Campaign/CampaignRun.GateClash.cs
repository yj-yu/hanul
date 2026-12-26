using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

// Keep just enough of the departed watch to walk the same two files back.
// The solver clears a disbanded army's squads before writing BattleResolved.
internal sealed class GateClash(Army militia, Army enemy, int from, int owner)
{
    internal readonly int Region = militia.Node;
    internal readonly int MilitiaId = militia.Id;
    internal readonly int EnemyId = enemy.Id;
    internal readonly int From = from;
    internal readonly int Owner = owner;
    internal readonly int Mobilized = militia.Strength;
    internal readonly int EnemyStrength = enemy.Strength;
    internal readonly ContentId FirstUnit = militia.Squads.First(s => s.Count > 0).Unit;
    internal readonly ContentId LastUnit = militia.Squads.Last(s => s.Count > 0).Unit;
    internal int Survivors = -1;
    internal bool Disbanded;
    internal bool Resolved => After >= 0;
    internal float Age;
    internal float After = -1;
}

public sealed partial class CampaignRun
{
    // A short-lived presentation, never a second source of recruits. Reloading
    // during a battle picks up the existing companies from the pending pair.
    private readonly List<GateClash> _gateClashes = new();

    internal int GateLayoutVersion { get; private set; }

    private bool CanSeeGate(int region) => ViewFaction >= 0 && (uint)region < (uint)World.RegionCount
        && World.Regions[region].Owner == ViewFaction
        && (Explorer == null || (uint)region < (uint)Explorer.Regions.Length
            && Explorer.Regions[region] != RegionKnowledge.Unknown);

    internal GateClash? LastGateClash(int region)
    {
        foreach (var clash in _gateClashes)
            if (clash.Region == region && clash.Owner == ViewFaction && CanSeeGate(region)) return clash;
        return null;
    }

    private void SeeGatePair(int region, int a, int b)
    {
        if (!CanSeeGate(region) || World.ArmyById(a) is not { IsAlive: true } defender
            || World.ArmyById(b) is not { IsAlive: true } foe) return;
        if (!defender.Militia) (defender, foe) = (foe, defender);
        if (!defender.Militia || defender.Node != region || World.SideOf(defender) != ViewFaction
            || defender.Strength <= 0 || World.SideOf(foe) == ViewFaction) return;

        int from = foe.EdgeFrom;
        if (from == region || (uint)from >= (uint)World.RegionCount || Explorer is { } map &&
            ((uint)from >= (uint)map.Regions.Length || map.Regions[from] == RegionKnowledge.Unknown)) from = -1;
        if (foe.Node < 0 && (from < 0 || Explorer is { } fog && ((uint)foe.EdgeTo >= (uint)fog.Regions.Length
            || fog.Regions[foe.EdgeTo] == RegionKnowledge.Unknown))) return;
        for (int i = _gateClashes.Count - 1; i >= 0; --i)
            if (_gateClashes[i].Region == region) _gateClashes.RemoveAt(i);
        _gateClashes.Add(new GateClash(defender, foe, from, ViewFaction));
        GateLayoutVersion++;
    }

    private void ObserveGateClash(CampaignEvent e)
    {
        if (e.Kind == CampaignEventKind.BattleOpened)
        {
            SeeGatePair(e.Region, e.ArmyA, e.ArmyB);
            return;
        }
        if (e.Kind is not (CampaignEventKind.ArmyDisbanded or CampaignEventKind.BattleResolved)
            || LastGateClash(e.Region) is not { Resolved: false } clash) return;
        if (e.Kind == CampaignEventKind.ArmyDisbanded)
        {
            if (e.ArmyA != clash.MilitiaId) return;
            clash.Disbanded = true;
            clash.Survivors = e.Amount;
            return;
        }
        if (!(e.ArmyA == clash.MilitiaId && e.ArmyB == clash.EnemyId
            || e.ArmyB == clash.MilitiaId && e.ArmyA == clash.EnemyId)) return;
        if (!clash.Disbanded)
            clash.Survivors = World.ArmyById(clash.MilitiaId)?.Strength ?? 0;
        clash.After = 0;
    }

    internal void StepGateClashes(float delta)
    {
        float dt = Math.Clamp(delta, 0, .1f);
        for (int i = _gateClashes.Count - 1; i >= 0; --i)
        {
            var clash = _gateClashes[i];
            clash.Age += dt;
            if (clash.Resolved) clash.After += dt;
            if (clash.After >= 6 || clash.Owner != ViewFaction || !CanSeeGate(clash.Region)
                || !clash.Resolved && World.ArmyById(clash.MilitiaId)?.State != ArmyState.InBattle)
            {
                _gateClashes.RemoveAt(i);
                GateLayoutVersion++;
            }
        }
        foreach (var battle in World.PendingBattles)
            if (LastGateClash(battle.Region) == null)
                SeeGatePair(battle.Region, battle.ArmyA, battle.ArmyB);
    }
}
