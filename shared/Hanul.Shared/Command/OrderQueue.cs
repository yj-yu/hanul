using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

/// <summary>What one queued step asks of a squad.</summary>
public enum QueuedStepKind : byte
{
    /// <summary>March to <see cref="QueuedStep.Target"/>; the step ends on arrival.</summary>
    Move = 0,

    /// <summary>Turn to <see cref="QueuedStep.Facing"/>; ends at once.</summary>
    Face = 1,

    /// <summary>Attack <see cref="QueuedStep.TargetSquadId"/> (or the nearest enemy); the last step of a queue.</summary>
    Attack = 2,

    /// <summary>Stop at the current anchor while the other squads assemble.</summary>
    Hold = 3,
}

/// <summary>One step of a squad's queued orders.</summary>
public readonly record struct QueuedStep(QueuedStepKind Kind, FixVec2 Target, Fix64 Facing, int TargetSquadId = -1)
{
    public static QueuedStep MoveTo(FixVec2 target) => new(QueuedStepKind.Move, target, Fix64.Zero);

    public static QueuedStep FaceTo(Fix64 facing) => new(QueuedStepKind.Face, FixVec2.Zero, facing);

    public static QueuedStep AttackSquad(int squadId) => new(QueuedStepKind.Attack, FixVec2.Zero, Fix64.Zero, squadId);

    public static QueuedStep StandFast() => new(QueuedStepKind.Hold, FixVec2.Zero, Fix64.Zero);
}

/// <summary>
/// The player's orders that wait their turn: march here, then there, then turn to face the enemy, then charge.
/// It lives beside the battle (on the client) and turns the steps into ordinary squad commands one at a time as
/// each squad finishes the last, so lockstep peers and replays see only the commands, never the queue.
/// </summary>
public sealed class OrderQueue
{
    private readonly SortedDictionary<int, Queue<QueuedStep>> _steps = new();
    private readonly Dictionary<int, (QueuedStep Step, int Tick)> _running = new();
    private readonly List<AttackAssembly> _assemblies = new();
    public const int WithdrawalExtensionSeconds = 6;

    private CoveredWithdrawal? _withdrawal;

    private sealed class AttackAssembly(SortedDictionary<int, int> targets, int deadline)
    {
        public SortedDictionary<int, int> Targets { get; } = targets;
        public int Deadline { get; set; } = deadline;
        public bool ReleaseReady { get; set; }
    }

    private sealed class CoveredWithdrawal(HashSet<int> guards, Dictionary<int, FixVec2> withdrawing, int deadline)
    {
        public HashSet<int> Guards { get; } = guards;
        public Dictionary<int, FixVec2> Withdrawing { get; } = withdrawing;
        public int Deadline { get; set; } = deadline;
        public bool Extended { get; set; }
    }

    /// <summary>True when the squad has steps still waiting or running.</summary>
    public bool Has(int squadId) => HasStagingSteps(squadId) || _assemblies.Any(plan => plan.Targets.ContainsKey(squadId));

    private bool HasStagingSteps(int squadId) => _steps.ContainsKey(squadId) || _running.ContainsKey(squadId);

    /// <summary>The guards hold their original posts until the first group reaches its new line or the signal is given.</summary>
    public void CoverWithdrawal(IReadOnlyList<PlannedMove> guards, IReadOnlyList<PlannedMove> withdrawing, int deadline)
    {
        foreach (PlannedMove move in guards)
        {
            Set(move.Id, new[] { QueuedStep.StandFast(), QueuedStep.FaceTo(move.Facing),
                QueuedStep.MoveTo(move.Target), QueuedStep.FaceTo(move.Facing) });
        }
        foreach (PlannedMove move in withdrawing)
        {
            Set(move.Id, new[] { QueuedStep.MoveTo(move.Target), QueuedStep.FaceTo(move.Facing) });
        }
        _withdrawal = new CoveredWithdrawal(guards.Select(move => move.Id).ToHashSet(),
            withdrawing.ToDictionary(move => move.Id, move => move.Target), deadline);
    }

