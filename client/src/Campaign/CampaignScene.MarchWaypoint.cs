using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private (int Army, int From, int Stop)? _marchWaypoint;
    private int _pickingWaypointArmy = -1;

    private Army? WaypointArmy() =>
        _townView is not { Active: true } && _fieldView is not { Active: true, Visible: true }
        && _run is { AwaitingBattle: null } run
        && World.ArmyById(_selectedArmy) is { Node: >= 0, IsAlive: true, State: not ArmyState.InBattle } army
        && run.Commands(army) ? army : null;

    private int WaypointFor(Army army) =>
        _marchWaypoint is { } mark && mark.Army == army.Id && mark.From == army.Node ? mark.Stop : -1;

    private void BeginMarchWaypoint()
    {
        if (WaypointArmy() is not { } army)
        {
            _run!.Note(Loc.T("고을에 있는 지휘 부대를 먼저 고른다."));
            return;
        }
        if (CancelMarchWaypoint())
        {
            return;
        }

        _pickingWaypointArmy = army.Id;
        _run!.Note(Loc.T("지도에서 경유할 고을을 고른다."));
    }

    private bool CancelMarchWaypoint()
    {
        bool staged = _pickingWaypointArmy >= 0 || _marchWaypoint is not null;
        _pickingWaypointArmy = -1;
        _marchWaypoint = null;
        return staged;
    }

    private bool ChooseMarchWaypoint(int region, bool shortcut = false)
    {
        if (!shortcut && (_pickingWaypointArmy < 0 || _pickingWaypointArmy != _selectedArmy))
        {
            return false;
        }
        if (WaypointArmy() is not { } army || region < 0 || region == army.Node || !MapKnowsRegion(region)
            || World.FindPath(army, army.Node, region) is not { Count: > 0 })
        {
            _run!.Note(Loc.T("지금 부대가 닿을 수 있는 다른 고을을 고른다."));
            return true;
        }
        if (WaypointFor(army) == region)
        {
            CancelMarchWaypoint();
            return true;
        }

        _marchWaypoint = (army.Id, army.Node, region);
        _pickingWaypointArmy = -1;
        _run!.Note(Loc.F("{0} 경유 · 행군할 목적지를 고른다.", _run.RegionName(region)));
        GameAudio.Play("select_001", -12f, 150);
        return true;
    }

    private bool OrderMarchThroughWaypoint(int target)
    {
        if (WaypointArmy() is not { } army || WaypointFor(army) < 0)
        {
            return false;
        }

        int via = WaypointFor(army);
        if (target < 0 || target == army.Node || !MapKnowsRegion(target) ||
            World.MarchThrough(army, army.Node, via, target) is not { Path.Count: > 0 })
        {
            _run!.Note(Loc.T("경유지에서 닿을 수 있는 목적지를 고른다."));
            return true;
        }

        _run!.March(army.Id, World.RegionData(target).Id, World.RegionData(via).Id);
        CancelMarchWaypoint();
        GameAudio.PlayOneOf("footstep0", 4, -6f, 120, 0.1f, first: 0);
        return true;
    }

    private void DrawMarchWaypoint(CanvasItem canvas)
    {
        if (_marchWaypoint is not { } mark || WaypointArmy() is not { } army || WaypointFor(army) < 0)
        {
            return;
        }

        Vector2 at = Screen(_regionPixels[mark.Stop]) - new Vector2(0f, 7f);
        if (MapFrame.HasPoint(at))
        {
            canvas.DrawArc(at, 5f, 0f, Mathf.Tau, 4, UiPalette.Ink, 3f);
            canvas.DrawArc(at, 5f, 0f, Mathf.Tau, 4, UiPalette.GoldHi, 1.5f);
        }
    }
}
