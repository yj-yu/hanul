using System.Runtime.CompilerServices;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>
/// A field battle: squads of content-defined units take orders, hold formation, close, shoot, strike,
/// lose heart and run. Everything here is integer or <see cref="Fix64"/> math in a fixed order, so the
/// server, every client and every replay compute the same state hash tick after tick.
/// </summary>
public sealed partial class BattleWorld : SimWorld
{
    public const int MeleeCooldownTicks = SimClock.BattleTicksPerSecond;
    public const int RangedCooldownTicks = SimClock.BattleTicksPerSecond * 3;
    public const int MoraleCheckInterval = 10;
    public const int RetargetInterval = 10;
    public const int ChargeTicks = 10;
    private const int GridCellSize = 4;
    private const int ContactCellSize = 2;
    private const int DenseContactCellSize = 1;
    private const int ContactGridMinSoldiers = 2048;
    private const int DrawWinner = 2;

    /// <summary>With both sides still standing but no blow struck for this long, the field is left undecided.</summary>
    public const int StalemateTicks = SimClock.BattleTicksPerSecond * 60;

    // An assault can spend its first minute crossing terrain before reaching the walls.
    private const int SiegeOpeningStalemateTicks = 2 * StalemateTicks;

    /// <summary>How often a marching squad re-plans its route; a stale route is also dropped when its goal moves.</summary>
    public const int ReplanTicks = 60;
    private static readonly Fix64 WaypointReachSquared = Fix64.FromFraction(1, 16);
    private static readonly Fix64 ReplanDriftSquared = Fix64.FromInt(36);

    /// <summary>Upper bound on how far a soldier can move in one tick, including separation pushes.</summary>
    private static readonly Fix64 MaxMovePerTick = Fix64.One;
    private static readonly Fix64 EngageRadius = Fix64.FromInt(3);
    private static readonly Fix64 EngageRadiusSquared = EngageRadius * EngageRadius;
    private static readonly Fix64 MeleeReach = Fix64.FromFraction(6, 5);
    private static readonly Fix64 PointBlank = Fix64.FromInt(2);
    internal static readonly Fix64 PointBlankSquared = PointBlank * PointBlank;
    private static readonly Fix64 SeparationRadius = Fix64.FromFraction(3, 5);
    private static readonly Fix64 SeparationRadiusSquared = SeparationRadius * SeparationRadius;
    private static readonly Fix64 SeparationStrength = Fix64.FromFraction(1, 2);
    private static readonly Fix64 ProjectileSpeedPerTick = Fix64.FromFraction(3, 4);
    private static readonly Fix64 ImpactRadius = Fix64.FromFraction(4, 5);
    private static readonly Fix64 ImpactRadiusSquared = ImpactRadius * ImpactRadius;
    private static readonly Fix64 HitChance = Fix64.FromFraction(3, 5);

    /// <summary>Morale a squad loses each time one of its soldiers is hit by a poisoned dart.</summary>
    private static readonly Fix64 PoisonMoralePenalty = Fix64.Half;
    private static readonly Fix64 ArrivalTolerance = Fix64.FromFraction(1, 4);
    private static readonly Fix64 SlotTolerance = Fix64.FromFraction(1, 10);
    private static readonly Fix64 SlotToleranceSquared = SlotTolerance * SlotTolerance;
    internal const int RoutingMorale = 20;
    private static readonly Fix64 RoutMorale = Fix64.FromInt(RoutingMorale);
    internal const int WaveringMorale = 40;
    private static readonly Fix64 WaverMorale = Fix64.FromInt(WaveringMorale);
    private static readonly Fix64 RoutSpeedMultiplier = Fix64.FromFraction(3, 2);
    private static readonly Fix64 FleeSearchRadius = Fix64.FromInt(12);
    private static readonly Fix64 TrampleRadius = Fix64.FromFraction(4, 5);

    /// <summary>Enemies this close find a hidden squad.</summary>
    public static readonly Fix64 SpotRadius = Fix64.FromInt(3);
    private static readonly Fix64 SpotRadiusSquared = SpotRadius * SpotRadius;
    private static readonly Fix64 HideClearRadius = Fix64.FromInt(10);
    private static readonly Fix64 AmbushContactRadius = Fix64.FromInt(6);

    /// <summary>How long, once in contact, a sprung ambush keeps landing its blows as if from behind.</summary>
    public const int AmbushWindowTicks = SimClock.BattleTicksPerSecond * 5;

    /// <summary>Extra damage a pike (anti-cavalry) soldier deals to a mounted one, horse or elephant.</summary>
    internal const int AntiCavalryBonus = 4;
    private static readonly Fix64 PanicRadius = Fix64.FromInt(12);
    private static readonly Fix64 PanicRadiusSquared = PanicRadius * PanicRadius;
    private static readonly Fix64 PanicPenalty = Fix64.FromInt(6);
    private static readonly Fix64 PressurePenalty = Fix64.FromInt(4);
    private static readonly Fix64 StrainPenalty = Fix64.FromInt(2);
    private static readonly Fix64 RallyRecovery = Fix64.FromInt(3);
    private static readonly Fix64 GeneralRallyBonus = Fix64.FromInt(2);
    private static readonly Fix64 ReformBonus = Fix64.FromInt(2);
    private static readonly Fix64 GeneralAuraRadiusSquared = Fix64.FromInt(64);

    /// <summary>How long after their last blow a general still counts as fighting at the front.</summary>
    public const int FrontWindowTicks = SimClock.BattleTicksPerSecond * 4;

    /// <summary>Morale per check a general fighting at the front gives the squads of their side near them.</summary>
    private static readonly Fix64 FrontMorale = Fix64.One;
    private static readonly Fix64 FrontRadiusSquared = Fix64.FromInt(100);

    /// <summary>Farthest a squad following the banner may keep from its general.</summary>
    private static readonly Fix64 FollowEngageRadius = Fix64.FromInt(4);
    private static readonly Fix64 FollowOffsetMaxSquared = Fix64.FromInt(30 * 30);

    /// <summary>Thirty seconds between 「집결」 shouts.</summary>
    public const int RallyCooldownTicks = SimClock.BattleTicksPerSecond * 30;
    public static readonly Fix64 RallyShoutRadius = Fix64.FromInt(8);
    private static readonly Fix64 RallyShoutRadiusSquared = RallyShoutRadius * RallyShoutRadius;
    private static readonly Fix64 RallyShoutMorale = Fix64.FromInt(15);
    private static readonly Fix64 RallyShoutRalliedMorale = Fix64.FromInt(60);
    private static readonly Fix64 GeneralDeathRadiusSquared = Fix64.FromInt(400);

    /// <summary>A ranged squad backs away once a fighting enemy squad is closer than this share of its range.</summary>
    private static readonly Fix64 SkirmishRangeFraction = Fix64.FromFraction(1, 2);
    private static readonly Fix64 GeneralDeathPenalty = Fix64.FromInt(25);
    private static readonly Fix64 GeneralReachSlack = Fix64.FromFraction(1, 5);
    private static readonly Fix64 SwingCone = Fix64.FromFraction(7, 10);
    private static readonly Fix64 BlockDamageFactor = Fix64.FromFraction(3, 10);
    private static readonly Fix64 StaminaRegenPerTick = Fix64.FromFraction(1, 2);

    private static readonly Fix64 BlockDrainPerTick = Fix64.FromFraction(1, 2);
    private static readonly Fix64 DashCost = Fix64.FromInt(20);
    private static readonly Fix64 SwingCost = Fix64.FromInt(5);

    private const long CasualtyMoraleScale = 260;

    private const int FlourishWardTicks = SimClock.BattleTicksPerSecond * 4;
    private static readonly Fix64 FlourishRallyMorale = Fix64.FromInt(6);
    private static readonly Fix64 FlourishSecondWind = Fix64.FromInt(15);
    public static readonly Fix64 FlourishStingRadius = Fix64.FromInt(3);
    private const int FlourishStingDamage = 10;

    public const int SwingCooldownTicks = 12;
    public const int DashDurationTicks = 6;
    public const int DashCooldownTicks = 40;
    public const int MaxSwingTargets = 6;

    /// <summary>Blows a town gate takes before it gives; a war beast or giant lands four times its attack, like a ram.</summary>
    public const int GateMaxHp = 30000;
    private const int RamFactor = 4;
    private const int SapperFactor = 3;

    /// <summary>Morale the town's squads lose, and the besiegers' squads gain, when the gate gives.</summary>
    public static readonly Fix64 GateFallMorale = Fix64.FromInt(30);

    /// <summary>How close an enemy general must be to be challenged.</summary>
    public static readonly Fix64 DuelChallengeRadius = Fix64.FromInt(10);
    private static readonly Fix64 DuelChallengeRadiusSquared = DuelChallengeRadius * DuelChallengeRadius;

    /// <summary>A duellist at or under this share of his health (percent) yields.</summary>
    public const int DuelYieldPercent = 25;

    /// <summary>A duel with no yield by then ends with honours even.</summary>
    public const int DuelMaxTicks = SimClock.BattleTicksPerSecond * 30;

    /// <summary>Morale the winner's squads gain, and the loser's squads lose, within sight of a duel.</summary>
    public static readonly Fix64 DuelMorale = Fix64.FromInt(20);
    private static readonly Fix64 DuelWitnessRadiusSquared = Fix64.FromInt(25 * 25);
    public const int DuelLoserCooldownTicks = SimClock.BattleTicksPerSecond * 90;
    public const int DuelWinnerCooldownTicks = SimClock.BattleTicksPerSecond * 30;

    private readonly ContentDatabase _content;
    private readonly UnitType[] _unitTypes;
    private readonly (Fix64 Pace, Fix64 Range)[] _soldierGroundStats;
    private readonly int _fieldSize;
    private readonly Fix64 _fieldMax;
    private readonly Battlefield _field;
    private readonly BattleWeather _weather;
    private int _gateHp;
    private int _pendingGateDamage;
    private readonly BattleFire _fire;
    private readonly (int Outer, int Inner)[] _wallSpans;
    private readonly FieldPaths _paths;
    private readonly SpatialGrid _grid;
    private readonly SpatialGrid? _contactGrid;
    private readonly List<int> _queryBuffer = new(256);
    private readonly List<int> _cleaveBuffer = new(64);
    private readonly List<PendingHit> _pendingHits = new(1024);
    private FixVec2[] _tickStartPositions = Array.Empty<FixVec2>();
    private FixVec2[] _tickStartAnchors = Array.Empty<FixVec2>();
    private readonly List<Squad> _routBuffer = new();
    private int[] _slotOwners = Array.Empty<int>();
    private Soldier[] _soldiers;
    private Squad[] _squads;
    private General[] _generals;
    private List<Projectile> _projectiles = new();
    private int _winner = -1;
    private int _lastHurtTick;
    private int _endTick = -1;

    private BattleWorld(BattleSetup setup, UnitType[] unitTypes, Soldier[] soldiers, Squad[] squads, General[] generals)
        : base(setup.Seed)
    {
        _content = setup.Content;
        _unitTypes = unitTypes;
        _fieldSize = setup.FieldSize;
        _fieldMax = Fix64.FromInt(setup.FieldSize);
        _field = setup.Field;
        GuardCart = setup.GuardCart;
        _weather = setup.Weather;
        // Unit stats and weather are fixed for the battle. Select the current ground and climb cost each tick.
        _soldierGroundStats = new (Fix64 Pace, Fix64 Range)[unitTypes.Length * Battlefield.GroundKinds];
        Fix64 weatherRange = WeatherRules.RangeFactor(_weather);
        for (int i = 0; i < unitTypes.Length; i++)
        {
            UnitType unit = unitTypes[i];
            bool mounted = IsMounted(unit);
            Fix64 weatherSpeed = WeatherRules.SpeedFactor(_weather, mounted);
            for (int j = 0; j < Battlefield.GroundKinds; j++)
            {
                Ground ground = (Ground)j;
                _soldierGroundStats[i * Battlefield.GroundKinds + j] =
                    (unit.Stats.SpeedPerTick * Battlefield.SpeedFactor(ground, unit.Traits, mounted) * weatherSpeed,
                     unit.Stats.Range * Battlefield.RangeFactor(ground) * weatherRange);
            }
        }
        GateStartingHp = _field.Count(Ground.Gate) > 0 ? setup.GateHp ?? GateMaxHp : 0;
        _gateHp = GateStartingHp;
        _fire = new BattleFire(_field.Size);
        IsSiege = _field.HasWalls;
        _wallSpans = IsSiege ? new (int Outer, int Inner)[_fieldSize] : Array.Empty<(int Outer, int Inner)>();
        for (int row = 0; row < _wallSpans.Length; row++)
        {
            int outer = -1;
            int inner = -1;
            for (int x = 0; x < _fieldSize; x++)
            {
                if (_field.At(x, row) is Ground.Wall or Ground.Gate)
                {
                    outer = outer < 0 ? x : outer;
                    inner = x + 1;
                }
            }

            _wallSpans[row] = (outer, inner);
        }

        // The thickness at the gate, excluding the towers along the curtain wall.
        int gateRow = _fieldSize / 2;
        int gateInner = WallInsideX(gateRow);
        GateCentre = FixVec2.FromInts(gateInner >= 0 ? gateInner - 1 : gateRow, gateRow);
        OrdinaryGateDamagePercent = (gateInner - WallFaceX(gateRow)) switch
        {
            3 => 70,
            >= 4 => 45,
            _ => 100,
        };
        _posternRows = FindPosternRows();
        _engines = PlaceEngines(setup.Kit);
        _paths = new FieldPaths(_field);
        _soldiers = soldiers;
        _squads = squads;
        _generals = generals;
        _grid = new SpatialGrid(setup.FieldSize, GridCellSize, soldiers.Length, trimEnemyQueries: true);
        int contactCellsPerSide = (setup.FieldSize - 1) / ContactCellSize + 1;
        // Local repulsion benefits from small buckets. Cap their memory by troop count on large, sparse maps.
        if (soldiers.Length >= ContactGridMinSoldiers)
        {
            if ((long)setup.FieldSize * setup.FieldSize <= 32L * soldiers.Length)
                _contactGrid = new SpatialGrid(setup.FieldSize, DenseContactCellSize, soldiers.Length);
            else if ((long)contactCellsPerSide * contactCellsPerSide <= 8L * soldiers.Length)
                _contactGrid = new SpatialGrid(setup.FieldSize, ContactCellSize, soldiers.Length);
        }
    }

    public ContentDatabase Content => _content;

    public int FieldSize => _fieldSize;

    /// <summary>The ground under the battle: woods, hills, water and road per tile.</summary>
    public Battlefield Field => _field;

    /// <summary>The sky over the battle.</summary>
    public BattleWeather Weather => _weather;

    /// <summary>True when the field has a town wall: the left side besieges it and the right side holds it.</summary>
    public bool IsSiege { get; }

    /// <summary>True when a point lies inside the town, behind the wall's inner face; never true without walls.</summary>
    public bool InsideWalls(FixVec2 position)
    {
        int inner = WallInsideX(position.Y.FloorToInt());
        return inner >= 0 && position.X.FloorToInt() >= inner;
    }

    /// <summary>The fires on the field: burning and burnt-out cells of woods.</summary>
    public BattleFire Fires => _fire;

    /// <summary>The middle of the gate (between its two leaves); the field's centre when there are no walls.</summary>
    public FixVec2 GateCentre { get; }

    /// <summary>What is left of the town gate; zero when there is none or it has been battered down.</summary>
    public int GateHp => _gateHp;

    public int GateStartingHp { get; }

    /// <summary>How much of an ordinary hand weapon's damage gets through the gatehouse.</summary>
    public int OrdinaryGateDamagePercent { get; }

    /// <summary>True when the field has a gate and it still stands.</summary>
    public bool GateStands => _gateHp > 0;

    /// <summary>The ground under a point as it is now: a battered-down gate is open road.</summary>
    public Ground GroundAt(FixVec2 position)
    {
        Ground ground = _field.At(position);
        if (ground == Ground.Forest && _fire.IsBurnt(position))
        {
            // The woods are ash: no cover, no hiding, open going.
            return Ground.Open;
        }

        return ground == Ground.Gate && _gateHp <= 0 ? Ground.Road : ground;
    }

    public ReadOnlySpan<Soldier> Soldiers => _soldiers;

    public IReadOnlyList<Squad> Squads => _squads;

    public IReadOnlyList<General> Generals => _generals;

    public ReadOnlySpan<Projectile> Projectiles => _projectiles.ToArray();

    public int ProjectileCount => _projectiles.Count;

    /// <summary>Winner side (0 or 1), 2 for a draw, -1 while the battle runs.</summary>
    public int Winner => _winner;

    public bool IsOver => _winner >= 0;

    /// <summary>Tick during which the battle was decided, or -1 while it is still running.</summary>
    public int EndTick => _endTick;

    public UnitType UnitTypeAt(int unitIndex) => _unitTypes[unitIndex];

    /// <summary>Keep the current standard bearer while they can fight, or hand the flag to the nearest standing soldier.</summary>
    public int StandardBearerOf(Squad squad, int current = -1)
    {
        if (!squad.IsFighting || squad.Alive <= 0)
        {
            return -1;
        }

        int first = squad.FirstSoldier;
        int end = first + squad.SoldierCount;
        if (current >= first && current < end && _soldiers[current].State == SoldierState.Fighting)
        {
            return current;
        }

        int picked = -1;
        Fix64 best = Fix64.MaxValue;
        for (int i = first; i < end; i++)
        {
            ref readonly Soldier candidate = ref _soldiers[i];
            if (candidate.State != SoldierState.Fighting)
            {
                continue;
            }

            Fix64 distance = FixVec2.DistanceSquared(squad.Anchor, candidate.Position);
            if (distance < best)
            {
                picked = i;
                best = distance;
            }
        }

        return picked;
    }

