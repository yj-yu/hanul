using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static ImageTexture? _eavesSilk;
    private (int Region, string Venue, int Slot, Rect2 Bounds, float Depth)? _shownEaves;

    // The red paper and its warm centre match the greeter's hand lantern.
    // Tie it to the beam with a blue knot and two uneven gold streamers.
    private static ImageTexture PaintEavesSilk()
    {
        string[] rows =
        [
            "....kgk....",
            ".kbbkgkbbk.",
            ".bchcbchcb.",
            ".kbcbhbcbk.",
            "..kbgggbk..",
            "...kwwwk...",
            "..ksrrrsk..",
            ".ksraaarsk.",
            ".kragggark.",
            ".krghhhgrk.",
            ".kraghgark.",
            ".ksrgggrsk.",
            "..kwwwwwk..",
            "...kagak...",
            "...kg.ghk..",
            "..kha..ak..",
            "..ka...k...",
        ];
        const string keys = "kbcwsragh";
        Color[] ink =
        [
            new("#21192c"), new("#184791"), new("#45daff"), new("#602536"),
            new("#a31b31"), new("#f4432c"), new("#ff9c28"), new("#ffdb58"), new("#fffbd7"),
        ];
        using var art = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] != '.') art.SetPixel(x, y, ink[keys.IndexOf(rows[y][x])]);
        return ImageTexture.CreateFromImage(art);
    }

    // Called after StageWaitingHost on both paths, including frames with no
    // destination. The caller owns the story, the resident and the journey.
    private void StageHostEaves(TownSpatialView? view, List<(float Y, Action Draw)>? order,
        string? venue, TownLot? door)
    {
        var previous = _shownEaves;
        _shownEaves = null;
        if (venue != null && door != null && _waitingFeet == null && _hasTown && !_sea && !OnWay && !OnGateMarch && !Peek)
        {
            var silk = _eavesSilk ??= PaintEavesSilk();
            int side = venue is "market" or "office" or "yard" ? 1 : -1;
            if (view != null)
            {
                if (view.HangHostSilk(venue, door, side, silk) is { } hung)
                    _shownEaves = (_region, venue, hung.Slot, hung.Bounds, hung.Depth);
            }
            else if (order != null && _town != null)
                OrderFlatHostSilk(order, venue, side, silk);
        }
        if (view != null && (previous?.Region != _shownEaves?.Region || previous?.Venue != _shownEaves?.Venue))
            view.RefreshFieldPicture();
    }

    private void OrderFlatHostSilk(List<(float Y, Action Draw)> order, string venue, int side, Texture2D silk)
    {
        (Vector2 Position, string Piece)? selected = null;
        foreach (var item in _townPieces)
        {
            if (item.Piece == "gate") selected = item;
            if (item.Piece != venue) continue;
            selected = item;
            break;
        }
        if (selected is not { } piece || !InView(piece.Position, 74f)) return;
        var facade = EavesFacade(piece);
        Vector2 size = silk.GetSize();
        Vector2 hook = facade.Bounds.Position + facade.Bounds.Size * new Vector2(.5f + side * .22f, .40f);
        var bounds = new Rect2((hook - Vector2.Right * size.X * .5f).Round(), size);
        if (!new Rect2(Vector2.Zero, Size).Intersects(bounds)) return;
        float y = piece.Position.Y + .05f;
        _shownEaves = (_region, venue, -1, bounds, y);
        order.Add((y, () =>
        {
            if (!GameOptions.LowGraphics)
                DrawFieldGlow(bounds.GetCenter(), 10f, new Color(1f, .61f, .18f, .21f));
            DrawTextureRect(silk, bounds, false);
        }));
    }

    // Match DrawTownPiece's scaled source and the rounded foot of the same
    // building. The roof in the next row can cover part of the ribbons.
    private (Texture2D Sheet, Rect2 Source, Rect2 Bounds) EavesFacade((Vector2 Position, string Piece) piece)
    {
        var tile = _town!.Get(piece.Piece);
        Texture2D sheet = _town.Sheet;
        Rect2 src = tile.Source;
        float depth = tile.Feet, scale = 1f;
        if (_fieldArchitecture.TryGetValue(piece.Piece, out var flat))
            (sheet, src, depth, scale) = (flat.Art.Sheet, flat.Art.Source, flat.Art.Feet, flat.Scale);
        Vector2 size = (src.Size * scale).Round();
        return (sheet, src, new Rect2(TownArtOrigin(piece.Position - _camera, size.X, depth * scale), size));
    }

    private Rect2 HostEavesBounds => _shownEaves is { } shown && shown.Region == _region
        && (shown.Slot >= 0) == SpatialActive && _hasTown && !OnWay && !OnGateMarch && !_sea && !Peek
        && _waitingFeet == null ? shown.Bounds : default;

    private Vector2? HostEavesScreen => HostEavesAt(HostEavesBounds.GetCenter()) ? HostEavesBounds.GetCenter() : null;

    private bool HostEavesAt(Vector2 screen)
    {
        if (_shownEaves is not { } shown || _paintedWorldTick < 0 || _run == null || !HostEavesBounds.HasPoint(screen)
            || !new Rect2(Vector2.Zero, Size).HasPoint(screen) || _postcardFrame
            || screen.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(screen)
            || FieldActionOverlaps(new Rect2(screen, Vector2.One))) return false;
        if (SpatialActive)
        {
            if (_spatialDirty || !_spatial!.HitsFieldParty(screen, shown.Slot, shown.Slot + 1, exactGate: true)) return false;
            var ray = _spatial.FieldRayAt(screen);
            float depth = shown.Depth;
            foreach (var site in _sites)
                if (site.Shown(_run, Peek) && _spatialLandmarkBounds.TryGetValue(site.Id, out var box)
                    && box is { } solid && ray.Nearer(solid, ref depth)) return false;
            return true;
        }
        if (_eavesSilk == null || _town == null || !TownSpatialView.FlatSearchInk(screen, _eavesSilk,
            new Rect2(Vector2.Zero, _eavesSilk.GetSize()), shown.Bounds, false)) return false;
        foreach (var piece in _townPieces)
        {
            if (piece.Position.Y <= shown.Depth) continue;
            var front = EavesFacade(piece);
            if (TownSpatialView.FlatSearchInk(screen, front.Sheet, front.Source, front.Bounds, false)) return false;
        }
        var leader = FieldCommanderPose;
        if (leader.Feet.Y + .1f > shown.Depth && _run.Hero is { } hero)
        {
            var front = PersonDestination(leader.Feet - _camera);
            if (front.HasPoint(screen))
            {
                var (sheet, frame) = FieldPersonArt(_run.World, hero.Culture, hero, leader.Walked, leader.Moving, _faceRear);
                if (sheet != null && TownSpatialView.FlatSearchInk(screen, sheet, frame, front, _faceLeft)) return false;
            }
        }
        return true;
    }
}

