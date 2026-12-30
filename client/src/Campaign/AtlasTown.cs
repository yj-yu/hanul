using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>South-facing settlements in atlas pixels, with one opaque surface per silhouette.</summary>
internal static partial class AtlasTown
{
    internal static Model Build(Style style, bool seat, bool night, bool fortified = false, bool compact = false) =>
        new Builder(style.ForScale(compact), seat, night, fortified, compact).Build();

    // Project through the same rotated settlement transform as the roof.
    internal static Vector3 Threshold(bool seat) => new(0, .94f, (seat ? 8f : 6f) + 1.5f);

    private sealed partial class Builder
    {
        private readonly Style _style;
        private readonly Paint _p;
        private readonly bool _seat, _compact, _walled, _night;
        private readonly float _x, _z, _wall, _opening;
        private readonly Color _stone, _rim, _gold, _water, _roof, _lamp;

        internal Builder(Style style, bool seat, bool night, bool fortified, bool compact)
        {
            _style = style;
            _p = Palette(style, night);
            _seat = seat;
            _night = night;
            _compact = compact;
            _walled = seat || fortified;
            _x = seat ? 12 : 9;
            _z = seat ? 8 : 6;
            _wall = seat ? 4.65f : fortified ? 3.85f : 1.8f;
            _opening = style.Gate == GateForm.Highway ? 2.8f : 1.85f;
            // Match the cool stone and the recessed glaze seen from the gate.
            // Keep the cultural pigment, including on a red-tiled roof.
            bool tile = style.Roof == RoofForm.Tile;
            _roof = _p.Roof.Lerp(_p.Ink, night ? .14f : tile ? .16f : 0f);
            _stone = _p.Wall.Lerp(tile ? new Color("#45516a") : _p.Shade, tile ? .44f : .25f);
            _rim = _p.Wall.Lightened(night ? .06f : .14f);
            _lamp = night ? _p.Light.Lerp(new Color("#ffc05a"), .65f) : _p.Light.Lerp(_p.Wall, .48f);
            _gold = new Color("#ffca64").Lerp(_p.Accent, .17f);
            _water = night ? new("#37728d") : new("#408f99");
            // Leave space for the paired pass towers or the harbour boat
            // without growing all three buffers halfway through a model.
            int faces = compact ? 88 : 156;
            if (seat) faces += 24;
            if (style.Gate is GateForm.Pass or GateForm.Harbour) faces += 20;
            _vertices = new(faces * 4);
            _paint = new(faces * 4);
            _indices = new(faces * 6);
        }

        internal Model Build()
        {
            Court();
            Keep();
            bool harbour = _style.Gate == GateForm.Harbour;
            if (!_compact)
            {
                // Keep the eastern standard free. On the waterfront the
                // boat takes the place of the western wing of the gate.
                for (int side = -1; side <= 1; side += 2)
                {
                    if (side < 0 && harbour) continue;
                    float eave = _walled ? _wall + .8f : 3.3f;
                    if (_style.Gate == GateForm.Mountain && side < 0) eave += 1.6f;
                    Wing(side * (_x - 1.7f), _z - 2.4f, eave, 6f);
                }
                if (_walled || _style.Gate == GateForm.Mountain)
                    Wing(1.6f - _x, 1.7f - _z, _wall + 1.85f, 5.5f);
            }
            Entrance();
            if (harbour) Harbour();
            return Finish();
        }

        private void Court()
        {
            // Keep the clipped base inside the old stone pad. The first
            // edge is north, and the opposite run splits at the real door.
            float x = _x + .75f, z = _z + .65f;
            float cut = _style.Shape switch
            {
                WallShape.Round => z * .69f,
                WallShape.Octagon => z * .46f,
                WallShape.Star => z * .34f,
                WallShape.Irregular => z * .30f,
                _ => 1.15f,
            };
            const float floor = .81f;
            Span<Vector3> rim = stackalloc Vector3[]
            {
                new(-x + cut, floor, -z), new(x - cut, floor, -z),
                new(x, floor, -z + cut), new(x, floor, z - cut),
                new(x - cut, floor, z), new(-x + cut, floor, z),
                new(-x, floor, z - cut), new(-x, floor, -z + cut),
            };
            Color yard = _p.Shade.Lerp(_stone, .36f);
            Face(rim[0], rim[1], rim[4], rim[5], yard);
            Face(rim[1], rim[2], rim[3], rim[4], yard);
            Face(rim[5], rim[6], rim[7], rim[0], yard);
            var inner = new Vector3(1 - 1.5f / x, 1, 1 - 1.5f / z);
            Vector3 rise = Vector3.Up * (_wall - floor);
            for (int i = 0; i < 8; ++i)
            {
                Vector3 a = rim[i], b = rim[(i + 1) % 8];
                if (i is >= 2 and <= 6) Panel(a, b, floor, _p.Ink);
                if (i == 4)
                {
                    Curtain(a, new(_opening, floor, z));
                    if (_style.Gate != GateForm.Harbour) Curtain(new(-_opening, floor, z), b);
                }
                else if (i != 5 || _style.Gate != GateForm.Harbour) Curtain(a, b);
            }

            void Curtain(Vector3 a, Vector3 b)
            {
                Vector3 c = b * inner + rise, d = a * inner + rise;
                // The jambs run parallel. A radial inset would narrow the
                // opening at the back and leave two tips across the doorway.
                if (b.X == _opening) c.X = b.X;
                if (a.X == -_opening) d.X = a.X;
                Face(a + rise, b + rise, c, d, _rim);
                // At either yaw the near run hides its inner face, and the
                // far run its outer face. Both sides of the returns can show.
                if (a.Z > 0 || b.Z > 0)
                    Face(a, b, b + rise, a + rise, a.Z == b.Z ? _stone : _p.Shade);
                if (a.Z < 0 || b.Z < 0)
                    Face(d - rise, c - rise, c, d, _p.Shade);
            }
        }