    public bool IsWithdrawalGuard(int squadId) => _withdrawal?.Guards.Contains(squadId) == true;

    public (int Moving, int Guards) WithdrawalProgress
    {
        get
        {
            return _withdrawal is { } plan ? (plan.Withdrawing.Count, plan.Guards.Count) : (0, 0);
        }
    }

    public int WaveringWithdrawalGuards(BattleWorld world) =>
        _withdrawal?.Guards.Count(id => world.Squads[id].State == SquadState.Wavering) ?? 0;

    public int WithdrawalTicksLeft(BattleWorld world) =>
        _withdrawal is { } plan ? Math.Max(0, plan.Deadline - world.Tick) : 0;

    public bool CanExtendWithdrawal(BattleWorld world) =>
        !world.IsOver && _withdrawal is { Extended: false } plan
        && WithdrawalTicksLeft(world) is > 0 and <= SimClock.BattleTicksPerSecond * WithdrawalExtensionSeconds
        && plan.Guards.Count > 0
        && plan.Guards.All(id => Fighting(world, id) && world.Squads[id].State == SquadState.Steady)
        && plan.Withdrawing.Any(move => Fighting(world, move.Key) && world.Squads[move.Key].Anchor != move.Value);

    public readonly record struct WithdrawalReview(int LastArrivalTicks, int Late, int Blocked, IReadOnlyList<PlannedMove> Shorter);

    /// <summary>Checks the current first wave against the remaining cover and suggests nearer posts for stragglers.</summary>
    public WithdrawalReview ReviewWithdrawal(BattleWorld world, FixVec2? enemy)
    {
        int ticksLeft = WithdrawalTicksLeft(world);
        if (world.IsOver || ticksLeft == 0 || _withdrawal is not { Guards.Count: > 0 } plan)
            return new(0, 0, 0, []);

        int side = world.Squads[plan.Guards.First()].Side;
        var occupied = plan.Withdrawing.Values.Select(post => (post.X.FloorToInt(), post.Y.FloorToInt())).ToHashSet();
        foreach (Squad friend in world.Squads)
            if (friend.Side == side && friend.IsFighting && !plan.Withdrawing.ContainsKey(friend.Id))
                occupied.Add((friend.Anchor.X.FloorToInt(), friend.Anchor.Y.FloorToInt()));

        Squad[] guards = enemy.HasValue ? plan.Guards.Where(id => Fighting(world, id) && world.Squads[id].State == SquadState.Steady)
            .OrderBy(id => id).Select(id => world.Squads[id]).ToArray() : [];
        int last = 0, late = 0, blocked = 0;
        var route = new List<FixVec2>();
        var shorter = new List<PlannedMove>();
        foreach ((int id, FixVec2 post) in plan.Withdrawing.OrderBy(move => move.Key))
        {
            if (!Fighting(world, id) || world.Squads[id].Anchor == post)
                continue;

            Squad squad = world.Squads[id];
            int? arrival = HasStagingSteps(id) ? BattlePlanner.PendingWithdrawalArrival(world, squad, post, route) : null;
            if (arrival is int time)
            {
                last = Math.Max(last, time);
                if (time <= ticksLeft)
                    continue;
                late++;
            }
            else
            {
                blocked++;
            }

            if (enemy is { } threat && guards.MinBy(guard => FixVec2.DistanceSquared(squad.Anchor, guard.Anchor)) is { } screen
                && BattlePlanner.CloserWithdrawalPost(world, squad, post, screen.Anchor, threat, ticksLeft, occupied, route) is { } move)
            {
                shorter.Add(move);
                occupied.Add((move.Target.X.FloorToInt(), move.Target.Y.FloorToInt()));
            }
        }
        return new(last, late, blocked, shorter);
    }

