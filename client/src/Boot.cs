using Godot;
using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;

namespace Hanul.Client;

/// <summary>
/// First scene. Proves that the client links the simulation core by running a short headless skirmish
/// and showing its state hash; the real boot flow (Steam auth, world select) replaces this in sprint 1.
/// </summary>
public partial class Boot : Node2D
{
    public override void _Ready()
    {
        var simulation = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(seed: 42, soldiersPerSide: 50));
        simulation.Run(SimClock.BattleTicks(5));

        string status = $"protocol {ProtocolVersion.Current} · 5초 전투 해시 {simulation.LastHash:x16}";
        GD.Print(status);
        GetNode<Label>("Status").Text = status;
    }
}
