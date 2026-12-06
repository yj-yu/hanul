using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The host's hand for everyone outside the courts who is not played by a person: drifters with silver and a name raise
/// bands, captains fill their ranks where they rest, hunt outlaws they can beat, take contracts from courts at war and
/// march on their employer's enemies, falling back when outmatched. It reads the world and issues the same commands a
/// hero player would, so a person can take over any of these lives at any time.
/// </summary>
public sealed class BandsAi
{
    /// <summary>Hour of the day at which the roads are thought about.</summary>
    public const int Hour = 7;

    /// <summary>Men a captain's band grows toward and a drifter's first band is at most.</summary>
    public const int BandSize = 60;

    /// <summary>Silver a captain keeps back for wages and food before buying men.</summary>
    public const int Reserve = 40;

    private readonly HashSet<int> _players = new();
    private int _sequence;

    /// <summary>A hand for every captain and drifter except the characters listed, which people play.</summary>
    public BandsAi(params int[] playedHeroes)
    {
        foreach (int id in playedHeroes)
        {
            _players.Add(id);
        }
    }

    /// <summary>Leaves a character to their player from now on.</summary>
    public void Exclude(int characterId) => _players.Add(characterId);

    /// <summary>Commands for the world's current tick; empty except once a day.</summary>
    public IEnumerable<SimCommand> Think(CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new List<SimCommand>();
        if (world.Tick % CampaignWorld.TicksPerDay != CampaignWorld.TicksPerHour * Hour)
        {
            return commands;
        }

        int captains = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            if (armies[i].IsAlive && armies[i].Free && !armies[i].Outlaw)
            {
                captains++;
            }
        }

