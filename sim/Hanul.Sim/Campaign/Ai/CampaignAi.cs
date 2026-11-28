using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The simplest commander for a faction on the map: every rested, fed army marches on the nearest enemy region,
/// an army running out of food heads for the nearest friendly one, and an army taking a region stays put.
/// It reads the world and issues ordinary commands, so a player can replace it for any army at any time.
/// </summary>
public sealed class CampaignAi
{
    private const int MinFoodDaysToAdvance = 2;
    private int _sequence;

    public CampaignAi(int faction, int playerId)
    {
        Faction = faction;
        PlayerId = playerId;
    }

    public int Faction { get; }

    public int PlayerId { get; }

    /// <summary>Commands for the world's current tick.</summary>
    public IEnumerable<SimCommand> Think(CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new List<SimCommand>();
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.State != ArmyState.Idle || army.GraceTicks > 0 || army.Node < 0)
            {
                continue;
            }

            bool home = world.Regions[army.Node].Owner == Faction;
            bool hungry = army.Food < Fix64.FromInt(MinFoodDaysToAdvance);
            if (home == hungry)
            {
                // At home and hungry: the next day's rations come from the granary. Abroad and fed: hold the ground.
                continue;
            }

            int target = Nearest(world, army, friendly: hungry);
            if (target < 0 || target == army.Node)
            {
                continue;
            }

            commands.Add(new ArmyMoveCommand
            {
                Tick = world.Tick,
                PlayerId = PlayerId,
                Sequence = _sequence++,
                ArmyId = army.Id,
                Target = world.RegionData(target).Id,
            });
        }

        return commands;
    }

    /// <summary>Nearest region by march time that is friendly (<paramref name="friendly"/>) or enemy-held; ties go to the lower index.</summary>
    private int Nearest(CampaignWorld world, Army army, bool friendly)
    {
        int best = -1;
        Fix64 bestCost = Fix64.MaxValue;
        for (int r = 0; r < world.RegionCount; r++)
        {
            int owner = world.Regions[r].Owner;
            bool matches = friendly ? owner == Faction : owner >= 0 && CampaignWorld.AreHostile(owner, Faction);
            if (!matches || r == army.Node)
            {
                continue;
            }

            Fix64? cost = world.MarchCost(army, army.Node, r);
            if (cost is { } c && c < bestCost)
            {
                bestCost = c;
                best = r;
            }
        }

        return best;
    }
}
