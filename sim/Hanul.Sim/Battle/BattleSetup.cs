using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed record SquadSetup(
    ContentId UnitType,
    int Soldiers,
    FixVec2 Position,
    Fix64 Facing,
    FormationKind Formation = FormationKind.Line,
    int Veterans = 0);

/// <param name="MoraleShift">Points added to every squad's starting morale: the spirit the army brings from the campaign (0 in a skirmish).</param>
public sealed record ArmySetup(int Side, ContentId Culture, IReadOnlyList<SquadSetup> Squads, int MoraleShift = 0);

/// <summary>Everything needed to lay out a battle: content, seed, field, the two armies and their generals.</summary>
public sealed class BattleSetup
{
    public BattleSetup(
        ContentDatabase content,
        ulong seed,
        ArmySetup left,
        ArmySetup right,
        IReadOnlyList<GeneralSetup>? generals = null,
        int fieldSize = 200,
        Battlefield? field = null,
        BattleWeather weather = BattleWeather.Clear)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Side != 0 || right.Side != 1)
        {
            throw new ArgumentException("Armies must be side 0 (left) and side 1 (right).");
        }

        if (fieldSize < Battlefield.MinSize)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldSize), $"Field must be at least {Battlefield.MinSize} tiles.");
        }

        if (field is not null && field.Size != fieldSize)
        {
            throw new ArgumentException($"The battlefield is {field.Size} tiles a side but the field is {fieldSize}.", nameof(field));
        }

        Generals = generals ?? Array.Empty<GeneralSetup>();
        foreach (GeneralSetup general in Generals)
        {
            if (general.Side is not (0 or 1))
            {
                throw new ArgumentException($"General side {general.Side} must be 0 or 1.", nameof(generals));
            }
        }

        Armies = new[] { left, right };
        foreach (GeneralSetup general in Generals)
        {
            ArmySetup army = Armies[general.Side];
            int first = general.Side == 0 ? 0 : left.Squads.Count;
            if (general.FieldCorps < 0 || general.FieldCorps > 5
                || (general.FieldCorps == 0 ? general.LeadSquadId != -1
                    : (uint)(general.LeadSquadId - first) >= army.Squads.Count))
            {
                throw new ArgumentException("Field officers must lead a squad on their own side.", nameof(generals));
            }
        }
        Seed = seed;
        FieldSize = fieldSize;
        Field = field ?? Battlefield.Flat(fieldSize);
        Weather = weather;
    }

    public ContentDatabase Content { get; }

    public ulong Seed { get; }

    public IReadOnlyList<ArmySetup> Armies { get; }

    public IReadOnlyList<GeneralSetup> Generals { get; }

    public int FieldSize { get; }

    /// <summary>The ground under the battle; flat unless the setup was given a terrain to draw it from.</summary>
    public Battlefield Field { get; }

    /// <summary>The sky over the battle; clear unless the setup was given one.</summary>
    public BattleWeather Weather { get; }

    /// <summary>Strength of the town gate when the field has one; a town gate's <see cref="BattleWorld.GateMaxHp"/> unless a manor's gatehouse says otherwise.</summary>
    public int? GateHp { get; init; }

    /// <summary>Side zero guards a grain cart on a campaign road.</summary>
    public bool GuardCart { get; init; }

    /// <summary>The besiegers' rams, towers and ladders; only a field with a town wall uses them.</summary>
    public SiegeKit Kit { get; init; }

    /// <summary>The same battle with each army's starting morale shifted by the given points.</summary>
    public BattleSetup WithSpirit(int left, int right) =>
        new(Content, Seed, Armies[0] with { MoraleShift = left }, Armies[1] with { MoraleShift = right }, Generals, FieldSize, Field, Weather)
        {
            GateHp = GateHp,
            GuardCart = GuardCart,
            Kit = Kit,
        };

    /// <summary>
    /// Standard test battle: each culture fields its infantry, spear, archer and cavalry squads plus one
    /// general, facing each other across the middle of a 200-tile field. <paramref name="scale"/> multiplies squad sizes.
    /// With a <paramref name="terrain"/> the field gets that terrain's woods, hills and water; without one it is flat.
    /// <paramref name="weather"/> sets the sky; the benchmark is clear. With <paramref name="wonders"/> each side also
    /// fields its sorcerer circle behind the archers and its monsters on the open wing, where the culture has them.
    /// </summary>
    public static BattleSetup Skirmish(ContentDatabase content, ulong seed, ContentId leftCulture, ContentId rightCulture, int scale = 1, Terrain? terrain = null, BattleWeather weather = BattleWeather.Clear, bool wonders = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be positive.");
        }

        var generals = new[]
        {
            new GeneralSetup(0, PlayerId: 0, FixVec2.FromInts(66, 100), Fix64.Zero, GeneralStatsOf(content, leftCulture)),
            new GeneralSetup(1, PlayerId: 1, FixVec2.FromInts(134, 100), Fix64.Pi, GeneralStatsOf(content, rightCulture)),
        };

        return new BattleSetup(
            content,
            seed,
            new ArmySetup(0, leftCulture, StandardArmy(content, leftCulture, side: 0, scale, wonders)),
            new ArmySetup(1, rightCulture, StandardArmy(content, rightCulture, side: 1, scale, wonders)),
            generals,
            field: FieldFor(seed, terrain),
            weather: weather);
    }

    /// <summary>Soldiers in a sorcerer circle of the standard army.</summary>
    public const int CircleSize = 20;

    /// <summary>Beasts in a monster squad of the standard army.</summary>
    public const int BeastCount = 6;

    /// <summary>
    /// An assault on a walled town: the besiegers (left, side 0) form up as in a skirmish; the town's wall runs the
    /// field's height at <see cref="SiegeWallX"/> with a gate in the middle, the defenders' archers man the wall either
    /// side of the gate and their foot and horse wait behind it.
    /// </summary>
    public static BattleSetup Siege(ContentDatabase content, ulong seed, ContentId besiegers, ContentId defenders, int scale = 1, Terrain? terrain = null, BattleWeather weather = BattleWeather.Clear, SiegeKit kit = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Scale must be positive.");
        }

        var generals = new[]
        {
            new GeneralSetup(0, PlayerId: 0, FixVec2.FromInts(66, 100), Fix64.Zero, GeneralStatsOf(content, besiegers)),
            new GeneralSetup(1, PlayerId: 1, FixVec2.FromInts(SiegeWallX + 14, 100), Fix64.Pi, GeneralStatsOf(content, defenders)),
        };

        SiegeWorks works = terrain switch
        {
            Terrain.Forest or Terrain.Jungle => new SiegeWorks(1, 2, 72, 3),
            Terrain.Hills or Terrain.Mountain => new SiegeWorks(4, 4, 132, 3, RidgeCurtain: true),
            Terrain.River or Terrain.Coast => new SiegeWorks(2, 4, 100, 4),
            Terrain.Desert or Terrain.Steppe => new SiegeWorks(3, 2, 110, 5),
            _ => new SiegeWorks(2, 0, 100, 4),
        };
        Battlefield field = Battlefield.WithWorks(FieldFor(seed, terrain) ?? Battlefield.Flat(200),
            SiegeWallX, works.GateHalfWidth, works.Thickness, works.Towers, works.WetApproach, works.RidgeCurtain);
        return new BattleSetup(
            content,
            seed,
            new ArmySetup(0, besiegers, StandardArmy(content, besiegers, side: 0, scale)),
            new ArmySetup(1, defenders, Garrison(content, defenders, scale)),
            generals,
            field: field,
            weather: weather)
        {
            GateHp = BattleWorld.GateMaxHp * works.GatePercent / 100,
            Kit = kit,
        };
    }

    /// <summary>Column of the town wall's outer face in a siege.</summary>
    public const int SiegeWallX = 136;

    private static List<SquadSetup> Garrison(ContentDatabase content, ContentId culture, int scale)
    {
        IReadOnlyList<UnitType> units = content.UnitsOf(culture);
        if (units.Count == 0)
        {
            throw new ArgumentException($"Culture {culture} has no units.", nameof(culture));
        }

        var squads = new List<SquadSetup>();
        void Add(UnitRole role, int count, int x, int y)
        {
            UnitType? unit = units.FirstOrDefault(u => u.Role == role);
            if (unit is not null)
            {
                squads.Add(new SquadSetup(unit.Id, count * scale, FixVec2.FromInts(x, y), Fix64.Pi));
            }
        }

        Add(UnitRole.Infantry, 60, SiegeWallX + 8, 100);
        Add(UnitRole.Spear, 60, SiegeWallX + 8, 78);
        Add(UnitRole.Archer, 40, SiegeWallX, 82);
        Add(UnitRole.Cavalry, 30, SiegeWallX + 20, 118);
        return squads;
    }

    /// <summary>
    /// A field battle between two campaign armies: each side's unit blocks are laid out by role like a skirmish, in the
    /// order given, so survivors can be read back squad by squad. Each side gets its culture's general, or the stats of
    /// the person leading the army when the campaign names one.
    /// </summary>
    public static BattleSetup FromArmies(
        ContentDatabase content,
        ulong seed,
        ContentId leftCulture,
        IReadOnlyList<(ContentId Unit, int Count)> left,
        ContentId rightCulture,
        IReadOnlyList<(ContentId Unit, int Count)> right,
        Terrain? terrain = null,
        GeneralStats? leftGeneral = null,
        GeneralStats? rightGeneral = null,
        BattleWeather weather = BattleWeather.Clear,
        IReadOnlyList<int>? leftVeterans = null,
        IReadOnlyList<int>? rightVeterans = null,
        Battlefield? field = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var generals = new[]
        {
            new GeneralSetup(0, PlayerId: 0, FixVec2.FromInts(66, 100), Fix64.Zero, leftGeneral ?? GeneralStatsOf(content, leftCulture)),
            new GeneralSetup(1, PlayerId: 1, FixVec2.FromInts(134, 100), Fix64.Pi, rightGeneral ?? GeneralStatsOf(content, rightCulture)),
        };

        return new BattleSetup(
            content,
            seed,
            new ArmySetup(0, leftCulture, LayOut(content, left, side: 0, leftVeterans)),
            new ArmySetup(1, rightCulture, LayOut(content, right, side: 1, rightVeterans)),
            generals,
            field: field ?? FieldFor(seed, terrain),
            weather: weather);
    }

    /// <summary>Side of the square field a great battle is fought on.</summary>
    public const int GrandFieldSize = 400;

    /// <summary>
    /// A great battle (대군 전투): each side fields <paramref name="corps"/> corps abreast in each of
    /// <paramref name="lines"/> lines, every corps the culture's standard army at twice its size (foot in the middle,
    /// archers behind, horse on the outer side), the later lines reserves behind the first. Five corps use a wider field.
    /// Four corps in two lines give some three thousand men a side in sixty-four squads: big enough for the large war,
    /// small enough for a modest machine to simulate at full speed.
    /// </summary>
    public static BattleSetup Grand(ContentDatabase content, ulong seed, ContentId leftCulture, ContentId rightCulture, int corps = 4, int lines = 2, Terrain? terrain = null, BattleWeather weather = BattleWeather.Clear, bool wonders = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (corps is < 1 or > 5 || lines is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(corps), "A great battle has one to five corps in one to three lines.");
        }

        int fieldSize = corps == 5 ? GrandFieldSize + 100 : GrandFieldSize;
        int middle = fieldSize / 2;
        GeneralStats leftStats = GeneralStatsOf(content, leftCulture);
        GeneralStats rightStats = GeneralStatsOf(content, rightCulture);
        var generals = new List<GeneralSetup>
        {
            new(0, PlayerId: 0, FixVec2.FromInts(middle - 46, middle), Fix64.Zero, leftStats),
            new(1, PlayerId: 1, FixVec2.FromInts(middle + 46, middle), Fix64.Pi, rightStats),
        };
        var leftLeads = new List<(int Corps, int Squad)>();
        var rightLeads = new List<(int Corps, int Squad)>();
        List<SquadSetup> leftArmy = GrandArmy(content, leftCulture, 0, corps, lines, wonders, middle, leftLeads);
        List<SquadSetup> rightArmy = GrandArmy(content, rightCulture, 1, corps, lines, wonders, middle, rightLeads);
        if (corps == 5)
        {
            AddFieldOfficers(0, leftStats, leftArmy, leftLeads, 0);
            AddFieldOfficers(1, rightStats, rightArmy, rightLeads, leftArmy.Count);
        }
        return new BattleSetup(
            content,
            seed,
            new ArmySetup(0, leftCulture, leftArmy),
            new ArmySetup(1, rightCulture, rightArmy),
            generals,
            fieldSize: fieldSize,
            field: terrain is null ? null : Battlefield.Generate(seed, terrain.Value, fieldSize),
            weather: weather);

        void AddFieldOfficers(int side, GeneralStats commander, List<SquadSetup> army,
            List<(int Corps, int Squad)> leads, int first)
        {
            GeneralStats stats = commander with
            {
                Hp = Math.Max(1, commander.Hp * 3 / 5),
                Attack = Math.Max(1, commander.Attack * 2 / 3),
                Speed = Fix64.Max(commander.Speed, Fix64.FromInt(5)),
                Skills = Array.Empty<GeneralSkill>(),
            };
            foreach ((int corpsNumber, int squadIndex) in leads)
            {
                SquadSetup lead = army[squadIndex];
                FixVec2 behind = FixVec2.FromInts(side == 0 ? -FieldOfficerDistance : FieldOfficerDistance, 0);
                generals.Add(new GeneralSetup(side, PlayerId: -1, lead.Position + behind, lead.Facing, stats)
                {
                    FieldCorps = corpsNumber,
                    LeadSquadId = first + squadIndex,
                });
            }
        }
    }

    internal const int FieldOfficerDistance = 5;

    private static List<SquadSetup> GrandArmy(ContentDatabase content, ContentId culture, int side, int corps,
        int lines, bool wonders, int middle, List<(int Corps, int Squad)> leads)
    {
        IReadOnlyList<UnitType> units = content.UnitsOf(culture);
        if (units.Count == 0)
        {
            throw new ArgumentException($"Culture {culture} has no units.", nameof(culture));
        }

        const int Size = 2;
        const int CorpsSpan = 92;
        const int LineDepth = 34;
        int back = side == 0 ? -1 : 1;
        Fix64 facing = side == 0 ? Fix64.Zero : Fix64.Pi;
        var squads = new List<SquadSetup>();
        for (int line = 0; line < lines; line++)
        {
            int frontX = middle + back * (40 + line * LineDepth);
            for (int c = 0; c < corps; c++)
            {
                // Corps centred on the field's middle, spaced so the foot of neighbours do not touch.
                int y = middle + (2 * c - (corps - 1)) * CorpsSpan / 2;
                int outward = y < middle ? -1 : 1;
                void Add(UnitRole role, int count, int dx, int dy)
                {
                    UnitType? unit = units.FirstOrDefault(u => u.Role == role);
                    if (unit is not null)
                    {
                        squads.Add(new SquadSetup(unit.Id, count * Size, FixVec2.FromInts(frontX + back * dx, y + dy), facing));
                    }
                }

                int lead = squads.Count;
                Add(UnitRole.Infantry, 60, 0, 21);
                Add(UnitRole.Spear, 60, 0, -21);
                Add(UnitRole.Archer, 40, 9, 0);
                Add(UnitRole.Cavalry, 30, 14, outward * 34);
                if (line == 0 && squads.Count > lead)
                {
                    leads.Add((c + 1, lead));
                }
                if (wonders && line == 0)
                {
                    // The front line's corps each bring a circle behind the archers and beasts on the inner wing.
                    Add(UnitRole.Support, CircleSize / Size, 16, 0);
                    Add(UnitRole.Unique, BeastCount / Size, 2, -outward * 34);
                }
            }
        }

        return squads;
    }

    /// <summary>The 200-tile field a terrain draws for this seed, or null for the flat benchmark field.</summary>
    public static Battlefield? FieldFor(ulong seed, Terrain? terrain) =>
        terrain is null ? null : Battlefield.Generate(seed, terrain.Value, 200);

    /// <summary>The culture's general as battle stats; a culture without an archetype gets the shared defaults and no skills.</summary>
    public static GeneralStats GeneralStatsOf(ContentDatabase content, ContentId culture)
    {
        ArgumentNullException.ThrowIfNull(content);
        GeneralArchetype? archetype = content.GetCulture(culture).General;
        return archetype is null ? GeneralStats.Default : GeneralStats.From(archetype);
    }

    private static List<SquadSetup> StandardArmy(ContentDatabase content, ContentId culture, int side, int scale, bool wonders = false)
    {
        IReadOnlyList<UnitType> units = content.UnitsOf(culture);
        if (units.Count == 0)
        {
            throw new ArgumentException($"Culture {culture} has no units.", nameof(culture));
        }

        int frontX = side == 0 ? 70 : 130;
        int back = side == 0 ? -1 : 1;
        Fix64 facing = side == 0 ? Fix64.Zero : Fix64.Pi;
        var squads = new List<SquadSetup>();

        void Add(UnitRole role, int count, int dx, int y)
        {
            UnitType? unit = units.FirstOrDefault(u => u.Role == role);
            if (unit is not null)
            {
                squads.Add(new SquadSetup(unit.Id, count * scale, FixVec2.FromInts(frontX + back * dx, y), facing));
            }
        }

        Add(UnitRole.Infantry, 60, 0, 100);
        Add(UnitRole.Spear, 60, 0, 78);
        Add(UnitRole.Archer, 40, 8, 100);
        Add(UnitRole.Cavalry, 30, 4, 126);
        if (wonders)
        {
            Add(UnitRole.Support, CircleSize, 14, 100);
            Add(UnitRole.Unique, BeastCount, 2, 58);
        }

        return squads;
    }

    /// <summary>Places blocks by role where the standard army puts them; a second block of a role stands beside the first.</summary>
    /// <summary>
    /// An assault on a lord's manor: the besiegers (left) as in a field battle, the holders (right) behind a wall built
    /// from the manor's own ring: thicker of stone, towers where it has them, a gate as strong as its gatehouse. The
    /// holders' archers stand on the wall, the rest behind it, the manor's garrison after the army's own squads; the
    /// besiegers bring the engines of <paramref name="kit"/>.
    /// </summary>
    public static BattleSetup ManorSiege(
        ContentDatabase content,
        ulong seed,
        ContentId besiegerCulture,
        IReadOnlyList<(ContentId Unit, int Count)> besiegers,
        ContentId holderCulture,
        IReadOnlyList<(ContentId Unit, int Count)> holders,
        SiegeWorks works,
        Terrain? terrain = null,
        GeneralStats? besiegerGeneral = null,
        GeneralStats? holderGeneral = null,
        BattleWeather weather = BattleWeather.Clear,
        SiegeKit kit = default,
        IReadOnlyList<int>? besiegerVeterans = null,
        IReadOnlyList<int>? holderVeterans = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(besiegers);
        ArgumentNullException.ThrowIfNull(holders);
        ArgumentNullException.ThrowIfNull(works);
        var generals = new[]
        {
            new GeneralSetup(0, PlayerId: 0, FixVec2.FromInts(66, 100), Fix64.Zero, besiegerGeneral ?? GeneralStatsOf(content, besiegerCulture)),
            new GeneralSetup(1, PlayerId: 1, FixVec2.FromInts(SiegeWallX + works.Thickness + 12, 100), Fix64.Pi, holderGeneral ?? GeneralStatsOf(content, holderCulture)),
        };
        Battlefield field = Battlefield.WithWorks(FieldFor(seed, terrain) ?? Battlefield.Flat(200),
            SiegeWallX, works.GateHalfWidth, works.Thickness, works.Towers, works.WetApproach, works.RidgeCurtain);
        return new BattleSetup(
            content,
            seed,
            new ArmySetup(0, besiegerCulture, LayOut(content, besiegers, side: 0, besiegerVeterans)),
            new ArmySetup(1, holderCulture, LayOutHolders(content, holders, works.Thickness, holderVeterans)),
            generals,
            field: field,
            weather: weather)
        {
            GateHp = Math.Max(1, BattleWorld.GateMaxHp * Math.Max(10, works.GatePercent) / 100),
            Kit = kit,
        };
    }

    private static List<SquadSetup> LayOutHolders(ContentDatabase content, IReadOnlyList<(ContentId Unit, int Count)> blocks, int thickness, IReadOnlyList<int>? veterans = null)
    {
        if (blocks.Count == 0)
        {
            throw new ArgumentException("An army needs at least one block.", nameof(blocks));
        }

        var squads = new List<SquadSetup>(blocks.Count);
        int archers = 0;
        int foot = 0;
        for (int b = 0; b < blocks.Count; b++)
        {
            (ContentId unitId, int count) = blocks[b];
            if (count <= 0)
            {
                throw new ArgumentException($"Block of {unitId} has no soldiers.", nameof(blocks));
            }

            UnitType unit = content.GetUnit(unitId);
            (int x, int y) = unit.Role switch
            {
                UnitRole.Archer or UnitRole.Skirmisher => (SiegeWallX + (thickness - 1) / 2, (archers++ % 2 == 0 ? 82 : 118) - (archers - 1) / 2 * 10),
                UnitRole.Cavalry or UnitRole.HeavyCavalry => (SiegeWallX + thickness + 20, 118),
                _ => (SiegeWallX + thickness + 6 + (foot / 3) * 6, 78 + (foot++ % 3) * 22),
            };
            squads.Add(new SquadSetup(unitId, count, FixVec2.FromInts(x, y), Fix64.Pi, Veterans: VeteransOf(veterans, b, count)));
        }

        return squads;
    }

    /// <summary>The veterans of block <paramref name="index"/>, clamped to the block's soldiers; none when no list is given.</summary>
    private static int VeteransOf(IReadOnlyList<int>? veterans, int index, int count) =>
        veterans is null || index >= veterans.Count ? 0 : Math.Clamp(veterans[index], 0, count);

    private static List<SquadSetup> LayOut(ContentDatabase content, IReadOnlyList<(ContentId Unit, int Count)> blocks, int side, IReadOnlyList<int>? veterans = null)
    {
        if (blocks.Count == 0)
        {
            throw new ArgumentException("An army needs at least one block.", nameof(blocks));
        }

        int frontX = side == 0 ? 70 : 130;
        int back = side == 0 ? -1 : 1;
        Fix64 facing = side == 0 ? Fix64.Zero : Fix64.Pi;
        var seen = new int[Enum.GetValues<UnitRole>().Length];
        var squads = new List<SquadSetup>(blocks.Count);
        for (int b = 0; b < blocks.Count; b++)
        {
            (ContentId unitId, int count) = blocks[b];
            if (count <= 0)
            {
                throw new ArgumentException($"Block of {unitId} has no soldiers.", nameof(blocks));
            }

            UnitType unit = content.GetUnit(unitId);
            (int dx, int y) = unit.Role switch
            {
                UnitRole.Spear => (0, 78),
                UnitRole.Archer => (8, 100),
                UnitRole.Cavalry => (4, 126),
                UnitRole.Support => (14, 100),
                UnitRole.Unique => (2, 58),
                _ => (0, 100),
            };
            int shift = seen[(int)unit.Role]++;
            squads.Add(new SquadSetup(unitId, count, FixVec2.FromInts(frontX + back * (dx + shift * 6), y - shift * 22), facing, Veterans: VeteransOf(veterans, b, count)));
        }

        return squads;
    }
}

/// <summary>What a manor's ring of walls brings to the field of a siege: how thick the wall is, its towers, and its gate.</summary>
public sealed record SiegeWorks(int Thickness, int Towers, int GatePercent, int GateHalfWidth, bool WetApproach = false, bool RidgeCurtain = false);
