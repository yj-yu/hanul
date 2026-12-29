using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private BankReflections? _bankWater;

    // One local river, ford or canal material per outdoor layout. Its lamps
    // stay in the same XZ coordinates as the water through camera turns.
    private sealed class BankReflections(ShaderMaterial water)
    {
        private const int Slots = 6;
        private readonly Vector4[] _sources = new Vector4[Slots];
        private readonly float[] _ranks = new float[Slots];
        private int _count;
        private float _strength = -1f;

        // The bridge papers come first, even when real-time omni lights
        // are disabled. Resolve ties in construction order, never by camera.
        internal void Offer(Vector3 paper, float radius, float rank)
        {
            int at = _count;
            while (at > 0 && rank < _ranks[at - 1]) at--;
            if (at == Slots) return;
            if (_count < Slots) _count++;
            for (int i = _count - 1; i > at; i--)
            {
                _sources[i] = _sources[i - 1];
                _ranks[i] = _ranks[i - 1];
            }
            _sources[at] = new Vector4(paper.X, paper.Y, paper.Z, 1f / (radius * radius));
            _ranks[at] = rank;
        }

        // Reuse the actual fixed papers before BakeLampMap consumes them.
        // A covered bridge tile alone is not evidence of visible water.
        internal void CollectStreet(TownPlan plan, int tile, List<Vector3> lamps)
        {
            const float radius = 42f;
            int steps = Mathf.CeilToInt(radius / tile);
            Vector2 size = new(tile, tile * DepthScale);
            foreach (var lamp in lamps)
            {
                float height = lamp.Y - Canal;
                if (height <= 0f || height >= radius) continue;
                Vector2 point = new(lamp.X, lamp.Z);
                int column = Mathf.FloorToInt(point.X / size.X);
                int row = Mathf.FloorToInt(point.Y / size.Y);
                float closest = radius * radius;
                bool crossing = false;
                for (int y = row - steps; y <= row + steps; y++)
                for (int x = column - steps; x <= column + steps; x++)
                {
                    if (!plan.InBounds(x, y)) continue;
                    var cell = plan[x, y];
                    if (cell is not (TownTile.Water or TownTile.Bridge)) continue;
                    Vector2 corner = size * new Vector2(x, y);
                    float d2 = point.DistanceSquaredTo(point.Clamp(corner, corner + size));
                    if (cell == TownTile.Bridge) crossing |= d2 < tile * tile * 4f;
                    else closest = Mathf.Min(closest, d2 + height * height);
                }
                if (closest < radius * radius)
                    Offer(lamp, radius, closest + (crossing ? 0f : radius * radius));
            }
        }

        internal void Light(float strength, FieldRiverChannel? river, List<Transform3D> posts, StandardMaterial3D paper)
        {
            if (strength == _strength) return;
            if (_strength < 0f)
            {
                // Gate posts settle after the river and bridge geometry, but
                // before the first outdoor frame. Use the fitted model centres.
                // On the river the rank-zero bridge papers always precede
                // the road posts. Town water only receives fixed papers.
                int paperCount = _count;
                if (river != null)
                {
                    foreach (var post in posts)
                    {
                        var lamp = post.Origin + post.Basis.Y * 16f;
                        float y = lamp.Z / DepthScale;
                        float edge = Mathf.Max(0f, Mathf.Abs(lamp.X - river.CentreAt(y)) - river.HalfWidthAt(y));
                        float height = lamp.Y - FieldRiverChannel.WaterLevel;
                        float d2 = edge * edge + height * height;
                        const float radius = 44f;
                        if (d2 < radius * radius) Offer(lamp, radius, d2);
                    }
                }
                if (_count != 0)
                {
                    water.SetShaderParameter("bank_lamps", _sources);
                    water.SetShaderParameter("bank_count", _count);
                    water.SetShaderParameter("bank_papers", paperCount);
                    if (_count > paperCount) water.SetShaderParameter("bank_road_glow", GatePoolTint);
                }
            }
            _strength = strength;
            if (_count == 0) return;
            water.SetShaderParameter("bank_glow", new Color(paper.Emission, strength));
        }
    }
}
