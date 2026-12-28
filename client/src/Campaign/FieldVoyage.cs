using System.Numerics;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>A direct sea link has no overland way. An inlet or a tidal road between towns still does.</summary>
internal readonly record struct FieldVoyage(int From, int To, int Sea, int Duration, bool BetweenSeas, Vector2 Start, Vector2 End, Vector2 Bend)
{
    internal static bool OnLink(CampaignWorld world, Character hero) =>
        hero is { IsAlive: true, Army: < 0, TravelTo: >= 0, Region: >= 0 }
        && hero.Region < world.RegionCount && hero.TravelTo < world.RegionCount
        && (world.IsSea(hero.Region) || world.IsSea(hero.TravelTo));

    internal static FieldVoyage Begin(CampaignWorld world, Character hero, float width, float height)
    {
        int from = hero.Region, to = hero.TravelTo;
        var a = world.RegionData(from).Position;
        var b = world.RegionData(to).Position;
        Vector2 axis = new(b.X - a.X, b.Y - a.Y);
        return Plot(from, to, world.IsSea(from), world.IsSea(to), world.TravelTicks(from, to), axis, width, height);
    }

    // Start or finish at the centre of the navigable sea. A shoreward leg retraces the same channel.
    internal static FieldVoyage Plot(int from, int to, bool fromSea, bool toSea, int ticks,
        Vector2 bearing, float width, float height)
    {
        Vector2 centre = new(width * .5f, height * .5f);
        Vector2 axis = bearing == Vector2.Zero ? (from < to ? Vector2.UnitX : -Vector2.UnitX) : Vector2.Normalize(bearing);
        float reach = Math.Min((centre.X - 56f) / Math.Max(.001f, Math.Abs(axis.X)),
            (centre.Y - 56f) / Math.Max(.001f, Math.Abs(axis.Y)));
        Vector2 start = fromSea ? centre : centre - axis * reach;
        Vector2 end = toSea && !fromSea ? centre : centre + axis * reach;
        float turn = ((from ^ to) & 1) == 0 ? 1f : -1f;
        Vector2 bend = new Vector2(-axis.Y, axis.X) * (turn * (from < to ? 1f : -1f) * reach * .095f);
        return new(from, to, fromSea ? from : to, Math.Max(1, ticks), fromSea && toSea, start, end, bend);
    }

    internal float Progress(int remaining, int? recorded)
    {
        // Sea speed is constant. Resolve the sub-pixel motion within the saved per-mille
        // interval, but never let a legacy or adjusted fare pull us off the recorded leg.
        float clock = Math.Clamp(1f - remaining / (float)Duration, 0f, 1f);
        if (recorded is not int part) return clock;
        return Math.Clamp(clock, part / 1000f, Math.Min(1f, (part + 1) / 1000f));
    }

    internal Vector2 Position(float t) => Vector2.Lerp(Start, End, t) + Bend * (4f * t * (1f - t));
    internal Vector2 Heading(float t) => Vector2.Normalize(End - Start + Bend * (4f - 8f * t));

    // Place the last port first. Slide neighbouring buoys onto a second arc
    // before changing their map bearing. No simulation order or random draw.
    internal static Vector2[] Moorings(IReadOnlyList<Vector2> bearings, int home)
    {
        var marks = new Vector2[bearings.Count];
        static Vector2 OnArc(Vector2 axis, float size)
            => axis * (size / (axis / new Vector2(168, 100)).Length());
        if ((uint)home < (uint)marks.Length)
            marks[home] = OnArc(bearings[home] == Vector2.Zero ? Vector2.UnitX : bearings[home], .59f);

        for (int i = 0; i < marks.Length; i++)
        {
            if (i == home) continue;
            float angle = MathF.Atan2(bearings[i].Y, bearings[i].X);
            float best = -1f;
            for (int turn = 0; turn <= 36 && best < 42f * 42f; turn++)
            {
                float delta = ((turn + 1) / 2) * (turn % 2 == 0 ? -.08f : .08f);
                Vector2 axis = new(MathF.Cos(angle + delta), MathF.Sin(angle + delta));
                for (int row = 0; row < 3; row++)
                {
                    Vector2 point = OnArc(axis, row switch { 0 => 1f, 1 => .64f, _ => .82f });
                    float gap = float.MaxValue;
                    for (int j = 0; j < marks.Length; j++)
                        if (j != i && marks[j] != Vector2.Zero)
                            gap = Math.Min(gap, Vector2.DistanceSquared(marks[j], point));
                    if (gap <= best) continue;
                    marks[i] = point;
                    best = gap;
                    if (best >= 42f * 42f) break;
                }
            }
        }
        return marks;
    }
}
