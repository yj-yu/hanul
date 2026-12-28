using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The field is suspended behind the town. Read its last accepted file,
    // including any empty posts, without moving the column or its trail.
    internal void StageGateEscort(TownSpatialView view, GateSurvey gate, float time)
    {
        if (_run is not { } run || _rallyOffer == null || _rallyReport != null || ColumnCartFeet == null) return;
        Color silk = FieldClock(run.World).ActorTint.Lerp(Colors.White, .24f);
        // The tripod marks the parked cart even while the square's guide
        // is carrying a smaller pennant on the way back to the gate.
        view.BeginGateEscort();
        view.ShowGateStandard(gate.ToTown(_rallyFlag), time, silk);

        Color coat = EscortLight(silk);
        for (int i = 0; i < _escortCount; i++)
        {
            ref var guard = ref _escort[i];
            Vector2 feet = gate.ToTown(guard.Feet);
            Vector2 heading = gate.ToTown(guard.Feet + guard.Heading) - feet;
            if (EscortArt(i, view.FieldDirection(heading)) is not { } art) continue;
            view.AddGateEscort(art.Sheet, art.Frame, feet, PersonSpriteOffset, coat, art.Left, PersonScale);
        }
        view.EndGateEscort();
    }
}

internal sealed partial class TownSpatialView
{
    internal void ShowGateStandard(Vector2 feet, float time, Color tint)
    {
        var flag = RallyTexture(false, time, UiFx.Still);
        AddGateEscort(flag, new Rect2(Vector2.Zero, flag.GetSize()), feet, PennantPivot, tint,
            false, RallyFlagScale, 1.1f);
    }

    internal void AddGateEscort(Texture2D sheet, Rect2 frame, Vector2 feet, Vector2 offset,
        Color tint, bool left, float scale, float shadow = 1f)
    {
        float size = scale * shadow;
        AddContact(feet, scale: size, surface: GateRoadHeight(feet + Vector2.Right * size));
        AddBillboard(sheet, frame, Spatial(feet, GateRoadHeight(feet) + .75f), offset, tint,
            left, markOcclusion: false, pixelSize: scale);
    }
}