    /// <summary>Replots only the shown first-wave moves, leaving the guards and the signal time intact.</summary>
    public bool ShortenWithdrawal(BattleWorld world, FixVec2 enemy, IReadOnlyList<int> shownSquads)
    {
        if (_withdrawal is not { } plan || shownSquads.Count == 0)
            return false;

        var current = ReviewWithdrawal(world, enemy).Shorter;
        if (!current.Select(move => move.Id).SequenceEqual(shownSquads))
            return false;

        foreach (PlannedMove move in current)
        {
            Set(move.Id, new[] { QueuedStep.MoveTo(move.Target), QueuedStep.FaceTo(move.Facing) });
            plan.Withdrawing[move.Id] = move.Target;
        }
        return true;
    }

    /// <summary>Lets a steady rearguard hold once more without delaying its recall when the first wave arrives.</summary>
    public bool ExtendWithdrawal(BattleWorld world)
    {
        if (_withdrawal is not { } plan || !CanExtendWithdrawal(world))
            return false;

        plan.Deadline += SimClock.BattleTicks(WithdrawalExtensionSeconds);
        plan.Extended = true;
        return true;
    }

    /// <summary>Frees selected guards to follow their queued withdrawal while the rest keep covering.</summary>
    public int CallInSelectedGuards(BattleWorld world, IEnumerable<int> ids)
    {
        if (_withdrawal is not { } plan)
            return 0;

        int released = 0;
        foreach (int id in ids)
        {
            if (Fighting(world, id) && plan.Guards.Remove(id))
                released++;
        }
        return released;
    }

    public void CallInGuards()
    {
        if (_withdrawal is { } plan)
        {
            plan.Deadline = 0;
        }
    }