internal sealed partial class TownSpatialView
{
    // Use the already transformed roof index. It includes turned side streets
    // and the far row after it has been shifted and scaled to fit the ward.
    private Vector3? HostSilkHook(string venue, TownLot door, int side)
    {
        Aabb? arch = null;
        for (int i = 0; i < _gateRoofs.Count; i++)
        {
            var (box, piece) = _gateRoofs[i];
            if (piece == "gate")
            {
                arch ??= box;
                continue;
            }
            // The first elevated band after the foundation and wall is
            // the lower eave. The extra roof meshes are for precise picking.
            if (piece != venue || box.Position.Y < 4f) continue;
            bool measured = i < _gateBuildings.Count;
            if (measured && (_gateBuildings[i].Target.Lot != door || _gateBuildings[i].Faces != null)) continue;
            float rise = measured ? box.Size.Y / 3f : 1f;
            float lip = measured ? 2f * rise * rise : 1.5f;
            return new Vector3(box.GetCenter().X + side * box.Size.X * .22f,
                box.Position.Y + 4.5f * rise, box.End.Z + lip + .55f);
        }
        // The requested street may lie beyond the cropped village. Hang
        // the same piece on the lintel, clear of the shield and gate lamps.
        if (arch is not { } gate) return null;
        bool tiled = gate.Size.Z > 32f;
        float offset = tiled ? Mathf.Max(8f, (gate.Size.X - 24f) * .5f - 7f) : 12f;
        return new Vector3(gate.GetCenter().X + side * offset, tiled ? 25f : 28f,
            gate.End.Z + (tiled ? .6f : 7.6f));
    }

    internal (int Slot, Rect2 Bounds, float Depth)? HangHostSilk(string venue, TownLot door, int side, Texture2D silk)
    {
        if (HostSilkHook(venue, door, side) is not { } hook) return null;
        var camera = _camera.GlobalTransform;
        float depth = (camera.Origin - hook).Dot(camera.Basis.Z);
        if (depth <= CameraNear || depth >= CameraFar) return null;
        // Pin the first row to timber as the lens turns. Limit the extra
        // width at a distance so this can never grow into a map marker.
        float unit = 2f * _cameraHalfSlope * depth / RenderSize.Y;
        float scale = Mathf.Clamp(unit * .94f, 1f, 1.30f);
        Vector2 size = silk.GetSize();
        Vector2 offset = Vector2.Down * ((size.Y - 1f) * .5f);
        Vector2 origin = ProjectToView(hook);
        var bounds = new Rect2(origin + (offset - size * .5f) * (scale / unit), size * (scale / unit));
        if (!new Rect2(Vector2.Zero, RenderSize).Intersects(bounds)) return null;
        int slot = StreetSpriteCount;
        AddBillboard(silk, new Rect2(Vector2.Zero, size), hook, offset, Colors.White, false,
            markOcclusion: false, pixelSize: scale);
        return (slot, bounds, depth);
    }
}
