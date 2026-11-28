using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The simplest commander for a faction on the map: every rested, fed army marches on the nearest enemy region,
/// an army running out of food heads for the nearest friendly one, and an army taking a region stays put. The
/// strongest army at the capital stays as its guard while another army can carry the war, sallying only against
/// enemies that come near. It reads the world and issues ordinary commands, so a player can replace it for any
/// army at any time.
/// </summary>
public sealed class CampaignAi
{
    private const int MinFoodDaysToAdvance = 2;

    /// <summary>Below this many men an army waits at home for recruits unless it is already near its establishment.</summary>
    public const int MinAdvanceStrength = 40;

    /// <summary>The capital guard answers threats to its own regions this far away (ticks of march) and no farther.</summary>
    public const int GuardReach = CampaignWorld.TicksPerDay;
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
        MergeRemnants(world, commands);
        IReadOnlyList<Army> armies = world.Armies;
        int guard = Guard(world);
        int capital = Capital(world);
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || army.State != ArmyState.Idle || army.Node < 0)
            {
                continue;
            }

            int threat = Threat(world, army.Node);
            bool holdsCapital = army.Node == capital && world.Regions[capital].Owner == Faction;
            if (Outmatched(army.Strength, threat) && !(holdsCapital && !Overrun(army.Strength, threat)))
            {
                // A stronger enemy is here or on its way: fall back rather than be caught. The capital is held
                // against anything short of twice the army's numbers.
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
            if (army.Id == guard && !hungry)
            {
                int order = GuardOrder(world, army);
                if (order >= 0 && order != army.Node)
                {
                    commands.Add(Move(world, army, order));
                }

                continue;
            }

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

            if (holdsCapital && guard < 0 && HostileAtTheGates(world, capital))
            {
                // The last field army does not leave the capital while an enemy stands next door or marches on it,
                // except to crush a neighbour it clearly outnumbers before the enemy digs in; nothing marching on
                // the capital itself is left unanswered.
                int sally = Threat(world, capital) > 0 ? -1 : SallyTarget(world, army, capital);
                if (sally >= 0)
                {
                    commands.Add(Move(world, army, sally));
                }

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

    /// <summary>
    /// Two of the faction's armies resting in the same friendly region, one of them too weak to advance, become one:
    /// the weaker marches into the stronger (ties go into the lower id), so a remnant keeps its men in the field
    /// instead of waiting for recruits or disbanding.
    /// </summary>
    private void MergeRemnants(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army weak = armies[i];
            if (!Resting(world, weak) || weak.Strength >= MinAdvanceStrength || weak.Strength * 10 >= weak.FullStrength * 7)
            {
                continue;
            }

            Army? host = null;
            for (int j = 0; j < armies.Count; j++)
            {
                Army other = armies[j];
                if (j == i || other.Node != weak.Node || !Resting(world, other))
                {
                    continue;
                }

                bool stronger = other.Strength > weak.Strength || (other.Strength == weak.Strength && other.Id < weak.Id);
                if (stronger && (host is null || other.Strength > host.Strength))
                {
                    host = other;
                }
            }

            if (host is not null)
            {
                commands.Add(new ArmyMergeCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = weak.Id, IntoArmyId = host.Id });
            }
        }
    }

    private bool Resting(CampaignWorld world, Army army) =>
        army.Faction == Faction && army.IsAlive && !army.Militia && army.State == ArmyState.Idle && army.Node >= 0
        && world.Regions[army.Node].Owner == Faction;

    /// <summary>
    /// An army is outmatched unless it brings a quarter again as many men as the enemy: the AI wants that margin
    /// before it attacks, and gives ground without it.
    /// </summary>
    public static bool Outmatched(int own, int hostile) => own * 4 < hostile * 5;

    /// <summary>An army is overrun when the enemy brings twice its numbers; even a capital's guard gives way then.</summary>
    public static bool Overrun(int own, int hostile) => own * 2 < hostile;

    /// <summary>The neighbouring region holding the largest hostile force the army can still crush, or -1 when there is none.</summary>
    private int SallyTarget(CampaignWorld world, Army army, int capital)
    {
        IReadOnlyList<int> links = world.LinksOf(capital);
        int best = -1;
        int bestThreat = 0;
        for (int k = 0; k < links.Count; k++)
        {
            int threat = Threat(world, links[k], includeDestinations: true);
            if (threat > bestThreat && !Outmatched(army.Strength, threat))
            {
                best = links[k];
                bestThreat = threat;
            }
        }

        return best;
    }

    /// <summary>True when a hostile field army stands in the region or next to it, or marches on either.</summary>
    private bool HostileAtTheGates(CampaignWorld world, int region)
    {
        if (Threat(world, region) > 0)
        {
            return true;
        }

        IReadOnlyList<int> links = world.LinksOf(region);
        for (int k = 0; k < links.Count; k++)
        {
            if (Threat(world, links[k]) > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The army that guards the capital: the faction's strongest field army (ties to the lower id), as long as another
    /// field army is fit to carry the war; -1 when there is none (the last fit army attacks like any other) or the
    /// map has no capital for the faction. The guard keeps to the capital and answers threats nearby.
    /// </summary>
    public int Guard(CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (Capital(world) < 0)
        {
            return -1;
        }

        Army? guard = null;
        int fit = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia)
            {
                continue;
            }

            if (FitToAdvance(army))
            {
                fit++;
            }

            if (guard is null || army.Strength > guard.Strength)
            {
                guard = army;
            }
        }

        return guard is not null && fit >= 2 ? guard.Id : -1;
    }

    /// <summary>
    /// Where the guard should be: a nearby own region under threat if it can face it, else the capital (to hold it,
    /// or to retake it when it is lost and not too strongly held), else where it stands.
    /// </summary>
    private int GuardOrder(CampaignWorld world, Army army)
    {
        int capital = Capital(world);
        int threatened = NearestThreatenedOwnRegion(world, army);
        if (threatened >= 0)
        {
            return threatened;
        }

        if (army.Node == capital)
        {
            return capital;
        }

        if (world.Regions[capital].Owner == Faction || !Outmatched(army.Strength, HostileStrengthAt(world, capital)))
        {
            MarchTable table = world.MarchTable(army, army.Node);
            if (table.Reaches(capital) && !PathIsBlocked(world, army, table, capital))
            {
                return capital;
            }
        }

        return army.Node;
    }

    private static bool FitToAdvance(Army army) =>
        army.Food >= Fix64.FromInt(MinFoodDaysToAdvance)
        && (army.Strength >= MinAdvanceStrength || army.Strength * 10 >= army.FullStrength * 7);

    /// <summary>The capital region of the faction's culture, or -1 when the map has none.</summary>
    private int Capital(CampaignWorld world)
    {
        ContentId culture = world.Factions[Faction].Culture;
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region region = world.RegionData(r);
            if (region.Capital && region.Culture == culture)
            {
                return r;
            }
        }

        return -1;
    }

    /// <summary>Nearest own region within <see cref="GuardReach"/> that an enemy stands in or marches on, if the army can face it.</summary>
    private int NearestThreatenedOwnRegion(CampaignWorld world, Army army)
    {
        int best = -1;
        Fix64 bestCost = Fix64.FromInt(GuardReach);
        MarchTable table = world.MarchTable(army, army.Node);
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != Faction || !table.Reaches(r))
            {
                continue;
            }

            int threat = Threat(world, r, includeDestinations: true);
            if (threat == 0 || Outmatched(army.Strength, threat))
            {
                continue;
            }

            Fix64 cost = table.Cost[r];
            if (cost < bestCost && !PathIsBlocked(world, army, table, r))
            {
                bestCost = cost;
                best = r;
            }
        }

        return best;
    }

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
        MarchTable table = world.MarchTable(army, army.Node);
        for (int r = 0; r < world.RegionCount; r++)
        {
            int owner = world.Regions[r].Owner;
            bool matches = friendly ? owner == Faction : owner >= 0 && CampaignWorld.AreHostile(owner, Faction);
            if (!matches || r == army.Node || !table.Reaches(r))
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

            Fix64 cost = table.Cost[r];
            if (cost < bestCost && !PathIsBlocked(world, army, table, r))
            {
                bestCost = cost;
                best = r;
            }
        }

        return best;
    }

    /// <summary>True when the quickest route passes a region where a stronger enemy stands; the army would never arrive.</summary>
    private bool PathIsBlocked(CampaignWorld world, Army army, MarchTable table, int target)
    {
        for (int node = table.Previous[target]; node >= 0 && node != table.From; node = table.Previous[node])
        {
            if (Outmatched(army.Strength, HostileStrengthAt(world, node)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Hostile men standing in a region or marching toward it; with <paramref name="includeDestinations"/> also those
    /// whose whole march ends there, which is what a guard watching the roads reacts to.
    /// </summary>
    private int Threat(CampaignWorld world, int region, bool includeDestinations = false)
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

            bool bound = other.Node < 0 && (other.EdgeTo == region || (includeDestinations && other.Path.Count > 0 && other.Path[^1] == region));
            if (other.Node == region || bound)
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
