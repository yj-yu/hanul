using Godot;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private TownLayer? _spatialDetails;
    private int _guardhouseLot = -1;

    private Rect2? SpatialGuardhouse()
    {
        _guardhouseLot = -1;
        Placed? building = _placed.Find(placed => placed.Venue == "barracks" && placed.Lot is not null);
        if (building?.Lot is not { } lot)
        {
            return null;
        }

        _guardhouseLot = lot.Id;
        StructureDef def = _defs[lot.Structure];
        (int width, int depth) = Hanul.Sim.Campaign.TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
        return new Rect2(lot.X * Tile, lot.Y * Tile, width * Tile, depth * Tile);
    }

    private void UpdateSpatialTown(Vector2 offset, float hour)
    {
        if (_spatial is not { } view)
        {
            return;
        }

        bool active = !Inside && !Building && !GameOptions.LowGraphics && _ground is not null && _sprites is not null;
        view.SetActive(active);
        _world!.Visible = !active;
        _spatialDetails!.Visible = active;
        if (!active)
        {
            return;
        }

        Color tint = TownTint(hour) * _grade;
        view.BeginFrame(offset, _zoom, tint, hour);
        var visible = new Rect2(_camera, new Vector2(Width, Height) / _zoom).Grow(110f);
        foreach (Placed placed in _placed)
        {
            TownSprite sprite = placed.Sprite;
            if (placed.Fortification || (placed.Lot is { } lot && lot.Id == _guardhouseLot)
                || !visible.Intersects(new Rect2(placed.Position, sprite.Source.Size)))
            {
                continue;
            }

            var feet = new Vector2(placed.Position.X + sprite.Width / 2f, placed.FeetY);
            var adjustment = new Vector2(0f, placed.Position.Y + sprite.Height / 2f - feet.Y);
            view.AddSprite(sprite.Sheet, sprite.Source, feet, adjustment, tint, sprite.Mirrored);
        }

        foreach (Npc npc in _npcs)
        {
            if (!npc.Indoors && visible.HasPoint(npc.Position))
            {
                Character? person = npc.Id >= 0 && npc.Look < 0 ? _run!.World.CharacterById(npc.Id) : null;
                AddSpatialPerson(view, npc.Culture, npc.Position, npc.FaceLeft, npc.Walked,
                    npc.Wait <= 0 && npc.Path.Count > 0, tint, npc.Look, person);
            }
        }
        if (_run!.Hero is { } hero)
        {
            AddSpatialPerson(view, hero.Culture, _hero, _faceLeft, _walked, _moving, tint, -1, hero);
        }
        view.EndFrame();
        _spatialDetails.Position = offset;
        _spatialDetails.Scale = new Vector2(_zoom, _zoom);
        _spatialDetails.QueueRedraw();
    }

    private void PaintSpatialDetails(Node2D canvas)
    {
        var visible = new Rect2(_camera, new Vector2(Width, Height) / _zoom).Grow(36f);
        foreach (var flag in _gateFlags)
        {
            if (!visible.HasPoint(flag.Foot))
            {
                continue;
            }

            Vector2 foot = flag.Roof is { } roof
                ? (_spatial!.ProjectRoof(roof) - canvas.Position) / _zoom
                : flag.Foot;
            DrawGateFlag(canvas, foot.Round(), flag.ToLeft);
        }

        PaintSigns(canvas, visible);
        PaintScheduleTalk(canvas);
        if (_walkPath.Count > 0 && !InnOpen)
        {
            float pulse = 3f + Mathf.Sin(_time * 6f) * 1.5f;
            canvas.DrawArc(_walkPath[^1], pulse, 0, Mathf.Tau, 12, new Color(Ui.UiPalette.GoldHi, 0.8f), 1f);
        }
    }

    private void AddSpatialPerson(TownSpatialView view, ContentId culture, Vector2 feet, bool left, float walked,
        bool moving, Color tint, int look, Character? person)
    {
        UnitSprites sprites = _sprites!;
        ImageTexture? folk = look >= 0 ? sprites.ForFolk(culture) : null;
        ImageTexture? sheet = folk ?? (person is not null ? sprites.Commanders.Of(_run!.World, person) : null) ?? sprites.ForGeneral(culture);
        if (sheet is null)
        {
            return;
        }
        int frame = moving ? 1 + (int)(walked / 6f) % 4 : 0;
        Rect2 source = folk is not null ? sprites.FolkRect(look, frame) : sprites.FrameRect(frame);
        view.AddContact(feet);
        view.AddSprite(sheet, source, feet, new Vector2(0f, 3f - SpriteSize / 2f), tint, left);
    }
}
