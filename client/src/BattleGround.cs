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
    private BattleHamletArt? _hamlets;
    private BattleFieldFeatures? _features;
    private Vector2[] _reliefHouses = [];
    private Vector2[] _reliefCourts = [];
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
        if (Relief is not null)
        {
            // Small changes are invisible. Updating them every frame redraws the entire relief viewport.
            const float visibleStep = 0.005f;
            wet = Mathf.Snapped(wet, visibleStep);
            snow = Mathf.Snapped(snow, visibleStep);
        }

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

    public void Present(GroundArt art, string terrain, Battlefield field, string? culture)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(field);
        Field = field;
        _fieldPixels = field.Size * BattleScene.PixelsPerTile;
        _fieldMaterial = art.FieldMaterial(field, terrain, Relief is not null);
        _wet = 0f;
        _snow = 0f;
        _hamlets?.QueueFree();
        _hamlets = null;
        _features?.QueueFree();
        _features = null;
        Vector2[] houses = BattleHamletArt.HousesOn(field);
        Vector2[] courts = BattleHamletArt.CourtyardsOn(field);
        if (Relief is { } relief)
        {
            _reliefHouses = houses;
            _reliefCourts = courts;
            relief.Present(field, _fieldMaterial);
            ReprojectHamlets();
        }
        else
        {
            Material = _fieldMaterial;
            Vector2[] banks = BattleFieldFeatures.StoneBanks(field);
            if (banks.Length > 0)
            {
                _features = new BattleFieldFeatures(banks);
                AddChild(_features);
            }

            if (houses.Length > 0 && culture is not null)
            {
                _hamlets = new BattleHamletArt(houses, courts, culture) { TextureFilter = TextureFilterEnum.Nearest };
                AddChild(_hamlets);
            }
        }
        QueueRedraw();
    }

    internal void ReprojectHamlets() =>
        Relief?.PresentHamlets(Field!.Terrain, _reliefHouses, _reliefCourts);

    public override void _Draw()
    {
        if (Field is not null && Relief is null)
        {
            DrawRect(new Rect2(0, 0, _fieldPixels, _fieldPixels), Colors.White);
        }
    }
}