        private void Entrance()
        {
            bool pass = _style.Gate == GateForm.Pass;
            bool wharf = _style.Gate is GateForm.Landing or GateForm.Harbour;
            float lintel = _walled ? _wall + 1.1f : 3.85f;
            Vector3 sill = Threshold(_seat);
            if (wharf)
                Block(sill - new Vector3(0, .38f, .08f), _opening * 2 + 5, 2.6f, .54f, _water, _water, _p.Ink);
            Block(sill + Vector3.Forward, _opening * 2, 3.8f, .93f,
                wharf ? _p.Trim : _rim, _p.Shade, _p.Ink);
            if (!_compact && _style.Gate is GateForm.Mountain or GateForm.Pass)
                Block(sill + new Vector3(0, -.45f, 1.48f), 2 * _opening + 1.5f, 1.3f, .48f, _rim, _p.Ink, _p.Shade);

            // The dark interior is set back behind two freestanding jambs.
            // Their exposed sides remain visible from either map angle.
            // Leave one stone of shadow visible under the beam, even when
            // looking steeply down over it at continental scale.
            Panel(new(-_opening, lintel, _z + .55f), new(_opening, lintel, _z + .55f), lintel - .94f, _p.Ink);
            float jamb = pass ? 2.1f : 1.6f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (_opening + .5f * jamb);
                float top = lintel + (pass ? 1.4f : 0);
                Block(new(x, top, _z), jamb, 3, top - .8f, _rim, _p.Trim, _p.Shade);
                if (pass)
                    Hip(x, _z, 4.1f, 4.5f, top, top + 2.4f, _roof, _p.Crest, .65f);
                if (!_compact || _night)
                {
                    float half = _night ? .77f : .56f;
                    Panel(new(x - half, lintel - .24f, _z + 1.56f),
                        new(x + half, lintel - .24f, _z + 1.56f), _night ? 1.97f : 1.45f, _lamp);
                }
            }
            float width = 2 * _opening + 4.9f;
            Block(new(0, lintel + .65f, _z), width - 1, 2.8f, .88f, _p.Accent, _p.Trim, _p.Shade);
            if (pass) return;
            if (_walled && _style.Roof is RoofForm.Tile or RoofForm.Gable or RoofForm.Thatch)
                Hip(0, _z, width, 4.6f, lintel + .7f, lintel + 3.4f, _roof, _seat ? _gold : _p.Crest,
                    _style.Roof == RoofForm.Tile ? .74f : 0);
            else
                Block(new(0, lintel + 1.1f, _z), width, 3.6f, .65f, _seat ? _gold : _p.Accent, _p.Ink, _p.Trim);
        }

        private void Harbour()
        {
            // Leave the western jamb clear of the bow. Keep the hull,
            // water and sail inside the label bounds at the largest yaw.
            float x = _seat ? -8.16f : -6.66f;
            Block(new(x, .91f, _z), _seat ? 9 : 7.2f, 4.8f, .84f, _water, _p.Shade, _p.Ink);
            Block(new(x, 1.9f, _z + 1.5f), _seat ? 8.8f : 6.2f, 2.3f, 1.2f, _p.Trim, _p.Ink, _p.Ink);
            Block(new(x, 12, _z + 1.5f), .9f, .9f, 10.2f, _gold, _p.Ink, _p.Ink);
            Vector3 a = new(x, 11.2f, _z + 2), b = new(x, 7, _z + 3.4f), c = new(x, 3, _z + 2.2f);
            Vector3 dx = Vector3.Right * (_seat ? 3.7f : 3.1f);
            Face(a - dx * .55f, a + dx * .55f, b + dx, b - dx, new("#fff1c9"));
            Face(b - dx, b + dx, c + dx, c - dx, _gold);
        }
    }
}
