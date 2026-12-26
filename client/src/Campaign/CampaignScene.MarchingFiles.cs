using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // Use the bend at this leg, including the first tick after a reversal.
    // Keep the sign of X stable on near-vertical streets.
    private Vector2 ColumnDirection(Army army)
    {
        int from = army.EdgeFrom, to = army.EdgeTo;
        float t = ArmyLinkProgress(army);
        Vector2 dir = MapTravelPoint(from, to, t - .01f).DirectionTo(MapTravelPoint(from, to, t + .01f));
        if (Mathf.Abs(dir.X) < .14f) dir.X = Mathf.Sign(_regionPixels[to].X - _regionPixels[from].X) * .01f;
        return dir;
    }

    private void PlaceMarchingFiles()
    {
        if (_tokens is not { } tokens || _run is not { Autoplay: false } run
            || ArmyRoad.Current(run) is not { Army: { Node: < 0, Strength: > 0 } army } leg
            || !run.Commands(army) || !MapKnowsRegion(leg.From) || !MapKnowsRegion(leg.To)
            || !_armyPixels.TryGetValue(army.Id, out Vector2 at) || !MapFrame.Grow(40).HasPoint(at)) return;

        Vector2 dir = ColumnDirection(army);
        bool royal = run.HasRoyalStandard(army);
        var lead = new ArmyTokens.Bearer(army, at, dir.X < 0, dir.Y < 0, royal, run.CompanyBanner(army, royal));
        tokens.Column = lead;
        // The pinned standard belongs to its commander even while another
        // unit is selected. Yield the route and the scouts to that selection.
        if (_selectedArmy >= 0 && _selectedArmy != army.Id) return;
        Vector2 Road(float t) => MapTravelPoint(leg.From, leg.To, t);
        float length = Road(0).DistanceTo(Road(1)) * _zoom;
        if (length < 52) return;
        // A gate may push the marker along the curve. Project the displayed
        // feet back onto that curve before spacing the files. Never bridge
        // across another company that displaced our marker sideways.
        float centre = leg.Progress;
        for (int i = 0; i < 2; i++)
        {
            Vector2 tangent = (Road(centre + .01f) - Road(centre - .01f)) * (50f * _zoom);
            centre = Mathf.Clamp(centre + (at - Screen(Road(centre))).Dot(tangent)
                / Mathf.Max(1, tangent.LengthSquared()), 0, 1);
        }
        if (at.DistanceSquaredTo(Screen(Road(centre))) > 64) return;

        // The crossing already draws the two companies in separate lanes.
        foreach (var (other, _) in _armyDrawOrder)
            if (ArmyRoad.Separating(World, army, other) && leg.Progress + ArmyLinkProgress(other) <= 1.25f
                && Screen(Road(leg.Progress)).DistanceSquaredTo(Screen(Road(1 - ArmyLinkProgress(other)))) <= 36 * 36)
                return;

        Rect2 own = FormationBounds(army, at);
        Rect2 general = new(at.X - 8, at.Y - 19, 16, 33);
        Span<int> ranks = stackalloc int[GameOptions.LowGraphics ? 3 : 5];
        if (CompanyRanks.Fill(army, ranks) == 0) return;
        int rank = 0;
        for (int station = 0; station <= ranks.Length; station++)
        {
            while (rank < ranks.Length && ranks[rank] < 0) rank++;
            if (rank == ranks.Length) break;
            // The first survivor can fall back under the standard if the
            // gate blocks the scout. Never lose a man for trying a full lane.
            float offset = station == 0 ? 16 : -16 - 9 * (station - 1);
            float t = centre + offset / length;
            if (t <= 0 || t >= 1) continue;
            Vector2 forward = Road(t - .01f).DirectionTo(Road(t + .01f));
            Vector2 shoulder = forward.Orthogonal() * (station % 2 == 0 ? 3 : -3);
            Vector2 ground = Screen(Road(t));
            ContentId unit = army.Squads[ranks[rank]].Unit;
            if (Place(ground + shoulder, unit, forward, rank) || Place(ground - shoulder, unit, forward, rank))
                rank++;
        }
        tokens.Files.Sort(static (a, b) => a.Feet.Y.CompareTo(b.Feet.Y));

        bool Place(Vector2 foot, ContentId unit, Vector2 forward, int index)
        {
            var soldier = new ArmyTokens.Rank(unit, foot.Round(), forward.X < 0, forward.Y < 0, index);
            Rect2 box = soldier.Bounds;
            if (!MapFrame.Encloses(box) || general.Intersects(box) || lead.Flag.Intersects(box)
                || lead.Pole.Intersects(box)) return false;
            foreach (Rect2 other in _formationBoxes)
                if (other != own && box.Intersects(other)) return false;
            foreach (var placed in tokens.Files)
                if (placed.Feet.DistanceSquaredTo(soldier.Feet) < 7 * 7) return false;
            tokens.Files.Add(soldier);
            return true;
        }
    }
}

public sealed partial class ArmyTokens
{
    internal readonly record struct Bearer(Army Army, Vector2 Feet, bool Left, bool Rear, bool Royal, Texture2D Cloth)
    {
        public Vector2 Mast => Feet + new Vector2(Left ? 7 : -7, Royal ? -37 : -34);
        public Rect2 Pole => new(Mast.X - 3, Mast.Y, 7, 31);
        public Rect2 Flag => new(Mast.X - (Left ? 0 : Cloth.GetWidth()), Mast.Y + 1, Cloth.GetWidth(), Cloth.GetHeight() + 2);
    }

    internal readonly record struct Rank(ContentId Unit, Vector2 Feet, bool Left, bool Rear, int Index)
    {
        public Rect2 Bounds => new(Feet.X - 5, Feet.Y - 13, 10, 15);
    }

    internal Bearer? Column { get; set; }
    internal List<Rank> Files { get; } = new(5);

    private void DrawColumn(CanvasItem canvas, Bearer lead, float walked, float seconds, Color light)
    {
        foreach (var file in Files)
        {
            var directional = _sprites.ForDirectionalUnit(file.Unit, file.Rear);
            var sheet = directional ?? _sprites.ForUnit(file.Unit);
            if (sheet == null) continue;
            int pose = UiFx.Still ? 0 : UnitSprites.WalkFrame(walked, directional != null, phaseOffset: file.Index & 3);
            Rect2 source = _sprites.FrameRect(pose, sheet, file.Index);
            Vector2 foot = file.Feet;
            canvas.DrawRect(new Rect2(foot.X - 5, foot.Y, 10, 2), new Color("#19192fc0"));
            canvas.DrawTextureRectRegion(sheet, new Rect2(foot.X - 7, foot.Y - 13,
                file.Left ? -14 : 14, 14), source, light);
        }
        Vector2 mast = lead.Mast;
        Heraldry.DrawFlying(canvas, lead.Cloth, mast + new Vector2(lead.Left ? 1 : -1, 3),
            seconds, 1f, !lead.Left, lightTint: light, mobile: true);
        if (lead.Royal)
            canvas.DrawTexture(FieldView.RoyalStaff, lead.Pole.Position, light);
        else
            Heraldry.DrawPole(canvas, mast + Vector2.Down * 28, 25, mobile: true);
    }
}
