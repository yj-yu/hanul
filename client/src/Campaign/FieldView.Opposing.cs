using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int OpposingLimit = 6;
    private const float ScoutOffset = 29f;
    private const float FileSpacing = 16f;
    private const float MeetingGap = 36f;
    private readonly (bool Left, bool Rear)[] _opposingFacing = new (bool, bool)[OpposingLimit];
    private (Army Army, int General, int Day, ImageTexture Cloth)? _opposingColours;

    private readonly record struct RoadColumn(Army Company, float Front, int Files, int Scouts, float Framing,
        bool Approaching = false, bool Behind = false, bool Separating = false, float Passing = 0f)
    {
        // Move into single file alongside the other column on the same road.
        public float Lane(int file) => Mathf.Lerp(file % 2 == 0 ? 4f : -4f, 18f, Passing);
    }
    private (Army Army, int Tick, int Way, int From, bool Low)? _columnSample;
    private RoadColumn? _sampledColumn;

    // The same road may carry two columns before a battle, or during the
    // respite after one. Never manufacture a meeting at the player's feet.
    // Both views use the same front file, including when we turn away.
    private RoadColumn? NearbyColumn()
    {
        if (!OnWay || _run == null || _march is not { } leg || ContactEnemy != null
            || leg.Army.AtSea || _sea || _roadDistance.Length < 2) return null;
        CampaignWorld world = _run.World;
        var key = (leg.Army, world.Tick, leg.Way, leg.From, GameOptions.LowGraphics);
        if (_columnSample == key) return _sampledColumn;
        _columnSample = key;
        _sampledColumn = null;
        Army? nearest = null;
        float front = 0f, distance = float.PositiveInfinity;
        foreach (Army other in world.Armies)
        {
            if (other == leg.Army || other.Node >= 0 || other.State != ArmyState.Marching
                || !other.IsAlive || other.AtSea) continue;
            bool opposite = ArmyRoad.Opposite(world, leg.Army, other);
            if (!opposite && (other.EdgeFrom != leg.From || other.EdgeTo != leg.To
                || !world.Hostile(leg.Army, other))) continue;
            float progress = ArmyRoad.LinkProgress(world, other);
            if (opposite) progress = 1f - progress;
            float separation = Mathf.Abs(progress - leg.Progress);
            if (separation > distance || separation == distance && nearest != null && other.Id > nearest.Id
                || other.Strength <= 0) continue;
            distance = separation;
            nearest = other;
            front = progress;
        }
        if (nearest == null) return null;

        float at = RoadDistance(front);
        float travelled = RoadDistance(leg.Progress);
        float gap = at - travelled;
        if (Mathf.Abs(gap) >= 440f) return null;
        int strength = nearest.Strength;
        int limit = Math.Min(strength, GameOptions.LowGraphics ? 4 : OpposingLimit);
        int own = ColumnCount(leg.Army);
        int van = ScoutCount(own);
        if (nearest.EdgeFrom == leg.To)
        {
            float remaining = (float)(world.LinkLength(leg.From, leg.To) - leg.Army.Progress - nearest.Progress).ToDouble();
            // When combat is suspended the files can pass on the shoulder.
            // Keep the crossing continuous through zero and space the ranks
            // again once both armies have cleared each other.
            float passBy = leg.Army.GraceTicks > 0 || nearest.GraceTicks > 0
                ? 1f - Mathf.SmoothStep(.15f, .75f, Mathf.Abs(remaining)) : 0f;
            if (ArmyRoad.Separating(world, leg.Army, nearest))
            {
                // Leave room for both rearguards. Taper only at the town
                // entrance so a widening gap never pulls the enemy backwards.
                int rear = Math.Min(own - van, 3);
                int filesAway = Math.Min(limit, 4);
                float tail = rear == 0 ? 0 : FileGap(rear - 1);
                float space = tail + MeetingGap + FileSpacing * (filesAway - 1);
                float frontFile = at - Mathf.Min(space, .65f * at) * (1f - passBy);
                float span = travelled - frontFile;
                if (passBy == 0f && span < MeetingGap) return null;
                float rankRoom = Mathf.Lerp(span - MeetingGap, _roadDistance[^1] - frontFile, passBy);
                filesAway = Math.Clamp(1 + Mathf.FloorToInt(rankRoom / FileSpacing), 1, filesAway);
                return _sampledColumn = new RoadColumn(nearest, frontFile, filesAway, van,
                    1f - Mathf.SmoothStep(210f, 320f, span), Separating: true, Passing: passBy);
            }
            // Link progress tracks a point per army. As the two points close,
            // reserve space for the actual files that will meet on this road.
            var line = MeetingFiles(van, travelled, strength);
            if (line.Count == 0) return null;
            float first = Mathf.Min(_roadDistance[^1], travelled + FrontSpacing(gap, remaining, line.First - travelled));
            first = Mathf.Lerp(first, at, passBy);
            int visible = Mathf.FloorToInt((_roadDistance[^1] - first) / FileSpacing) + 1;
            return _sampledColumn = new RoadColumn(nearest, first, Math.Min(line.Count, visible), line.Scouts,
                1f - Mathf.SmoothStep(205f, 335f, gap), Approaching: true, Passing: passBy);
        }
        // During a truce the two armies can pass one another. Space their
        // ranks from the signed campaign gap, independent of a queued order.
        // Both banners keep moving when we release and resume the pursuit.
        float units = (float)(nearest.Progress - leg.Army.Progress).ToDouble();
        if (units < 0f)
        {
            int rear = Math.Min(own - van, RearFiles);
            float space = MeetingGap + (rear > 0 ? ScoutOffset + (rear - 1) * FileSpacing : 0f);
            float pass = 1f - Mathf.SmoothStep(.4f, 1f, -units);
            float first = travelled - FrontSpacing(-gap, -units, space) * Mathf.SmoothStep(0f, 1f, -units);
            if (first < 0f) return null;
            int visible = Mathf.FloorToInt(first / FileSpacing) + 1;
            return _sampledColumn = new RoadColumn(nearest, first, Math.Min(limit, visible), van,
                1f - Mathf.SmoothStep(205f, 335f, -gap), Behind: true, Passing: pass);
        }
        const float spread = 172f;
        if (gap < spread)
        {
            gap = Mathf.Min(_roadDistance[^1] - travelled, spread * .5f + gap * gap / (2f * spread));
            at = travelled + gap;
        }
        if (units < .75f)
        {
            float pass = 1f - Mathf.SmoothStep(.3f, .75f, units);
            float first = travelled + gap * Mathf.SmoothStep(0f, .75f, units);
            int visible = Mathf.FloorToInt(first / FileSpacing) + 1;
            int ranks = Math.Min(limit, 2 + Mathf.RoundToInt((limit - 2) * pass));
            return _sampledColumn = new RoadColumn(nearest, first, Math.Min(visible, ranks),
                Mathf.RoundToInt(Mathf.Lerp(ForwardScouts(gap), van, pass)),
                Mathf.Lerp(ForwardFraming(gap), 1f, pass), Passing: pass);
        }
        if (gap < 25) return null;
        // Fold the leading scouts into our ranks first, then thin the tail
        // of the column ahead. Keep both files on the walkable centreline.
        int scouts = ForwardScouts(gap);
        float room = gap - 25f - (scouts > 0 ? ScoutOffset + FileSpacing * (scouts - 1) : 0);
        int files = Math.Clamp(1 + Mathf.FloorToInt(room / FileSpacing), 1, limit);
        return _sampledColumn = new RoadColumn(nearest, at, files, scouts, ForwardFraming(gap));
    }

    private static float ForwardFraming(float gap) =>
        Mathf.SmoothStep(25, 108, gap) * (1f - Mathf.SmoothStep(200, 330, gap));

    private const int RearFiles = 5;

    // One map unit separates the front files at contact. Expand the final
    // stretch into formation space without freezing either marching column.
    private static float FrontSpacing(float gap, float units, float minimum)
    {
        const float spread = 250f;
        if (gap >= spread) return gap;
        float contact = gap / Mathf.Max(1f, units);
        return Mathf.Lerp(minimum, spread, (gap - contact) / (spread - contact));
    }

    // At a town approach, fold scouts back into the column until there is
    // room for the facing files. Never put either company beyond the road.
    private (int Scouts, float First, int Count) MeetingFiles(int scouts, float travelled, int strength)
    {
        float room = _roadDistance[^1] - travelled;
        int wanted = Math.Min(strength, GameOptions.LowGraphics ? 4 : OpposingLimit);
        float first;
        while (true)
        {
            first = MeetingGap + (scouts == 0 ? 0 : ScoutOffset + FileSpacing * (scouts - 1));
            if (scouts == 0 || room >= first + FileSpacing * (Math.Min(wanted, 2) - 1)) break;
            scouts--;
        }
        int count = Math.Clamp(1 + Mathf.FloorToInt((room - first) / FileSpacing), 0, wanted);
        return (scouts, travelled + first, count);
    }

    private bool OpposingStep(int file, float first, float lane, out Vector2 feet, out Vector2 heading)
    {
        if (!ColumnPosition(first + FileSpacing * file, file, out feet, out heading, lane)) return false;
        heading = -heading;
        return true;
    }
}
