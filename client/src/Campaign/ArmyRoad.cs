using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The overland leg of the army the player is personally leading.</summary>
internal readonly record struct ArmyRoad(Army Army, int Way, int From, int To, float Progress)
{
    public static ArmyRoad? Current(CampaignRun? run)
    {
        if (run?.Hero is not { IsAlive: true, Army: >= 0 } hero
            || run.World.ArmyById(hero.Army) is not { State: ArmyState.Marching, AtSea: false } army
            || army.General != hero.Id)
            return null;

        // At a through stop the edge still names the leg just completed. On
        // an edge a halt order clears Path but the army finishes that leg.
        bool atNode = army.Node >= 0;
        if (atNode && army.Path.Count == 0) return null;
        int from = atNode ? army.Node : army.EdgeFrom;
        int to = atNode ? army.Path[0] : army.EdgeTo;
        CampaignWorld world = run.World;
        // WayBetween exists only between two land regions. A shore path
        // has sea scenery and tides but the army does not embark there.
        int way = world.WayBetween(from, to);
        if (way < 0) return null;

        return new ArmyRoad(army, way, from, to, atNode ? 0f : LinkProgress(world, army));
    }

    // A completed march leaves its endpoints on the army, including on
    // older saves. A reversal names the road we retraced, not a claim
    // that this company reached the town at the other end.
    public static int ReturnFrom(CampaignWorld world, Army army)
    {
        int from = army.EdgeFrom;
        if (army is not { State: ArmyState.Idle, IsAlive: true, AtSea: false, Militia: false, Path.Count: 0 }
            || army.EdgeTo != army.Node || army.Node == from || army.Progress.Sign != 0
            || (uint)army.Node >= (uint)world.RegionCount || (uint)from >= (uint)world.RegionCount
            || world.IsSea(army.Node) || world.IsSea(from)) return -1;
        return world.WayBetween(army.Node, from) >= 0 ? from : -1;
    }

    // The world map and the field must switch direction on the same tick.
    public static float LinkProgress(CampaignWorld world, Army army)
    {
        var distance = world.LinkLength(army.EdgeFrom, army.EdgeTo);
        return distance.Sign > 0 ? Math.Clamp((float)(army.Progress / distance).ToDouble(), 0f, 1f) : 0f;
    }

    // Only compare positions on this leg. The next step in an enemy's orders
    // is private. Once the two columns have passed, it is no longer a warning.
    public static bool Opposite(CampaignWorld world, Army own, Army other) =>
        own.Node < 0 && own.State == ArmyState.Marching && !own.AtSea && own.IsAlive
        && other.Node < 0 && other.EdgeFrom == own.EdgeTo && other.EdgeTo == own.EdgeFrom
        && other.State == ArmyState.Marching && other.IsAlive && !other.AtSea
        && world.Hostile(own, other);

    public static bool Oncoming(CampaignWorld world, Army own, Army other) =>
        Opposite(world, own, other) && own.Progress + other.Progress <= world.LinkLength(own.EdgeFrom, own.EdgeTo);

    public static bool Separating(CampaignWorld world, Army own, Army other) =>
        Opposite(world, own, other) && own.Progress + other.Progress > world.LinkLength(own.EdgeFrom, own.EdgeTo);

    public static string Approach(CampaignRun run, Army other, bool behind = false)
    {
        string who = other.General >= 0 ? run.PersonName(other.General) : run.ArmyLabel(other.Id);
        if (behind) return Loc.IsEnglish ? $"{who} ({other.Strength}) behind" : $"후방 {who} {other.Strength}명";
        return Loc.IsEnglish ? $"{who} ({other.Strength}) approaching" : $"{who} {other.Strength}명 접근";
    }
}

public sealed partial class CampaignRun
{
    // A route search starts at the far end of the road and can pick a detour.
    // Pin only the short trip back to the town we just left, including on reload.
    internal bool TurnMarchBack(Army army)
    {
        if (!Commands(army) || !World.CanTurnMarchBack(army)) return false;
        TakeBackMarch(army.Id);
        _simulation.Submit(new ArmyMoveCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = army.Id,
            Target = World.RegionData(army.EdgeFrom).Id, FixedPath = [army.EdgeFrom],
        });
        return true;
    }
}
