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

    public BattleRelief? Relief { get; init; }
    private ShaderMaterial? _fieldMaterial;
    private float _wet;
    private float _snow;

    public override void _Ready()
    {
        if (Relief is { } relief)
        {
            AddChild(relief);
        }
    }

    public void Settle(float wet, float snow)
    {
        if (_wet == wet && _snow == snow)
        {
            return;
        }

        _wet = wet;
        _snow = snow;
        GroundArt.Settle(_fieldMaterial, wet, snow);
        Relief?.WeatherChanged(wet);
    }

    /// <summary>The field being drawn, so the scene knows when a new battle needs a new ground.</summary>
    public Battlefield? Field { get; private set; }

    public void Present(GroundArt art, string terrain, Battlefield field)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(field);
        Field = field;
        _fieldPixels = field.Size * BattleScene.PixelsPerTile;
        _fieldMaterial = art.FieldMaterial(field, terrain, Relief is not null);
        _wet = 0f;
        _snow = 0f;
        if (Relief is { } relief)
        {
            relief.Present(field, _fieldMaterial);
        }
        else
        {
            Material = _fieldMaterial;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Field is not null && Relief is null)
        {
            DrawRect(new Rect2(0, 0, _fieldPixels, _fieldPixels), Colors.White);
        }
    }
}
