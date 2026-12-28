using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleScene
{
    private float _defaultBattlePitch = BattleRelief.DefaultPitch;
    private float _defaultBattleYaw;

    internal static (float Yaw, float Pitch) FieldAngles(Terrain terrain) => terrain switch
    {
        Terrain.Coast => (-16f, 32f),
        Terrain.River => (-12f, 34f),
        Terrain.Mountain or Terrain.Hills => (13f, 33f),
        Terrain.Forest or Terrain.Jungle => (10f, 40f),
        _ => (8f, 37f),
    };

    private void SetFieldCamera(BattleRelief relief, BattleWorld world)
    {
        (_defaultBattleYaw, _defaultBattlePitch) = world.IsSiege || world.Field.IsFlat || world.Field.Size >= BattleSetup.GrandFieldSize
            ? (0f, BattleRelief.DefaultPitch)
            : FieldAngles(world.Field.Terrain);

        // A small travelling column needs depth across the ranks. Keep
        // mass battles, fortifications and convoy missions in tactical view.
        if (CampaignHandoff.Battle != null && !world.IsSiege && !world.Field.IsFlat
            && !world.GuardCart && world.Soldiers.Length <= 1500 && world.FieldSize < BattleSetup.GrandFieldSize)
            _defaultBattlePitch -= 12f;

        _battleHorizon?.SetLandscape(world.Field.Terrain);
        _viewYaw = _viewYawTarget = _defaultBattleYaw;
        _viewPitch = _viewPitchTarget = _defaultBattlePitch;
        ApplyBattleView(relief);
    }

    private void ResetBattleView() =>
        AdjustView(WrapBattleYaw(_defaultBattleYaw - _viewYawTarget), _defaultBattlePitch - _viewPitchTarget);

    private void ApplyBattleView(BattleRelief relief)
    {
        _viewYawRadians = Mathf.DegToRad(_viewYaw);
        _camera!.Rotation = _viewYawRadians;
        _feet!.Rotation = _viewYawRadians;
        relief.SetView(_viewPitch, _viewYaw);
        _battleHorizon?.Present(_viewPitch, _viewYawRadians, relief.OpticalPitch, relief.LensHalfFovTangent, Daylight.FieldTint(_hour));
        UpdateAngleButton();
    }
}
