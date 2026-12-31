using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    internal BattleWorld? PhoneField => _session is { Ready: true } ? World : null;
    internal int PhoneSide => Math.Max(0,LocalSide);
    internal General? PhoneLeader => PlayerCommander();
    internal bool PhoneOrders => _commandMode;
    internal bool PhoneResult => _resultShown;
    internal bool PhonePaused => _session is { Paused: true };
    internal bool PhoneMoving => MoveTargeting;
    internal string PhoneSpeed => BattleTopHud.SpeedMark(_session?.Speed ?? 1);
    internal int PhoneSelection => _selectedSquads.Count;
    internal void PauseBattle() => TogglePause();
    internal void FasterBattle() => CycleSpeed();
    internal void ChangeCamera(float step) => ZoomBy(step);

    internal void PhoneCommand()
    {
        if (MoveTargeting) CancelMoveTarget("");
        ToggleCommandMode();
        if (_commandMode && _selectedSquads.Count == 0) PhoneSelectAll();
    }

    internal void PhoneSelectAll()
    {
        _selectedSquads.Clear();
        foreach (Squad squad in World.Squads)
            if (squad.Side == LocalSide && squad.IsFighting) _selectedSquads.Add(squad.Id);
    }

    internal void PhoneMarch() => ToggleMoveTarget();
    internal void PhoneOrder(SquadOrderKind kind) => OrderSelected(kind, FixVec2.Zero);
    internal void PhoneFollow() => FollowSelected();
    internal void PhoneFire() => FireArrowsSelected();

    internal readonly record struct Regiment(string Name,int Number,int Max,bool Selected);
    internal void PhoneUnits(List<Regiment> output)
    {
        output.Clear();
        bool group = World.Squads.Count(s => s.Side == LocalSide) > BattleHud.GroupAbove;
        var indices = group ? new Dictionary<int,int>() : null;
        foreach (var squad in World.Squads)
        {
            if (squad.Side != LocalSide) continue;
            bool selected = _selectedSquads.Contains(squad.Id);
            if (indices != null && indices.TryGetValue(squad.UnitIndex,out int i))
            {
                var old = output[i];
                output[i] = new(old.Name,old.Number+squad.Alive,old.Max+squad.SoldierCount,old.Selected || selected);
                continue;
            }
            indices?.Add(squad.UnitIndex,output.Count);
            output.Add(new(Loc.Of(World.UnitTypeOf(squad).Names),squad.Alive,squad.SoldierCount,selected));
        }
    }

    internal void PhoneSelect(int i)
    {
        SelectOwnSquad(i);
        LocateSelectedSquad();
    }

    // Keep a short thumb tap even when both edges arrived between simulation ticks.
    internal void PhoneStrike(GeneralKey control)
    {
        if (_session is not { AcceptsInput:true, Paused:false } || _resultShown || _commandMode) return;
        _phoneStrike |= control switch
        {
            GeneralKey.Attack => GeneralButtons.Attack,
            GeneralKey.Dash => GeneralButtons.Dash,
            GeneralKey.Skill1 => GeneralButtons.Skill1,
            GeneralKey.Skill2 => GeneralButtons.Skill2,
            GeneralKey.Rally => GeneralButtons.Rally,
            GeneralKey.Duel => GeneralButtons.Duel,
            _ => GeneralButtons.None,
        };
    }

    private GeneralButtons _phoneStrike;
    private FixVec2 _phoneAim;
    private int _aimUntil;
    internal void CancelPhoneStrike() => _phoneStrike = GeneralButtons.None;

    // A tap on the field aims normally. Thumb attacks use a nearby visible opponent
    // instead of the last mouse pointer (possibly a menu position). This changes
    // only the local input vector and never the resolver or the simulation.
    private FixVec2 PhoneAim(General own, FixVec2 move, GeneralButtons buttons)
    {
        if ((buttons & GeneralButtons.Dash) != 0 && move != FixVec2.Zero) return move;
        if (World.Tick >= _aimUntil)
        {
            _aimUntil = World.Tick + Math.Max(1,SimClock.BattleTicksPerSecond/6);
            Fix64 best = Fix64.MaxValue;
            _phoneAim = FixVec2.Zero;
            void Consider(FixVec2 point)
            {
                var offset = point-own.Position;
                var distance = offset.LengthSquared;
                if (distance >= best || offset == FixVec2.Zero) return;
                best = distance;
                _phoneAim = offset;
            }
            foreach (var enemy in World.Generals)
                if (enemy.IsAlive && enemy.Side != own.Side) Consider(enemy.Position);
            foreach (var squad in World.Squads)
            {
                if (!squad.IsFighting || squad.Side == own.Side || Unseen(squad)) continue;
                Consider(squad.Anchor);
            }
            if (best < Fix64.FromInt(196))
            {
                best = Fix64.MaxValue;
                foreach (var enemy in World.Generals)
                    if (enemy.IsAlive && enemy.Side != own.Side) Consider(enemy.Position);
                foreach (ref readonly Soldier enemy in World.Soldiers)
                    if (enemy.State == SoldierState.Fighting && enemy.Side != own.Side
                        && !Unseen(World.Squads[enemy.SquadId])) Consider(enemy.Position);
            }
        }
        return _phoneAim != FixVec2.Zero ? _phoneAim : move != FixVec2.Zero ? move : FixVec2.FromAngle(own.Facing);
    }
}
