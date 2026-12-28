using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Lazy<ArrayMesh> StreetBoardFrame = new(BuildStreetBoard);
    private sealed record BoardPosting(ArrayMesh Mesh, TriangleMesh Shape, Aabb Bounds);
    private static readonly BoardPosting?[] BoardPostings = new BoardPosting?[8];
    private MeshInstance3D? _streetBoard;
    private MeshInstance3D _boardPapers = null!;
    private BoardPosting? _boardPosting;
    private StandardMaterial3D? _streetBoardLight;

    internal void ShowStreetBoard(Vector2? feet, bool focused, float moon, int papers = 3, bool letter = false)
    {
        if (_streetBoard != null && !AttachedToField(_streetBoard)) _streetBoard = null;
        if (feet is not { } at)
        {
            if (_streetBoard is { Visible: true }) _streetBoard.Hide();
            return;
        }

        // PlaceBoard picks the north edge of an open street tile. Align the
        // posts to that edge, leaving the footpath under the eaves clear.
        if (_streetBoard == null)
        {
            _streetBoard = new MeshInstance3D { Name = "StreetBoard", Mesh = StreetBoardFrame.Value };
            _fortifications.AddChild(_streetBoard);
            _boardPapers = new MeshInstance3D { Name = "Notices" };
            _streetBoard.AddChild(_boardPapers);
            _boardPosting = null;
            _streetBoard.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh, Position = Vector3.Up * (Deck + .14f), Scale = new(1.86f, 1, 1.04f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        Vector3 position = GroundActorSpatial(at);
        if (_streetBoard.Position != position) _streetBoard.Position = position;
        int count = Math.Clamp(papers, 0, 3);
        int slot = count + (letter ? 4 : 0);
        var posting = BoardPostings[slot] ??= BuildBoardPosting(count, letter);
        if (_boardPosting != posting)
        {
            _boardPapers.Mesh = posting.Mesh;
            _boardPosting = posting;
        }
        if (!_streetBoard.Visible) _streetBoard.Show();

        // Only the paper catches the warm light. The shared mesh stays
        // immutable when a different town or viewport is staged.
        StandardMaterial3D? light = null;
        if (focused && count != 0)
        {
            if (_streetBoardLight == null)
            {
                _streetBoardLight = RackMaterial(1f);
                _streetBoardLight.Emission = new Color("#ffcf85");
            }
            light = _streetBoardLight;
            float strength = Mathf.Lerp(.72f, 1.28f, moon);
            if (light.EmissionEnergyMultiplier != strength) light.EmissionEnergyMultiplier = strength;
        }
        if (_boardPapers.GetSurfaceOverrideMaterial(0) != light)
            _boardPapers.SetSurfaceOverrideMaterial(0, light);
    }

    internal bool HitsStreetBoard(Vector2 screen)
    {
        if (!Visible) return false;
        if (RoomView) return HitsCourt(screen, float.PositiveInfinity, board: true);
        var (pixel, camera, ray) = StreetRay(screen);
        if (StreetBoardDepth(camera, ray, CameraFar) is not { } depth) return false;
        // The shared street occlusion test also includes the board. Stop
        // just short of the hit so it cannot shadow its own paper or tiles.
        if (CoversDelivery(camera.Origin, ray, depth)
            || StreetMeshInFront(camera, ray, pixel, depth - .025f)) return false;

        // Only check loose cargo over an exposed board pixel. These picks
        // use the raw StreetBoardInFront test, so a load behind it cannot win.
        return !HitsDelivery(screen) && !HitsWatchCart(screen) && !HitsWatchDepot(screen);
    }

    internal bool StreetBoardInFront(Transform3D camera, Vector3 ray, float reach) =>
        StreetBoardDepth(camera, ray, reach).HasValue;

    // Raw intersection only. This is also used for actors behind the
    // board, including the open space between the two stone shoes.
    private float? StreetBoardDepth(Transform3D camera, Vector3 ray, float reach)
    {
        if (reach <= CameraNear || !AttachedToField(_streetBoard)
            || _streetBoard is not { Visible: true } board || _boardPosting is not { } posting) return null;
        Transform3D world = board.GlobalTransform, local = world.AffineInverse();
        Vector3 start = local * (camera.Origin + ray * CameraNear);
        Vector3 end = local * (camera.Origin + ray * reach);
        if (!posting.Bounds.IntersectsSegment(start, end)) return null;
        using var hit = posting.Shape.IntersectSegment(start, end);
        if (hit.Count == 0) return null;
        float depth = (camera.Origin - world * hit["position"].AsVector3()).Dot(camera.Basis.Z);
        return depth > CameraNear && depth < reach ? depth : null;
    }

    private static ArrayMesh BuildStreetBoard()
    {
        using var frame = FieldSurface();
        Color ink = new("#382534"), cedar = new("#8b4834"), cut = new("#c47b4b");
        Color slate = new("#29354b"), tile = new("#4b637e"), ridge = new("#788ea0");
        RackBox(frame, new(0, 12.6f, 0), new(16.5f, 11.6f, 1.4f), cedar);
        RackBox(frame, new(0, 7.1f, 0), new(18, 1.2f, 2.3f), ink);
        RackBox(frame, new(0, 17.9f, 0), new(18.6f, 1.5f, 2.6f), cut);
        RackBox(frame, new(0, 18.9f, 0), new(20, 1.1f, 6.2f), slate);
        RackBox(frame, new(0, 19.8f, 0), new(19.6f, 1, 4.5f), tile);
        RackBox(frame, new(0, 20.7f, 0), new(20.2f, 1, 2.1f), ridge);
        for (int x = -8; x <= 8; x += 2)
            RackBox(frame, new(x, 19.3f, 0), new(.82f, .85f, 6.5f), tile);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 7.35f;
            RackBox(frame, new(x, .55f, 0), new(3.35f, 1.95f, 3.4f), ridge);
            RackBox(frame, new(x, 9.65f, 0), new(1.85f, 16.9f, 2.22f), ink);
            RackBox(frame, new(x, 5.7f, 0), new(2.1f, .85f, 2.45f), cut);
            RackBox(frame, new(side * 9.8f, 20.55f, 0), new(2.4f, 1.45f, 5.4f), tile, side * .38f);
        }
        frame.GenerateNormals();
        return FinishFieldSurface(frame, RackMaterial(.17f));
    }

    private static BoardPosting BuildBoardPosting(int count, bool letter)
    {
        using var paper = FieldSurface();
        Color ink = new("#382534"), hanji = new("#ffedc2"), seal = new("#bd3429");
        for (int side = -1; side <= 1; side += 2)
        {
            // Torn corners left under the tacks must not read as a live notice.
            if (count == 0)
            {
                Color scrap = new("#c3a57a");
                RackBox(paper, new(side * -4.7f, 16, side * .84f), new(2.25f, 1.3f, .26f), scrap, side * .12f);
                RackBox(paper, new(side * 3f, 15.3f, side * .84f), new(1.3f, 1.7f, .26f), scrap, side * -.33f);
                continue;
            }
            RackBox(paper, new(side * -3.9f, 12.95f, side * .84f), new(4.55f, 7.7f, .26f), hanji, side * .05f);
            RackBox(paper, new(side * -3.9f, 15.15f, side * 1.04f), new(3, .8f, .2f), ink);
            RackBox(paper, new(side * -4.45f, 13.6f, side * 1.04f), new(1.85f, .62f, .2f), ink);
            RackBox(paper, new(side * -3.05f, 10.85f, side * 1.04f), new(1.55f, 1.6f, .2f), seal);
            if (count < 2) continue;
            RackBox(paper, new(side * .65f, 13.75f, side * .84f), new(3.45f, 6.25f, .26f), new("#efcb8e"));
            RackBox(paper, new(side * .65f, 14.6f, side * 1.04f), new(.9f, 2.75f, .2f), ink);
            if (count < 3) continue;
            RackBox(paper, new(side * 4.55f, 12.05f, side * .84f), new(3.05f, 6.45f, .26f), hanji, side * -.08f);
            RackBox(paper, new(side * 4.55f, 13.6f, side * 1.04f), new(1.65f, 1.5f, .2f), seal);
        }
        paper.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(paper, RackMaterial(count == 0 ? .15f : .32f));
        if (letter) HangBoardLetter(mesh);

        // Keep a single ray test for the fixed joinery and the visible
        // posting. The hanging letter projects past the end of the eave.
        var frame = StreetBoardFrame.Value;
        Vector3[] faces = [.. frame.GetFaces(), .. mesh.GetFaces()];
        var shape = new TriangleMesh();
        shape.CreateFromFaces(faces);
        return new(mesh, shape, frame.GetAabb().Merge(mesh.GetAabb()));
    }

    private static void HangBoardLetter(ArrayMesh mesh)
    {
        // MissionSeal's folded flap, gold cord and vermilion wax. The
        // layers pass through a single packet so either road sees the seal.
        using var packet = FieldSurface();
        Vector3 centre = new(-11.8f, 15.05f, 0);
        Color gold = new("#ffc34a");
        RackBox(packet, new(-10, 18.75f, 0), new(5.35f, .78f, 1.2f), UiPalette.GoldLo);
        RackBox(packet, centre + new Vector3(0, 3.05f, 0), new(1.05f, 1.9f, .9f), gold);
        RackBox(packet, centre, new(7.3f, 5.9f, .8f), UiPalette.Ink);
        RackBox(packet, centre, new(6.4f, 5f, 1f), UiPalette.GoldHi);
        RackBox(packet, centre + Vector3.Up * 1.8f, new(6.4f, 1.45f, 1.15f), UiPalette.Cream);
        for (int side = -1; side <= 1; side += 2)
            RackBox(packet, centre + new Vector3(side * 1.65f, .95f, 0), new(3.55f, .72f, 1.3f), UiPalette.GoldLo, side * .41f);
        RackBox(packet, centre, new(1.32f, 5.1f, 1.45f), gold);
        RackBox(packet, centre + Vector3.Down * .5f, new(2.5f, 2.5f, 1.66f), UiPalette.Vermilion);
        RackBox(packet, centre + Vector3.Up * .16f, new(.8f, .7f, 1.8f), UiPalette.Cream);
        packet.GenerateNormals();
        packet.SetMaterial(RackMaterial(.95f));
        packet.Commit(mesh);
    }
}
