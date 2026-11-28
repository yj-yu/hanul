using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Server.Headless;

/// <summary>
/// Runs a battle with no network and no renderer, both sides commanded by <see cref="BattleAi"/>.
/// Used by CI to prove that two runs with the same seed produce the same state hash, and by developers
/// to profile the simulation alone.
/// </summary>
public static class HeadlessBattle
{
    public static readonly ContentId LeftCulture = ContentId.Parse("core:culture/hanmoe");
    public static readonly ContentId RightCulture = ContentId.Parse("core:culture/cheonwon");

    public static HeadlessResult Run(ContentDatabase content, ulong seed, int ticks, int scale = 1) =>
        Run(content, seed, ticks, LeftCulture, RightCulture, scale);

    public static HeadlessResult Run(ContentDatabase content, ulong seed, int ticks, ContentId left, ContentId right, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(content);
        BattleSetup setup = BattleSetup.Skirmish(content, seed, left, right, scale);
        var simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var commanders = new[] { new BattleAi(0, playerId: 0, seed ^ 0xA1), new BattleAi(1, playerId: 1, seed ^ 0xB2) };

        for (int ran = 0; ran < ticks; ran++)
        {
            foreach (BattleAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(simulation.World))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }

        int rallies = 0;
        foreach (Squad squad in simulation.World.Squads)
        {
            rallies += squad.Rallies;
        }

        return new HeadlessResult(
            simulation.LastHash,
            simulation.World.Tick,
            simulation.World.Winner,
            simulation.World.EndTick,
            simulation.World.AliveCount(0),
            simulation.World.AliveCount(1),
            simulation.World.Soldiers.Length,
            rallies);
    }
}

public sealed record HeadlessResult(ulong Hash, int Ticks, int Winner, int EndTick, int AliveLeft, int AliveRight, int Soldiers, int Rallies);
