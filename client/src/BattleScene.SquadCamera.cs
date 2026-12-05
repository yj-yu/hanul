using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private int[] _locatedCandidates = [];
    private int _locatedSquad = -1;
    private ulong _locatedSquadUntil;

    private static bool CanLocateSquad(Squad squad) =>
        squad.Alive > 0 && (squad.IsFighting || squad.State == SquadState.Routing);

    private void LocateRosterSquad(int index)
    {
        if (_session is { Ready: true } && World.Squads.Where(squad => squad.Side == LocalSide).ElementAtOrDefault(index) is { } squad)
        {
            LocateSelectedSquad([squad.Id]);
        }
    }

    private void LocateSelectedSquad(IReadOnlyCollection<int>? only = null)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || MoveTargeting)
        {
            return;
        }

        int[] candidates = SelectedFriendlySquads().Where(squad => CanLocateSquad(squad)
            && (only is null || only.Contains(squad.Id))).Select(squad => squad.Id).ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        int after = candidates.SequenceEqual(_locatedCandidates) ? Array.IndexOf(candidates, _locatedSquad) : -1;
        int id = candidates[(after + 1) % candidates.Length];
        _locatedCandidates = candidates;
        _locatedSquad = id;
        _locatedSquadUntil = Time.GetTicksMsec() + 2500;
        _swallowLeft = true;
        InspectBattlePoint(SquadInspectionPoint(World.Squads[id]));
    }

    private Vector2 SquadInspectionPoint(Squad squad) =>
        ToPixels(BattleHud.IsRoutingOnField(squad) ? World.RallyShoutAnchor(squad) : squad.Anchor);

    private void ClearSquadInspection()
    {
        _inspectionLookLeft = 0;
        _locatedSquadUntil = 0;
    }

    private void DrawLocatedSquad(Rect2 view)
    {
        if (_resultShown || Time.GetTicksMsec() >= _locatedSquadUntil || _locatedSquad == _routedFocus
            || !_selectedSquads.Contains(_locatedSquad) || (uint)_locatedSquad >= (uint)World.Squads.Count)
        {
            return;
        }

        Squad squad = World.Squads[_locatedSquad];
        if (!CanLocateSquad(squad))
        {
            return;
        }

        Vector2 at = PresentedBattleFoot(SquadInspectionPoint(squad));
        if (view.HasPoint(at))
        {
            float unit = 1f / _zoom;
            DrawCircle(at, 8f * unit, UiPalette.Ink, filled: false, width: 3f * unit);
            DrawCircle(at, 8f * unit, UiPalette.GoldHi, filled: false, width: 1.2f * unit);
            DrawMarchTag(at, Loc.F("{0}번 부대 {1}", ReliefSquadNumber(squad.Id), Loc.Of(World.UnitTypeOf(squad).Names)),
                UiPalette.GoldHi, unit, -26f);
        }
    }
}
