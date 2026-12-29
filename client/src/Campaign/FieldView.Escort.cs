using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A file of up to four figures stands for the town's actual levy. They are
    // not party members and never displace a companion from the travel party.
    private struct EscortGuard
    {
        public Vector2 Feet, Heading;
        public FieldFollowerMotion.Gait Gait;
        public bool Left, Rear;
        public (bool Left, bool Rear) StreetFacing;
    }

    private readonly EscortGuard[] _escort = new EscortGuard[4];
    private ContentId? _escortCulture;
    private UnitType? _escortFront, _escortSupport;
    private int _escortCount;

    private bool UpdateEscort(bool restoring = false)
    {
        if (!restoring && (_waitingCart != null || _rallyWalk != null && _rallyHalt.HasValue))
        {
            // Keep the file that reached the bend until it actually takes
            // another step. A passing companion must not displace a guard
            // while the traveller is coming back to the head of the file.
            bool stopped = false;
            for (int i = 0; i < _escortCount; i++)
            {
                ref var guard = ref _escort[i];
                if (guard.Gait.Moving && guard.Gait.Person is { } role)
                    stopped |= guard.Gait.Update(role, guard.Feet.X, guard.Feet.Y);
            }
            return stopped;
        }

        int before = _escortCount;
        _escortCount = 0;
        if (ColumnCartFeet is not { } cart || _rallyCart is not { } post || _run is not { } run || _sprites == null
            || (_rallyReport?.Offer ?? _rallyOffer) is not { } offer) return before != 0;

        var culture = run.World.RegionData(_region).Culture;
        if (_escortCulture != culture)
        {
            _escortCulture = culture;
            (_escortFront, _escortSupport) = run.RallyUnits(_region);
        }
        if (_escortFront == null) return before != 0;

        int home = offer.Guards - (_rallyReport?.Losses ?? 0);
        int count = home > 0 ? Math.Clamp(home / 5, 1, _escort.Length) : 0;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            // The first infantryman takes the same shafts as in town.
            // Keep his original file as a fallback on a crowded bend.
            bool ahead = (i & 1) == 0;
            Vector2 feet, heading;
            if (i == 0 && PullingCart && CanHoldShaft(cart, ColumnCartHeading))
            {
                heading = ColumnCartHeading;
                feet = cart + heading * CartShaft;
            }
            else if ((_rallyWalk != null || restoring) && RallyTrail.Count > 0)
            {
                float gap = i switch { 0 => 24f, 1 => CartGap + 42f, 2 => 42f, _ => CartGap + 62f };
                var sample = FieldFollowerMotion.Sample(ColumnHead, RallyTrail, gap,
                    static (a, b) => a.DistanceTo(b), static (a, b, t) => a.Lerp(b, t));
                heading = RallyHeading(sample.Index).Normalized();
                if (heading.IsZeroApprox()) heading = _fieldHeading;
                var spread = heading.Orthogonal() * (i is 0 or 3 ? 11f : -11f);
                // Single file on ledges and narrow decks. Leave room for the
                // standard on bends even when the cart is pointing uphill.
                feet = sample.Feet + spread;
                if (feet.DistanceSquaredTo(_rallyFlag) < 18 * 18) feet = sample.Feet - spread;
                if (!Walkable(feet)) feet = sample.Feet;
                if (feet.DistanceSquaredTo(cart) < 23 * 23) continue;
                if (RallyReady && !ahead) heading = -heading;
            }
            else
            {
                float side = ahead ? 1f : -1f;
                // Leave the posted guards at their stations as the cart enters.
                float gap = (LocalStandard ? 21f : 46f) + (i < 2 ? 0 : 18f);
                feet = post + new Vector2(side * gap, i < 2 ? 2f : -7f);
                heading = new Vector2(-side, .15f);
            }
            if (!Walkable(feet) || CrowdsColumn(feet) || CrowdsEscort(feet)
                || CartState >= 0 && feet.DistanceSquaredTo(_rallyFlag) < 18 * 18) continue;

            ref var guard = ref _escort[_escortCount++];
            changed |= guard.Heading != heading;
            changed |= guard.Gait.Update(i, feet.X, feet.Y);
            guard.Heading = heading;
            guard.Feet = feet;
        }
        return changed || before != _escortCount;
    }

    private bool CrowdsEscort(Vector2 feet)
    {
        for (int i = 0; i < _escortCount; i++)
            if (feet.DistanceSquaredTo(_escort[i].Feet) < 13 * 13) return true;
        return false;
    }

    private (ImageTexture Sheet, Rect2 Frame, bool Left)? EscortArt(int slot, Vector2? streetDirection = null)
    {
        ref var guard = ref _escort[slot];
        if (_sprites == null || guard.Gait.Person is not { } index || _escortFront == null) return null;
        var direction = streetDirection ?? FieldScreenDirection(guard.Heading);
        // Enter on the last field pose. A near-axial turn in the town lens
        // must not change the remembered shoulder when the field resumes.
        var (left, rear) = streetDirection.HasValue ? guard.StreetFacing : (guard.Left, guard.Rear);
        guard.StreetFacing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear);
        if (!streetDirection.HasValue) (guard.Left, guard.Rear) = guard.StreetFacing;
        var unit = index == 1 ? _escortSupport ?? _escortFront : _escortFront;
        var directional = _sprites.ForDirectionalUnit(unit.Id, guard.StreetFacing.Rear);
        var sheet = directional ?? _sprites.ForUnit(unit.Id);
        if (sheet == null) return null;
        int pose = !streetDirection.HasValue && guard.Gait.Moving && !UiFx.Still
            ? UnitSprites.WalkFrame(guard.Gait.Phase, directional != null, phaseOffset: index) : 0;
        return (sheet, _sprites.FrameRect(pose, sheet, index), guard.StreetFacing.Left);
    }

    private static Color EscortLight(Color tint)
    {
        // A little warm reflected light from the lanterns keeps dark coats
        // legible at night without changing the ambient daylight palette.
        float night = Mathf.Clamp((1f - tint.G) * 2f, 0f, 1f);
        return tint.Lerp(new Color(1.12f, 1.03f, .93f), .48f * night);
    }

    private void StageEscort(TownSpatialView view, Color tint)
    {
        tint = EscortLight(tint);
        for (int i = 0; i < _escortCount; i++)
        {
            if (EscortArt(i) is not { } art) continue;
            var feet = _escort[i].Feet;
            view.AddContact(feet, field: true, scale: PersonScale);
            view.AddSprite(art.Sheet, art.Frame, feet, PersonSpriteOffset, tint, art.Left, pixelSize: PersonScale);
        }
    }

    private bool HitsFlatEscort(Vector2 at)
    {
        if (_marketBody.HasPoint(at) || PersonDestination(FieldCommanderPose.Feet - _camera).HasPoint(at)) return false;
        for (int i = 0; i < _escortCount; i++)
        {
            var bounds = PersonDestination(_escort[i].Feet - _camera);
            if (bounds.HasPoint(at) && EscortArt(i) is { } art
                && TownSpatialView.FlatSearchInk(at, art.Sheet, art.Frame, bounds, art.Left)) return true;
        }
        return false;
    }

    private void OrderEscort(List<(float Y, Action Draw)> order)
    {
        for (int i = 0; i < _escortCount; i++)
        {
            if (EscortArt(i) is not { } art) continue;
            var feet = _escort[i].Feet;
            var frame = art.Frame;
            if (art.Left) frame = MirrorFrame.Horizontal(frame);
            order.Add((FieldDepth(feet), () =>
            {
                var at = feet - _camera;
                WorldContactShadow.Draw(this, at, PersonScale);
                DrawTextureRectRegion(art.Sheet, PersonDestination(at), frame);
            }));
        }
    }
}