    public UnitType UnitTypeOf(in Soldier soldier) => _unitTypes[soldier.UnitIndex];

    public UnitType UnitTypeOf(Squad squad)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return _unitTypes[squad.UnitIndex];
    }

    /// <summary>Nominal shot distance for a ranged squad standing on this ground in the current weather.</summary>
    public Fix64? RangedReachAt(Squad squad, Ground ground) => UnitTypeOf(squad).Stats.IsRanged
        ? _soldierGroundStats[squad.UnitIndex * Battlefield.GroundKinds + (int)ground].Range
        : null;

    public int AliveCount(int side)
    {
        int count = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            if (_squads[i].Side == side)
            {
                count += _squads[i].Alive;
            }
        }

        return count;
    }

    /// <summary>True while the side has a squad in the fight or a routing squad strong enough to rally.</summary>
    public bool CanStillFight(int side)
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side == side && (squad.IsFighting || CanRally(squad)))
            {
                return true;
            }
        }

        return false;
    }

    public int FightingSquadCount(int side)
    {
        int count = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            if (_squads[i].Side == side && _squads[i].IsFighting)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Whole seconds to recover this much stamina at the normal, unblocked rate.</summary>
    public static int StaminaRecoverySeconds(int amount) => Fix64.Ceiling(
        Fix64.FromInt(Math.Max(0, amount)) / (StaminaRegenPerTick * Fix64.FromInt(SimClock.BattleTicksPerSecond))).FloorToInt();

    internal static int StartingSquadMorale(int unitMorale, int campaignShift) =>
        Math.Clamp(unitMorale + campaignShift, 10, 100);

    public static BattleWorld Create(BattleSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        var unitTypes = new List<UnitType>();
        var unitIndexById = new Dictionary<ContentId, int>();
        int soldierTotal = 0;
        int squadTotal = 0;
        foreach (ArmySetup army in setup.Armies)
        {
            foreach (SquadSetup squad in army.Squads)
            {
                if (squad.Soldiers <= 0)
                {
                    throw new ArgumentException($"Squad of {squad.UnitType} has no soldiers.", nameof(setup));
                }

                if (!unitIndexById.ContainsKey(squad.UnitType))
                {
                    unitIndexById[squad.UnitType] = unitTypes.Count;
                    unitTypes.Add(setup.Content.GetUnit(squad.UnitType));
                }

                soldierTotal += squad.Soldiers;
                squadTotal++;
            }
        }

        var soldiers = new Soldier[soldierTotal];
        var squads = new Squad[squadTotal];
        var generals = new General[setup.Generals.Count];
        var world = new BattleWorld(setup, unitTypes.ToArray(), soldiers, squads, generals);

        for (int i = 0; i < generals.Length; i++)
        {
            GeneralSetup g = setup.Generals[i];
            GeneralStats stats = g.Stats ?? GeneralStats.Default;
            generals[i] = new General
            {
                Id = i,
                Side = (byte)g.Side,
                PlayerId = g.PlayerId,
                Stats = stats,
                FieldCorps = g.FieldCorps,
                LeadSquadId = g.LeadSquadId,
                Position = world.ClampToField(g.Position),
                Facing = g.Facing,
                Hp = stats.Hp,
                Stamina = Fix64.FromInt(stats.MaxStamina),
                State = GeneralState.Alive,
            };
        }

        int soldierId = 0;
        int squadId = 0;
        foreach (ArmySetup army in setup.Armies)
        {
            foreach (SquadSetup squadSetup in army.Squads)
            {
                int unitIndex = unitIndexById[squadSetup.UnitType];
                UnitType unit = unitTypes[unitIndex];
                var squad = new Squad
                {
                    Id = squadId,
                    Side = (byte)army.Side,
                    UnitIndex = unitIndex,
                    FirstSoldier = soldierId,
                    SoldierCount = squadSetup.Soldiers,
                    Alive = squadSetup.Soldiers,
                    AliveAtLastCheck = squadSetup.Soldiers,
                    Veterans = Math.Clamp(squadSetup.Veterans, 0, squadSetup.Soldiers),
                    Order = SquadOrderKind.Hold,
                    Formation = squadSetup.Formation,
                    Width = FormationLayout.WidthFor(squadSetup.Formation, squadSetup.Soldiers),
                    Anchor = world.ClampToField(squadSetup.Position),
                    Facing = squadSetup.Facing,
                    Morale = Fix64.FromInt(StartingSquadMorale(unit.Stats.Morale, army.MoraleShift)),
                    State = SquadState.Steady,
                };
                squad.RefreshFacing();
                squads[squadId] = squad;

                for (int slot = 0; slot < squadSetup.Soldiers; slot++)
                {
                    soldiers[soldierId] = new Soldier
                    {
                        Id = soldierId,
                        SquadId = squadId,
                        Side = (byte)army.Side,
                        UnitIndex = unitIndex,
                        SlotIndex = slot,
                        Position = world.ClampToField(squad.SlotPosition(slot)),
                        Hp = slot < squad.Veterans ? unit.Stats.Hp + unit.Stats.Hp * Veterancy.HpPercent / 100 : unit.Stats.Hp,
                        Cooldown = world.Random.NextInt(0, MeleeCooldownTicks),
                        TargetId = -1,
                        Ammo = unit.Stats.Ammo,
                        MovingTicks = 0,
                        State = SoldierState.Fighting,
                    };
                    soldierId++;
                }

                squadId++;
            }
        }

        return world;
    }

    public override void WriteHash(StateHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        hasher.Add(_content.Fingerprint);
        hasher.Add(_fieldSize);
        hasher.Add(_field.Checksum);
        hasher.Add((byte)_weather);
        hasher.Add(_gateHp);
        hasher.Add(_unitTypes.Length);
        for (int i = 0; i < _unitTypes.Length; i++)
        {
            hasher.Add(_unitTypes[i].Id.Value);
        }

        hasher.Add(_squads.Length);
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            hasher.Add(q.Id);
            hasher.Add(q.Side);
            hasher.Add(q.UnitIndex);
            hasher.Add(q.FirstSoldier);
            hasher.Add(q.SoldierCount);
            hasher.Add(q.Veterans);
            hasher.Add(q.Alive);
            hasher.Add(q.AliveAtLastCheck);
            hasher.Add(q.Rallies);
            hasher.Add(q.Fled);
            hasher.Add(q.ShockLosses);
            hasher.Add(q.FlankHits);
            hasher.Add(q.RearHits);
            hasher.Add(q.Hidden ? 1 : 0);
            hasher.Add(q.Springing ? 1 : 0);
            hasher.Add(q.AmbushTicks);
            hasher.Add(q.Ambushes);
            hasher.Add((int)q.Encirclement);
            hasher.Add(q.TimesEncircled);
            hasher.Add(q.DisorderTicks);
            hasher.Add(q.DisorderedHits);
            hasher.Add(q.FireArrows ? 1 : 0);
            hasher.Add(q.Skirmishing ? 1 : 0);
            hasher.Add(q.BoundTicks);
            hasher.Add(q.BlindTicks);
            hasher.Add((byte)q.Order);
            hasher.Add(q.TargetPosition);
            hasher.Add(q.TargetSquadId);
            hasher.Add((byte)q.Formation);
            hasher.Add(q.Width);
            hasher.Add(q.Anchor);
            hasher.Add(q.Facing);
            hasher.Add(q.Morale);
            hasher.Add((byte)q.State);
            hasher.Add(q.Path.Count);
            for (int w = 0; w < q.Path.Count; w++)
            {
                hasher.Add(q.Path[w]);
            }

            hasher.Add(q.PathIndex);
            hasher.Add(q.PathGoal);
            hasher.Add(q.PathPlannedTick);
        }

        hasher.Add(_generals.Length);
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            hasher.Add(g.Id);
            hasher.Add(g.Side);
            hasher.Add(g.PlayerId);
            if (g.FieldCorps != 0)
            {
                hasher.Add(g.FieldCorps);
                hasher.Add(g.LeadSquadId);
            }
            hasher.Add(g.Stats.Hp);
            hasher.Add(g.Stats.Attack);
            hasher.Add(g.Stats.Defense);
            hasher.Add(g.Stats.Speed);
            hasher.Add(g.Stats.Reach);
            hasher.Add(g.Stats.MaxStamina);
            hasher.Add(g.Stats.Skills.Count);
            foreach (GeneralSkill skill in g.Stats.Skills)
            {
                hasher.Add(skill.Id);
                hasher.Add((byte)skill.Kind);
                hasher.Add(skill.Cooldown);
                hasher.Add(skill.Stamina);
                hasher.Add(skill.Radius);
                hasher.Add(skill.Power);
                hasher.Add(skill.Duration);
                hasher.Add(skill.Rank);
                hasher.Add((byte)skill.Flourish);
            }

            hasher.Add(g.Position);
            hasher.Add(g.Facing);
            hasher.Add(g.Hp);
            hasher.Add(g.Stamina);
            hasher.Add(g.AttackCooldown);
            hasher.Add(g.DashTicks);
            hasher.Add(g.DashCooldown);
            hasher.Add(g.Blocking);
            hasher.Add((byte)g.State);
            hasher.Add(g.Kills);
            hasher.Add(g.RallyCooldown);
            hasher.Add(g.RallyShouts);
            hasher.Add(g.FrontTicks);
            for (int k = 0; k < General.MaxSkills; k++)
            {
                hasher.Add(g.SkillCooldowns[k]);
            }

            hasher.Add(g.SkillCasts);
            hasher.Add(g.DuelWith);
            hasher.Add(g.DuelTicks);
            hasher.Add(g.DuelCooldown);
            hasher.Add(g.DuelsWon);
            hasher.Add(g.DuelsLost);
            hasher.Add(g.PendingMove);
            hasher.Add(g.PendingAim);
            hasher.Add((byte)g.PendingButtons);
        }

        hasher.Add(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            hasher.Add(s.Id);
            hasher.Add(s.SquadId);
            hasher.Add(s.Side);
            hasher.Add(s.UnitIndex);
            hasher.Add(s.SlotIndex);
            hasher.Add(s.Position);
            hasher.Add(s.Hp);
            hasher.Add(s.Cooldown);
            hasher.Add(s.TargetId);
            hasher.Add(s.Ammo);
            hasher.Add(s.MovingTicks);
            hasher.Add((byte)s.State);
        }

        hasher.Add(_projectiles.Count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            hasher.Add(p.ShooterId);
            hasher.Add(p.Side);
            hasher.Add(p.Origin);
            hasher.Add(p.Target);
            hasher.Add(p.TotalTicks);
            hasher.Add(p.TicksLeft);
            hasher.Add(p.Attack);
            hasher.Add(p.Flaming ? 1 : 0);
        }

        _fire.Hash(hasher);
        HashEngines(hasher);
        HashSpells(hasher);
        HashEngineShots(hasher);
        HashSortiePassages(hasher);
        HashGateBrace(hasher);
        HashChargeBreak(hasher);

        hasher.Add(_winner);
        hasher.Add(_lastHurtTick);
        hasher.Add(_endTick);
        if (GuardCart)
        {
            hasher.Add(CartDamage == 0 ? CartTag : DamagedCartTag);
            hasher.Add(CartDangerTicks);
            if (CartDamage > 0) hasher.Add(CartDamage);
        }
    }

    private static void WriteSkills(SimWriter writer, IReadOnlyList<GeneralSkill> skills)
    {
        writer.WriteInt32(skills.Count);
        foreach (GeneralSkill skill in skills)
        {
            writer.WriteString(skill.Id);
            writer.WriteByte((byte)skill.Kind);
            writer.WriteString(skill.Names.Ko);
            writer.WriteString(skill.Names.En);
            writer.WriteInt32(skill.Cooldown);
            writer.WriteInt32(skill.Stamina);
            writer.WriteFix64(skill.Radius);
            writer.WriteInt32(skill.Power);
            writer.WriteInt32(skill.Duration);
            writer.WriteInt32(skill.Rank);
            writer.WriteBool(skill.Path is not null);
            if (skill.Path is not null)
            {
                writer.WriteString(skill.Path.Ko);
                writer.WriteString(skill.Path.En);
            }

            writer.WriteByte((byte)skill.Flourish);
        }
    }

    private static GeneralSkill[] ReadSkills(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > General.MaxSkills)
        {
            throw new InvalidDataException($"Snapshot general carries {count} skills.");
        }

        var skills = new GeneralSkill[count];
        for (int i = 0; i < count; i++)
        {
            skills[i] = new GeneralSkill
            {
                Id = reader.ReadString(),
                Kind = (GeneralSkillKind)reader.ReadByte(),
                Names = new LocalizedText { Ko = reader.ReadString(), En = reader.ReadString() },
                Cooldown = reader.ReadInt32(),
                Stamina = reader.ReadInt32(),
                Radius = reader.ReadFix64(),
                Power = reader.ReadInt32(),
                Duration = reader.ReadInt32(),
            };
            skills[i] = skills[i] with
            {
                Rank = reader.ReadInt32(),
                Path = reader.ReadBool() ? new LocalizedText { Ko = reader.ReadString(), En = reader.ReadString() } : null,
            };
            skills[i] = skills[i] with { Flourish = (SkillFlourish)reader.ReadByte() };
        }

        return skills;
    }

    public override void Save(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SaveHeader(writer);
        writer.WriteUInt64(_content.Fingerprint);
        writer.WriteInt32(_fieldSize);
        _field.Write(writer);
        writer.WriteByte((byte)_weather);
        writer.WriteInt32(_gateHp);
        writer.WriteInt32(_unitTypes.Length);
        for (int i = 0; i < _unitTypes.Length; i++)
        {
            writer.WriteString(_unitTypes[i].Id.Value);
        }

        writer.WriteInt32(_squads.Length);
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            writer.WriteInt32(q.Id);
            writer.WriteByte(q.Side);
            writer.WriteInt32(q.UnitIndex);
            writer.WriteInt32(q.FirstSoldier);
            writer.WriteInt32(q.SoldierCount);
            writer.WriteInt32(q.Alive);
            writer.WriteInt32(q.AliveAtLastCheck);
            writer.WriteInt32(q.Rallies);
            writer.WriteInt32(q.Fled);
            writer.WriteInt32(q.ShockLosses);
            writer.WriteInt32(q.FlankHits);
            writer.WriteInt32(q.RearHits);
            writer.WriteBool(q.Hidden);
            writer.WriteBool(q.Springing);
            writer.WriteInt32(q.AmbushTicks);
            writer.WriteInt32(q.Ambushes);
            writer.WriteByte((byte)q.Encirclement);
            writer.WriteInt32(q.TimesEncircled);
            writer.WriteInt32(q.DisorderTicks);
            writer.WriteInt32(q.DisorderedHits);
            writer.WriteBool(q.FireArrows);
            writer.WriteByte(q.Skirmishing ? (byte)1 : (byte)0);
            writer.WriteInt32(q.BoundTicks);
            writer.WriteInt32(q.BlindTicks);
            writer.WriteByte((byte)q.Order);
            writer.WriteFixVec2(q.TargetPosition);
            writer.WriteInt32(q.TargetSquadId);
            writer.WriteByte((byte)q.Formation);
            writer.WriteInt32(q.Width);
            writer.WriteFixVec2(q.Anchor);
            writer.WriteFix64(q.Facing);
            writer.WriteFix64(q.Morale);
            writer.WriteByte((byte)q.State);
            writer.WriteInt32(q.Path.Count);
            for (int w = 0; w < q.Path.Count; w++)
            {
                writer.WriteFixVec2(q.Path[w]);
            }

            writer.WriteInt32(q.PathIndex);
            writer.WriteFixVec2(q.PathGoal);
            writer.WriteInt32(q.PathPlannedTick);
        }

        writer.WriteInt32(_generals.Length);
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            writer.WriteInt32(g.Id);
            writer.WriteByte(g.Side);
            writer.WriteInt32(g.PlayerId);
            writer.WriteInt32(g.Stats.Hp);
            writer.WriteInt32(g.Stats.Attack);
            writer.WriteInt32(g.Stats.Defense);
            writer.WriteFix64(g.Stats.Speed);
            writer.WriteFix64(g.Stats.Reach);
            writer.WriteInt32(g.Stats.MaxStamina);
            WriteSkills(writer, g.Stats.Skills);
            writer.WriteFixVec2(g.Position);
            writer.WriteFix64(g.Facing);
            writer.WriteInt32(g.Hp);
            writer.WriteFix64(g.Stamina);
            writer.WriteInt32(g.AttackCooldown);
            writer.WriteInt32(g.DashTicks);
            writer.WriteInt32(g.DashCooldown);
            writer.WriteBool(g.Blocking);
            writer.WriteByte((byte)g.State);
            writer.WriteInt32(g.Kills);
            writer.WriteInt32(g.RallyCooldown);
            writer.WriteInt32(g.RallyShouts);
            writer.WriteInt32(g.FrontTicks);
            for (int k = 0; k < General.MaxSkills; k++)
            {
                writer.WriteInt32(g.SkillCooldowns[k]);
            }

            writer.WriteInt32(g.SkillCasts);
            writer.WriteInt32(g.DuelWith);
            writer.WriteInt32(g.DuelTicks);
            writer.WriteInt32(g.DuelCooldown);
            writer.WriteInt32(g.DuelsWon);
            writer.WriteInt32(g.DuelsLost);
            writer.WriteFixVec2(g.PendingMove);
            writer.WriteFixVec2(g.PendingAim);
            writer.WriteByte((byte)g.PendingButtons);
        }

        writer.WriteInt32(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            writer.WriteInt32(s.Id);
            writer.WriteInt32(s.SquadId);
            writer.WriteByte(s.Side);
            writer.WriteInt32(s.UnitIndex);
            writer.WriteInt32(s.SlotIndex);
            writer.WriteFixVec2(s.Position);
            writer.WriteInt32(s.Hp);
            writer.WriteInt32(s.Cooldown);
            writer.WriteInt32(s.TargetId);
            writer.WriteInt32(s.Ammo);
            writer.WriteInt32(s.MovingTicks);
            writer.WriteByte((byte)s.State);
        }

        writer.WriteInt32(_projectiles.Count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            writer.WriteInt32(p.ShooterId);
            writer.WriteByte(p.Side);
            writer.WriteFixVec2(p.Origin);
            writer.WriteFixVec2(p.Target);
            writer.WriteInt32(p.TotalTicks);
            writer.WriteInt32(p.TicksLeft);
            writer.WriteInt32(p.Attack);
            writer.WriteBool(p.Flaming);
        }

        _fire.Write(writer);
        WriteEngines(writer);

        writer.WriteInt32(_winner);
        writer.WriteInt32(_lastHurtTick);
        writer.WriteInt32(_endTick);
        WriteSpells(writer);
        WriteEngineShots(writer);
        WriteSortiePassages(writer);
        WriteGateBrace(writer);
        WriteFieldOfficers(writer);
        WriteChargeBreak(writer);
        WriteChargeBreakSources(writer);
        if (GuardCart)
        {
            writer.WriteUInt32(CartDamage == 0 ? CartTag : DamagedCartTag);
            writer.WriteInt32(CartDangerTicks);
            if (CartDamage > 0) writer.WriteByte((byte)CartDamage);
        }
        WriteTechniqueTallies(writer);
    }

    public override void Load(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        LoadHeader(reader);
        ulong fingerprint = reader.ReadUInt64();
        if (fingerprint != _content.Fingerprint && fingerprint != _content.FingerprintBeforePracticeAlternatives)
        {
            throw new InvalidDataException("Snapshot was recorded with different content.");
        }

        int fieldSize = reader.ReadInt32();
        if (fieldSize != _fieldSize)
        {
            throw new InvalidDataException($"Snapshot field size {fieldSize} does not match {_fieldSize}.");
        }

        Battlefield field = Battlefield.Read(reader);
        if (field.Checksum != _field.Checksum)
        {
            throw new InvalidDataException("Snapshot was recorded on a different battlefield.");
        }

        var weather = (BattleWeather)reader.ReadByte();
        if (weather != _weather)
        {
            throw new InvalidDataException($"Snapshot was recorded under {weather}, not {_weather}.");
        }

        int gateHp = reader.ReadInt32();

        int unitCount = reader.ReadInt32();
        if (unitCount != _unitTypes.Length)
        {
            throw new InvalidDataException("Snapshot unit type table does not match this battle.");
        }

        for (int i = 0; i < unitCount; i++)
        {
            string id = reader.ReadString();
            if (id != _unitTypes[i].Id.Value)
            {
                throw new InvalidDataException($"Snapshot unit type {id} does not match {_unitTypes[i].Id}.");
            }
        }

        int squadCount = reader.ReadInt32();
        var squads = new Squad[squadCount];
        for (int i = 0; i < squadCount; i++)
        {
            var q = new Squad
            {
                Id = reader.ReadInt32(),
                Side = reader.ReadByte(),
                UnitIndex = reader.ReadInt32(),
                FirstSoldier = reader.ReadInt32(),
                SoldierCount = reader.ReadInt32(),
            };
            q.Alive = reader.ReadInt32();
            q.AliveAtLastCheck = reader.ReadInt32();
            q.Rallies = reader.ReadInt32();
            q.Fled = reader.ReadInt32();
            q.ShockLosses = reader.ReadInt32();
            q.FlankHits = reader.ReadInt32();
            q.RearHits = reader.ReadInt32();
            q.Hidden = reader.ReadBool();
            q.Springing = reader.ReadBool();
            q.AmbushTicks = reader.ReadInt32();
            q.Ambushes = reader.ReadInt32();
            q.Encirclement = (Encirclement)reader.ReadByte();
            q.TimesEncircled = reader.ReadInt32();
            q.DisorderTicks = reader.ReadInt32();
            q.DisorderedHits = reader.ReadInt32();
            q.FireArrows = reader.ReadBool();
            q.Skirmishing = reader.ReadByte() != 0;
            q.BoundTicks = reader.ReadInt32();
            q.BlindTicks = reader.ReadInt32();
            q.Order = (SquadOrderKind)reader.ReadByte();
            q.TargetPosition = reader.ReadFixVec2();
            q.TargetSquadId = reader.ReadInt32();
            q.Formation = (FormationKind)reader.ReadByte();
            q.Width = reader.ReadInt32();
            q.Anchor = reader.ReadFixVec2();
            q.Facing = reader.ReadFix64();
            q.Morale = reader.ReadFix64();
            q.State = (SquadState)reader.ReadByte();
            int waypoints = reader.ReadInt32();
            if (waypoints < 0 || waypoints > _fieldSize * _fieldSize)
            {
                throw new InvalidDataException($"Squad {q.Id} has {waypoints} waypoints in the snapshot.");
            }

            for (int w = 0; w < waypoints; w++)
            {
                q.Path.Add(reader.ReadFixVec2());
            }

            q.PathIndex = reader.ReadInt32();
            q.PathGoal = reader.ReadFixVec2();
            q.PathPlannedTick = reader.ReadInt32();
            q.RefreshFacing();
            squads[i] = q;
        }

        int generalCount = reader.ReadInt32();
        var generals = new General[generalCount];
        for (int i = 0; i < generalCount; i++)
        {
            int id = reader.ReadInt32();
            byte side = reader.ReadByte();
            int playerId = reader.ReadInt32();
            var stats = new GeneralStats
            {
                Hp = reader.ReadInt32(),
                Attack = reader.ReadInt32(),
                Defense = reader.ReadInt32(),
                Speed = reader.ReadFix64(),
                Reach = reader.ReadFix64(),
                MaxStamina = reader.ReadInt32(),
                Skills = ReadSkills(reader),
            };
            var g = new General { Id = id, Side = side, PlayerId = playerId, Stats = stats };
            g.Position = reader.ReadFixVec2();
            g.Facing = reader.ReadFix64();
            g.Hp = reader.ReadInt32();
            g.Stamina = reader.ReadFix64();
            g.AttackCooldown = reader.ReadInt32();
            g.DashTicks = reader.ReadInt32();
            g.DashCooldown = reader.ReadInt32();
            g.Blocking = reader.ReadBool();
            g.State = (GeneralState)reader.ReadByte();
            g.Kills = reader.ReadInt32();
            g.RallyCooldown = reader.ReadInt32();
            g.RallyShouts = reader.ReadInt32();
            g.FrontTicks = reader.ReadInt32();
            for (int k = 0; k < General.MaxSkills; k++)
            {
                g.SkillCooldowns[k] = reader.ReadInt32();
            }

            g.SkillCasts = reader.ReadInt32();
            g.DuelWith = reader.ReadInt32();
            g.DuelTicks = reader.ReadInt32();
            g.DuelCooldown = reader.ReadInt32();
            g.DuelsWon = reader.ReadInt32();
            g.DuelsLost = reader.ReadInt32();
            g.PendingMove = reader.ReadFixVec2();
            g.PendingAim = reader.ReadFixVec2();
            g.PendingButtons = (GeneralButtons)reader.ReadByte();
            generals[i] = g;
        }

        int soldierCount = reader.ReadInt32();
        var soldiers = new Soldier[soldierCount];
        for (int i = 0; i < soldierCount; i++)
        {
            soldiers[i] = new Soldier
            {
                Id = reader.ReadInt32(),
                SquadId = reader.ReadInt32(),
                Side = reader.ReadByte(),
                UnitIndex = reader.ReadInt32(),
                SlotIndex = reader.ReadInt32(),
                Position = reader.ReadFixVec2(),
                Hp = reader.ReadInt32(),
                Cooldown = reader.ReadInt32(),
                TargetId = reader.ReadInt32(),
                Ammo = reader.ReadInt32(),
                MovingTicks = reader.ReadInt32(),
                State = (SoldierState)reader.ReadByte(),
            };
        }

        int projectileCount = reader.ReadInt32();
        var projectiles = new List<Projectile>(projectileCount);
        for (int i = 0; i < projectileCount; i++)
        {
            projectiles.Add(new Projectile
            {
                ShooterId = reader.ReadInt32(),
                Side = reader.ReadByte(),
                Origin = reader.ReadFixVec2(),
                Target = reader.ReadFixVec2(),
                TotalTicks = reader.ReadInt32(),
                TicksLeft = reader.ReadInt32(),
                Attack = reader.ReadInt32(),
                Flaming = reader.ReadBool(),
            });
        }

        _fire.Read(reader);
        ReadEngines(reader);

        _squads = squads;
        _generals = generals;
        _soldiers = soldiers;
        _projectiles = projectiles;
        _gateHp = gateHp;
        _winner = reader.ReadInt32();
        _lastHurtTick = reader.ReadInt32();
        _endTick = reader.ReadInt32();
        ReadSpells(reader);
        _gateBraceBuilt = false;
        _gateBraceHp = 0;
        ClearGateBraceWork();
        GuardCart = false;
        CartDangerTicks = 0;
        CartDamage = 0;
        ReadBattleExtensions(reader);
    }

    private void ReadBattleExtensions(SimReader reader)
    {
        if (reader.EndOfData)
        {
            return;
        }

        uint tag = reader.ReadUInt32();
        if (tag == EngineShotSnapshotTag)
        {
            ReadEngineShots(reader);
            if (reader.EndOfData)
            {
                return;
            }

            tag = reader.ReadUInt32();
        }

        if (tag == SortiePassageSnapshotTag)
        {
            ReadSortiePassages(reader);
            if (reader.EndOfData)
            {
                return;
            }

            tag = reader.ReadUInt32();
        }

        if (tag == GateBraceSnapshotTag)
        {
            ReadGateBrace(reader);
            if (reader.EndOfData)
            {
                return;
            }

            tag = reader.ReadUInt32();
        }

        if (tag == FieldOfficersSnapshotTag)
        {
            ReadFieldOfficers(reader);
            if (reader.EndOfData)
                return;
            tag = reader.ReadUInt32();
        }

        if (tag == ChargeBreakSnapshotTag)
        {
            ReadChargeBreak(reader);
            if (reader.EndOfData)
                return;
            tag = reader.ReadUInt32();
        }

        if (tag == ChargeBreakSourceSnapshotTag)
        {
            ReadChargeBreakSources(reader);
            if (reader.EndOfData)
                return;
            tag = reader.ReadUInt32();
        }

        if (tag is CartTag or DamagedCartTag)
        {
            GuardCart = true;
            CartDangerTicks = reader.ReadInt32();
            if ((uint)CartDangerTicks > CartLossTicks) throw new InvalidDataException("Invalid wagon clock.");
            // A legacy clock alone is not evidence of lost cargo.
            if (tag == DamagedCartTag)
            {
                CartDamage = reader.ReadByte();
                if (CartDamage is < 1 or > MaxCartDamage) throw new InvalidDataException("Invalid wagon damage.");
            }
            if (reader.EndOfData) return;
            tag = reader.ReadUInt32();
        }

        if (tag is not (TechniqueTallySnapshotTag or TechniqueTreatmentSnapshotTag or TechniqueMoraleSnapshotTag
            or TechniqueTriageSnapshotTag or TechniqueChargeSnapshotTag))
        {
            throw new InvalidDataException("Unknown battle snapshot extension.");
        }

        ReadTechniqueTallies(reader, tag);
    }

    protected override void Apply(SimCommand command)
    {
        switch (command)
        {
            case SquadOrderCommand order:
            {
                Squad squad = RequireSquad(order.SquadId);
                if (order.Order == SquadOrderKind.Extract)
                {
                    if (!IsSiege && squad.IsFighting)
                    {
                        squad.Order = SquadOrderKind.Extract;
                        squad.TargetPosition = new FixVec2(squad.Side == 0 ? Fix64.Zero : _fieldMax, squad.Anchor.Y);
                        squad.TargetSquadId = -1;
                        squad.ClearPath();
                    }
                    break;
                }

                if (order.Order == SquadOrderKind.BraceGate)
                {
                    StartGateBrace(squad);
                    break;
                }

                if (squad.Id == _gateBraceSquadId)
                {
                    ClearGateBraceWork();
                }

                if (order.Order is SquadOrderKind.BurnEngine or SquadOrderKind.SabotageEngine)
                {
                    ApplyEngineTarget(squad, order.Order, order.TargetSquadId, order.SortieExitRow);
                    break;
                }

                if (order.Order == SquadOrderKind.RecallSortie)
                {
                    if (CanRecallSortie(squad))
                    {
                        squad.Order = SquadOrderKind.RecallSortie;
                        squad.ClearPath();
                    }

                    break;
                }

                if (order.Order == SquadOrderKind.Follow)
                {
                    // The banner is the general of the squad's side that the ordering player leads (any of the side's otherwise).
                    int banner = BannerFor(squad.Side, order.PlayerId);
                    if (banner < 0 || order.TargetPosition.LengthSquared > FollowOffsetMaxSquared)
                    {
                        break;
                    }

                    squad.Order = SquadOrderKind.Follow;
                    squad.TargetPosition = order.TargetPosition;
                    squad.TargetSquadId = banner;
                    squad.ClearPath();
                    break;
                }

                FixVec2 destination = order.Order == SquadOrderKind.MoveTo
                    ? MarchDestination(order.TargetPosition, squad.Anchor)
                    : ClampToField(order.TargetPosition);
                squad.Order = order.Order > SquadOrderKind.Follow ? SquadOrderKind.Hold : order.Order;
                squad.TargetPosition = destination;
                squad.TargetSquadId = order.TargetSquadId >= 0 && order.TargetSquadId < _squads.Length ? order.TargetSquadId : -1;
                squad.ClearPath();
                break;
            }

            case SquadFormationCommand formation:
            {
                Squad squad = RequireSquad(formation.SquadId);
                if (formation.Formation > FormationKind.Wedge)
                {
                    break;
                }

                squad.Formation = formation.Formation;
                squad.Width = FormationLayout.WidthFor(formation.Formation, squad.SoldierCount);
                break;
            }

            case SquadFireCommand fire:
            {
                Squad squad = RequireSquad(fire.SquadId);
                squad.FireArrows = fire.Fire && _unitTypes[squad.UnitIndex].Stats.IsRanged;
                break;
            }

            case SiegeEngineOrderCommand engine:
                ApplyEngineOrder(engine);
                break;

            case SquadFaceCommand face:
            {
                Squad squad = RequireSquad(face.SquadId);
                squad.Facing = face.Facing;
                break;
            }

            case SquadCastCommand cast:
            {
                Squad squad = RequireSquad(cast.SquadId);
                if (_unitTypes[squad.UnitIndex].Spell is not null)
                {
                    squad.CastOrdered = true;
                    squad.CastTarget = ClampToField(cast.Target);
                }

                break;
            }

            case GeneralInputCommand input:
            {
                General general = RequireGeneral(input.GeneralId);
                general.PendingMove = input.Move;
                general.PendingAim = input.Aim;
                general.PendingButtons = input.Buttons;
                break;
            }

            default:
                throw new InvalidOperationException($"BattleWorld cannot apply {command.GetType().Name}.");
        }
    }

    protected override void Step()
    {
        if (_winner >= 0)
        {
            return;
        }

        _grid.Rebuild(_soldiers);
        _contactGrid?.Rebuild(_soldiers);
        SnapshotPositions();
        UpdateCover();

        for (int i = 0; i < _squads.Length; i++)
        {
            UpdateSquad(_squads[i]);
        }

        for (int i = 0; i < _generals.Length; i++)
        {
            UpdateGeneral(_generals[i]);
        }

        // Every soldier decides from where everyone stood when the tick began and all blows land at the
        // end, so update order cannot favour either side.
        for (int i = 0; i < _soldiers.Length; i++)
        {
            UpdateSoldier(i);
        }

        UpdateProjectiles();
        if (Tick % SimClock.BattleTicksPerSecond == 0 && _fire.Any)
        {
            BurnSoldiers();
            _fire.Spread(_field, _weather, Random);
        }

        UpdateEngines();
        UpdateSpells();
        ApplyPendingHits();
        FinishExtractions();
        CompleteTechniqueTallies();
        UpdateDuels();

        if ((Tick + 1) % MoraleCheckInterval == 0)
        {
            UpdateMorale();
        }

        AdvanceGateBraceWork();
        CheckWinner();
    }

    /// <summary>
    /// Who lies hidden this tick, judged for every squad before anyone moves so neither side reads the other's change
    /// first. A squad holding still in woods with no enemy close drops out of sight; an enemy that walks within
    /// <see cref="SpotRadius"/> finds it. A hidden squad ordered to attack, or one whose men struck last tick, springs
    /// its ambush: for the first <see cref="AmbushWindowTicks"/> of contact its blows land as if from behind.
    /// </summary>
    private void UpdateCover()
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.AmbushTicks > 0)
            {
                // The surprise lasts for the first seconds of contact, however long the rush out of the trees takes;
                // a squad called back loses it.
                if (squad.Order != SquadOrderKind.Attack || !squad.IsFighting)
                {
                    squad.AmbushTicks = 0;
                }
                else if (NearestEnemySoldier(squad.Anchor, squad.Side, AmbushContactRadius) >= 0)
                {
                    squad.AmbushTicks--;
                }
            }

            if (squad.Hidden && (squad.Order == SquadOrderKind.Attack || squad.Springing))
            {
                squad.Hidden = false;
                squad.Springing = false;
                squad.AmbushTicks = AmbushWindowTicks;
                squad.Ambushes++;
                continue;
            }

            squad.Springing = false;
            bool coverable = squad.IsFighting && Covers(squad) && !_fire.IsBurning(squad.Anchor);
            if (!coverable)
            {
                squad.Hidden = false;
            }
            else if (squad.Hidden)
            {
                squad.Hidden = NearestEnemySoldier(squad.Anchor, squad.Side, SpotRadius) < 0;
            }
            else
            {
                squad.Hidden = squad.AmbushTicks == 0 && NearestEnemySoldier(squad.Anchor, squad.Side, HideClearRadius) < 0;
            }
        }
    }

    /// <summary>
    /// Whether the squad's ground and order let it drop out of sight: holding still in woods, or for the forest-born
    /// also on the march through them; the marsh-born hide in reeds as others hide in trees.
    /// </summary>
    private bool Covers(Squad squad)
    {
        UnitTraits traits = _unitTypes[squad.UnitIndex].Traits;
        bool still = squad.Order == SquadOrderKind.Hold;
        bool marching = squad.Order == SquadOrderKind.MoveTo;
        return GroundAt(squad.Anchor) switch
        {
            Ground.Forest => still || (marching && (traits & UnitTraits.ForestBorn) != 0),
            Ground.Marsh => (traits & UnitTraits.MarshBorn) != 0 && (still || marching),
            _ => false,
        };
    }

    /// <summary>Whether soldiers of <paramref name="side"/> can see this soldier from <paramref name="distanceSquared"/> away.</summary>
    private bool CanSee(int soldier, Fix64 distanceSquared) =>
        !_squads[_soldiers[soldier].SquadId].Hidden || distanceSquared <= SpotRadiusSquared;

    private void SnapshotPositions()
    {
        if (_tickStartPositions.Length != _soldiers.Length)
        {
            _tickStartPositions = new FixVec2[_soldiers.Length];
        }

        for (int i = 0; i < _soldiers.Length; i++)
        {
            _tickStartPositions[i] = _soldiers[i].Position;
        }

        if (_tickStartAnchors.Length != _squads.Length)
        {
            _tickStartAnchors = new FixVec2[_squads.Length];
        }

        for (int i = 0; i < _squads.Length; i++)
        {
            _tickStartAnchors[i] = _squads[i].Anchor;
        }
    }

    /// <summary>Where another squad stood when the tick began, so squad update order favours neither side.</summary>
    private FixVec2 TickStartAnchor(Squad other) => _tickStartAnchors[other.Id];

    private Squad RequireSquad(int squadId)
    {
        if (squadId < 0 || squadId >= _squads.Length)
        {
            throw new InvalidOperationException($"Unknown squad {squadId}.");
        }

        return _squads[squadId];
    }

    private General RequireGeneral(int generalId)
    {
        if (generalId < 0 || generalId >= _generals.Length)
        {
            throw new InvalidOperationException($"Unknown general {generalId}.");
        }

        return _generals[generalId];
    }

    private void UpdateSquad(Squad squad)
    {
        squad.Skirmishing = false;
        if (squad.ChargeBreakTicks > 0 && --squad.ChargeBreakTicks == 0)
            squad.ChargeBreakSource = null;
        if (squad.BoundTicks > 0)
        {
            squad.BoundTicks--;
        }

        if (squad.BlindTicks > 0)
        {
            squad.BlindTicks--;
        }

        if (squad.DisorderTicks > 0)
        {
            squad.DisorderTicks--;
        }

        if (!squad.IsFighting)
        {
            return;
        }

        UnitType unit = _unitTypes[squad.UnitIndex];
        bool mounted = IsMounted(unit);
        Ground anchorGround = GroundAt(squad.Anchor);
        Fix64 speed = unit.Stats.SpeedPerTick * Battlefield.SpeedFactor(anchorGround, unit.Traits, mounted)
            * WeatherRules.SpeedFactor(_weather, mounted) * Flanking.SpeedFactor(squad.Formation) * ClimbFactor(squad.Side, squad.Anchor, anchorGround);

        switch (squad.Order)
        {
            case SquadOrderKind.Extract:
                squad.Facing = squad.Side == 0 ? Fix64.Pi : Fix64.Zero;
                break;

            case SquadOrderKind.BurnEngine:
            case SquadOrderKind.SabotageEngine:
            case SquadOrderKind.RecallSortie:
                UpdateEngineTarget(squad, unit, mounted, speed);
                break;

            case SquadOrderKind.MoveTo:
            {
                FixVec2 delta = squad.TargetPosition - squad.Anchor;
                Fix64 distance = delta.Length;
                if (distance <= ArrivalTolerance && (!_field.HasCliffs || _paths.CliffsClear(squad.Anchor, squad.TargetPosition)))
                {
                    squad.Anchor = squad.TargetPosition;
                    squad.Order = SquadOrderKind.Hold;
                    squad.ClearPath();
                }
                else
                {
                    FixVec2 heading = Steer(squad, squad.TargetPosition, mounted) - squad.Anchor;
                    Fix64 leg = heading.Length;
                    if (leg.Raw > 0)
                    {
                        Fix64 step = Fix64.Min(speed, leg);
                        FixVec2 next = ClampToField(AvoidCliffs(squad.Anchor, squad.Anchor + heading * (step / leg)));
                        squad.Facing = heading.Angle();
                        if (_gateHp <= 0 || _field.At(next) != Ground.Gate)
                        {
                            // A shut gate stops the squad's line at its face; the men at the front hack at it.
                            squad.Anchor = next;
                        }
                    }
                }

                break;
            }

            case SquadOrderKind.Attack:
            {
                Squad? target = ResolveAttackTarget(squad);
                if (target is null)
                {
                    squad.Order = SquadOrderKind.Hold;
                    break;
                }

                if (!unit.Stats.IsRanged && (unit.Traits & UnitTraits.Swift) == 0
                    && (target.State == SquadState.Routing || (target.Order == SquadOrderKind.Retreat && target.IsFighting)))
                {
                    // Running after men who fall back strings a squad out: a feigned retreat waits for exactly this.
                    // The swift run down a fleeing enemy without losing their ranks.
                    squad.DisorderTicks = Stratagems.DisorderWindowTicks;
                }

                bool firing = unit.Stats.IsRanged && HasAmmunition(squad);
                if (firing && TrySkirmish(squad, unit, speed))
                {
                    break;
                }

                FixVec2 delta = TickStartAnchor(target) - squad.Anchor;
                Fix64 distance = delta.Length;
                Fix64 standOff = firing ? unit.Stats.Range * Fix64.FromFraction(4, 5) : MeleeReach;
                if (distance > standOff)
                {
                    // Straight at the enemy when the way is clear; otherwise along the route to the ford or around the bog.
                    FixVec2 heading = Steer(squad, TickStartAnchor(target), mounted) - squad.Anchor;
                    Fix64 leg = heading.Length;
                    bool direct = squad.PathIndex >= squad.Path.Count;
                    Fix64 step = Fix64.Min(speed, direct ? distance - standOff : leg);
                    if (leg.Raw > 0)
                    {
                        squad.Anchor = ClampToField(AvoidCliffs(squad.Anchor, squad.Anchor + heading * (step / leg)));
                    }
                }

                if (distance.Raw > 0)
                {
                    squad.Facing = delta.Angle();
                }

                break;
            }

            case SquadOrderKind.Follow:
            {
                if (squad.TargetSquadId < 0 || squad.TargetSquadId >= _generals.Length || !_generals[squad.TargetSquadId].IsAlive)
                {
                    squad.Order = SquadOrderKind.Hold;
                    squad.TargetSquadId = -1;
                    squad.ClearPath();
                    break;
                }

                FixVec2 goal = ClampToField(_generals[squad.TargetSquadId].Position + squad.TargetPosition);
                FixVec2 delta = goal - squad.Anchor;
                Fix64 distance = delta.Length;
                // Men who have closed with the enemy fight where they stand; the banner moves on without them until they are clear.
                if (distance > ArrivalTolerance && NearestEnemySoldier(squad.Anchor, squad.Side, FollowEngageRadius, current: true) < 0)
                {
                    FixVec2 heading = Steer(squad, goal, mounted) - squad.Anchor;
                    Fix64 leg = heading.Length;
                    if (leg.Raw > 0)
                    {
                        Fix64 step = Fix64.Min(speed, leg);
                        FixVec2 next = ClampToField(AvoidCliffs(squad.Anchor, squad.Anchor + heading * (step / leg)));
                        squad.Facing = heading.Angle();
                        if (_gateHp <= 0 || _field.At(next) != Ground.Gate)
                        {
                            squad.Anchor = next;
                        }
                    }
                }

                break;
            }

            case SquadOrderKind.Retreat:
            {
                Squad? threat = NearestEnemySquad(squad);
                if (threat is not null)
                {
                    FixVec2 away = squad.Anchor - TickStartAnchor(threat);
                    if (away.IsZero)
                    {
                        away = squad.Side == 0 ? -FixVec2.UnitX : FixVec2.UnitX;
                    }

                    // Give ground with the front still facing the threat, using the same routes as an ordered march.
                    FixVec2 goal = ClampToField(squad.Anchor + away.Normalized() * FleeSearchRadius);
                    FixVec2 heading = Steer(squad, goal, mounted) - squad.Anchor;
                    Fix64 leg = heading.Length;
                    squad.Facing = (-away).Angle();
                    if (leg.Raw > 0)
                    {
                        FixVec2 next = ClampToField(AvoidCliffs(squad.Anchor, squad.Anchor + heading * (Fix64.Min(speed, leg) / leg)));
                        if (_gateHp <= 0 || _field.At(next) != Ground.Gate)
                        {
                            squad.Anchor = next;
                        }
                    }
                }

                break;
            }

            case SquadOrderKind.Hold:
            default:
                break;
        }

        squad.RefreshFacing();
    }

    /// <summary>
    /// Where the squad steers this tick to reach <paramref name="goal"/>: the next waypoint of its route around water
    /// and marsh, or the goal itself when the straight line is clear. Plans on first use, every <see cref="ReplanTicks"/>,
    /// and whenever the goal drifts from the planned one. The anchor lands exactly on each waypoint before turning, so
    /// the legs it walks are the legs that were checked against the water.
    /// </summary>
    private FixVec2 Steer(Squad squad, FixVec2 goal, bool mounted)
    {
        if (DirectSiegeMarch(squad.Side, squad.Anchor, goal, mounted))
        {
            return goal;
        }

        bool stale = squad.PathPlannedTick < 0
            || Tick - squad.PathPlannedTick >= ReplanTicks
            || FixVec2.DistanceSquared(goal, squad.PathGoal) > ReplanDriftSquared;
        if (stale)
        {
            squad.Path.Clear();
            squad.PathIndex = 0;
            squad.PathGoal = goal;
            squad.PathPlannedTick = Tick;
            if (!_paths.LineIsClear(squad.Anchor, goal, mounted))
            {
                _paths.Find(squad.Anchor, goal, mounted, squad.Path);
            }
        }

        while (squad.PathIndex < squad.Path.Count && FixVec2.DistanceSquared(squad.Anchor, squad.Path[squad.PathIndex]) <= WaypointReachSquared)
        {
            squad.PathIndex++;
        }

        return squad.PathIndex < squad.Path.Count ? squad.Path[squad.PathIndex] : goal;
    }

    private bool DirectSiegeMarch(int side, FixVec2 from, FixVec2 goal, bool mounted)
    {
        if (OverTheEngines(side, from, goal))
        {
            return true;
        }

        if (mounted)
        {
            return false;
        }

        // An attacking foothold can step down to its apron. A garrison can move along its own ramparts.
        bool apron = side == 0 && GroundAt(from) == Ground.Wall
            && Fix64.Abs(goal.Y - from.Y) <= Fix64.Half && OutsideSiegeWall(goal)
            && goal.X >= Fix64.FromInt(WallFaceX(goal.Y.FloorToInt()) - 7);
        bool rampart = side == 1 && IsBastionTile(goal);
        return (apron || rampart) && _paths.LineIsClear(from, goal, mounted: false, allowWalls: true);
    }

    /// <summary>Computes the next march's waypoints without changing the squad's orders. An unreachable goal leaves the list empty.</summary>
    public void PreviewMarchRoute(Squad squad, FixVec2 target, List<FixVec2> route)
    {
        ArgumentNullException.ThrowIfNull(squad);
        PreviewMarchRoute(squad, squad.Anchor, target, route);
    }

    /// <summary>Previews a route from a planned waypoint without moving the squad.</summary>
    public void PreviewMarchRoute(Squad squad, FixVec2 from, FixVec2 target, List<FixVec2> route)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(route);
        route.Clear();
        FixVec2 goal = MarchDestination(target, from);
        if (GroundAt(goal) == Ground.Gate)
        {
            // A standing gate stops movement even when the coarse path grid can route to it.
            return;
        }

        bool mounted = (UnitTypeOf(squad).Traits & UnitTraits.Mounted) != 0;
        if (DirectSiegeMarch(squad.Side, from, goal, mounted) || _paths.LineIsClear(from, goal, mounted))
        {
            route.Add(goal);
        }
        else
        {
            _paths.Find(from, goal, mounted, route);
        }
    }

    /// <summary>Whether the squad still has a soldier able to shoot.</summary>
    public bool HasAmmunition(Squad squad)
    {
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
        {
            if (_soldiers[i].State == SoldierState.Fighting && _soldiers[i].Ammo > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Shoot-and-fall-back: a ranged squad with arrows left backs away from the nearest enemy soldier
    /// that has come within half its range, provided that soldier's unit is clearly slower (the squad
    /// moves at five quarters of its speed or more). It keeps facing the enemy so the men shoot while
    /// giving ground. Horse archers kite foot soldiers this way; foot archers cannot outrun infantry
    /// and stand their ground as before. Returns true when the squad backed away this tick.
    /// </summary>
    private bool TrySkirmish(Squad squad, UnitType unit, Fix64 speed)
    {
        int nearest = NearestEnemySoldier(squad.Anchor, squad.Side, unit.Stats.Range * SkirmishRangeFraction);
        if (nearest < 0)
        {
            return false;
        }

        ref readonly Soldier enemy = ref _soldiers[nearest];
        if (enemy.State == SoldierState.Routing)
        {
            return false;
        }

        UnitType enemyUnit = _unitTypes[enemy.UnitIndex];
        if (unit.Stats.Speed * 4 < enemyUnit.Stats.Speed * 5)
        {
            return false;
        }

        FixVec2 away = squad.Anchor - _tickStartPositions[nearest];
        Fix64 distance = away.Length;
        if (distance.Raw == 0)
        {
            return false;
        }

        squad.Anchor = ClampToField(AvoidCliffs(squad.Anchor, squad.Anchor + away * (speed / distance)));
        squad.Facing = (-away).Angle();
        squad.Skirmishing = true;
        return true;
    }

    private Squad? ResolveAttackTarget(Squad squad)
    {
        if (squad.TargetSquadId >= 0)
        {
            Squad explicitTarget = _squads[squad.TargetSquadId];
            if (explicitTarget.Side != squad.Side && explicitTarget.Alive > 0)
            {
                return explicitTarget;
            }

            squad.TargetSquadId = -1;
        }

        return NearestEnemySquad(squad);
    }

    /// <summary>Nearest enemy squad still in the fight; routing squads are only chased once none is left.</summary>
    private Squad? NearestEnemySquad(Squad squad)
    {
        Squad? best = null;
        Fix64 bestDistance = Fix64.MaxValue;
        bool bestFighting = false;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad other = _squads[i];
            if (other.Side == squad.Side || other.Alive == 0 || other.Hidden)
            {
                continue;
            }

            bool fighting = other.IsFighting;
            if (bestFighting && !fighting)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(squad.Anchor, TickStartAnchor(other));
            if (d < bestDistance || (fighting && !bestFighting))
            {
                bestDistance = d;
                best = other;
                bestFighting = fighting;
            }
        }

        return best;
    }

    private void UpdateSoldier(int index)
    {
        ref Soldier s = ref _soldiers[index];
        if (!s.IsAlive)
        {
            return;
        }

        Squad squad = _squads[s.SquadId];
        UnitType unit = _unitTypes[s.UnitIndex];
        if (s.Cooldown > 0)
        {
            s.Cooldown--;
        }

        Ground footing = GroundAt(s.Position);
        bool passageMarch = TrySortieFormationStep(squad, s.Position, out FixVec2 passageStep, out bool throughPostern);
        Ground movementGround = throughPostern && footing == Ground.Wall && AtPostern(s.Position) ? Ground.Road : footing;
        int groundStats = s.UnitIndex * Battlefield.GroundKinds;
        Fix64 pace = _soldierGroundStats[groundStats + (int)movementGround].Pace
            * ClimbFactor(s.Side, s.Position, footing);
        if (squad.State == SquadState.Routing || s.State == SoldierState.Routing)
        {
            Flee(ref s, squad, unit, pace);
            return;
        }

        if (squad.Order == SquadOrderKind.Extract)
        {
            RunForRear(ref s, squad, unit, pace);
            return;
        }

        Fix64 range = _soldierGroundStats[groundStats + (int)footing].Range;
        Fix64 searchRadius = Fix64.Max(EngageRadius, range + Fix64.One);
        bool targetInvalid = s.TargetId < 0 || !_soldiers[s.TargetId].IsAlive;
        if (targetInvalid || (Tick + s.Id) % RetargetInterval == 0)
        {
            s.TargetId = NearestEnemySoldier(s.Position, s.Side, searchRadius, visibleOnly: true);
        }

        FixVec2 slot = passageMarch ? passageStep : squad.SlotPosition(s.SlotIndex);
        bool returning = IsSortieReturning(squad);
        if (returning && !passageMarch)
        {
            slot = SortieReturnSlot(squad, s.Position, slot);
        }
        SiegeEngine? demolition = DemolitionTarget(squad, s.Position);
        FixVec2 before = s.Position;
        bool acted = false;
        Fix64 reach = unit.Stats.IsRanged ? MeleeReach : unit.Stats.Range;

        General? generalInReach = NearestEnemyGeneral(s.Position, s.Side, reach + GeneralReachSlack);
        if (generalInReach is not null)
        {
            if (s.Cooldown == 0)
            {
                StrikeGeneral(ref s, generalInReach, unit);
            }

            acted = true;
        }
        else if (s.TargetId >= 0)
        {
            ref readonly Soldier target = ref _soldiers[s.TargetId];
            FixVec2 targetPosition = _tickStartPositions[s.TargetId];
            FixVec2 delta = targetPosition - s.Position;
            Fix64 distanceSquared = delta.LengthSquared;
            Fix64 reachSquared = reach * reach;

            if (unit.Stats.IsRanged && squad.Order != SquadOrderKind.BurnEngine && s.Ammo > 0
                && squad.BlindTicks == 0 && distanceSquared > PointBlankSquared && distanceSquared <= range * range)
            {
                if (s.Cooldown == 0)
                {
                    if (!TryFireAtEngine(ref s, squad, unit, footing, range, urgentOnly: true))
                    {
                        Fire(ref s, targetPosition, unit);
                    }
                }

                acted = true;
                MoveTowards(ref s, slot, pace);
            }
            else if (distanceSquared <= reachSquared)
            {
                if (s.Cooldown == 0)
                {
                    Strike(ref s, in target, unit);
                }

                acted = true;
            }
            else if (AtGate(in s, squad))
            {
                BatterGate(ref s, unit);
                acted = true;
            }
            else if (demolition is null && squad.Order != SquadOrderKind.BurnEngine && !passageMarch
                && !returning && !squad.Skirmishing && squad.BlindTicks == 0
                && (squad.Order == SquadOrderKind.Attack || distanceSquared <= EngageRadiusSquared))
            {
                MoveTowards(ref s, targetPosition, pace);
                acted = true;
            }
        }

        if (!acted && AtGate(in s, squad))
        {
            BatterGate(ref s, unit);
            acted = true;
        }

        if (!acted)
        {
            TryFireAtEngine(ref s, squad, unit, footing, range);
            if (demolition is null)
            {
                MoveTowards(ref s, slot, pace, precise: passageMarch);
            }
            else if (FixVec2.DistanceSquared(s.Position, demolition.Position) > DemolitionReachSquared(demolition.Kind))
            {
                MoveTowards(ref s, demolition.Position, pace);
            }
        }

        Separate(ref s);
        s.Position = ClampToField(s.Position);

        Fix64 moved = FixVec2.DistanceSquared(before, s.Position);
        Fix64 half = pace / 2;
        s.MovingTicks = moved >= half * half ? s.MovingTicks + 1 : 0;
    }

    /// <summary>
    /// A besieger (the left side) on the move beside a standing gate, with nobody to fight in reach, sets about the gate
    /// instead of pressing against it.
    /// </summary>
    private bool AtGate(in Soldier s, Squad squad)
    {
        if (_gateHp <= 0 || s.Side != 0 || squad.Order is not (SquadOrderKind.Attack or SquadOrderKind.MoveTo))
        {
            return false;
        }

        int x = s.Position.X.FloorToInt();
        int y = s.Position.Y.FloorToInt();
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (_field.At(x + dx, y + dy) == Ground.Gate)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a fighting soldier in the squad has reached striking distance of the closed gate.</summary>
    public bool HasTroopsAtClosedGate(Squad squad)
    {
        if (!GateStands || squad.Side != 0 || !squad.IsFighting)
            return false;

        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier soldier = ref _soldiers[i];
            if (soldier.State == SoldierState.Fighting && AtGate(in soldier, squad))
                return true;
        }
        return false;
    }

    /// <summary>One blow at the gate on the melee cooldown; riders cannot hack at it, war beasts and giants ram it at four times their attack.</summary>
    private void BatterGate(ref Soldier s, UnitType unit)
    {
        if (s.Cooldown > 0)
        {
            return;
        }

        bool ram = (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0;
        if ((unit.Traits & UnitTraits.Mounted) != 0 && !ram)
        {
            return;
        }

        int blow = unit.Stats.Attack + Random.NextInt(0, 4);
        if (ram)
        {
            blow *= RamFactor;
        }
        else if ((unit.Traits & UnitTraits.StoneFooted) != 0)
        {
            // Stone-folk sappers know where a gate's hinges sit in the masonry.
            blow *= SapperFactor;
        }
        else if (OrdinaryGateDamagePercent < 100)
        {
            blow = Math.Max(1, (int)((long)blow * OrdinaryGateDamagePercent / 100));
        }

        _pendingGateDamage += blow;
        s.Cooldown = MeleeCooldownTicks;
        s.MovingTicks = 0;
    }

    private void MoveTowards(ref Soldier s, FixVec2 destination, Fix64 speed, bool precise = false)
    {
        FixVec2 delta = destination - s.Position;
        Fix64 squared = delta.LengthSquared;
        // The exact root still handles the tolerance's rounded boundary.
        if (squared.Raw == 0 || (!precise && squared < SlotToleranceSquared))
        {
            return;
        }

        Fix64 distance = Fix64.Sqrt(squared);
        if (!precise && distance <= SlotTolerance)
        {
            return;
        }

        Fix64 step = Fix64.Min(speed, distance);
        s.Position = AvoidCliffs(s.Position, s.Position + delta * (step / distance));
    }

    private void Separate(ref Soldier s)
    {
        SpatialGrid grid = _contactGrid ?? _grid;
        var (minX, minY, maxX, maxY) = grid.CellBounds(s.Position, SeparationRadius);
        int stride = grid.CellsPerSide;
        FixVec2 push = FixVec2.Zero;
        // Each contribution is less than one tile per axis. Their sum fits in Q32.32 regardless of cell order.
        for (int y = minY; y <= maxY; y++)
        {
            int end = y * stride + maxX;
            for (int cell = y * stride + minX; cell <= end; cell++)
            {
                foreach (int other in grid.CellSoldiers(cell))
                {
                    if (other == s.Id || !_soldiers[other].IsAlive)
                    {
                        continue;
                    }

                    FixVec2 diff = s.Position - _tickStartPositions[other];
                    if (Fix64.Abs(diff.X) >= SeparationRadius || Fix64.Abs(diff.Y) >= SeparationRadius)
                    {
                        continue;
                    }

                    Fix64 d2 = diff.LengthSquared;
                    if (d2.Raw == 0)
                    {
                        // Preserve the existing exclusion of distances that round to zero.
                        continue;
                    }

                    if (d2 < SeparationRadiusSquared)
                    {
                        Fix64 d = Fix64.Sqrt(d2);
                        push += diff * ((SeparationRadius - d) * SeparationStrength / d);
                    }
                }
            }
        }

        s.Position = AvoidCliffs(s.Position, s.Position + push);
    }

    private void Strike(ref Soldier attacker, in Soldier target, UnitType unit)
    {
        UnitType targetUnit = _unitTypes[target.UnitIndex];
        Ground footing = GroundAt(attacker.Position);
        bool chargeReady = CanDeliverCharge(in attacker, unit) && Battlefield.AllowsCharge(footing);
        Ground targetGround = GroundAt(target.Position);
        int footingBonus = Battlefield.MeleeBonus(footing, targetGround) + Battlefield.TraitFooting(unit.Traits, footing)
            + WallReachRelief(unit, attacker.Side, attacker.Position, footing, targetGround);
        Squad struck = _squads[target.SquadId];
        Squad striker = _squads[attacker.SquadId];
        StrikeAspect aspect = struck.IsFighting
            ? Flanking.AspectOf(attacker.Position, target.Position, struck.FacingCos, struck.FacingSin, struck.Formation)
            : StrikeAspect.Front;
        if (striker.Hidden || striker.AmbushTicks > 0)
        {
            // Out of the trees: nobody was facing that way.
            striker.Springing |= striker.Hidden;
            aspect = struck.IsFighting ? StrikeAspect.Rear : StrikeAspect.Front;
        }

        if (aspect == StrikeAspect.Flank)
        {
            struck.FlankHits++;
        }
        else if (aspect == StrikeAspect.Rear)
        {
            struck.RearHits++;
        }

        int situation = 0;
        if (struck.DisorderTicks > 0 && struck.IsFighting)
        {
            // Strung out from the chase: the feigned retreat turns on them.
            struck.DisorderedHits++;
            situation += Stratagems.DisorderBonus;
        }

        if (striker.Encirclement == Encirclement.Trapped)
        {
            situation += Stratagems.DeathGroundBonus;
        }

        int chargeDivisor = WeatherRules.ChargeDivisor(_weather) * Flanking.ChargeDivisor(struck.Formation);
        bool charging = chargeReady && striker.ChargeBreakTicks == 0;
        int roll = Random.NextInt(0, 4);
        int damage = MeleeDamage(unit, targetUnit, charging, roll, footingBonus, aspect, struck.Formation, chargeDivisor, striker.Formation, situation);
        if (chargeReady && !charging && striker.ChargeBreakSource is { } source)
        {
            int chargedDamage = MeleeDamage(unit, targetUnit, true, roll, footingBonus, aspect, struck.Formation, chargeDivisor, striker.Formation, situation);
            RecordWeakenedCharge(source, chargedDamage - damage);
        }
        _pendingHits.Add(new PendingHit(
            target.Id,
            damage,
            TargetIsGeneral: false,
            SourceGeneralId: -1,
            Terror: (unit.Traits & UnitTraits.Terrifying) != 0,
            Rear: aspect == StrikeAspect.Rear));
        if (unit.Stats.Cleave > 0)
        {
            Cleave(attacker, target, unit, damage);
        }

        attacker.Cooldown = MeleeCooldownTicks;
        attacker.MovingTicks = 0;
    }

    /// <summary>A monster's blow sweeps on: up to its cleave more enemies beside the target take two thirds of it.</summary>
    private void Cleave(in Soldier attacker, in Soldier target, UnitType unit, int damage)
    {
        Fix64 reach = MeleeReach + Fix64.One;
        Fix64 reachSquared = reach * reach;
        _cleaveBuffer.Clear();
        _grid.Query(target.Position, reach, _cleaveBuffer);
        int left = unit.Stats.Cleave;
        int share = System.Math.Max(1, damage * 2 / 3);
        bool terror = (unit.Traits & UnitTraits.Terrifying) != 0;
        for (int k = 0; k < _cleaveBuffer.Count && left > 0; k++)
        {
            ref readonly Soldier other = ref _soldiers[_cleaveBuffer[k]];
            if (other.Id == target.Id || other.Side == attacker.Side || !other.IsAlive
                || FixVec2.DistanceSquared(_tickStartPositions[other.Id], target.Position) > reachSquared)
            {
                continue;
            }

            _pendingHits.Add(new PendingHit(other.Id, share, TargetIsGeneral: false, SourceGeneralId: -1, Terror: terror));
            left--;
        }
    }

    /// <summary>
    /// Damage of one melee blow between soldiers: attack less half the defence plus the roll, the charge bonus when the
    /// attacker is charging (halved into a pike wall), the pike bonus when an anti-cavalry soldier hits a mount, and the
    /// <paramref name="footing"/> bonus of the ground (downhill, uphill, wading), the flank or rear bonus of the
    /// <paramref name="aspect"/> the blow lands on, the open-order penalty of the target's formation, and a charge
    /// divided by <paramref name="chargeDivisor"/> when mud, snow or a square takes the weight out of it. The formations of
    /// both sides add their stratagem bonuses, and <paramref name="situation"/> carries the rest: a strung-out pursuer
    /// struck, a squad fighting on death ground.
    /// </summary>
    internal static int MeleeDamage(
        UnitType attacker,
        UnitType target,
        bool charging,
        int roll,
        int footing = 0,
        StrikeAspect aspect = StrikeAspect.Front,
        FormationKind targetFormation = FormationKind.Line,
        int chargeDivisor = 1,
        FormationKind attackerFormation = FormationKind.Line,
        int situation = 0)
    {
        int damage = attacker.Stats.Attack - target.Stats.Defense / 2 + roll + footing + Flanking.MeleeBonus(aspect, targetFormation)
            + Stratagems.StrikerBonus(attackerFormation, aspect) + Stratagems.Exposure(targetFormation, aspect) + situation;
        if (charging)
        {
            int charge = Stratagems.ChargeOf(attackerFormation, attacker.Stats.Charge) / System.Math.Max(1, chargeDivisor);
            if ((target.Traits & UnitTraits.AntiCavalry) != 0)
            {
                charge /= 2;
            }

            if ((target.Traits & (UnitTraits.StoneFooted | UnitTraits.Giant)) != 0)
            {
                // Stone-footed and giant soldiers take no shock from a charge.
                charge = 0;
            }

            damage += charge;
        }

        if ((attacker.Traits & UnitTraits.AntiCavalry) != 0 && (target.Traits & UnitTraits.Mounted) != 0)
        {
            damage += AntiCavalryBonus;
        }

        return System.Math.Max(1, damage);
    }

    /// <summary>Damage of an arrow that lands: attack plus the roll, less half the defence unless the shooter pierces armour.</summary>
    internal static int ShotDamage(UnitType shooter, UnitType target, int roll)
    {
        int defence = (shooter.Traits & UnitTraits.ArmorPiercing) != 0 ? 0 : target.Stats.Defense / 2;
        return System.Math.Max(1, shooter.Stats.Attack - defence + roll);
    }

    private void Fire(ref Soldier shooter, FixVec2 targetPosition, UnitType unit)
    {
        Squad volley = _squads[shooter.SquadId];
        volley.Springing |= volley.Hidden;
        LaunchArrow(in shooter, targetPosition, unit.Stats.Attack, volley.FireArrows && FireRules.Burns(_weather));
        if (volley.FireArrows && shooter.Ammo > 1)
        {
            // Pitch and rag: a fire arrow takes two from the quiver.
            shooter.Ammo--;
        }

        shooter.Ammo--;
        shooter.Cooldown = RangedCooldownTicks;
    }

    private void LaunchArrow(in Soldier shooter, FixVec2 targetPosition, int damage, bool flaming, int? engineId = null)
    {
        Fix64 distance = FixVec2.Distance(shooter.Position, targetPosition);
        int ticks = System.Math.Max(1, Fix64.Ceiling(distance / ProjectileSpeedPerTick).FloorToInt());
        _projectiles.Add(new Projectile
        {
            ShooterId = shooter.Id,
            Side = shooter.Side,
            Origin = shooter.Position,
            Target = targetPosition,
            TotalTicks = ticks,
            TicksLeft = ticks,
            Attack = damage,
            Flaming = flaming,
            TargetEngineId = engineId,
        });
    }

    private void UpdateProjectiles()
    {
        if (_projectiles.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            p.TicksLeft--;
            _projectiles[i] = p;
            if (p.TicksLeft > 0)
            {
                continue;
            }

            if (p.TargetEngineId is { } engineId)
            {
                if (EngineById(engineId) is { Stands: true } engine
                    && FixVec2.DistanceSquared(engine.Position, p.Target) <= EngineShotImpactRadiusSquared)
                {
                    HitSiegeEngine(engine, p.Attack);
                }

                continue;
            }

            if (p.Flaming)
            {
                _fire.TryIgnite(_field, p.Target, Random);
            }

            int victim = NearestEnemySoldier(p.Target, p.Side, ImpactRadius, current: true);
            if (victim >= 0 && FixVec2.DistanceSquared(_soldiers[victim].Position, p.Target) <= ImpactRadiusSquared)
            {
                UnitType victimUnit = _unitTypes[_soldiers[victim].UnitIndex];
                Fix64 chance = HitChance * Battlefield.CoverFactor(GroundAt(p.Origin), GroundAt(p.Target), victimUnit.Traits)
                    * WeatherRules.HitFactor(_weather) * Flanking.ShotFactor(_squads[_soldiers[victim].SquadId].Formation);
                if (Random.Chance(chance))
                {
                    UnitType shooterUnit = _unitTypes[_soldiers[p.ShooterId].UnitIndex];
                    int damage = ShotDamage(shooterUnit, victimUnit, Random.NextInt(0, 4));
                    _pendingHits.Add(new PendingHit(victim, damage, TargetIsGeneral: false, SourceGeneralId: -1, Terror: p.Flaming, Poison: (shooterUnit.Traits & UnitTraits.MarshBorn) != 0));
                }
            }
        }

        _projectiles.RemoveAll(static p => p.TicksLeft <= 0);
    }

    // Scratch only. Soldiers run down their own lanes at terrain speed, diverting around rock
    // faces when necessary. They give up all attacks and cannot bank charge ticks on the way out.
    private readonly List<FixVec2> _exitDetour = new();

    private void RunForRear(ref Soldier s, Squad squad, UnitType unit, Fix64 pace)
    {
        FixVec2 before = s.Position;
        Fix64 rear = squad.TargetPosition.X;
        Fix64 sprint = Fix64.Min(pace * 3, MaxMovePerTick);
        Fix64 step = Fix64.Clamp(rear - before.X, -sprint, sprint);
        s.Position = AvoidCliffs(before, new FixVec2(before.X + step, before.Y));
        if (step != Fix64.Zero && s.Position == before
            && _paths.Find(before, new FixVec2(rear, before.Y), IsMounted(unit), _exitDetour))
        {
            MoveTowards(ref s, _exitDetour[0], sprint, precise: true);
        }
        s.TargetId = -1;
        s.MovingTicks = s.Position == before ? 0 : 1;
    }

    private void FinishExtractions()
    {
        // An arrow or blow on the last step still counts, whichever side moved first.
        foreach (Squad squad in _squads)
        {
            if (squad.Order != SquadOrderKind.Extract || !squad.IsFighting)
                continue;

            int end = squad.FirstSoldier + squad.SoldierCount;
            for (int i = squad.FirstSoldier; i < end; i++)
            {
                ref Soldier s = ref _soldiers[i];
                if (s.IsAlive && s.Position.X == squad.TargetPosition.X)
                {
                    // A successful exit isn't a casualty at the next morale check.
                    squad.AliveAtLastCheck--;
                    LeaveField(ref s, squad);
                }
            }
            squad.Anchor = squad.Alive == 0 ? squad.TargetPosition : Centroid(squad);
        }
    }

    private static void LeaveField(ref Soldier s, Squad squad)
    {
        s.State = SoldierState.Fled;
        squad.Alive--;
        squad.Fled++;
        if (squad.Alive == 0)
        {
            squad.State = SquadState.Destroyed;
        }
    }

    private void Flee(ref Soldier s, Squad squad, UnitType unit, Fix64 pace)
    {
        int enemy = NearestEnemySoldier(s.Position, s.Side, FleeSearchRadius);
        FixVec2 away = enemy < 0 ? FixVec2.Zero : s.Position - _tickStartPositions[enemy];
        if (away.IsZero)
        {
            away = s.Side == 0 ? -FixVec2.UnitX : FixVec2.UnitX;
        }

        // Sprint while the enemy is close; jog towards friendly ground once clear, so a rally can catch up.
        Fix64 speed = enemy < 0 ? pace : pace * RoutSpeedMultiplier;
        s.Position = AvoidCliffs(s.Position, s.Position + away.Normalized() * speed);
        if (s.Position.X <= Fix64.Zero || s.Position.X >= _fieldMax || s.Position.Y <= Fix64.Zero || s.Position.Y >= _fieldMax)
        {
            s.Position = ClampToField(s.Position);
            LeaveField(ref s, squad);
            return;
        }

        if (unit.Stats.Trample > 0 && s.Cooldown == 0)
        {
            Trample(ref s, unit);
        }
    }

    /// <summary>
    /// A rampaging war beast hurts whoever it runs through, friend or foe, once per melee cooldown.
    /// Its own herd is spared, or a routing squad would grind itself down while it runs together.
    /// </summary>
    private void Trample(ref Soldier s, UnitType unit)
    {
        int victim = NearestSoldierOutsideSquad(s.Position, s.SquadId, TrampleRadius);
        if (victim < 0)
        {
            return;
        }

        int damage = System.Math.Max(1, unit.Stats.Trample - _unitTypes[_soldiers[victim].UnitIndex].Stats.Defense / 2 + Random.NextInt(0, 4));
        _pendingHits.Add(new PendingHit(victim, damage, TargetIsGeneral: false, SourceGeneralId: -1));
        s.Cooldown = MeleeCooldownTicks;
    }

    private void Kill(ref Soldier target)
    {
        target.State = SoldierState.Dead;
        target.Hp = 0;
        Squad squad = _squads[target.SquadId];
        squad.Alive--;
        if (squad.Alive == 0)
        {
            squad.State = SquadState.Destroyed;
        }
    }

    private void UpdateMorale()
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.State == SquadState.Routing)
            {
                UpdateRoutingMorale(squad);
                continue;
            }

            if (!squad.IsFighting)
            {
                continue;
            }

            JudgeEncirclement(squad);
            int lost = squad.AliveAtLastCheck - squad.Alive;
            int shock = lost + squad.ShockLosses;
            squad.AliveAtLastCheck = squad.Alive;
            squad.ShockLosses = 0;
            if (lost > 0)
                CloseRanks(squad);

            squad.Morale = MoraleAtCheck(squad, squad.Morale, lost, shock);
            if (squad.Morale < RoutMorale && squad.Encirclement == Encirclement.Trapped)
            {
                // Death ground: nowhere to run, so nobody does.
                squad.Morale = RoutMorale;
                squad.State = SquadState.Wavering;
            }
            else if (squad.Morale < RoutMorale && squad.BoundTicks == 0)
            {
                _routBuffer.Add(squad);
            }
            else
            {
                squad.State = squad.Morale < WaverMorale ? SquadState.Wavering : SquadState.Steady;
            }
        }

        // Routs and the panic they spread land after every squad has been judged, so a side whose squads
        // come first in the list does not see its collapse cascade within a single check.
        foreach (Squad squad in _routBuffer)
        {
            Rout(squad);
        }

        _routBuffer.Clear();
    }

    /// <summary>
    /// Counts the directions, of eight around the squad's anchor, closed by enemy soldiers standing within
    /// <see cref="Stratagems.EncircleRadius"/>, and judges whether the squad is encircled or trapped.
    /// </summary>
    private void JudgeEncirclement(Squad squad)
    {
        Span<int> counts = stackalloc int[8];
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            if (s.Side == squad.Side || s.State != SoldierState.Fighting || !Stratagems.WithinEncircleRange(squad.Anchor, s.Position))
            {
                continue;
            }

            FixVec2 offset = s.Position - squad.Anchor;
            if (!offset.IsZero && !_squads[s.SquadId].Hidden)
            {
                // Fox-folk illusions: every elusive soldier looks like two in the ring.
                counts[Stratagems.Octant(offset)] += (_unitTypes[s.UnitIndex].Traits & UnitTraits.Elusive) != 0 ? 2 : 1;
            }
        }

        int closed = 0;
        for (int k = 0; k < 8; k++)
        {
            if (counts[k] >= Stratagems.SoldiersToCloseSide)
            {
                closed++;
            }
        }

        Encirclement judged = Stratagems.Judge(closed);
        if (judged == Encirclement.Trapped && TerrorClose(squad))
        {
            // Death ground needs men who have given up on living; ogres at the ring break that resolve.
            judged = Encirclement.Encircled;
        }
        if (judged != Encirclement.None && squad.Encirclement == Encirclement.None)
        {
            squad.TimesEncircled++;
        }

        squad.Encirclement = judged;
    }

    /// <summary>The gate gives: the town's defenders lose heart and the besiegers take it.</summary>
    private void GateFalls()
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (!squad.IsFighting)
            {
                continue;
            }

            Fix64 maxMorale = Fix64.FromInt(_unitTypes[squad.UnitIndex].Stats.Morale);
            squad.Morale = squad.Side == 1
                ? Fix64.Max(Fix64.Zero, squad.Morale - GateFallMorale)
                : Fix64.Min(maxMorale, squad.Morale + GateFallMorale);
        }
    }

    /// <summary>True when a terrifying enemy squad that is still fighting stands within the encirclement radius of the squad.</summary>
    private bool TerrorClose(Squad squad)
    {
        Fix64 reach = Stratagems.EncircleRadius * 2;
        Fix64 reachSquared = reach * reach;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad other = _squads[i];
            if (other.Side != squad.Side && other.IsFighting && other.Alive > 0
                && (_unitTypes[other.UnitIndex].Traits & UnitTraits.Terrifying) != 0
                && FixVec2.DistanceSquared(other.Anchor, squad.Anchor) <= reachSquared)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A routing squad that gets clear of the enemy recovers and, once it is calm enough, rallies.</summary>
    private void UpdateRoutingMorale(Squad squad)
    {
        // Pursuers chase where the men actually are, not where the squad broke.
        squad.Anchor = AvoidCliffs(squad.Anchor, Centroid(squad));
        if (!CanRally(squad) || NearestEnemySoldier(squad.Anchor, squad.Side, FleeSearchRadius, current: true) >= 0)
        {
            return;
        }

        squad.Morale += RoutingMoraleRecovery(squad.Side, squad.Anchor);

        if (squad.Morale >= WaverMorale)
        {
            Rally(squad);
        }
    }

    /// <summary>Whether a routed squad still has enough men and an unused chance to rally.</summary>
    public static bool CanRally(Squad squad) =>
        squad.State == SquadState.Routing && squad.Rallies < Squad.MaxRallies && squad.Alive * 4 >= squad.SoldierCount;

    /// <summary>
    /// Survivors from the back rows step into empty front slots. Without this a thinned squad kept its
    /// men scattered through a formation sized for its full strength, and two remnants could stand with
    /// touching anchors yet never reach each other, which stalled battles for good.
    /// </summary>
    private void CloseRanks(Squad squad)
    {
        if (_slotOwners.Length < squad.SoldierCount)
        {
            _slotOwners = new int[squad.SoldierCount];
        }

        Array.Fill(_slotOwners, -1, 0, squad.SoldierCount);
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].IsAlive)
            {
                _slotOwners[_soldiers[i].SlotIndex] = i;
            }
        }

        int back = squad.SoldierCount - 1;
        for (int front = 0; front < squad.Alive; front++)
        {
            if (_slotOwners[front] >= 0)
            {
                continue;
            }

            while (back > front && _slotOwners[back] < 0)
            {
                back--;
            }

            if (back <= front)
            {
                break;
            }

            int soldier = _slotOwners[back];
            _slotOwners[back] = -1;
            _slotOwners[front] = soldier;
            _soldiers[soldier].SlotIndex = front;
        }
    }

    private FixVec2 Centroid(Squad squad)
    {
        FixVec2 sum = FixVec2.Zero;
        int count = 0;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].IsAlive)
            {
                sum += _soldiers[i].Position;
                count++;
            }
        }

        return count == 0 ? squad.Anchor : sum / count;
    }

    /// <summary>
    /// The general's 「집결」 shout: routing squads within earshot that can still rally do so at once, and
    /// squads still fighting take heart. One shout per cooldown; it costs stamina like a dash.
    /// </summary>
    private void RallyShout(General g)
    {
        g.RallyShouts++;
        BattleAbilityImpact impact = g.RecordAbility(Tick, 0);
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side != g.Side)
            {
                continue;
            }

            if (squad.State == SquadState.Routing)
            {
                squad.Anchor = RallyShoutAnchor(squad);
                if (CanRally(squad) && RallyShoutReaches(g, squad.Anchor))
                {
                    Fix64 before = squad.Morale;
                    // Well above the wavering line, or the squad would break again at the first loss.
                    squad.Morale = Fix64.Max(squad.Morale, RallyShoutRalliedMorale);
                    Rally(squad);
                    squad.State = SquadState.Steady;
                    impact.AffectFormation(squad, BattleAbilityEffect.Recover, morale: MoraleEffect(before, squad.Morale));
                }

                continue;
            }

            if (squad.IsFighting && RallyShoutReaches(g, squad.Anchor))
            {
                var before = (squad.Morale, squad.State);
                (squad.Morale, squad.State) = SteadiedBy(squad, RallyShoutMorale);
                if (before != (squad.Morale, squad.State))
                    impact.AffectFormation(squad, BattleAbilityEffect.Support,
                        morale: MoraleEffect(before.Morale, squad.Morale, before.State == SquadState.Wavering && squad.State == SquadState.Steady));
            }
        }
    }

    /// <summary>The point tested when the general calls this formation back into line.</summary>
    public FixVec2 RallyShoutAnchor(Squad squad) => squad.State == SquadState.Routing
        ? AvoidCliffs(squad.Anchor, Centroid(squad)) : squad.Anchor;

    /// <summary>Whether a formation in the area is eligible for a rally shout.</summary>
    public bool IsRallyShoutSquadTarget(General general, Squad squad) =>
        squad.Side == general.Side && (squad.IsFighting || CanRally(squad))
        && RallyShoutReaches(general, RallyShoutAnchor(squad));

    /// <summary>Whether an eligible formation would gain from a rally shout.</summary>
    public bool RallyShoutChangesFormation(Squad squad) =>
        squad.State == SquadState.Routing || SteadiedBy(squad, RallyShoutMorale) != (squad.Morale, squad.State);

    /// <summary>Whether the general's rally reaches this point on the field.</summary>
    public static bool RallyShoutReaches(General general, FixVec2 anchor) =>
        FixVec2.DistanceSquared(anchor, general.Position) <= RallyShoutRadiusSquared;

    /// <summary>Whether a squad would receive the main effect of a nearby formation, morale, or fog skill.</summary>
    public bool IsGeneralSkillSquadTarget(General general, GeneralSkill skill, Squad squad) =>
        IsGeneralSkillSquadTarget(general, skill.Kind, skill.Radius * skill.Radius, squad);

    private bool IsGeneralSkillSquadTarget(General general, GeneralSkillKind kind, Fix64 radiusSquared, Squad squad) =>
        squad.IsFighting && FixVec2.DistanceSquared(squad.Anchor, general.Position) <= radiusSquared && (kind switch
        {
            GeneralSkillKind.Bind or GeneralSkillKind.Fervour or GeneralSkillKind.Bulwark or GeneralSkillKind.FieldAid => squad.Side == general.Side,
            GeneralSkillKind.Terror => squad.Side != general.Side,
            GeneralSkillKind.Fog => squad.Side != general.Side && _unitTypes[squad.UnitIndex].Stats.IsRanged,
            GeneralSkillKind.BreakCharge => squad.Side != general.Side && _unitTypes[squad.UnitIndex].Stats.Charge > 0,
            _ => false,
        });

    private Fix64 RaiseMorale(Squad squad, Fix64 morale, Fix64 power) =>
        Fix64.Max(morale, Fix64.Min(Fix64.FromInt(_unitTypes[squad.UnitIndex].Stats.Morale), morale + power));

    private (Fix64 Morale, SquadState State) SteadiedBy(Squad squad, Fix64 power)
    {
        Fix64 morale = RaiseMorale(squad, squad.Morale, power);
        return (morale, morale >= WaverMorale ? SquadState.Steady : squad.State);
    }

    private static bool CanRefreshAttack(in Soldier soldier) => soldier.IsAlive && soldier.Cooldown != 0;

    private bool HasAttackToRefresh(Squad squad)
    {
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (CanRefreshAttack(in _soldiers[i]))
                return true;
        }
        return false;
    }

    private static Fix64 MoraleAfterTerror(Squad squad, GeneralSkill skill) =>
        Fix64.Max(Fix64.Zero, squad.Morale - Fix64.FromInt(skill.Power));

    private static FormationMoraleEffect MoraleEffect(Fix64 before, Fix64 after, bool steadied = false) =>
        new(after.FloorToInt() - before.FloorToInt(), steadied,
            before >= WaverMorale && after < WaverMorale && after >= RoutMorale,
            before >= RoutMorale && after < RoutMorale);

    /// <summary>Shows the morale change at the current positions. Crossing a threshold alone does not order a retreat.</summary>
    public FormationMoraleEffect PreviewFormationMorale(General general, GeneralSkill? skill, Squad squad)
    {
        if (skill is null)
        {
            if (!IsRallyShoutSquadTarget(general, squad))
                return default;
            if (squad.State == SquadState.Routing)
                return MoraleEffect(squad.Morale, Fix64.Max(squad.Morale, RallyShoutRalliedMorale));

            var (rallyMorale, rallyState) = SteadiedBy(squad, RallyShoutMorale);
            return MoraleEffect(squad.Morale, rallyMorale, squad.State == SquadState.Wavering && rallyState == SquadState.Steady);
        }

        if (skill.Kind is not (GeneralSkillKind.Bind or GeneralSkillKind.Fervour or GeneralSkillKind.Terror)
            && skill.Flourish != SkillFlourish.Rally)
            return default;

        var (morale, state) = (squad.Morale, squad.State);
        if (IsGeneralSkillSquadTarget(general, skill, squad))
        {
            if (skill.Kind is GeneralSkillKind.Bind or GeneralSkillKind.Fervour)
                (morale, state) = SteadiedBy(squad, Fix64.FromInt(skill.Power));
            else if (skill.Kind == GeneralSkillKind.Terror)
                morale = MoraleAfterTerror(squad, skill);
        }
        if (skill.Flourish == SkillFlourish.Rally && IsGeneralSkillFlourishSquadTarget(general, skill, squad))
            morale = RaiseMorale(squad, morale, FlourishRallyMorale);
        return MoraleEffect(squad.Morale, morale, squad.State == SquadState.Wavering && state == SquadState.Steady);
    }

    /// <summary>Reports which formation effects would change something if the skill were resolved now.</summary>
    public (bool Primary, bool Mastery, bool Eligible) PreviewFormationSkill(General general, GeneralSkill skill, Squad squad)
    {
        bool primaryTarget = IsGeneralSkillSquadTarget(general, skill, squad);
        bool masteryTarget = IsGeneralSkillFlourishSquadTarget(general, skill, squad);
        if (!primaryTarget && !masteryTarget)
            return default;

        var before = (Morale: squad.Morale, State: squad.State);
        var after = primaryTarget && (skill.Kind is GeneralSkillKind.Bind or GeneralSkillKind.Fervour)
            ? SteadiedBy(squad, Fix64.FromInt(skill.Power)) : before;
        int durationTicks = skill.Duration * SimClock.BattleTicksPerSecond;
        // Binding and blindness lose a tick before generals act.
        bool primary = primaryTarget && (skill.Kind switch
        {
            GeneralSkillKind.Bind => after != before || System.Math.Max(0, squad.BoundTicks - 1) < durationTicks,
            GeneralSkillKind.Fervour => after != before || HasAttackToRefresh(squad),
            GeneralSkillKind.Terror => MoraleAfterTerror(squad, skill) != squad.Morale,
            GeneralSkillKind.Fog => System.Math.Max(0, squad.BlindTicks - 1) < durationTicks,
            GeneralSkillKind.Bulwark => squad.WardTicks < durationTicks + 1,
            GeneralSkillKind.FieldAid => skill.Power > 0 && CanTreatWounds(squad),
            GeneralSkillKind.BreakCharge => System.Math.Max(0, squad.ChargeBreakTicks - 1) < durationTicks,
            _ => false,
        });
        bool mastery = masteryTarget && (skill.Flourish switch
        {
            SkillFlourish.Rally => RaiseMorale(squad, after.Morale, FlourishRallyMorale) != after.Morale,
            SkillFlourish.Ward => System.Math.Max(squad.WardTicks,
                primary && skill.Kind == GeneralSkillKind.Bulwark ? durationTicks + 1 : 0) < FlourishWardTicks,
            _ => false,
        });
        return (primary, mastery, true);
    }

    /// <summary>Resolves a culture's skill using its authored range, strength, and duration.</summary>
    /// <summary>Stamina immediately after the selected ability alone, before regeneration or other actions.
    /// Slot zero is rally and subsequent slots refer to the equipped techniques.</summary>
    public static Fix64? PreviewAbilityStamina(General caster, int slot)
    {
        GeneralAbilityStatus status = slot == 0 ? caster.RallyStatus : caster.SkillStatus(slot - 1);
        if (!status.Ready)
            return null;

        Fix64 stamina = slot > 0 && caster.Stats.Skills[slot - 1].Flourish == SkillFlourish.SecondWind
            ? StaminaWithSecondWind(caster) : caster.Stamina;
        return stamina - Fix64.FromInt(status.StaminaCost);
    }

    /// <summary>Waiting ticks if the proposed stamina expenditure delays this ability.
    /// Assumes uninterrupted recovery and no further stamina costs.</summary>
    public static int PreviewDelayedAbilityTicks(General caster, int slot, Fix64 afterStamina)
    {
        GeneralAbilityStatus status = slot == 0 ? caster.RallyStatus : caster.SkillStatus(slot - 1);
        if (status.Blocker == GeneralAbilityBlocker.Unavailable || status.StaminaCost > caster.Stats.MaxStamina)
            return 0;

        int before = WaitAt(caster.Stamina);
        int after = WaitAt(afterStamina);
        return after > before ? after : 0;

        int WaitAt(Fix64 stamina)
        {
            Fix64 missing = Fix64.Max(Fix64.Zero, Fix64.FromInt(status.StaminaCost) - stamina);
            int recovery = Fix64.Ceiling(missing / StaminaRegenPerTick).FloorToInt();
            return Math.Max(status.CooldownTicks, recovery);
        }
    }

    private static Fix64 StaminaWithSecondWind(General caster) =>
        Fix64.Min(Fix64.FromInt(caster.Stats.MaxStamina), caster.Stamina + FlourishSecondWind);

    private void CastSkill(General g, int slot, GeneralSkill skill)
    {
        g.SkillCasts++;
        BattleAbilityImpact impact = g.RecordAbility(Tick, slot + 1, skill);
        _techniquesThisTick.Add((g, slot, impact));
        Fix64 radiusSquared = skill.Radius * skill.Radius;
        int durationTicks = skill.Duration * SimClock.BattleTicksPerSecond;
        switch (skill.Kind)
        {
            case GeneralSkillKind.Bind:
            case GeneralSkillKind.Fervour:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (!IsGeneralSkillSquadTarget(g, skill.Kind, radiusSquared, squad))
                    {
                        continue;
                    }

                    var before = (squad.Morale, squad.State, squad.BoundTicks);
                    bool refreshedAttack = false;
                    (squad.Morale, squad.State) = SteadiedBy(squad, Fix64.FromInt(skill.Power));

                    if (skill.Kind == GeneralSkillKind.Bind)
                    {
                        squad.BoundTicks = System.Math.Max(squad.BoundTicks, durationTicks);
                    }
                    else
                    {
                        // Fervour: every soldier is ready to strike this instant.
                        int end = squad.FirstSoldier + squad.SoldierCount;
                        for (int j = squad.FirstSoldier; j < end; j++)
                        {
                            if (CanRefreshAttack(in _soldiers[j]))
                            {
                                refreshedAttack = true;
                                _soldiers[j].Cooldown = 0;
                            }
                        }
                    }
                    if (refreshedAttack || before != (squad.Morale, squad.State, squad.BoundTicks))
                        impact.AffectFormation(squad, BattleAbilityEffect.Support,
                            morale: MoraleEffect(before.Morale, squad.Morale, before.State == SquadState.Wavering && squad.State == SquadState.Steady));
                }

                break;

            case GeneralSkillKind.Terror:
            case GeneralSkillKind.Fog:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (!IsGeneralSkillSquadTarget(g, skill.Kind, radiusSquared, squad))
                    {
                        continue;
                    }

                    var before = (squad.Morale, squad.BlindTicks);
                    if (skill.Kind == GeneralSkillKind.Terror)
                    {
                        squad.Morale = MoraleAfterTerror(squad, skill);
                    }
                    else
                    {
                        squad.BlindTicks = System.Math.Max(squad.BlindTicks, durationTicks);
                    }
                    if (before != (squad.Morale, squad.BlindTicks))
                        impact.AffectFormation(squad, BattleAbilityEffect.Disrupt, visible: !squad.Hidden,
                            morale: MoraleEffect(before.Morale, squad.Morale));
                }

                break;

            case GeneralSkillKind.Sweep:
                Sweep(g, skill, radiusSquared, impact);
                break;

            case GeneralSkillKind.Bulwark:
            case GeneralSkillKind.FieldAid:
            case GeneralSkillKind.BreakCharge:
                ApplyFormationTechnique(g, slot, skill, radiusSquared, durationTicks, impact);
                break;

            default:
                break;
        }

        Flourish(g, skill, radiusSquared, impact);
    }

    /// <summary>Whether a friendly formation would receive the separate mastery effect of this skill.</summary>
    public bool IsGeneralSkillFlourishSquadTarget(General general, GeneralSkill skill, Squad squad) =>
        skill.Flourish is SkillFlourish.Rally or SkillFlourish.Ward
        && FlourishReaches(general, squad, skill.Radius * skill.Radius);

    private static bool FlourishReaches(General general, Squad squad, Fix64 radiusSquared) =>
        squad.Side == general.Side && squad.IsFighting && FixVec2.DistanceSquared(squad.Anchor, general.Position) <= radiusSquared;

    /// <summary>The radius of an effect that hits individual enemies, if this skill has one.</summary>
    public static Fix64 GeneralSkillStrikeRadius(GeneralSkill skill) => skill.Kind == GeneralSkillKind.Sweep
        ? (skill.Flourish == SkillFlourish.Sting ? Fix64.Max(skill.Radius, FlourishStingRadius) : skill.Radius)
        : skill.Flourish == SkillFlourish.Sting ? FlourishStingRadius : Fix64.Zero;

    /// <summary>Whether a soldier would be struck by a sweep or a close-range mastery effect.</summary>
    public static bool IsGeneralSkillSoldierTarget(General general, in Soldier soldier, Fix64 radiusSquared) =>
        soldier.Side != general.Side && soldier.IsAlive && FixVec2.DistanceSquared(soldier.Position, general.Position) <= radiusSquared;

    /// <summary>Whether a sweep would strike this opposing general.</summary>
    public static bool IsSweepGeneralTarget(General general, General other, Fix64 radiusSquared) =>
        other.Side != general.Side && other.IsAlive && FixVec2.DistanceSquared(other.Position, general.Position) <= radiusSquared;

    /// <summary>The extra touch of a mastered skill path, after the skill itself.</summary>
    private void Flourish(General g, GeneralSkill skill, Fix64 radiusSquared, BattleAbilityImpact impact)
    {
        switch (skill.Flourish)
        {
            case SkillFlourish.Rally:
            case SkillFlourish.Ward:
                for (int i = 0; i < _squads.Length; i++)
                {
                    Squad squad = _squads[i];
                    if (!FlourishReaches(g, squad, radiusSquared))
                    {
                        continue;
                    }

                    var before = (squad.Morale, squad.WardTicks);
                    if (skill.Flourish == SkillFlourish.Ward)
                    {
                        squad.WardTicks = System.Math.Max(squad.WardTicks, FlourishWardTicks);
                    }
                    else
                    {
                        squad.Morale = RaiseMorale(squad, squad.Morale, FlourishRallyMorale);
                    }
                    if (before != (squad.Morale, squad.WardTicks))
                        impact.AffectFormation(squad, BattleAbilityEffect.Mastery, morale: MoraleEffect(before.Morale, squad.Morale));
                }

                break;

            case SkillFlourish.SecondWind:
                Fix64 stamina = g.Stamina;
                g.Stamina = StaminaWithSecondWind(g);
                impact.RecoveredStamina = g.Stamina > stamina;
                break;

            case SkillFlourish.Sting:
                _queryBuffer.Clear();
                _grid.Query(g.Position, FlourishStingRadius, _queryBuffer);
                for (int k = 0; k < _queryBuffer.Count; k++)
                {
                    ref readonly Soldier target = ref _soldiers[_queryBuffer[k]];
                    if (IsGeneralSkillSoldierTarget(g, target, FlourishStingRadius * FlourishStingRadius))
                    {
                        _pendingHits.Add(new PendingHit(target.Id, FlourishStingDamage, TargetIsGeneral: false, SourceGeneralId: g.Id, Ability: impact));
                    }
                }

                break;

            default:
                break;
        }
    }

    /// <summary>Strikes every enemy around the general, soldiers and generals alike, with no cone and no target cap.</summary>
    private void Sweep(General g, GeneralSkill skill, Fix64 radiusSquared, BattleAbilityImpact impact)
    {
        _queryBuffer.Clear();
        _grid.Query(g.Position, skill.Radius, _queryBuffer);
        for (int k = 0; k < _queryBuffer.Count; k++)
        {
            ref readonly Soldier target = ref _soldiers[_queryBuffer[k]];
            if (!IsGeneralSkillSoldierTarget(g, target, radiusSquared))
            {
                continue;
            }

            int damage = System.Math.Max(1, skill.Power - _unitTypes[target.UnitIndex].Stats.Defense / 2 + Random.NextInt(0, 6));
            _pendingHits.Add(new PendingHit(target.Id, damage, TargetIsGeneral: false, SourceGeneralId: g.Id, Ability: impact));
        }

        for (int i = 0; i < _generals.Length; i++)
        {
            General other = _generals[i];
            if (!IsSweepGeneralTarget(g, other, radiusSquared))
            {
                continue;
            }

            int damage = System.Math.Max(1, skill.Power - other.Stats.Defense / 2);
            if (other.Blocking)
            {
                damage = System.Math.Max(1, (Fix64.FromInt(damage) * BlockDamageFactor).FloorToInt());
            }

            _pendingHits.Add(new PendingHit(other.Id, damage, TargetIsGeneral: true, SourceGeneralId: g.Id, Ability: impact));
        }
    }

    private void Rally(Squad squad)
    {
        squad.Rallies++;
        CloseRanks(squad);
        squad.State = SquadState.Wavering;
        squad.Order = SquadOrderKind.Hold;
        squad.TargetSquadId = -1;
        squad.AliveAtLastCheck = squad.Alive;
        Squad? threat = NearestEnemySquad(squad);
        if (threat is not null)
        {
            FixVec2 toward = threat.Anchor - squad.Anchor;
            if (!toward.IsZero)
            {
                squad.Facing = toward.Angle();
                squad.RefreshFacing();
            }
        }

        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].State == SoldierState.Routing)
            {
                _soldiers[i].State = SoldierState.Fighting;
                _soldiers[i].TargetId = -1;
            }
        }
    }

    /// <summary>Everyone standing in a burning cell takes a burn once a second; burns terrify like a blow from behind.</summary>
    private void BurnSoldiers()
    {
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            if (s.IsAlive && _fire.IsBurning(s.Position) && (_unitTypes[s.UnitIndex].Traits & UnitTraits.Amphibious) == 0)
            {
                // The sea folk's wet skins do not take fire.
                _pendingHits.Add(new PendingHit(i, FireRules.BurnDamage, TargetIsGeneral: false, SourceGeneralId: -1, Terror: true));
            }
        }
    }

    private void Rout(Squad squad)
    {
        squad.State = SquadState.Routing;
        squad.Morale = Fix64.Zero;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].State == SoldierState.Fighting)
            {
                _soldiers[i].State = SoldierState.Routing;
            }
        }

        for (int i = 0; i < _squads.Length; i++)
        {
            Squad friend = _squads[i];
            if (friend.Side == squad.Side && friend.Id != squad.Id && friend.IsFighting
                && (_unitTypes[friend.UnitIndex].Traits & UnitTraits.Monster) == 0
                && FixVec2.DistanceSquared(friend.Anchor, squad.Anchor) <= PanicRadiusSquared)
            {
                friend.Morale = Fix64.Max(Fix64.Zero, friend.Morale - PanicPenalty);
            }
        }
    }

    private void CheckWinner()
    {
        bool left = CanStillFight(0);
        bool right = CanStillFight(1);
        if (!left || !right)
        {
            _winner = !left && !right ? DrawWinner : !left ? 1 : 0;
            _endTick = Tick;
        }
        else if (GuardCart)
        {
            CheckCart();
        }
        else if (Tick - _lastHurtTick >= StalemateTicks && !SiegeApproachMayContinue())
        {
            _winner = DrawWinner;
            _endTick = Tick;
        }
    }

    private bool SiegeApproachMayContinue()
    {
        if (!IsSiege || _lastHurtTick > 0 || Tick >= SiegeOpeningStalemateTicks)
        {
            return false;
        }

        return _squads.Any(squad => squad.Side == 0 && squad.IsFighting
            && (squad.Order is SquadOrderKind.MoveTo or SquadOrderKind.Attack or SquadOrderKind.Follow)
            && squad.Anchor != TickStartAnchor(squad))
            || _engines.Any(engine => engine.State == SiegeEngineState.Moving && EngineHasRoute(engine));
    }

    /// <summary>
    /// Nearest living enemy soldier within <paramref name="radius"/>. During soldier updates the search uses
    /// positions from the start of the tick; after the moves (<paramref name="current"/>) it uses live ones.
    /// The grid is built from tick-start positions, so a live search widens the query by one tick of movement.
    /// </summary>
    private int NearestEnemySoldier(FixVec2 position, int side, Fix64 radius, bool current = false, bool visibleOnly = false)
    {
        var (minX, minY, maxX, maxY) = _grid.CellBounds(position, current ? radius + MaxMovePerTick : radius);
        int best = -1;
        Fix64 bestDistance = radius * radius;
        for (int y = minY; y <= maxY; y++)
        {
            int first = minX, last = maxX;
            _grid.LimitEnemyColumns(y, side, ref first, ref last);
            if (first > last)
                continue;

            Fix64 rowDistance = current ? Fix64.Zero : _grid.CellAxisDistanceSquared(position.Y, y);
            for (int x = first; x <= last; x++)
            {
                ReadOnlySpan<int> candidates = _grid.EnemyCandidatesInCell(y * _grid.CellsPerSide + x, side);
                // Only snapshot positions are still inside their indexed cell.
                if (candidates.IsEmpty || (!current && rowDistance + _grid.CellAxisDistanceSquared(position.X, x) > bestDistance))
                {
                    continue;
                }

                // Visit the same cells and soldier IDs in the same order, keeping the first exact tie.
                foreach (int j in candidates)
                {
                    ref readonly Soldier other = ref _soldiers[j];
                    if (other.Side == side || !other.IsAlive)
                    {
                        continue;
                    }

                    Fix64 distance = FixVec2.DistanceSquared(position, current ? other.Position : _tickStartPositions[j]);
                    if (distance > bestDistance || (best >= 0 && distance == bestDistance) || (visibleOnly && !CanSee(j, distance)))
                    {
                        continue;
                    }

                    bestDistance = distance;
                    best = j;
                }
            }
        }

        return best;
    }

    /// <summary>Nearest living soldier of any side within <paramref name="radius"/> that is not in <paramref name="squadId"/>, by tick-start positions.</summary>
    private int NearestSoldierOutsideSquad(FixVec2 position, int squadId, Fix64 radius)
    {
        _queryBuffer.Clear();
        _grid.Query(position, radius, _queryBuffer);
        int best = -1;
        Fix64 bestDistance = radius * radius;
        for (int k = 0; k < _queryBuffer.Count; k++)
        {
            int j = _queryBuffer[k];
            ref readonly Soldier other = ref _soldiers[j];
            if (other.SquadId == squadId || !other.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(position, _tickStartPositions[j]);
            if (d <= bestDistance && (best < 0 || d < bestDistance))
            {
                bestDistance = d;
                best = j;
            }
        }

        return best;
    }

    private void UpdateGeneral(General g)
    {
        if (!g.IsAlive)
        {
            return;
        }

        if (g.AttackCooldown > 0)
        {
            g.AttackCooldown--;
        }

        if (g.DashCooldown > 0)
        {
            g.DashCooldown--;
        }

        if (g.RallyCooldown > 0)
        {
            g.RallyCooldown--;
        }

        if (g.FrontTicks > 0)
        {
            g.FrontTicks--;
        }

        if (g.DuelCooldown > 0)
        {
            g.DuelCooldown--;
        }

        for (int k = 0; k < General.MaxSkills; k++)
        {
            if (g.SkillCooldowns[k] > 0)
            {
                g.SkillCooldowns[k]--;
            }
        }

        GeneralButtons buttons = g.PendingButtons;
        FixVec2 move = g.PendingMove;
        FixVec2 aim = g.PendingAim;
        g.PendingButtons = GeneralButtons.None;
        g.PendingMove = FixVec2.Zero;
        g.PendingAim = FixVec2.Zero;

        if (g.FieldCorps != 0 && !g.InDuel)
        {
            DirectFieldOfficer(g, out move, out aim, out buttons);
        }

        if ((buttons & GeneralButtons.Duel) != 0 && !g.InDuel && g.DuelCooldown == 0)
        {
            Challenge(g);
        }

        if (g.InDuel)
        {
            // In single combat the two close on each other and nobody else matters.
            FixVec2 toFoe = _generals[g.DuelWith].Position - g.Position;
            aim = toFoe;
            Fix64 closeEnough = g.Stats.Reach * 4 / 5;
            move = toFoe.LengthSquared > closeEnough * closeEnough ? toFoe : FixVec2.Zero;
        }

        if (!aim.IsZero)
        {
            g.Facing = aim.Angle();
        }
        else if (!move.IsZero)
        {
            g.Facing = move.Angle();
        }

        g.Blocking = (buttons & GeneralButtons.Block) != 0 && g.Stamina.Sign > 0;

        if ((buttons & GeneralButtons.Dash) != 0 && g.DashTicks == 0 && g.DashCooldown == 0 && g.Stamina >= DashCost && !move.IsZero)
        {
            g.DashTicks = DashDurationTicks;
            g.DashCooldown = DashCooldownTicks;
            g.Stamina -= DashCost;
        }

        if ((buttons & GeneralButtons.Rally) != 0 && g.RallyStatus.Ready)
        {
            RallyShout(g);
            g.RallyCooldown = RallyCooldownTicks;
            g.Stamina -= Fix64.FromInt(General.RallyStaminaCost);
        }

        for (int k = 0; k < g.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralButtons button = k == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
            GeneralSkill skill = g.Stats.Skills[k];
            if ((buttons & button) != 0 && g.SkillStatus(k).Ready)
            {
                CastSkill(g, k, skill);
                g.SkillCooldowns[k] = skill.Cooldown * SimClock.BattleTicksPerSecond;
                g.Stamina -= Fix64.FromInt(skill.Stamina);
            }
        }

        Fix64 speed = g.SpeedPerTick * Battlefield.SpeedFactor(GroundAt(g.Position), mounted: false) * WeatherRules.SpeedFactor(_weather, mounted: false);
        if (g.DashTicks > 0)
        {
            speed *= 3;
            g.DashTicks--;
        }
        else if (g.Blocking)
        {
            speed /= 2;
        }

        if (!move.IsZero)
        {
            FixVec2 direction = move.LengthSquared > Fix64.One ? move.Normalized() : move;
            g.Position = ClampToField(AvoidCliffs(g.Position, g.Position + direction * speed));
        }

        if (g.Blocking)
        {
            g.Stamina = Fix64.Max(Fix64.Zero, g.Stamina - BlockDrainPerTick);
        }
        else
        {
            g.Stamina = Fix64.Min(Fix64.FromInt(g.Stats.MaxStamina), g.Stamina + StaminaRegenPerTick);
        }

        if ((buttons & GeneralButtons.Attack) != 0 && g.AttackCooldown == 0 && !g.Blocking && g.Stamina >= SwingCost)
        {
            if (g.InDuel)
            {
                DuelStrike(g);
            }
            else
            {
                Swing(g);
            }

            g.AttackCooldown = SwingCooldownTicks;
            g.Stamina -= SwingCost;
        }
    }

    /// <summary>Calls out the nearest enemy general within reach of a challenge who is free to fight; both are bound until one yields.</summary>
    private void Challenge(General g)
    {
        General? foe = null;
        Fix64 best = DuelChallengeRadiusSquared;
        for (int i = 0; i < _generals.Length; i++)
        {
            General other = _generals[i];
            if (other.Side == g.Side || !other.IsAlive || other.InDuel || other.DuelCooldown > 0)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(other.Position, g.Position);
            if (d <= best)
            {
                best = d;
                foe = other;
            }
        }

        if (foe is null)
        {
            return;
        }

        g.DuelWith = foe.Id;
        foe.DuelWith = g.Id;
        g.DuelTicks = 0;
        foe.DuelTicks = 0;
    }

    /// <summary>A duellist's blow at his opponent: attack less half the defence and a wide roll, cut by a raised shield.</summary>
    private void DuelStrike(General g)
    {
        General foe = _generals[g.DuelWith];
        Fix64 reach = g.Stats.Reach + GeneralReachSlack;
        if (FixVec2.DistanceSquared(foe.Position, g.Position) > reach * reach)
        {
            return;
        }

        int damage = g.Stats.Attack - foe.Stats.Defense / 2 + Random.NextInt(0, 9);
        if (foe.Blocking)
        {
            damage = (Fix64.FromInt(damage) * BlockDamageFactor).FloorToInt();
        }

        _pendingHits.Add(new PendingHit(foe.Id, System.Math.Max(1, damage), TargetIsGeneral: true, SourceGeneralId: -1));
    }

    /// <summary>
    /// Settles duels after the blows land: a fallen or beaten duellist (at <see cref="DuelYieldPercent"/> of his health)
    /// loses, and the squads that saw it take heart or lose it; a duel that runs <see cref="DuelMaxTicks"/> ends even.
    /// Each pair is judged once, from the lower id.
    /// </summary>
    private void UpdateDuels()
    {
        for (int i = 0; i < _generals.Length; i++)
        {
            General a = _generals[i];
            if (!a.InDuel || a.DuelWith < a.Id)
            {
                continue;
            }

            General b = _generals[a.DuelWith];
            a.DuelTicks++;
            b.DuelTicks++;
            bool aBeaten = !a.IsAlive || a.Hp * 100 <= a.Stats.Hp * DuelYieldPercent;
            bool bBeaten = !b.IsAlive || b.Hp * 100 <= b.Stats.Hp * DuelYieldPercent;
            if (aBeaten == bBeaten && a.DuelTicks < DuelMaxTicks)
            {
                continue;
            }

            if (aBeaten != bBeaten)
            {
                General winner = aBeaten ? b : a;
                General loser = aBeaten ? a : b;
                winner.DuelsWon++;
                loser.DuelsLost++;
                winner.DuelCooldown = DuelWinnerCooldownTicks;
                loser.DuelCooldown = DuelLoserCooldownTicks;
                for (int q = 0; q < _squads.Length; q++)
                {
                    Squad squad = _squads[q];
                    if (!squad.IsFighting || FixVec2.DistanceSquared(squad.Anchor, winner.Position) > DuelWitnessRadiusSquared)
                    {
                        continue;
                    }

                    Fix64 max = Fix64.FromInt(_unitTypes[squad.UnitIndex].Stats.Morale);
                    squad.Morale = squad.Side == winner.Side
                        ? Fix64.Min(max, squad.Morale + DuelMorale)
                        : Fix64.Max(Fix64.Zero, squad.Morale - DuelMorale);
                }
            }
            else
            {
                a.DuelCooldown = DuelWinnerCooldownTicks;
                b.DuelCooldown = DuelWinnerCooldownTicks;
            }

            a.DuelWith = -1;
            b.DuelWith = -1;
        }
    }

    private void Swing(General g)
    {
        FixVec2 facing = FixVec2.FromAngle(g.Facing);
        Fix64 reachSquared = g.Stats.Reach * g.Stats.Reach;
        _queryBuffer.Clear();
        _grid.Query(g.Position, g.Stats.Reach, _queryBuffer);
        int hits = 0;
        for (int k = 0; k < _queryBuffer.Count && hits < MaxSwingTargets; k++)
        {
            ref readonly Soldier target = ref _soldiers[_queryBuffer[k]];
            if (target.Side == g.Side || !target.IsAlive)
            {
                continue;
            }

            FixVec2 delta = target.Position - g.Position;
            Fix64 distanceSquared = delta.LengthSquared;
            if (distanceSquared > reachSquared)
            {
                continue;
            }

            if (distanceSquared.Raw > 0 && FixVec2.Dot(facing, delta.Normalized()) < SwingCone)
            {
                continue;
            }

            int damage = System.Math.Max(1, g.Stats.Attack - _unitTypes[target.UnitIndex].Stats.Defense / 2 + Random.NextInt(0, 6));
            _pendingHits.Add(new PendingHit(target.Id, damage, TargetIsGeneral: false, SourceGeneralId: g.Id));
            hits++;
        }
    }

    private void StrikeGeneral(ref Soldier attacker, General target, UnitType unit)
    {
        int baseDamage = unit.Stats.Attack - target.Stats.Defense / 2 + Random.NextInt(0, 4);
        Squad striker = _squads[attacker.SquadId];
        bool chargeReady = CanDeliverCharge(in attacker, unit);
        bool charging = chargeReady && striker.ChargeBreakTicks == 0;
        int damage = AfterBlock(charging ? baseDamage + unit.Stats.Charge : baseDamage);
        if (chargeReady && !charging && striker.ChargeBreakSource is { } source)
            RecordWeakenedCharge(source, AfterBlock(baseDamage + unit.Stats.Charge) - damage);

        _pendingHits.Add(new PendingHit(target.Id, damage, TargetIsGeneral: true, SourceGeneralId: -1));
        attacker.Cooldown = MeleeCooldownTicks;
        attacker.MovingTicks = 0;

        int AfterBlock(int hitDamage) => System.Math.Max(1, target.Blocking
            ? (Fix64.FromInt(hitDamage) * BlockDamageFactor).FloorToInt() : hitDamage);
    }

    /// <summary>
    /// Lands every blow dealt this tick at once. Nobody gets to kill an opponent before that opponent has
    /// acted, which keeps two equal armies equal whatever order they are updated in.
    /// </summary>
    private void ApplyPendingHits()
    {
        for (int i = 0; i < _pendingHits.Count; i++)
        {
            PendingHit hit = _pendingHits[i];
            if (hit.TargetIsGeneral)
            {
                General g = _generals[hit.TargetId];
                _lastHurtTick = Tick;
                if (!g.IsAlive)
                {
                    continue;
                }

                g.Hp -= hit.Damage;
                hit.Ability?.HitGeneral(g);
                if (g.Hp <= 0)
                {
                    KillGeneral(g);
                }
            }
            else
            {
                ref Soldier s = ref _soldiers[hit.TargetId];
                _lastHurtTick = Tick;
                if (!s.IsAlive)
                {
                    continue;
                }

                int damage = Warded(hit.TargetId, hit.Damage);
                s.Hp -= damage;
                if (damage > 0 && hit.Ability is { } impact)
                    impact.HitSoldier(s, visible: !_squads[s.SquadId].Hidden);
                if (hit.SourceGeneralId >= 0 && _generals[hit.SourceGeneralId].Side != _squads[s.SquadId].Side)
                {
                    _generals[hit.SourceGeneralId].FrontTicks = FrontWindowTicks;
                }
                if (hit.Poison)
                {
                    Squad poisoned = _squads[s.SquadId];
                    poisoned.Morale = Fix64.Max(Fix64.Zero, poisoned.Morale - PoisonMoralePenalty);
                }

                if (s.Hp <= 0)
                {
                    if (hit.Terror || hit.Rear)
                    {
                        _squads[s.SquadId].ShockLosses++;
                    }

                    Kill(ref s);
                    if (hit.SourceGeneralId >= 0)
                    {
                        _generals[hit.SourceGeneralId].Kills++;
                    }
                }
            }
        }

        _pendingHits.Clear();
        if (_pendingGateDamage > 0)
        {
            bool stood = _gateHp > 0;
            _gateHp = System.Math.Max(0, _gateHp - AbsorbGateDamage(_pendingGateDamage));
            _pendingGateDamage = 0;
            _lastHurtTick = Tick;
            if (stood && _gateHp == 0)
            {
                GateFalls();
            }
        }
    }

    /// <summary>Damage dealt during a tick, applied once everyone has acted.</summary>
    private readonly record struct PendingHit(int TargetId, int Damage, bool TargetIsGeneral, int SourceGeneralId, bool Terror = false, bool Poison = false, bool Rear = false, BattleAbilityImpact? Ability = null);

    private void KillGeneral(General g)
    {
        g.State = GeneralState.Down;
        g.Hp = 0;
        g.Blocking = false;
        g.DashTicks = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side == g.Side && squad.IsFighting
                && FixVec2.DistanceSquared(squad.Anchor, g.Position) <= GeneralDeathRadiusSquared)
            {
                squad.Morale = Fix64.Max(Fix64.Zero, squad.Morale - GeneralDeathPenalty);
            }
        }
    }

    private General? NearestEnemyGeneral(FixVec2 position, int side, Fix64 radius)
    {
        General? best = null;
        Fix64 bestDistance = radius * radius;
        Fix64 broadReach = radius + Fix64.One;
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side == side || !g.IsAlive || g.InDuel)
            {
                // Soldiers stand back from single combat.
                continue;
            }

            FixVec2 delta = g.Position - position;
            // A whole tile of margin preserves the existing fixed-point inclusion and tie rules.
            if (Fix64.Abs(delta.X) > broadReach || Fix64.Abs(delta.Y) > broadReach)
            {
                continue;
            }
            Fix64 d = delta.LengthSquared;
            if (d <= bestDistance && (best is null || d < bestDistance))
            {
                bestDistance = d;
                best = g;
            }
        }

        return best;
    }

    /// <summary>The general whose banner a squad of the side follows for the player: theirs, else the side's first living one, else -1.</summary>
    private int BannerFor(int side, int playerId)
    {
        int any = -1;
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side != side || !g.IsAlive)
            {
                continue;
            }

            if (g.PlayerId == playerId)
            {
                return i;
            }

            any = any < 0 ? i : any;
        }

        return any;
    }

    /// <summary>Whether a general of the squad's own side fights at the front within reach of it.</summary>
    private bool OwnGeneralAtFront(Squad squad)
    {
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side == squad.Side && g.AtTheFront && FixVec2.DistanceSquared(squad.Anchor, g.Position) <= FrontRadiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private Fix64 RoutingMoraleRecovery(int side, FixVec2 anchor) =>
        RallyRecovery + (HasOwnGeneralNear(side, anchor) ? GeneralRallyBonus : Fix64.Zero);

    private bool HasOwnGeneralNear(int side, FixVec2 anchor)
    {
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side == side && g.IsAlive && FixVec2.DistanceSquared(anchor, g.Position) <= GeneralAuraRadiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMounted(UnitType unit) => (unit.Traits & UnitTraits.Mounted) != 0;

    /// <summary>A move aimed at rock stops at its nearest walkable edge, preferring the side the squad approaches from.</summary>
    public FixVec2 MarchDestination(FixVec2 requested, FixVec2 from)
    {
        FixVec2 target = ClampToField(requested);
        if (!_field.HasCliffs || _field.At(target) != Ground.Cliff)
        {
            return target;
        }

        int x = target.X.FloorToInt();
        int y = target.Y.FloorToInt();
        for (int radius = 1; radius <= 8; radius++)
        {
            FixVec2 nearest = from;
            Fix64 best = Fix64.MaxValue;
            for (int dy = -radius; dy <= radius; dy++)
            {
                int dx = radius - Math.Abs(dy);
                Consider(x - dx, y + dy);
                if (dx != 0)
                {
                    Consider(x + dx, y + dy);
                }
            }

            if (best != Fix64.MaxValue)
            {
                return nearest;
            }

            void Consider(int column, int row)
            {
                if ((uint)column >= (uint)_fieldSize || (uint)row >= (uint)_fieldSize || _field.At(column, row) == Ground.Cliff)
                {
                    return;
                }

                FixVec2 tile = FixVec2.FromInts(column, row) + new FixVec2(Fix64.Half, Fix64.Half);
                Fix64 distance = FixVec2.DistanceSquared(tile, from);
                if (distance < best)
                {
                    nearest = tile;
                    best = distance;
                }
            }
        }

        return from;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private FixVec2 AvoidCliffs(FixVec2 from, FixVec2 to) => _field.HasCliffs ? StepAroundCliff(from, to) : to;

    private FixVec2 StepAroundCliff(FixVec2 from, FixVec2 to)
    {
        if ((from.X.FloorToInt() == to.X.FloorToInt() && from.Y.FloorToInt() == to.Y.FloorToInt())
            || _paths.CliffsClear(from, to))
        {
            return to;
        }

        var across = new FixVec2(to.X, from.Y);
        if (across != from && _paths.CliffsClear(from, across))
        {
            return across;
        }

        var along = new FixVec2(from.X, to.Y);
        return _paths.CliffsClear(from, along) ? along : from;
    }

    private FixVec2 ClampToField(FixVec2 position) =>
        new(Fix64.Clamp(position.X, Fix64.Zero, _fieldMax), Fix64.Clamp(position.Y, Fix64.Zero, _fieldMax));
}
