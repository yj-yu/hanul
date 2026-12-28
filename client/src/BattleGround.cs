using Godot;
using Hanul.Client.Ui;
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
    private float _waveSeconds;
    private float _wet;
    private float _snow;
    private bool _hasFlowingWater;
    private ulong _waterFrame;
    private ulong _rainFrame;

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
        Relief?.RefreshTerrain();
    }

    internal void AdvanceSurfaceAnimation(BattleFx fx, double delta)
    {
        if (UiFx.Still || GameOptions.LowGraphics || _fieldMaterial is null || (!_hasFlowingWater && _wet <= 0f))
        {
            return;
        }

        // Use the same stepped pigment animation in relief and flat battles.
        ulong elapsed = Time.GetTicksMsec();
        if (Relief is not null && _hasFlowingWater)
        {
            // Reuse the relief viewport's existing cadence, including frames drawn for moving troops.
            _waveSeconds = (_waveSeconds + (float)delta) % 20f;
            _fieldMaterial.SetShaderParameter("wave_clock", _waveSeconds * (Mathf.Tau / 20f));
            fx.SetFordWakes(_fieldMaterial);
        }
        bool changed = false;
        ulong waterFrame = elapsed * 3 / 1000;
        if (_hasFlowingWater && waterFrame != _waterFrame)
        {
            _waterFrame = waterFrame;
            _fieldMaterial.SetShaderParameter("water_frame", (float)waterFrame);
            changed = true;
        }

        ulong rainFrame = elapsed / 200;
        if (_wet > 0f && rainFrame != _rainFrame)
        {
            _rainFrame = rainFrame;
            _fieldMaterial.SetShaderParameter("rain_frame", (float)rainFrame);
            changed = true;
        }

        if (changed)
        {
            Relief?.RefreshTerrain();
        }
    }

    /// <summary>The field being drawn, so the scene knows when a new battle needs a new ground.</summary>
    public Battlefield? Field { get; private set; }

    internal void Present(GroundArt art, string terrain, Battlefield field, string? culture, BattleLighting lighting)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(field);
        Field = field;
        _fieldPixels = field.Size * BattleScene.PixelsPerTile;
        _fieldMaterial = art.FieldMaterial(field, terrain, Relief is not null);
        _hasFlowingWater = field.Cells.Contains((byte)Ground.Water) || field.Cells.Contains((byte)Ground.Ford);
        _waveSeconds = 0f;
        _waterFrame = ulong.MaxValue;
        _rainFrame = ulong.MaxValue;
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
            relief.Present(field, _fieldMaterial);
            relief.PresentHamlets(field, houses, courts, lighting);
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

    public override void _Draw()
    {
        if (Field is not null && Relief is null)
        {
            DrawRect(new Rect2(0, 0, _fieldPixels, _fieldPixels), Colors.White);
        }
    }
}
