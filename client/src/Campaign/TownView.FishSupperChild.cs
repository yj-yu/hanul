using Godot;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Share the local civilian costume and its fixed idle pose. Children do not
    // need an adult street slot or the traveller's animated commander sheet.
    private (ImageTexture? Sheet, Rect2 Source, float Scale) SupperChildArt(Character child)
    {
        bool girl = child.Sex == Sex.Female;
        if (_sprites is not { } sprites || _run is null ||
            sprites.ForDirectionalFolk(child.Culture, girl ? "maid" : "youth", rear: false, female: girl) is not { } sheet)
            return default;
        float scale = _run.World.AgeOf(child) switch
        {
            < 6 => 0.275f,
            < 12 => 0.325f,
            _ => 0.4f,
        };
        return (sheet, sprites.CivilianFrameRect(0, sheet, child.Culture, child.Id), scale);
    }

    private void StageSupperChild(TownSpatialView view, Character child, Vector2 feet, bool left, Color tint)
    {
        var (sheet, source, scale) = SupperChildArt(child);
        if (sheet is null) return;
        if (_run!.World.IsNight) tint = tint.Lerp(new Color("#ffe0bd"), 0.36f);
        view.AddContact(feet, scale: scale);
        view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, left, pixelSize: scale, light: view.PersonLight(feet));
    }

    private void PaintSupperChild(Node2D canvas, Character child, Vector2 feet, bool left)
    {
        var (sheet, source, scale) = SupperChildArt(child);
        if (sheet is null) return;
        WorldContactShadow.Draw(canvas, feet, scale);
        Vector2 size = source.Size * scale;
        var target = new Rect2((feet + PersonSpriteOffset * scale - size * 0.5f).Round(), size);
        if (left) source = new Rect2(source.End.X, source.Position.Y, -source.Size.X, source.Size.Y);
        canvas.DrawTextureRectRegion(sheet, target, source);
    }
}
