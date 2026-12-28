using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Signs leave faces clear. Ambient speech can drop the resident range
    // afterwards so a speaker's own face doesn't suppress their bubble.
    private int GatherStreetSilhouettes(List<Rect2> occupied)
    {
        // Leave room to click the paper bird and the host as well. Their
        // pointer targets extend beyond the visible paper and face.
        if (CanTurnCompany && _spatial!.WaySwallowPoint is { } bird)
            occupied.Add(new Rect2(bird, Vector2.Zero).Grow(Mathf.Max(8f, _zoom * 9f)));

        int firstResident = _spatial!.AppendStreetSilhouettes(occupied);
        if (_gateHost is { Indoors: false } host)
            occupied.Add(new Rect2(ToView(host.Position) + Vector2.Up * (7f * _zoom), Vector2.Zero).Grow(13f * _zoom));
        return firstResident;
    }
}

internal sealed partial class TownSpatialView
{
    private readonly List<Rect2> _streetWatch = new(16);
    private readonly List<Rect2> _streetPeople = new(32);
    private int _residentStart;

    internal int StreetSpriteCount => _used;

    internal bool IsPorterLoad(int slot) => (uint)slot < (uint)_visibleBillboards
        && _billboards[slot].Sheet is ImageTexture held && Array.IndexOf(PorterLoads, held) >= 0;

    // A label over a paper or the standard on its roof would take the
    // click and send the player down a different road. Reserve the same
    // geometry for the view from a doorway and the view from the street.
    internal void ReserveNotice(List<Rect2> occupied)
    {
        if (_streetBoard is not { Visible: true } board || !AttachedToField(board)
            || _boardPosting is not { } sheets) return;
        ReserveStreetProp(occupied, board.GlobalTransform,
            _boardEmblem is { } mark ? sheets.Bounds.Merge(mark.Bounds) : sheets.Bounds);
    }

    private void ReserveStreetProp(List<Rect2> occupied, Transform3D world, Aabb box)
    {
        var camera = _camera.GlobalTransform;
        float depth = (camera.Origin - world.Origin).Dot(camera.Basis.Z);
        if (depth <= CameraNear || depth >= CameraFar) return;
        var bounds = new Rect2(ProjectToView(world * box.Position), Vector2.Zero);
        for (int i = 1; i < 8; ++i)
            bounds = bounds.Expand(ProjectToView(world * box.GetEndpoint(i)));
        if (bounds.Intersects(new Rect2(0, 0, TownView.Width, TownView.Height)))
            occupied.Add(bounds.Grow(1f));
    }

    internal int AppendStreetSilhouettes(List<Rect2> occupied)
    {
        occupied.AddRange(_streetWatch);
        int firstResident = occupied.Count + _residentStart;
        occupied.AddRange(_streetPeople);
        return firstResident;
    }

    // Snapshot the same billboards that EndFrame left visible. This preserves
    // the displayed shoulder of each standard and the last rendered positions
    // on frames skipped by the low graphics setting.
    internal void CaptureStreetSilhouettes(int residents, int escort, int sentries, int traveller,
        Texture2D? pole, Texture2D? shiftSign, int partnerSlot)
    {
        _streetWatch.Clear();
        _streetPeople.Clear();
        ReserveNotice(_streetWatch);
        if (_foodStall is { Stand.Visible: true } stall && AttachedToField(stall.Stand))
            ReserveStreetProp(_streetWatch, stall.Stand.GlobalTransform, stall.Bounds);
        Transform3D camera = _camera.GlobalTransform;
        float near = _camera.Near, far = _camera.Far;
        Rect2 screen = new(0, 0, TownView.Width, TownView.Height);

        foreach (var stand in _streetStands)
        {
            if (stand == null) continue;
            // GatePostAt tests a 14 by 16 target. Leave the flame visible too.
            float height = stand.Fire.Visible ? 20f : 16f;
            Reserve(_streetWatch, SpriteOrigin(stand.Feet), Vector2.Up * (height * .5f), new(15, height));
        }

        for (int i = escort; i < _visibleBillboards; ++i)
        {
            // DrawCompanySprite emits the bearer, pole and cloth together,
            // both on the march and at a post (including the barracks steps).
            if (i + 2 < traveller && ReferenceEquals(_billboards[i + 1].Sheet, pole))
            {
                Person(_streetWatch, _billboards[i]);
                var staff = _billboards[++i];
                Reserve(_streetWatch, staff.Feet, staff.Offset, staff.Source.Size);
                var cloth = _billboards[++i];
                // Match OverCompanyFlag's clickable border around the silk.
                Reserve(_streetWatch, cloth.Feet, cloth.Offset, new(19, 21));
                continue;
            }
            Person(i >= sentries && i < traveller ? _streetWatch : _streetPeople, _billboards[i]);
        }

        _residentStart = _streetPeople.Count;
        for (int i = residents; i < escort; ++i)
        {
            var actor = _billboards[i];
            // Loads and hand lanterns follow their carrier. Keep each load
            // separate so a sign can still fit between distant porters.
            if (i + 1 < escort && IsPorterLoad(i + 1))
            {
                Person(_streetWatch, actor);
                var load = _billboards[++i];
                Reserve(_streetWatch, load.Feet, load.Offset, load.Source.Size);
            }
            // The hiring sign remains a click target during passing conversations.
            else if (ReferenceEquals(actor.Sheet, shiftSign))
                Reserve(_streetWatch, actor.Feet, actor.Offset, actor.Source.Size);
            else if (actor.PixelSize == 1f || actor.Source.Size == new Vector2(9, 11))
                Reserve(_streetPeople, actor.Feet, actor.Offset * actor.PixelSize, actor.Source.Size * actor.PixelSize);
            // The person we are following can turn towards the camera.
            // Keep their face clear even while the E action stays the same.
            else Person(i == partnerSlot ? _streetWatch : _streetPeople, actor);
        }

        // Trim the transparent sides of the 40px atlas, retaining the
        // 14 by 18 guard target at normal scale and smaller supper guests.
        void Person(List<Rect2> list, BillboardSlot slot) =>
            Reserve(list, slot.Feet, slot.Offset * slot.PixelSize, new Vector2(28, 38) * slot.PixelSize);

        void Reserve(List<Rect2> list, Vector3 origin, Vector2 offset, Vector2 size)
        {
            float depth = (camera.Origin - origin).Dot(camera.Basis.Z);
            if (depth <= near || depth >= far) return;
            // Use TrySpritePixel's camera plane and viewport density, including
            // perspective at the actor's actual depth on stairs and bridges.
            Vector3 centre = origin + camera.Basis.X * offset.X - camera.Basis.Y * offset.Y;
            Vector3 half = (camera.Basis.X * size.X - camera.Basis.Y * size.Y) * .5f;
            Vector2 corner = ProjectToView(centre - half);
            var bounds = new Rect2(corner, ProjectToView(centre + half) - corner).Grow(.5f);
            if (screen.Intersects(bounds)) list.Add(bounds);
        }
    }
}
