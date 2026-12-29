using Godot;
using Hanul.Sim.Content;
using Gate = Hanul.Client.Campaign.AtlasTown.GateForm;
using Roof = Hanul.Client.Campaign.AtlasTown.RoofForm;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private FlatTowns? _flatTowns;

    private void AttachFlatTowns(Sprite2D picture, CampaignMapArt art)
    {
        if (!TownSpatialView.HasDisplay || (art.Terrain != null && TownSpatialView.ExplorationEnabled)) return;
        // This child inherits the painted map's transform and stays below its
        // owner and fog overlay, the roads, standards, fires and moving armies.
        _flatTowns = new FlatTowns(this, art) { TextureFilter = TextureFilterEnum.Nearest };
        picture.AddChild(_flatTowns);
    }

    // Cloth is drawn last and may extend past the wall or over another roof.
    private int PickFlatTown(Vector2 point, int pin)
    {
        if (_flatTowns is not { Showing: true } flat) return pin;
        for (int i = _regionsInView.Count - 1; i >= 0; i--)
        {
            int r = _regionsInView[i];
            if (OnTownFlag(r, _projectedRegions[r], point)) return r;
        }
        int town = flat.TownAt(point);
        return town >= 0 ? town : pin;
    }

    private sealed partial class FlatTowns : Node2D
    {
        private const int Columns = 16, Pitch = 17, Row = 15;
        private readonly CampaignScene _scene;
        private readonly CampaignMapArt _art;
        private readonly int _density;
        private readonly List<(int Region, Rect2 Ground, Rect2 Source)> _towns = new();
        private readonly (Rect2 Walls, Vector2 Foot, Vector2 Sill)[] _placements;
        private readonly bool[] _known;
        private ImageTexture? _sheet;
        private byte[] _pixels = [];
        private Rect2 _view;
        private bool _night, _show;
        internal bool Showing => _show;

        public FlatTowns(CampaignScene scene, CampaignMapArt art)
        {
            _scene = scene;
            _art = art;
            _density = Math.Max(1, (int)MathF.Round(art.PixelsPerUnit * .75f));
            _known = new bool[scene.World.RegionCount];
            _placements = new (Rect2, Vector2, Vector2)[_known.Length];
            if (scene._life != null) scene._life.KnownRegions = _known;
            if (scene._marks != null) scene._marks.KnownRegions = _known;
        }

        // Refresh before RegionAt can cache the first pick after a zoom or discovery.
        internal void Refresh(Vector2 topLeft, float scale)
        {
            // Include sea lanes and distant pins even when no detail sheet is drawn.
            bool discovery = false;
            for (int r = 0; r < _known.Length; r++)
            {
                bool known = _scene.MapKnowsRegion(r);
                discovery |= _known[r] != known;
                _known[r] = known;
            }
            if (discovery)
            {
                _scene._regionProjection = default;
                _scene._armyPlacementStamp = _scene._marchMarkerStamp = null;
                _scene._commandView = null;
            }
            // Keep the painter's mipmapped towns until a gate pixel survives.
            if (scale * _density < .999f)
            {
                if (_show) QueueRedraw();
                _show = false;
                return;
            }
            _sheet ??= BuildSheet();
            Rect2 view = new(-topLeft / scale, MapFrame.Size / scale);
            bool night = Daylight.IsNight(_scene.MapHour);
            bool changed = discovery || !_show || night != _night || view != _view;
            _view = view;
            _show = true;
            _night = night;
            if (changed) QueueRedraw();
        }

        // Keep the walls, the garrison's clearance and the pole on the same
        // painted texels. Round only the pole, after applying the camera.
        internal (Rect2 Walls, Vector2 Foot)? Placement(int region)
        {
            if (!_show || !_known[region]) return null;
            var (walls, foot, _) = _placements[region];
            if (!walls.HasArea()) return null;
            var (origin, scale) = _scene.MapArtPlacement(_art);
            if (scale * _density < .999f) return null;
            return (new Rect2(origin + walls.Position * scale, walls.Size * scale),
                (origin + foot * scale).Round());
        }

        internal Vector2? GateAt(int region)
        {
            if (!_show || !_known[region]) return null;
            var (origin, scale) = _scene.MapArtPlacement(_art);
            return (origin + _placements[region].Sill * scale).Round();
        }

        internal int TownAt(Vector2 point)
        {
            if (!_show || _sheet == null) return -1;
            // A wheel or pan event can precede the next sprite update. Use the
            // same camera as the pins and sample the centre of the logical pixel.
            var (origin, scale) = _scene.MapArtPlacement(_art);
            if (scale * _density < .999f) return -1;
            Vector2 texel = (point.Floor() + Vector2.One * .5f - origin) / scale;
            // A clipped roof may be on screen even when its pin is outside
            // RegionDrawBounds. Test in reverse paint order, without a GPU read.
            for (int i = _towns.Count - 1; i >= 0; i--)
            {
                var (region, ground, source) = _towns[i];
                if (!_known[region] || !ground.HasPoint(texel)) continue;
                Vector2 local = (texel - ground.Position) / _density;
                int x = (int)source.Position.X + (int)local.X;
                int y = (int)source.Position.Y + (int)local.Y + (_night ? Row : 0);
                if (_pixels[(y * Columns * Pitch + x) * 4 + 3] != 0) return region;
            }
            return -1;
        }

        public override void _Draw()
        {
            if (!_show || _sheet == null) return;
            foreach (var (region, ground, source) in _towns)
            {
                if (!_known[region] || !_view.Intersects(ground)) continue;
                Rect2 tile = source;
                if (_night) tile.Position += Vector2.Down * Row;
                DrawTextureRectRegion(_sheet, ground, tile);
            }
        }

        public override void _ExitTree()
        {
            _sheet?.Dispose();
            _sheet = null;
            _pixels = [];
            _show = false;
            _towns.Clear();
        }

        private ImageTexture BuildSheet()
        {
            var slots = new Dictionary<(AtlasTown.Style Style, int Level, bool Seat), int>();
            for (int r = 0; r < _known.Length; r++)
            {
                var place = _scene.World.RegionData(r);
                if (place.IsSea) continue;
                // Match tools/mappaint/paint.py's paint_cities and stamp. The
                // PNG uses the original walls and capital, even for a new lord's
                // seat. The rounded screen pin can be many pixels away at 32x.
                int level = place.Capital ? 4 : Math.Clamp(place.City.Walls, 1, 3);
                var style = AtlasTown.ForRegion(_scene.World, r);
                var key = (style, level, place.Capital || _scene._seats.Contains(r));
                if (!slots.TryGetValue(key, out int slot)) slots.Add(key, slot = slots.Count);
                var units = new Vector2(place.Position.X, place.Position.Y);
                Vector2 pos = (units - _art.OriginUnits) * _art.PixelsPerUnit;
                Rect2 source = Cell(slot, level);
                int w = (int)source.Size.X * _density, h = (int)source.Size.Y * _density;
                Rect2 ground = new((int)pos.X - w / 2, (int)pos.Y + h / 2 - h + 1, w, h);
                _towns.Add((r, ground, source));

                // The sail and two irregular stone edges occupy the otherwise
                // transparent margins. Plant the pole one row into the east tower.
                int half = (int)source.Size.X / 2;
                var (parapet, height) = WallProfile(half, (int)source.Size.Y - 1, style.Gate);
                int west = style.Gate == Gate.Harbour ? 0 : _density;
                int east = half is 5 or 6 ? 0 : _density;
                var walls = new Rect2(ground.Position + Vector2.Right * west, new Vector2(w - west - east, h));
                var foot = ground.Position + new Vector2(source.Size.X - 1.5f, parapet - height + 1) * _density;
                _placements[r] = (walls, foot, new Vector2(ground.GetCenter().X, ground.End.Y));
            }
            int rows = Math.Max(1, (slots.Count + Columns - 1) / Columns);
            using var image = Image.CreateEmpty(Columns * Pitch, rows * Row * 2, false, Image.Format.Rgba8);
            image.Fill(Colors.Transparent);
            foreach (var (key, slot) in slots)
            {
                Rect2 cell = Cell(slot, key.Level);
                Paint(image, cell, key.Style, key.Seat, false);
                cell.Position += Vector2.Down * Row;
                Paint(image, cell, key.Style, key.Seat, true);
            }
            _pixels = image.GetData();
            return ImageTexture.CreateFromImage(image);
        }

        private static Rect2 Cell(int slot, int level) => new(
            1 + slot % Columns * Pitch, 1 + slot / Columns * Row * 2,
            7 + level * 2, level switch { 4 => 13, 3 => 9, _ => 8 });

        // Seven columns leave room for the pass towers or a west-side sail.
        // Every roof covers the ridge and both shoulders of the baked gable.
        private static string Ridge(Roof roof) => roof switch
        {
            Roof.Tile   => "..hah.." + "hrhrrsh" + "irrrssi",
            Roof.Tent   => "...a..." + ".hhrrs." + "hrrrssi",
            Roof.Flat   => ".hahah." + ".irrrs." + ".hrrss.",
            Roof.Dome   => "...a..." + "..hrs.." + ".hhrrs.",
            Roof.Thatch => "..hrr.." + ".hrrrs." + "hrsrssi",
            Roof.Sail   => "...ih.." + "..hira." + ".hhirs.",
            Roof.Shell  => "..aha.." + ".hrhrs." + ".rhrhs.",
            _           => "...h..." + "..hrs.." + ".hrirs.",
        };

        private static (int Parapet, int TowerHeight) WallProfile(int half, int floor, Gate gate) =>
            (floor == 12 ? 7 : 3, floor == 12 || gate == Gate.Pass ? 2 : half > 4 ? 1 : 0);

        private static void Paint(Image image, Rect2 cell, AtlasTown.Style style, bool seat, bool night)
        {
            var p = AtlasTown.Palette(style, night);
            int half = (int)cell.Size.X / 2, floor = (int)cell.Size.Y - 1;
            int x0 = (int)cell.Position.X + half, y0 = (int)cell.Position.Y;
            int edge = half - 1;
            var (parapet, height) = WallProfile(half, floor, style.Gate);
            Color tileShade = p.Roof.Lerp(p.Ink, .43f);
            Color sun = seat ? new Color("#ffd47b") : p.Crest;
            Color stone = p.Wall.Lerp(p.Light, .28f);
            Color pane = night ? p.Light : p.Trim;
            void Dot(int x, int y, Color c) => image.SetPixel(x0 + x, y0 + y, c);
            void Bar(int x, int y, int w, int h, Color c) => image.FillRect(new Rect2I(x0 + x, y0 + y, w, h), c);

            // A second, recessed storey and gilded finial mark the palace.
            int top = floor == 12 ? 2 : 0;
            if (top != 0)
            {
                Bar(0, 0, 1, 2, sun);
                Bar(-4, 5, 9, 2, p.Ink);
                Bar(-3, 5, 7, 1, p.Trim);
                for (int i = -2; i <= 2; i += 2) Dot(i, 5, p.Light);
                Bar(-4, 6, 9, 1, p.Roof);
            }
            string roof = Ridge(style.Roof);
            for (int i = 0; i < roof.Length; i++)
            {
                if (roof[i] == '.') continue;
                Dot(i % 7 - 3, top + i / 7, roof[i] switch
                {
                    'a' => seat ? sun : p.Accent, 'h' => sun, 'r' => p.Roof, 's' => tileShade, _ => p.Ink,
                });
            }

            // Lit coping above a dark return. Two stray edge stones on the
            // original medium and large stamps also need their shadow covered.
            Bar(-edge, parapet, edge * 2 + 1, floor - parapet + 1, p.Ink);
            Bar(1 - edge, parapet + 1, edge * 2 - 1, floor - parapet - 1, p.Wall);
            Bar(1 - edge, parapet + 1, edge * 2 - 1, 1, stone);
            Bar(edge - 1, parapet + 1, 1, floor - parapet - 1, p.Shade);
            if (half == 5) Bar(half, 5, 1, 2, p.Ink);
            if (half == 6) Dot(half, 6, p.Ink);
            for (int side = -1; side <= 1; side += 2)
            {
                int x = side * edge;
                Bar(x - (side > 0 ? 1 : 0), parapet - height, 2, height + 2, p.Ink);
                Dot(x, parapet - height, style.Shape == WallShape.Star ? p.Accent : stone);
                Dot(x - side, parapet + 1 - height, style.Gate == Gate.Pass ? p.Light : p.Shade);
                if (style.Shape is WallShape.Round or WallShape.Octagon)
                    Dot(x - side, floor - 1, p.Shade);
                if (edge >= 4) Dot(side * (edge - 2), floor - 2, pane);
            }

            Bar(-1, floor - 2, 3, 3, p.Ink);
            // Leave two bright stone jambs even on a seven-pixel harbour
            // where the folded sail occupies the entire western wall.
            Bar(-1, floor - 2, 1, 2, stone);
            Bar(1, floor - 2, 1, 2, p.Wall);
            Bar(-1, floor - 3, 3, 1, p.Trim);
            Dot(0, floor - 1, night ? p.Light : p.Accent);
            switch (style.Gate)
            {
                case Gate.Pass:
                    Bar(-1, floor - 3, 3, 1, p.Roof);
                    Dot(0, floor - 4, sun);
                    break;
                case Gate.Highway:
                    Dot(0, floor, stone);
                    break;
                case Gate.Mountain:
                    Bar(-2, floor - 3, 5, 1, p.Shade);
                    Dot(0, floor - 4, p.Trim);
                    break;
                case Gate.Harbour:
                    Bar(-edge, floor - 5, 1, 5, p.Ink);
                    Bar(1 - edge, floor - 4, 1, 3, new Color("#fff0be"));
                    Dot(-half, floor - 3, new Color("#eac275"));
                    Dot(-edge, floor - 2, p.Accent);
                    Bar(-half, floor - 1, 3, 1, p.Ink);
                    goto case Gate.Landing;
                case Gate.Landing:
                    Bar(-edge, floor, edge - 1, 1, night ? new Color("#386c86") : new Color("#4999ac"));
                    Dot(-2, floor, p.Crest);
                    break;
            }
        }
    }
}