        int cap = Math.Max(2, world.RegionCount / 6);
        IReadOnlyList<Character> people = world.People;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || _players.Contains(person.Id) || world.IsHero(person.Id))
            {
                continue;
            }

            if (person.Post == CharacterPost.Drifter)
            {
                if (captains < cap && RaiseFromTheRoad(world, person, commands))
                {
                    captains++;
                }
            }
            else if (person.Post == CharacterPost.Captain)
            {
                Lead(world, person, commands);
            }
        }

        return commands;
    }

    /// <summary>A drifter with some name and a purse gathers a band, one day in eight, where men are waiting.</summary>
    private bool RaiseFromTheRoad(CampaignWorld world, Character drifter, List<SimCommand> commands)
    {
        if (drifter.Fame < 12 || drifter.Silver < 60 || drifter.Region < 0 || (world.Day * 31 + drifter.Id) % 8 != 0)
        {
            return false;
        }

        UnitType? unit = CheapestFoot(world.RecruitsOf(drifter.Region));
        if (unit is null)
        {
            return false;
        }

        int price = CampaignWorld.RecruitPrice(unit);
        int count = Math.Min(Math.Min(world.Regions[drifter.Region].Recruits, (drifter.Silver - 20) / price), BandSize / 2);
        if (count < 8 || world.RaiseObstacle(drifter, unit.Id, count) is not null)
        {
            return false;
        }

        commands.Add(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(drifter.Id), Sequence = _sequence++, CharacterId = drifter.Id, Unit = unit.Id, Count = count });
        return true;
    }

    private void Lead(CampaignWorld world, Character captain, List<SimCommand> commands)
    {
        Army? band = world.ArmyById(captain.Army);
        if (band is null || !band.IsAlive || band.State != ArmyState.Idle || band.Node < 0 || band.GraceTicks > 0)
        {
            return;
        }

        int here = band.Node;
        int playerId = CampaignWorld.HeroPlayerId(captain.Id);
        int threat = HostileStrength(world, band, here);
        if (CampaignAi.Outmatched(band.Strength, threat))
        {
            int refuge = Nearest(world, band, r => r != here && HostileStrength(world, band, r) == 0 && !world.HostileToLand(band, world.Regions[r].Owner));
            if (refuge >= 0)
            {
                commands.Add(Move(world, band, refuge, playerId));
            }

            return;
        }

        if (threat == 0 && world.CanSettleNpcSpoils(band))
        {
            commands.Add(new SettleNpcSpoilsCommand
            {
                Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, ArmyId = band.Id,
            });
            return;
        }

        if (band.Employer >= 0 && band.Food < Fix64.FromInt(2))
        {
            int market = Nearest(world, band, r => r != here && world.Regions[r].Owner == band.Employer && world.Regions[r].Food > 0);
            if (market >= 0)
            {
                commands.Add(Move(world, band, market, playerId));
            }

            return;
        }

        int land = world.Regions[here].Owner;
        if (threat == 0 && land >= 0 && !world.HostileToLand(band, land) && CampaignAi.ShouldRecover(world, band))
        {
            return;
        }

        if (band.Strength < BandSize && captain.Silver > Reserve + 20)
        {
            UnitType? unit = CheapestFoot(world.RecruitsOf(here));
            if (unit is not null)
            {
                int price = CampaignWorld.RecruitPrice(unit);
                int count = Math.Min(Math.Min(world.Regions[here].Recruits, (captain.Silver - Reserve) / price), BandSize - band.Strength);
                if (count >= 5 && world.RaiseObstacle(captain, unit.Id, count) is null)
                {
                    commands.Add(new RaiseBandCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, CharacterId = captain.Id, Unit = unit.Id, Count = count });
                }
            }
        }

        Army? prey = Prey(world, band);
        if (prey is not null)
        {
            commands.Add(new ArmyPursueCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, ArmyId = band.Id, TargetArmyId = prey.Id });
            return;
        }

        if (band.Employer < 0)
        {
            int owner = world.Regions[here].Owner;
            if (owner >= 0 && world.ContractObstacle(owner, captain) is null)
            {
                commands.Add(new ContractCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, CharacterId = captain.Id, Faction = owner });
                return;
            }

            if (band.Strength >= CampaignWorld.MinContractStrength)
            {
                int court = Nearest(world, band, r => r != here && HiringCourt(world, world.Regions[r].Owner, band));
                if (court >= 0)
                {
                    commands.Add(Move(world, band, court, playerId));
                }
            }

            return;
        }

        int employer = band.Employer;
        Mission? mission = world.MissionOf(captain.Id);
        if (mission is null)
        {
            mission = PickMission(world, band, employer);
            if (mission is not null)
            {
                commands.Add(new TakeMissionCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, CharacterId = captain.Id, MissionId = mission.Id });
                return;
            }
        }
        else if (FollowMission(world, band, mission, playerId, commands))
        {
            return;
        }

        int ownerHere = world.Regions[here].Owner;
        if (ownerHere >= 0 && world.AtWar(employer, ownerHere))
        {
            if (!band.Raiding && (world.Regions[here].Food > 0 || world.Regions[here].Recruits > 0))
            {
                // A band hired for a war strips the enemy's land rather than sitting down to take it.
                commands.Add(new ArmyRaidCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, ArmyId = band.Id });
            }

            return;
        }

        int enemy = Nearest(world, band, r => r != here && world.Regions[r].Owner >= 0 && world.AtWar(employer, world.Regions[r].Owner)
            && !CampaignAi.Outmatched(band.Strength, HostileStrength(world, band, r)));
        if (enemy >= 0)
        {
            commands.Add(Move(world, band, enemy, playerId));
        }
    }

    /// <summary>The nearest open errand of the employer the band is strong enough for; a hired band earns its keep by them.</summary>
    private static Mission? PickMission(CampaignWorld world, Army band, int employer)
    {
        Mission? best = null;
        Fix64 bestCost = Fix64.MaxValue;
        MarchTable? table = null;
        IReadOnlyList<Mission> missions = world.Missions;
        for (int i = 0; i < missions.Count; i++)
        {
            Mission mission = missions[i];
            if (mission.Faction != employer || mission.State != MissionState.Open || mission.Kind == MissionKind.Introduce || band.Strength < mission.Needs
                || band.General < 0 || world.TakeObstacle(world.People[band.General], mission) is not null)
            {
                // An introduction wants a companion, not a column; the rest a contracted band takes when it may.
                continue;
            }

            int goal = CampaignAi.MissionGoal(world, mission);
            if (goal < 0)
            {
                continue;
            }

            int need = mission.Kind switch
            {
                MissionKind.HuntOutlaws => (world.ArmyById(mission.TargetArmy)?.Strength ?? 0) * 5 / 4,
                MissionKind.DriveOut => world.InvaderStrengthAt(employer, mission.Region),
                _ => HostileStrength(world, band, mission.Region),
            };
            if (CampaignAi.Outmatched(band.Strength, need) || (mission.Kind == MissionKind.TakeRegion && band.Strength < CampaignWorld.MinCaptureStrength))
            {
                continue;
            }

            table ??= world.MarchTable(band, band.Node);
            if (table.Reaches(goal) && table.Cost[goal] < bestCost)
            {
                bestCost = table.Cost[goal];
                best = mission;
            }
        }

        return best;
    }

    /// <summary>Closes on a hunted band, or marches to the errand's region and holds there; false when the errand has no goal left.</summary>
    private bool FollowMission(CampaignWorld world, Army band, Mission mission, int playerId, List<SimCommand> commands)
    {
        int goal = CampaignAi.MissionGoal(world, mission);
        if (goal < 0)
        {
            return false;
        }

        if (mission.Kind == MissionKind.HuntOutlaws)
        {
            Army target = world.ArmyById(mission.TargetArmy)!;
            if (target.Node >= 0 && (target.Node == band.Node || world.LinksOf(band.Node).Contains(target.Node)))
            {
                if (band.Pursuing != target.Id)
                {
                    commands.Add(new ArmyPursueCommand { Tick = world.Tick, PlayerId = playerId, Sequence = _sequence++, ArmyId = band.Id, TargetArmyId = target.Id });
                }

                return true;
            }
        }

        if (goal == band.Node || CampaignAi.Outmatched(band.Strength, HostileStrength(world, band, goal)))
        {
            return true;
        }

        commands.Add(Move(world, band, goal, playerId));
        return true;
    }

    /// <summary>An outlaw band standing here or next door that the band outnumbers by a quarter.</summary>
    private static Army? Prey(CampaignWorld world, Army band)
    {
        Army? best = null;
        IReadOnlyList<Army> armies = world.Armies;
        IReadOnlyList<int> links = world.LinksOf(band.Node);
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (!other.IsAlive || !other.Outlaw || other.Node < 0 || CampaignAi.Outmatched(band.Strength, other.Strength * 5 / 4))
            {
                continue;
            }

            if (other.Node != band.Node && !links.Contains(other.Node))
            {
                continue;
            }

            if (best is null || other.Loot > best.Loot)
            {
                best = other;
            }
        }

        return best;
    }

    private static bool HiringCourt(CampaignWorld world, int faction, Army band) =>
        faction >= 0 && world.AtWarWithAnyone(faction) && world.Factions[faction].Silver >= world.ContractPayFor(band, faction) * 10;

    private static int HostileStrength(CampaignWorld world, Army band, int region)
    {
        int total = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (other.IsAlive && other.Id != band.Id && (other.Node == region || (other.Node < 0 && other.EdgeTo == region)) && world.Hostile(other, band))
            {
                total += other.Strength;
            }
        }

        return total;
    }

    /// <summary>The nearest region by march time that passes the test; ties go to the lower index.</summary>
    private static int Nearest(CampaignWorld world, Army band, Func<int, bool> fits)
    {
        int best = -1;
        Fix64 bestCost = Fix64.MaxValue;
        MarchTable table = world.MarchTable(band, band.Node);
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (!table.Reaches(r) || !fits(r))
            {
                continue;
            }

            Fix64 cost = table.Cost[r];
            if (cost < bestCost)
            {
                bestCost = cost;
                best = r;
            }
        }

        return best;
    }

    private static UnitType? CheapestFoot(IReadOnlyList<UnitType> units)
    {
        UnitType? best = null;
        for (int i = 0; i < units.Count; i++)
        {
            UnitType unit = units[i];
            if (unit.Role is UnitRole.Infantry or UnitRole.Spear && (best is null || unit.Stats.Cost < best.Stats.Cost))
            {
                best = unit;
            }
        }

        return best;
    }

    private ArmyMoveCommand Move(CampaignWorld world, Army band, int target, int playerId) => new()
    {
        Tick = world.Tick,
        PlayerId = playerId,
        Sequence = _sequence++,
        ArmyId = band.Id,
        Target = world.RegionData(target).Id,
    };
}
