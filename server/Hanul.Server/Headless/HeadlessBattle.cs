using Hanul.Sim.Battle;
using Hanul.Sim.Core;

namespace Hanul.Server.Headless;

/// <summary>
/// Runs a battle with no network and no renderer. Used by CI to prove that two runs with the same
/// seed produce the same state hash, and by developers to profile the simulation alone.
/// </summary>
public static class HeadlessBattle
{
    public static ulong Run(ulong seed, int ticks)
    {
        var world = BattleWorld.CreateSkirmish(seed, soldiersPerSide: 200);
        var simulation = new Simulation<BattleWorld>(world);
        simulation.Run(ticks);
        return simulation.LastHash;
    }
}
