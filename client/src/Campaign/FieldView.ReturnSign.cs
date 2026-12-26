using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private RoadSign? ReturnSign { get; set; }
    private static readonly Color ReturnInk = new("#8de7ce");
    private StyleBoxFlat? _returnBoard;

    // This is the map's outgoing column, not a second army on the ground.
    // Never draw its whereabouts on the trail or read orders past this leg.
    private Army? KnownPursuit(Army own, int from)
    {
        if (_run is not { } run || run.Explorer?.Regions[_region] == RegionKnowledge.Unknown
            || run.Explorer?.Regions[from] == RegionKnowledge.Unknown || DepartingColumn(own) != null)
            return null;
        Army? leaving = null;
        foreach (Army other in run.World.Armies)
        {
            if (other is not { IsAlive: true, State: ArmyState.Marching, Node: < 0, AtSea: false }
                || other.EdgeFrom != _region || run.Explorer?.Regions[other.EdgeTo] == RegionKnowledge.Unknown
                || run.World.IsSea(other.EdgeTo) || !run.World.Hostile(own, other)) continue;
            if (leaving == null || other.Strength > leaving.Strength
                || other.Strength == leaving.Strength && other.Id < leaving.Id) leaving = other;
        }
        return leaving?.EdgeTo == from && BranchReachable(own, leaving) ? leaving : null;
    }

    private void SetReturnSign(RoadSign sign, Army? quarry)
    {
        sign.Title = "↩ " + sign.Title;
        float width = Mathf.Max(sign.Size.X, PixelFont.Title.GetStringSize(sign.Title,
            fontSize: UiTheme.JourneyPlaceSize).X + 16);
        if (quarry != null)
        {
            string name = quarry.General >= 0 ? _run!.PersonName(quarry.General) : _run!.ArmyLabel(quarry.Id);
            sign.Quarry = quarry;
            sign.Pursuit = Hotkeys.Caption("map.follow") + (Loc.IsEnglish ? $"  Pursue {name}" : $"  {name} 추격");
            width = Mathf.Max(width, PixelFont.Small.GetStringSize(sign.Pursuit, fontSize: SortieActionSize).X + 16);
        }
        sign.Size = new Vector2(Mathf.Ceil(width), quarry == null ? 35 : 56);
    }

    private void PaintReturnSign(RoadSign sign, bool lit)
    {
        _returnBoard ??= UiTheme.Flat(new Color("#0c282bf8"), ReturnInk, 4);
        float w = sign.Size.X;
        DrawStyleBox(lit ? _signGlow! : _returnBoard, new Rect2(Vector2.Zero, sign.Size));
        DrawString(PixelFont.Title, new Vector2(0, 15), sign.Title, HorizontalAlignment.Center, w,
            UiTheme.JourneyPlaceSize, ReturnInk);
        DrawString(PixelFont.Small, new Vector2(0, 29), sign.Fare, HorizontalAlignment.Center, w,
            SortieActionSize, UiPalette.Cream);
        if (sign.Pursuit == null) return;
        // A garrison report below the pursuit row belongs to the march.
        var strip = new Rect2(0, 35, w, 21f);
        sign.PursuitBounds = new Rect2(sign.Bounds.Position + strip.Position / Scale, strip.Size / Scale);
        bool pointed = sign.PursuitBounds.HasPoint(GetLocalMousePosition());
        DrawRect(strip.Grow(-2), new Color(pointed ? "#813b31" : "#4a2023"));
        DrawString(PixelFont.Small, new Vector2(0, 49), sign.Pursuit, HorizontalAlignment.Center,
            w, SortieActionSize, new Color("#ffcfaa"));
    }

    private bool FollowReturnTrail(Vector2 point)
    {
        if (ReturnSign is not { Quarry: { } target } sign || !sign.PursuitBounds.HasPoint(point)) return false;
        // A stale click must never fall through to the ordinary march action.
        if (_postedSortie is not { } posted || ReadySortie != posted.Army || InteractionOpen || !_surveyRoads
            || !AcceptsWorldInput || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)
            || ArmyRoad.ReturnFrom(_run!.World, posted.Army) != sign.Exit.Region
            || KnownPursuit(posted.Army, sign.Exit.Region) != target
            || !DirectSortie(sign.Exit, _run.World.MarchTable(posted.Army, _region))) return true;
        CommitPursuit(posted.Army, target);
        return true;
    }
}
