using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The batches regroup walls by material, then by visible ground cell.
    // Tag their original anchors while building so a roof over another lot,
    // its upper storey and the open spaces between columns all pick correctly.
    private Dictionary<Vector3, int>? _buildingAnchors;
    private int _firstBuildingPart, _pastBuildingParts;
    private readonly List<(int First, int End, int Owner)> _buildingFaces = new();

    private Vector3 BuildingAnchor(int owner, Vector3 at)
    {
        if (owner >= 0) _buildingAnchors![at] = owner;
        return at;
    }

    // TriangleMesh returns the original face index. Keep a range per part
    // instead of a copy of the geometry or an owner for every triangle.
    private int BuildingOwner(int face)
    {
        int low = 0, high = _buildingFaces.Count;
        while (low < high)
        {
            int mid = (low + high) / 2;
            var part = _buildingFaces[mid];
            if (face < part.First) high = mid;
            else if (face >= part.End) low = mid + 1;
            else return part.Owner;
        }
        return -1;
    }

    private readonly record struct StreetSample(Vector3 Origin, Vector3 Ray, float Start, float Gallery,
        float Depth, int Owner, bool Blocked);
    private StreetSample[]? _buildingSamples;
    private int _nextBuildingSample;

    internal Building? StreetBuildingAt(Vector2 screen) => StreetBuildingAt(screen, out _);

    // Return even a house without an entrance. A wall or a visible person
    // blocks a fallback click into the next street, but open paving doesn't.
    internal Building? StreetBuildingAt(Vector2 screen, out bool blocked)
    {
        blocked = false;
        if (_builtStreet is not { } street || _streetSurfaces.Count == 0) return null;
        var (pixel, camera, ray) = StreetRay(screen);
        var (start, gallery) = StreetCutaway(camera, ray, pixel);
        EnsureStreetPickIndex();
        StreetSample sample = SampleBuildings(camera, ray, pixel, start, gallery);
        // A waiting character or a moving wagon can change without moving
        // the camera. Never bake live foreground objects into static hits.
        float depth = sample.Depth;
        var sill = PickStreetSill(camera, ray, ref depth);
        if (CoversDelivery(camera.Origin, ray, depth)
            || StreetFurnitureInFront(camera, ray, pixel, depth))
        {
            blocked = true;
            return null;
        }
        blocked = sample.Blocked || sill.HasValue;
        return sill ?? (sample.Owner >= 0 ? street.Buildings[sample.Owner] : null);
    }

    private StreetSample SampleBuildings(Transform3D camera, Vector3 ray, Vector2 pixel, float start, float gallery)
    {
        // A caption samples a few neighbouring pixels each redraw. Cache
        // just those rays, including the ordered cutaway's two thresholds.
        var samples = _buildingSamples ??= new StreetSample[8];
        Vector3 eye = camera.Origin;
        foreach (var sample in samples)
            if (sample.Origin == eye && sample.Ray == ray && sample.Start == start && sample.Gallery == gallery)
                return sample;

        int owner = -1;
        bool blocked = false;
        float depth = ray.Y < 0f ? Mathf.Min(CameraFar, (eye.Y - Deck) / -ray.Y) : CameraFar;
        Cast(_streetWalls, start, true);
        Cast(_sideGateWalls, gallery, false);
        if (blocked && _townBridgeRuns.Count != 0 && (eye.Y + ray.Y * depth) < TownBridgePlane + MaxTownBridgeRise
            && TryTownBridgeHeight(TownPointer(pixel / _renderDensity), out float plank) && eye.Y + ray.Y * depth < plank)
        {
            depth = (plank - eye.Y) / ray.Y;
            owner = -1;
            blocked = false;
        }

        var result = new StreetSample(eye, ray, start, gallery, depth, owner, blocked);
        samples[_nextBuildingSample] = result;
        _nextBuildingSample = (_nextBuildingSample + 1) % samples.Length;
        return result;

        void Cast(TriangleMesh? walls, float from, bool houses)
        {
            if (walls == null || from >= depth) return;
            using var hit = walls.IntersectSegment(eye + ray * from, eye + ray * depth);
            if (hit.Count == 0) return;
            depth = (eye - hit["position"].AsVector3()).Dot(camera.Basis.Z);
            owner = houses ? BuildingOwner(hit["face_index"].AsInt32()) : -1;
            blocked = true;
        }
    }
}