    /// <summary>Records an attack to issue in one tick after each of these squads finishes its existing queue.</summary>
    public void CoordinateAttacks(IReadOnlyDictionary<int, int> targets, int deadline)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var members = new SortedDictionary<int, int>();
        foreach ((int squad, int target) in targets)
        {
            RemoveAssemblyMember(squad);
            members[squad] = target;
        }
        if (members.Count > 0)
        {
            _assemblies.Add(new AttackAssembly(members, deadline));
        }
    }

    public (int Ready, int Total) AssemblyProgress(BattleWorld world)
    {
        int ready = 0;
        int total = 0;
        foreach (AttackAssembly plan in _assemblies)
        {
            foreach (int id in plan.Targets.Keys)
            {
                if (Fighting(world, id))
                {
                    total++;
                    if (!HasStagingSteps(id))
                    {
                        ready++;
                    }
                }
            }
        }
        return (ready, total);
    }

    /// <summary>Counts squads ready to attack while their assembly is still staging.</summary>
    public int EarlyAttackCount(BattleWorld world) => _assemblies.Sum(plan => EarlyAttackCount(world, plan));

    /// <summary>Signals ready squads without disturbing the remaining staging orders.</summary>
    public int SignalReadyAttacks(BattleWorld world)
    {
        int signaling = 0;
        foreach (AttackAssembly plan in _assemblies)
        {
            int ready = EarlyAttackCount(world, plan);
            if (ready > 0)
            {
                plan.ReleaseReady = true;
                signaling += ready;
            }
        }
        return signaling;
    }

    private int EarlyAttackCount(BattleWorld world, AttackAssembly plan)
    {
        if (plan.ReleaseReady || world.Tick >= plan.Deadline)
            return 0;

        int ready = 0;
        bool waiting = false;
        foreach (int id in plan.Targets.Keys)
        {
            if (!Fighting(world, id))
                continue;
            if (HasStagingSteps(id))
                waiting = true;
            else
                ready++;
        }
        return waiting ? ready : 0;
    }

    /// <summary>Advances the signal to the next command tick, even if a staging move is unfinished.</summary>
    public void SignalAttacks()
    {
        foreach (AttackAssembly plan in _assemblies)
        {
            plan.Deadline = 0;
        }
    }

    /// <summary>The steps still waiting for a squad, after the one it is carrying out.</summary>
    public IEnumerable<QueuedStep> Waiting(int squadId) =>
        _steps.TryGetValue(squadId, out Queue<QueuedStep>? steps) ? steps : Enumerable.Empty<QueuedStep>();

    /// <summary>An ordinary attack ends the plan, so further stages cannot follow it.</summary>
    public bool HasTerminalAttack(int squadId) => Waiting(squadId).Any(step => step.Kind == QueuedStepKind.Attack);

    /// <summary>Orders still awaiting execution, grouping the turn at a waypoint with its move.</summary>
    public IEnumerable<QueuedStep> PendingOrders(int squadId)
    {
        QueuedStepKind? previous = Running(squadId)?.Kind;
        foreach (QueuedStep step in Waiting(squadId))
        {
            if (step.Kind != QueuedStepKind.Face || previous != QueuedStepKind.Move)
                yield return step;
            if (step.Kind == QueuedStepKind.Attack)
                yield break;
            previous = step.Kind;
        }

        if (CoordinatedAttack(squadId) is { } attack)
            yield return attack;
    }

    /// <summary>A synchronized attack still awaiting the signal or its staging moves.</summary>
    public QueuedStep? CoordinatedAttack(int squadId)
    {
        foreach (AttackAssembly plan in _assemblies)
        {
            if (plan.Targets.TryGetValue(squadId, out int target))
                return QueuedStep.AttackSquad(target);
        }
        return null;
    }

    /// <summary>Discards later orders while retaining a dispatched move and its final facing.</summary>
    public bool CancelPendingOrders(int squadId)
    {
        if (!PendingOrders(squadId).Any())
            return false;

        if (Running(squadId) is { Kind: QueuedStepKind.Move }
            && _steps.TryGetValue(squadId, out Queue<QueuedStep>? steps)
            && steps.TryPeek(out QueuedStep facing) && facing.Kind == QueuedStepKind.Face)
        {
            steps.Clear();
            steps.Enqueue(facing);
        }
        else
        {
            _steps.Remove(squadId);
        }
        RemovePlanMember(squadId);
        return true;
    }

    /// <summary>The step a squad is carrying out, if it came from the queue.</summary>
    public QueuedStep? Running(int squadId) => _running.TryGetValue(squadId, out var running) ? running.Step : null;

    /// <summary>Forgets a squad's queue, as a fresh order does.</summary>
    public void Clear(int squadId)
    {
        _steps.Remove(squadId);
        _running.Remove(squadId);
        RemovePlanMember(squadId);
    }

    private void RemovePlanMember(int squadId)
    {
        RemoveAssemblyMember(squadId);
        _withdrawal?.Guards.Remove(squadId);
        _withdrawal?.Withdrawing.Remove(squadId);
    }

    private void RemoveAssemblyMember(int squadId)
    {
        foreach (AttackAssembly plan in _assemblies)
        {
            plan.Targets.Remove(squadId);
        }
        _assemblies.RemoveAll(plan => plan.Targets.Count == 0);
    }

    private static bool Fighting(BattleWorld world, int id) =>
        id >= 0 && id < world.Squads.Count && world.Squads[id].IsFighting;

    /// <summary>Replaces a squad's orders with these steps.</summary>
    public void Set(int squadId, IEnumerable<QueuedStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        Clear(squadId);
        Append(squadId, steps);
    }

    /// <summary>Adds steps after whatever the squad has queued.</summary>
    public void Append(int squadId, IEnumerable<QueuedStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (!_steps.TryGetValue(squadId, out Queue<QueuedStep>? queue))
        {
            queue = new Queue<QueuedStep>();
            _steps[squadId] = queue;
        }

        foreach (QueuedStep step in steps)
        {
            queue.Enqueue(step);
        }

        if (queue.Count == 0)
        {
            _steps.Remove(squadId);
        }
    }

    /// <summary>
    /// The commands to send this tick: the next step of every squad that finished its last one. Squads that broke or
    /// died lose their queue. Tick, player and sequence are left for the session to stamp.
    /// </summary>
    public List<SimCommand> Pump(BattleWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (_withdrawal is { } withdrawal)
        {
            foreach ((int id, FixVec2 target) in withdrawal.Withdrawing)
            {
                if (!Fighting(world, id) || world.Squads[id].Anchor == target)
                {
                    withdrawal.Withdrawing.Remove(id);
                }
            }
            withdrawal.Guards.RemoveWhere(id => !Fighting(world, id));
            if (withdrawal.Withdrawing.Count == 0 || withdrawal.Guards.Count == 0 || world.Tick >= withdrawal.Deadline)
            {
                _withdrawal = null;
            }
        }

        var commands = new List<SimCommand>();
        foreach (int squadId in _steps.Keys.Concat(_running.Keys).Distinct().OrderBy(id => id).ToList())
        {
            if (!Fighting(world, squadId))
            {
                Clear(squadId);
                continue;
            }

            Squad squad = world.Squads[squadId];
            if (_running.TryGetValue(squadId, out var running))
            {
                // A command sent this tick is applied at the next: give the squad a tick to take it up before judging.
                bool taken = world.Tick > running.Tick + 1;
                bool done = running.Step.Kind switch
                {
                    QueuedStepKind.Move => taken && squad.Order != SquadOrderKind.MoveTo,
                    _ => true,
                };
                if (!done)
                {
                    continue;
                }

                _running.Remove(squadId);
            }

            while (_steps.TryGetValue(squadId, out Queue<QueuedStep>? queue) && queue.Count > 0)
            {
                if (queue.Peek().Kind == QueuedStepKind.Move && IsWithdrawalGuard(squadId))
                {
                    break;
                }
                QueuedStep step = queue.Dequeue();
                if (queue.Count == 0)
                {
                    _steps.Remove(squadId);
                }

                commands.Add(ToCommand(squadId, step));
                if (step.Kind is QueuedStepKind.Face or QueuedStepKind.Hold)
                {
                    // Taking position or turning takes no time: carry on in the same tick.
                    continue;
                }

                if (step.Kind == QueuedStepKind.Move)
                {
                    _running[squadId] = (step, world.Tick);
                }
                else
                {
                    // An ordinary attack overrides everything waiting behind it, including an assembly.
                    Clear(squadId);
                }

                break;
            }
        }

        for (int index = 0; index < _assemblies.Count;)
        {
            AttackAssembly plan = _assemblies[index];
            if (world.Tick < plan.Deadline && plan.Targets.Keys.Any(id => Fighting(world, id) && HasStagingSteps(id)))
            {
                if (plan.ReleaseReady)
                {
                    foreach ((int id, int target) in plan.Targets.ToArray())
                    {
                        if (Fighting(world, id) && !HasStagingSteps(id))
                        {
                            commands.Add(ToCommand(id, QueuedStep.AttackSquad(target)));
                            plan.Targets.Remove(id);
                        }
                    }
                    plan.ReleaseReady = false;
                }
                index++;
                continue;
            }

            foreach ((int id, int target) in plan.Targets)
            {
                _steps.Remove(id);
                _running.Remove(id);
                if (Fighting(world, id))
                {
                    commands.Add(ToCommand(id, QueuedStep.AttackSquad(target)));
                }
            }
            _assemblies.RemoveAt(index);
        }
        return commands;
    }

    /// <summary>The command one step stands for, unstamped.</summary>
    public static SimCommand ToCommand(int squadId, QueuedStep step) => step.Kind switch
    {
        QueuedStepKind.Move => new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.MoveTo, TargetPosition = step.Target },
        QueuedStepKind.Hold => new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.Hold },
        QueuedStepKind.Face => new SquadFaceCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Facing = step.Facing },
        _ => new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.Attack, TargetSquadId = step.TargetSquadId },
    };
}
