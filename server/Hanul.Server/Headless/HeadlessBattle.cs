using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Server.Headless;

/// <summary>
/// Runs a battle with no network and no renderer. Used by CI to prove that two runs with the same
/// seed produce the same state hash, and by developers to profile the simulation alone.
/// </summary>
public static class HeadlessBattle
{
    public static readonly ContentId LeftCulture = ContentId.Parse("core:culture/hanmoe");
    public static readonly ContentId RightCulture = ContentId.Parse("core:culture/cheonwon");

    public static HeadlessResult Run(ContentDatabase content, ulong seed, int ticks, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(content);
        BattleSetup setup = BattleSetup.Skirmish(content, seed, LeftCulture, RightCulture, scale);
        var simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));

        // Both commanders order a general advance at the first tick.
        int sequence = 0;
        foreach (Squad squad in simulation.World.Squads)
        {
            simulation.Submit(new SquadOrderCommand
            {
                Tick = 0,
                PlayerId = squad.Side,
                Sequence = sequence++,
                SquadId = squad.Id,
                Order = SquadOrderKind.Attack,
            });
        }

        int ran = 0;
        while (ran < ticks && !simulation.World.IsOver)
        {
            simulation.Step();
            ran++;
        }

        // Keep stepping to the requested tick so the hash always covers the same number of ticks.
        while (ran < ticks)
        {
            simulation.Step();
            ran++;
        }

        return new HeadlessResult(
            simulation.LastHash,
            simulation.World.Tick,
            simulation.World.Winner,
            simulation.World.AliveCount(0),
            simulation.World.AliveCount(1),
            simulation.World.Soldiers.Length);
    }
}

public sealed record HeadlessResult(ulong Hash, int Ticks, int Winner, int AliveLeft, int AliveRight, int Soldiers);
