using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>
/// Draws the battlefield's ground beneath everything else: the terrain texture with the field's woods, hills, water,
/// road and marsh shaded over it by <see cref="GroundArt.FieldMaterial"/>.
/// </summary>
public partial class BattleGround : Node2D
{
    private float _fieldPixels;

    /// <summary>The field being drawn, so the scene knows when a new battle needs a new ground.</summary>
    public Battlefield? Field { get; private set; }

    public void Present(GroundArt art, string terrain, Battlefield field)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(field);
        Field = field;
        _fieldPixels = field.Size * BattleScene.PixelsPerTile;
        Material = art.FieldMaterial(field, terrain);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Field is not null)
        {
            DrawRect(new Rect2(0, 0, _fieldPixels, _fieldPixels), Colors.White);
        }
    }
}
