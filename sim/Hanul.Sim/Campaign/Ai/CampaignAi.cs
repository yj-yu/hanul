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

    /// <summary>Below this many men an army waits at home for recruits unless it is already near its establishment.</summary>
    public const int MinAdvanceStrength = 40;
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
            if (army.Faction != Faction || !army.IsAlive || army.State != ArmyState.Idle || army.Node < 0)
            {
                continue;
            }

            if (Outmatched(army.Strength, Threat(world, army.Node)))
            {
                // A stronger enemy is here or on its way: fall back rather than be caught.
                int refuge = Nearest(world, army, friendly: true);
                if (refuge >= 0)
                {
                    commands.Add(Move(world, army, refuge));
                }

                continue;
            }

            if (army.GraceTicks > 0)
            {
                continue;
            }

            bool home = world.Regions[army.Node].Owner == Faction;
            bool hungry = army.Food < Fix64.FromInt(MinFoodDaysToAdvance) || army.Strength < CampaignWorld.MinCaptureStrength;
            if (home == hungry)
            {
                // At home and hungry (or a remnant): rations and recruits come from the granary. Abroad and fed: hold the ground.
                continue;
            }

            if (home && army.Strength < MinAdvanceStrength && army.Strength * 10 < army.FullStrength * 7)
            {
                // Too weak to attack: rest and take on recruits.
                continue;
            }

            int target = Nearest(world, army, friendly: hungry);
            if (target < 0 || target == army.Node)
            {
                continue;
            }

            commands.Add(Move(world, army, target));
        }

        return commands;
    }

    /// <summary>An army is outmatched when the enemy brings a quarter again as many men.</summary>
    public static bool Outmatched(int own, int hostile) => own * 4 < hostile * 5;

    private ArmyMoveCommand Move(CampaignWorld world, Army army, int target) => new()
    {
        Tick = world.Tick,
        PlayerId = PlayerId,
        Sequence = _sequence++,
        ArmyId = army.Id,
        Target = world.RegionData(target).Id,
    };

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

            if (!friendly && Outmatched(army.Strength, HostileStrengthAt(world, r)))
            {
                // Do not walk into a stronger garrison.
                continue;
            }

            if (friendly && Outmatched(army.Strength, Threat(world, r)))
            {
                // No refuge where a stronger enemy already waits or is heading.
                continue;
            }

            Fix64? cost = world.MarchCost(army, army.Node, r);
            if (cost is { } c && c < bestCost && !PathIsBlocked(world, army, r))
            {
                bestCost = c;
                best = r;
            }
        }

        return best;
    }

    /// <summary>True when the quickest route passes a region where a stronger enemy stands; the army would never arrive.</summary>
    private bool PathIsBlocked(CampaignWorld world, Army army, int target)
    {
        List<int>? path = world.FindPath(army, army.Node, target);
        if (path is null)
        {
            return true;
        }

        for (int i = 0; i + 1 < path.Count; i++)
        {
            if (Outmatched(army.Strength, HostileStrengthAt(world, path[i])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hostile men standing in a region or marching toward it.</summary>
    private int Threat(CampaignWorld world, int region)
    {
        int total = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (!other.IsAlive || !CampaignWorld.AreHostile(other.Faction, Faction))
            {
                continue;
            }

            if (other.Node == region || (other.Node < 0 && other.EdgeTo == region))
            {
                total += other.Strength;
            }
        }

        return total;
    }

    private int HostileStrengthAt(CampaignWorld world, int region)
    {
        int total = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (other.IsAlive && other.Node == region && CampaignWorld.AreHostile(other.Faction, Faction))
            {
                total += other.Strength;
            }
        }

        return total;
    }
}
