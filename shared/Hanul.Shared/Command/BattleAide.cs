using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Core;

namespace Hanul.Shared.Command;

/// <summary>
/// The player's lieutenant (부관): a commander thinking for the player's side, whose
/// orders are passed on only for the squads the player has handed over (and for the general, while the player
/// stands back to command). Squads the player keeps are never touched, so handing over two squads of riders to
/// work the flanks while you hold the line yourself is one key.
/// </summary>
public sealed class BattleAide
{
    private readonly BattleAi _ai;
    private readonly SortedSet<int> _squads = new();
    private readonly HashSet<int> _manual = new();
    private readonly HashSet<int> _manualEngines = new();

    public BattleAide(int side, ulong seed)
    {
        _ai = new BattleAi(side, playerId: 0, seed, keepReserve: false);
    }

    /// <summary>The squads the lieutenant leads now, in id order.</summary>
    public IReadOnlyCollection<int> Squads => _squads;

    /// <summary>True when the lieutenant also moves and fights with the general (while the player commands from above).</summary>
    public bool LeadsGeneral { get; set; }

    /// <summary>Automatically leads this side's squads, including reinforcements, until the player intervenes.</summary>
    public bool LeadsArmy { get; private set; }

    public bool HasSquadOrders => LeadsArmy || _squads.Count > 0;

    public BattleAdvice? LastAdvice { get; private set; }

    public void Appoint(Hanul.Sim.Campaign.People.AdvisorProfile? advisor)
    {
        _ai.Advisor = advisor;
        LastAdvice = null;
    }

    public bool Leads(int squadId) => LeadsArmy ? !_manual.Contains(squadId) : _squads.Contains(squadId);

    public void SetArmyControl(bool enabled)
    {
        LeadsArmy = enabled;
        _squads.Clear();
        _manual.Clear();
        _manualEngines.Clear();
    }

    public void TakeBackEngine(int engineId)
    {
        if (LeadsArmy)
            _manualEngines.Add(engineId);
    }

    public void Give(int squadId)
    {
        if (LeadsArmy)
        {
            _manual.Remove(squadId);
        }
        else
        {
            _squads.Add(squadId);
        }
    }

    public void TakeBack(int squadId)
    {
        if (LeadsArmy)
        {
            _manual.Add(squadId);
        }
        else
        {
            _squads.Remove(squadId);
        }
    }

    /// <summary>
    /// Hands the squads over, or takes them all back when every one of them is already the lieutenant's.
    /// Returns true when they are now the lieutenant's.
    /// </summary>
    public bool Toggle(IEnumerable<int> squadIds)
    {
        ArgumentNullException.ThrowIfNull(squadIds);
        List<int> ids = squadIds.OrderBy(id => id).ToList();
        bool all = ids.Count > 0 && ids.All(Leads);
        foreach (int id in ids)
        {
            if (all)
            {
                TakeBack(id);
            }
            else
            {
                Give(id);
            }
        }

        return !all && ids.Count > 0;
    }

    /// <summary>
    /// Thinks once for this tick (call it exactly once per tick, before the tick runs) and returns the general's
    /// input when the lieutenant leads the general, and the orders for the handed-over squads. Commands are unstamped
    /// in spirit: the session stamps them as the player's.
    /// </summary>
    public (GeneralInputCommand? General, List<SimCommand> Orders) Think(BattleWorld world, int generalId)
    {
        ArgumentNullException.ThrowIfNull(world);
        GeneralInputCommand? general = null;
        var orders = new List<SimCommand>();
        foreach (SimCommand command in _ai.Think(world, leadEngines: LeadsArmy, manualEngines: _manualEngines))
        {
            switch (command)
            {
                case GeneralInputCommand input when LeadsGeneral && input.GeneralId == generalId:
                    general = input;
                    break;
                case SquadOrderCommand order when Leads(order.SquadId):
                    if (_ai.TryGetAdvice(order.Sequence, out BattleAdvice advice)
                        && (LastAdvice is not { } earlier || earlier.Tick != advice.Tick || advice.Kind > earlier.Kind))
                        LastAdvice = advice;
                    orders.Add(order);
                    break;
                case SquadFormationCommand formation when Leads(formation.SquadId):
                    orders.Add(formation);
                    break;
                case SquadFireCommand fire when Leads(fire.SquadId):
                    orders.Add(fire);
                    break;
                case SquadFaceCommand face when Leads(face.SquadId):
                    orders.Add(face);
                    break;
                case SiegeEngineOrderCommand engine:
                    orders.Add(engine);
                    break;
                default:
                    break;
            }
        }

        return (general, orders);
    }
}
