using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed record SquadSetup(
    ContentId UnitType,
    int Soldiers,
    FixVec2 Position,
    Fix64 Facing,
    FormationKind Formation = FormationKind.Line);

public sealed record ArmySetup(int Side, ContentId Culture, IReadOnlyList<SquadSetup> Squads);

/// <summary>Everything needed to lay out a battle: content, seed, field, the two armies and their generals.</summary>
public sealed class BattleSetup
{
    public BattleSetup(
        ContentDatabase content,
        ulong seed,
        ArmySetup left,
        ArmySetup right,
        IReadOnlyList<GeneralSetup>? generals = null,
        int fieldSize = 200)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Side != 0 || right.Side != 1)
        {
            throw new ArgumentException("Armies must be side 0 (left) and side 1 (right).");
        }

        if (fieldSize < 20)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldSize), "Field must be at least 20 tiles.");
        }

        Generals = generals ?? Array.Empty<GeneralSetup>();
        foreach (GeneralSetup general in Generals)
        {
            if (general.Side is not (0 or 1))
            {
                throw new ArgumentException($"General side {general.Side} must be 0 or 1.", nameof(generals));
            }
        }

        Seed = seed;
        Armies = new[] { left, right };
        FieldSize = fieldSize;
    }

    public ContentDatabase Content { get; }

    public ulong Seed { get; }

    public IReadOnlyList<ArmySetup> Armies { get; }

    public IReadOnlyList<GeneralSetup> Generals { get; }

    public int FieldSize { get; }

    /// <summary>
    /// Standard test battle: each culture fields its infantry, spear, archer and cavalry squads plus one
    /// general, facing each other across the middle of a 200-tile field. <paramref name="scale"/> multiplies squad sizes.
    /// </summary>
    public static BattleSetup Skirmish(ContentDatabase content, ulong seed, ContentId leftCulture, ContentId rightCulture, int scale = 1)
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
            new ArmySetup(0, leftCulture, StandardArmy(content, leftCulture, side: 0, scale)),
            new ArmySetup(1, rightCulture, StandardArmy(content, rightCulture, side: 1, scale)),
            generals);
    }

    /// <summary>The culture's general as battle stats; a culture without an archetype gets the shared defaults and no skills.</summary>
    public static GeneralStats GeneralStatsOf(ContentDatabase content, ContentId culture)
    {
        ArgumentNullException.ThrowIfNull(content);
        GeneralArchetype? archetype = content.GetCulture(culture).General;
        return archetype is null ? GeneralStats.Default : GeneralStats.From(archetype);
    }

    private static List<SquadSetup> StandardArmy(ContentDatabase content, ContentId culture, int side, int scale)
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
        return squads;
    }
}
