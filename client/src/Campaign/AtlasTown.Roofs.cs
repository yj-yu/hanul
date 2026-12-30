using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal static partial class AtlasTown
{
    private sealed partial class Builder
    {
        private void Keep()
        {
            const float x = -.72f, z = -1.65f;
            float width = _seat ? 17.8f : _walled ? 14f : 12f;
            if (_compact && !_seat) width += 1.7f;
            float depth = _seat ? 10f : 7.75f;
            float eave = _seat ? 7.4f : _walled ? 6.85f : 5.1f;
            float peak = _seat ? 18.2f : _walled ? 12.3f : 9.45f;
            Color crest = _seat ? _gold : _p.Crest;
            if (_style.Roof is RoofForm.Tent or RoofForm.Dome or RoofForm.Shell)
            {
                bool tent = _style.Roof == RoofForm.Tent;
                float floor = .81f;
                if (_seat)
                {
                    Hall(x, z, width, depth, eave, floor);
                    // Seat the drum on the terrace. Extending it down to the
                    // courtyard hides the windows and intersects the gold band.
                    floor = eave + 1;
                    Block(new(x, floor, z), width, depth, 1.2f, _p.Trim, _gold, _p.Shade);
                    width *= .81f;
                    depth *= .82f;
                    eave += 3.35f;
                }
                Pavilion(x, z, width, depth, eave, peak, tent, floor);
                return;
            }

            Hall(x, z, width, depth, eave, .81f);
            if (_style.Roof == RoofForm.Flat)
            {
                // A high sanctuary on a wider terrace, with a recessed
                // parapet on the hill forts and the mineral roof in view.
                Block(new(x, eave + .75f, z), width, depth, 1.15f, _roof, _p.Trim, _p.Shade);
                if (_seat)
                {
                    width *= .81f;
                    depth *= .82f;
                    Hall(x, z, width, depth, 11.8f, eave + .75f);
                    eave = 11.8f;
                    Block(new(x, eave + .7f, z), width, depth, .85f, _roof, _gold, _p.Shade);
                }
                float top = _style.Shape == WallShape.Star ? .84f : .61f;
                Block(new(x, peak - .8f, z), width * top, depth * .72f, peak - eave - 1.4f,
                    _roof, _stone, _p.Shade);
                Block(new(x, peak, z), width * top + 1, depth * .72f + 1, .91f, _roof, crest, _p.Trim);
                return;
            }

            float sweep = _style.Roof == RoofForm.Tile ? 1.34f : 0;
            if (_seat)
            {
                Hip(x, z, width, depth, eave, 11.65f, _roof.Darkened(.13f), _p.Crest, sweep);
                width *= .71f;
                depth *= .70f;
                eave = 13.75f;
                Hall(x, z, width, depth, eave, 8.8f);
            }
            Hip(x, z, width, depth, eave, peak, _roof, crest, sweep);
        }

        private void Hall(float x, float z, float width, float depth, float eave, float floor)
        {
            Block(new(x, eave, z), width - 1.8f, depth - 1.8f, eave - floor, _p.Shade, _p.Trim, _p.Shade);
            float face = z + depth / 2 - .83f;
            int windows = _compact && !_night ? 1 : 3;
            float bay = (width - 2.4f) / windows;
            float half = Mathf.Min(bay * .34f, 2.5f);
            float high = Mathf.Min(3.2f, eave - floor - .9f);
            for (int i = 0; i < windows; ++i)
            {
                float cx = x + (i - .5f * (windows - 1)) * bay;
                Panel(new(cx - half, eave - .7f, face), new(cx + half, eave - .7f, face),
                    high, i == windows / 2 ? _lamp : _night ? _gold.Darkened(.12f) : _p.Wall);
            }
        }

        private void Wing(float x, float z, float eave, float width)
        {
            if (_style.Roof == RoofForm.Tent)
            {
                Pavilion(x, z, width, 4.9f, eave, eave + 2.5f, true, .81f);
                return;
            }
            Block(new(x, eave, z), width - 1.3f, 3.9f, eave - .8f, _p.Shade, _stone, _p.Shade);
            Color roof = _style.Roof == RoofForm.Tile ? _roof.Darkened(.18f) : _roof.Lerp(_p.Trim, .24f);
            if (_style.Roof == RoofForm.Flat)
                Block(new(x, eave + 1, z), width, 5.1f, 1.15f, roof, _p.Trim, _p.Shade);
            else
                Hip(x, z, width, 5.1f, eave, eave + 2.7f, roof, _p.Crest, _style.Roof == RoofForm.Tile ? .65f : 0);
        }

        // All four pitches meet the same ridge. The exposed return is broad
        // on reed roofs, upright on gables and swept up at each tile corner.
        private void Hip(float x, float z, float width, float depth, float eave, float peak,
            Color roof, Color crest, float lift)
        {
            float half = width * .5f;
            float ridge = half * (_style.Roof switch
            {
                RoofForm.Gable => .96f,
                RoofForm.Thatch => .32f,
                RoofForm.Sail => .18f,
                _ => .56f,
            });
            Vector3 left = new(x - ridge, peak - .58f, z);
            Vector3 right = new(x + ridge, peak - .58f, z);
            bool sail = _style.Roof == RoofForm.Sail;
            if (sail)
            {
                left.X -= half * .42f;
                right.X -= half * .42f;
            }
            Block((left + right) * .5f + Vector3.Up * .58f, 2 * ridge + .55f, 1, .85f, crest, crest, _p.Shade);
            // The pitches and the two ends must share the same ridge edges,
            // even on the off-centre sail. The ridge cap covers the strip.
            Vector3 lip = Vector3.Back * .18f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 l = left + lip * side, r = right + lip * side;
                Vector3 mid = new(x, eave, z + side * depth * .5f);
                Vector3 a = new(x - half, eave + lift, mid.Z);
                Vector3 b = new(x + half, eave + lift + (sail ? 1.15f : 0), mid.Z);
                Color face = side > 0 ? roof : roof.Darkened(.25f);
                if (!_compact && side > 0 && width >= 12f && lift > 0)
                {
                    // Keep the hips joined to the end faces. A slower rise
                    // at the centre gives the tiled pitch a real concavity.
                    Vector3 low = a.Lerp(l, .38f), high = b.Lerp(r, .38f);
                    Vector3 middle = mid.Lerp((l + r) * .5f, .38f) - Vector3.Up * .52f;
                    Face(a, mid, middle, low, roof.Darkened(.23f));
                    Face(mid, b, high, middle, roof.Darkened(.32f));
                    // Read as broad banks of tiles even at one pixel per
                    // unit. Each bank meets its neighbour without decals.
                    Vector3 centre = (l + r) * .5f;
                    Vector3 west = low.Lerp(middle, .28f), east = high.Lerp(middle, .28f);
                    Vector3 westTop = l.Lerp(centre, .28f), eastTop = r.Lerp(centre, .28f);
                    Face(low, west, westTop, l, roof.Lerp(_p.Crest, .44f));
                    Face(west, middle, centre, westTop, roof.Lightened(.09f));
                    Face(middle, east, eastTop, centre, roof);
                    Face(east, high, r, eastTop, roof.Darkened(.21f));
                    Panel(a, mid, 1f, _p.Ink);
                    Panel(mid, b, 1f, _p.Ink);
                }
                else if (lift > 0 || sail)
                {
                    Vector3 centre = (l + r) * .5f;
                    Face(a, mid, centre, l, face);
                    Face(mid, b, r, centre, face.Darkened(.055f));
                    Panel(a, mid, .75f, _p.Ink);
                    Panel(mid, b, .75f, _p.Ink);
                }
                else
                {
                    Face(a, b, r, l, face);
                    Panel(a, b, .82f, _p.Ink);
                }
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 end = new(x + side * half, eave + lift + (sail && side > 0 ? 1.15f : 0), z);
                Vector3 crown = side < 0 ? left : right;
                Vector3 dz = Vector3.Back * (.5f * depth);
                Face(end - dz, end + dz, crown + lip, crown - lip,
                    side < 0 ? roof.Lightened(.23f) : roof.Darkened(.42f));
                Panel(end - dz, end + dz, .75f, _p.Ink);
            }
        }

        // An eight-sided drum with taut canvas, convex stone or a fluted shell.
        // The same octagon supplies every ring, keeping their joins watertight.
        private void Pavilion(float x, float z, float width, float depth, float eave, float peak, bool tent, float floor)
        {
            ReadOnlySpan<Vector2> ring = stackalloc Vector2[]
            {
                new(-.41f, -1), new(.41f, -1), new(1, -.41f), new(1, .41f),
                new(.41f, 1), new(-.41f, 1), new(-1, .41f), new(-1, -.41f),
            };
            bool shell = _style.Roof == RoofForm.Shell;
            Vector3 centre = new(x, eave, z);
            Vector3 axis = new(width * .5f, 0, depth * .5f);
            Vector3 rise = Vector3.Up * (peak - eave - .85f);
            for (int i = 0; i < 8; ++i)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % 8];
                Vector3 a = axis * new Vector3(p.X, 0, p.Y);
                Vector3 b = axis * new Vector3(q.X, 0, q.Y);
                Color face = (p.X + q.X) switch
                {
                    < -.5f => _roof.Lightened(.20f),
                    > .5f => _roof.Darkened(.31f),
                    _ => _roof,
                };
                if (i is >= 2 and <= 6)
                {
                    Panel(centre + a, centre + b, eave - floor, i == 4 ? _p.Wall : _stone);
                    Panel(centre + a * 1.03f, centre + b * 1.03f, .98f, _p.Trim);
                }
                Vector3 highA = centre + rise + a * .14f, highB = centre + rise + b * .14f;
                if (tent)
                    Face(centre + a, centre + b, highB, highA, face);
                else
                {
                    Vector3 shoulder = centre + rise * .58f;
                    Vector3 lowA = shoulder + a * (shell && (i & 1) == 0 ? .46f : .78f);
                    Vector3 lowB = shoulder + b * (shell && (i & 1) != 0 ? .46f : .78f);
                    Face(centre + a, centre + b, lowB, lowA, face);
                    Face(lowA, lowB, highB, highA, face.Lightened(.14f));
                }
            }
            Block(new(x, peak, z), width * .16f, depth * .16f, 1, _gold, _p.Accent, _p.Trim);
            float front = z + depth * .5f + .06f;
            float door = Mathf.Min(width * .12f, 1.45f);
            Panel(new(x - door, eave - .85f, front), new(x + door, eave - .85f, front),
                Mathf.Min(3.2f, eave - .85f - floor), _p.Trim);
        }
    }
}
