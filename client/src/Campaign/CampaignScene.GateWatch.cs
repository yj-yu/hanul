using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private readonly record struct Watchman(Texture2D Sheet, Rect2 Source, Vector2 Feet, bool Left, Color Light);

    // Keep the live gate authoritative. A second muster, a change in the
    // reserve, or the loss of the town ends a previous return immediately.
    private GateClash? VisibleSally(GateWatch watch)
    {
        if (watch.EnemyHeld || _run == null || World.Regions[watch.Region].Owner != _run.ViewFaction
            || _run.LastGateClash(watch.Region) is not { } clash) return null;
        if (watch.Raised)
            return World.ArmyById(clash.MilitiaId) is { IsAlive: true, Militia: true } levy
                && levy.Node == watch.Region ? clash : null;
        return clash is { Resolved: true, Disbanded: true } && watch.Militia == clash.Survivors ? clash : null;
    }

    private Vector2 GateFront(int region, GateClash? clash, Army? levy)
    {
        int enemy = clash?.EnemyId ?? -1;
        if (enemy < 0 && levy != null)
            foreach (var battle in World.PendingBattles)
            {
                if (battle.Region != region) continue;
                if (battle.ArmyA == levy.Id) enemy = battle.ArmyB;
                if (battle.ArmyB == levy.Id) enemy = battle.ArmyA;
                if (enemy >= 0) break;
            }
        Vector2 centre = _projectedRegions[region];
        if (_armyPixels.TryGetValue(enemy, out var feet) && World.ArmyById(enemy) is { IsAlive: true } foe
            && (foe.Node == region || foe.Node < 0 && MapKnowsRegion(foe.EdgeFrom) && MapKnowsRegion(foe.EdgeTo)))
            return centre.DirectionTo(feet);
        if (clash is { From: >= 0 } && MapKnowsRegion(clash.From))
            return centre.DirectionTo(_projectedRegions[clash.From]);
        return Vector2.Zero;
    }

    // Feet are offsets in projected pixels on the same levelled shoulder as
    // the town. Both renderers share the march, facing and squad selection.
    private Watchman? WatchFigure(GateWatch watch, GateClash? clash, int side, float size, Vector2? postOnStep = null)
    {
        if (_sprites == null || watch.EnemyHeld || watch.Militia <= 0) return null;
        int r = watch.Region;
        ContentId? type = null;
        Army? levy = null;
        if (watch.Raised)
        {
            foreach (var (army, _) in _armyDrawOrder)
            {
                if (army.Node != r || !army.Militia || !army.IsAlive || World.SideOf(army) != World.Regions[r].Owner) continue;
                levy = army;
                foreach (var squad in army.Squads)
                    if (squad.Count > 0 && (side > 0 || type == null)) type = squad.Unit;
                break;
            }
            if (levy == null || side < 0 && levy.Strength < 2) return null;
        }
        else
        {
            if (side < 0 && watch.Militia * 2 < CampaignWorld.MilitiaMinimum) return null;
            type = _run!.WatchAtGate(r);
        }

        bool seat = World.RegionData(r).Capital || _seats.Contains(r);
        Vector2 post = postOnStep ?? new Vector2(11.3f * side * size, (seat ? 20 : 18) * size * .743f - 1);
        Vector2 feet = post, heading = new(-side, .6f);
        float distance = 0;
        int stance = 0;
        Color light = Colors.White;
        if (clash != null || watch.Raised && watch.Fighting)
        {
            Vector2 front = GateFront(r, clash, levy);
            bool vertical = Mathf.Abs(front.X) < .25f;
            int flank = vertical ? side : Math.Sign(front.X);
            bool lead = side == flank;
            Vector2 line = vertical ? new(side * 28, 12 + 16 * front.Y)
                : new(flank * (lead ? 46 : 30), (lead ? 8 : 18) + 10 * front.Y);
            float age = UiFx.Still ? 10 : clash?.Age ?? 10;
            float outwards = Mathf.SmoothStep(lead ? 0 : .08f, lead ? .4f : .62f, age);
            float back = 0;
            bool hurt = clash is { Resolved: true } && clash.Survivors * 2 < clash.Mobilized;
            if (clash is { Resolved: true })
            {
                // Very short fights can resolve inside the first footstep.
                // Finish the advance before turning any survivors around.
                float since = Mathf.Min(clash.After, age - .66f);
                back = UiFx.Still ? 1 : Mathf.SmoothStep(.06f, hurt ? 1.25f : .86f, since);
                if (hurt) post += new Vector2(side * 5, 4);
                if (back == 0 && clash.Disbanded) type = side < 0 ? clash.FirstUnit : clash.LastUnit;
            }
            float stride = outwards * (1 - back);
            feet = post.Lerp(line, stride);
            // The second file crosses the threshold in front of the lintel.
            if (!lead) feet.Y += 5 * 4 * stride * (1 - stride);
            if (stride is > 0 and < 1)
            {
                heading = back > 0 ? post - line : line - post;
                distance = (back > 0 ? line : post).DistanceTo(feet);
            }
            else if (stride == 1)
            {
                heading = front == Vector2.Zero ? new Vector2(flank, .4f) : front;
                int beat = UiFx.Still ? 3 : (int)(age * 10 + (lead ? 0 : 5)) % 10;
                stance = beat < 6 ? 10 + beat : 0;
            }
            else if (back == 1)
            {
                heading = new Vector2(-side, -1);
                if (hurt) stance = 17;
            }
            light = hurt && back > 0 ? new Color("#ffbc99") : new Color(1.24f, 1.2f, 1.12f);
        }

        var facing = ProjectedSpriteFacing.Resolve(heading.X, heading.Y, side > 0, false);
        var culture = World.RegionData(r).Culture;
        var directional = type is { } unit ? _sprites.ForDirectionalUnit(unit, facing.Rear)
            : _sprites.ForDirectionalFolk(culture, "trainee", facing.Rear);
        var sheet = directional ?? (type.HasValue ? _sprites.ForUnit(type.Value) : null);
        if (sheet == null) return null;
        int pose = distance > 0 ? UnitSprites.WalkFrame(distance, directional != null)
            : directional != null ? stance : stance switch { 17 => 9, 13 => 6, > 0 => 5, _ => 0 };
        if ((pose + 1) * _sprites.FrameSize > sheet.GetWidth()) pose = 0;
        var source = type.HasValue ? _sprites.FrameRect(pose, sheet, side + 1)
            : _sprites.CivilianFrameRect(pose, sheet, culture, side + 1);
        return new Watchman(sheet, source, feet.Round(), facing.Left, light);
    }

    private void ReserveGateWatch(GateWatch watch)
    {
        if (!ShowArmyFigures) return;
        Vector2 p = _projectedRegions[watch.Region];
        if (!MapFrame.Grow(57).HasPoint(p)) return;
        _commandClearance.Add(GateBounds(watch.Region, p));
    }

    // Non-spatial fallback uses the same roster and two foot positions.
    private void DrawGateWatch(CanvasItem canvas, GateWatch watch, Vector2 gate)
    {
        if (_atlasActive) return;
        ClearGateTargets();
        if (!ShowArmyFigures || !MapFrame.Grow(57).HasPoint(gate)) return;
        var clash = VisibleSally(watch);
        bool seat = World.RegionData(watch.Region).Capital || _seats.Contains(watch.Region);
        Vector2 sill = gate.Round() + Vector2.Down * (seat ? 14 : 12);
        canvas.DrawRect(new Rect2(sill.X - 18, sill.Y - 4, 36, 10), new Color("#19192f"));
        canvas.DrawRect(new Rect2(sill.X - 17, sill.Y - 3, 34, 7), new Color("#473442"));
        canvas.DrawRect(new Rect2(sill.X - 5, sill.Y - 3, 10, 7), new Color("#9e8390"));
        SetGateTarget(2, sill, watch.Region);
        for (int side = -1; side <= 1; side += 2)
        {
            canvas.DrawRect(new Rect2(sill.X + 14 * side - 3, sill.Y + 1, 6, 2), new Color("#9e8390"));
            if (WatchFigure(watch, clash, side, 1.25f) is not { } figure) continue;
            Vector2 feet = gate.Round() + figure.Feet;
            canvas.DrawRect(new Rect2(feet.X - 5, feet.Y, 10, 2), new Color("#111026b0"));
            ArmyTokens.DrawFigure(canvas, figure.Sheet, figure.Source, feet, _sprites!.FrameSize, figure.Left);
            SetGateTarget(side < 0 ? 0 : 1, feet, watch.Region);
        }
    }

    private sealed partial class Atlas
    {
        private GateWatch? _watch;
        private int _watchOwner = -1;
        private MeshInstance3D? _apron;
        private bool _returning;
        private readonly MeshInstance3D[] _shadows = new MeshInstance3D[2];
        private readonly Sprite3D[] _guards = new Sprite3D[2];

        // One real gate on the active order. A pan reprojects it with the
        // town, a change of roster changes the people standing on its steps.
        private bool PlaceGateWatch()
        {
            GateWatch? next = _scene._commandView is { } view && view.Army.Id == _scene._selectedArmy
                && _scene.ShowArmyFigures && _scene._gateWatch is { } w && _scene.MapKnowsRegion(w.Region)
                && _settlements[w.Region].Model != null && (_settlements[w.Region].Seat || _scene._fitScale * _scene._zoom >= .29f)
                && MapFrame.Grow(57).HasPoint(_scene.Screen(_scene._regionPixels[w.Region])) ? w : null;
            int owner = next is { } place ? _scene.World.Regions[place.Region].Owner : -1;
            if (next == _watch && owner == _watchOwner) return false;
            _watch = next;
            _watchOwner = owner;
            if (next is not { } watch)
            {
                _scene.ClearGateTargets();
                _apron!.Hide();
                foreach (var sprite in _guards) sprite.Hide();
                foreach (var shadow in _shadows) shadow.Hide();
                return true;
            }
            if (_apron == null)
            {
                _apron = new MeshInstance3D();
                _land.AddChild(_apron);
                using var ground = new StoryGeometry();
                var ink = new Color("#252038");
                ground.Cap(Vector3.Zero, 10, 3, .2f, ink, ink, ink);
                Mesh shade = ground.Finish();
                for (int i = 0; i < _guards.Length; i++)
                {
                    var sprite = new Sprite3D
                    {
                        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                        RegionEnabled = true,
                        AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
                        AlphaScissorThreshold = .35f,
                    };
                    _view.AddChild(sprite);
                    _guards[i] = sprite;
                    _shadows[i] = new MeshInstance3D { Mesh = shade };
                    _view.AddChild(_shadows[i]);
                }
            }
            _apron.Show();
            _apron.Mesh = BuildGateApron(watch);
            return true;
        }

        private void SetGateTransform(float zoom, bool changed)
        {
            if (_watch is not { } watch) return;
            var clash = _scene.VisibleSally(watch);
            if (!changed && clash == null && !_returning) return;
            _returning = clash != null;
            _scene.ClearGateTargets();
            var (town, seat, _, _) = _settlements[watch.Region];
            if (town == null) return;
            float size = Mathf.Clamp(_scene.SettlementScale(watch.Region, seat) + .2f, .92f, 1.68f);
            float scale = size / zoom;
            // The apron begins at the model's actual gate. The guards stand
            // on the two outer steps, including on a rotated mountain pass.
            Vector3 gate = town.Transform * AtlasTown.Threshold(seat);
            _apron!.Position = new Vector3(gate.X, 0, gate.Z);
            _apron.Rotation = town.Rotation;
            _apron.Scale = new Vector3(scale, scale / _land.Scale.Y, scale);
            Vector3 sill = _apron.ToGlobal(new Vector3(0, .86f, 5));
            _scene.SetGateTarget(2, (MapFrame.Position + _eye.UnprojectPosition(sill)).Round(), watch.Region);
            for (int i = 0; i < _guards.Length; i++)
            {
                var sprite = _guards[i];
                var shadow = _shadows[i];
                int side = 2 * i - 1;
                Vector3 step = _apron.Transform * new Vector3(side * 11.3f, 0, 8) - town.Position;
                Vector2 post = new(step.X * zoom, step.Z * Rise * zoom);
                if (_scene.WatchFigure(watch, clash, side, size, post) is not { } figure)
                {
                    sprite.Hide();
                    shadow.Hide();
                    continue;
                }
                var pos = At(_scene._regionPixels[watch.Region] + figure.Feet / zoom) * _land.Scale;
                shadow.Position = pos + Vector3.Up * (.94f * scale);
                shadow.Scale = Vector3.One / zoom;
                shadow.Show();
                sprite.Texture = figure.Sheet;
                sprite.RegionRect = figure.Source;
                sprite.Offset = new Vector2(0, figure.Source.Size.Y / 2 - 4);
                sprite.FlipH = figure.Left;
                sprite.Modulate = figure.Light;
                sprite.Position = shadow.Position + Vector3.Up * (.2f / zoom);
                sprite.PixelSize = Mathf.Min(.81f, .55f * size) / zoom;
                sprite.Show();
                Vector2 projected = MapFrame.Position + _eye.UnprojectPosition(sprite.Position);
                _scene.SetGateTarget(i, projected.Round(), watch.Region);
            }
        }

        private static Mesh BuildGateApron(GateWatch watch)
        {
            using var court = new StoryGeometry();
            Color ink = new("#19192f"), side = new("#473442"), stone = new("#9e8390");
            Color wood = new("#9c4a31"), gold = new("#ffcd72"), torch = new("#fff1a9");
            bool manned = watch.Raised || watch.Militia >= CampaignWorld.MilitiaMinimum || watch.Garrison > 0;
            // A raised sill and the gap between the posts stay in place
            // even when the last recruit joins the departing column.
            court.Cap(new(0, .7f, 5), 29, 10, 1, side, ink, ink);
            court.Cap(new(0, .86f, 5), 9, 10, .16f, stone, side, ink);
            for (int s = -1; s <= 1; s += 2)
            {
                court.Cap(new(s * 11.3f, .86f, 8), 6, 2.6f, .16f, stone, ink, ink);
                court.Cap(new(s * 5, 6, 5), 2, 2, 5.3f, wood, wood, side);
                court.Cap(new(s * 5, 7, 5), 3, 3, 1, stone, ink, ink);
                if (manned && !watch.Capturing)
                    court.Cap(new(s * 5, 9, 5), 1.7f, 1.7f, 2, torch, gold, wood);
            }
            if (watch.Capturing || watch.EnemyHeld)
            {
                // The invader's two forks hang over the open passage.
                court.Cap(new(-5, 12, 5), 1, 1, 6, gold, ink, side);
                for (int i = 0; i < 2; i++)
                    court.Cap(new(-2.7f + 2 * i, 12, 5), 2, .8f, 6 - 2 * i, gold, new("#ef4935"), side);
            }
            else if (manned)
            {
                court.Beam(new(-5, 4, 6), new(5, 4, 6), 1.5f, 2, gold, wood, side);
                if (watch.Fighting)
                    for (int s = -1; s <= 1; s += 2)
                        court.Beam(new(s * 4, 1, 7), new(-s * 4, 10, 7), 1.2f, 1.4f, torch, gold, wood);
            }
            return court.Finish();
        }
    }
}
