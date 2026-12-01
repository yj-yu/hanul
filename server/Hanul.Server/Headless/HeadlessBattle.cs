using System.Globalization;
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

    /// <param name="traceSeconds">When above zero, prints every squad and general to <paramref name="trace"/> that often (game seconds).</param>
    /// <param name="traceSoldiers">When set, the trace also lists every soldier of the units whose name contains this text.</param>
    /// <param name="terrain">Region terrain to draw the battlefield from; null fights on the flat benchmark field.</param>
    public static HeadlessResult Run(ContentDatabase content, ulong seed, int ticks, ContentId left, ContentId right, int scale = 1, int traceSeconds = 0, TextWriter? trace = null, string? traceSoldiers = null, Terrain? terrain = null, BattleWeather weather = BattleWeather.Clear, bool siege = false, int siegeDays = 0, SiegeKit? kit = null, bool wonders = false, bool stopAtConclusion = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        BattleSetup setup = siege
            ? BattleSetup.Siege(content, seed, left, right, scale, terrain, weather, kit ?? SiegeKit.ForDays(siegeDays))
            : BattleSetup.Skirmish(content, seed, left, right, scale, terrain, weather, wonders);
        var simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var commanders = new[] { new BattleAi(0, playerId: 0, seed ^ 0xA1), new BattleAi(1, playerId: 1, seed ^ 0xB2) };
        int traceEvery = traceSeconds > 0 ? traceSeconds * SimClock.BattleTicksPerSecond : 0;

        bool startedClosed = simulation.World.GateStands;
        int breachTick = -1;
        for (int ran = 0; ran < ticks && (!stopAtConclusion || !simulation.World.IsOver); ran++)
        {
            if (traceEvery > 0 && simulation.World.Tick % traceEvery == 0 && !simulation.World.IsOver)
            {
                Trace(simulation.World, trace ?? Console.Out, traceSoldiers);
            }

            foreach (BattleAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(simulation.World))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            if (startedClosed && breachTick < 0 && !simulation.World.GateStands)
            {
                breachTick = simulation.World.Tick;
            }
        }

        if (traceEvery > 0)
        {
            Trace(simulation.World, trace ?? Console.Out, traceSoldiers);
        }

        int rallies = 0;
        int fled = 0;
        int flank = 0;
        int rear = 0;
        int encircled = 0;
        int disordered = 0;
        foreach (Squad squad in simulation.World.Squads)
        {
            encircled += squad.TimesEncircled;
            disordered += squad.DisorderedHits;
            rallies += squad.Rallies;
            fled += squad.Fled;
            flank += squad.FlankHits;
            rear += squad.RearHits;
        }

        int duels = 0;
        foreach (General general in simulation.World.Generals)
        {
            duels += general.DuelsWon;
        }

        return new HeadlessResult(
            simulation.LastHash,
            simulation.World.Tick,
            simulation.World.Winner,
            simulation.World.EndTick,
            simulation.World.AliveCount(0),
            simulation.World.AliveCount(1),
            simulation.World.Soldiers.Length,
            rallies,
            fled,
            flank,
            rear,
            duels,
            encircled,
            disordered,
            simulation.World.Fires.Burnt.Count + simulation.World.Fires.Burning.Count,
            simulation.World.GateHp,
            simulation.World.Engines.Count,
            simulation.World.EnginesDestroyed)
        {
            GateStartingHp = simulation.World.GateStartingHp,
            GateBreachTick = breachTick,
            RamGateDamage = simulation.World.Engines.Sum(engine => engine.GateDamage),
        };
    }

    /// <summary>One line per squad and general: enough to see why a side collapses without a renderer.</summary>
    private static void Trace(BattleWorld world, TextWriter output, string? soldierFilter)
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"t={world.Tick / SimClock.BattleTicksPerSecond}s alive={world.AliveCount(0)}/{world.AliveCount(1)}{(world.IsSiege ? $" gate={world.GateHp}" : string.Empty)}"));
        foreach (Squad squad in world.Squads)
        {
            UnitType unit = world.UnitTypeOf(squad);
            int ammo = 0;
            int end = squad.FirstSoldier + squad.SoldierCount;
            for (int i = squad.FirstSoldier; i < end; i++)
            {
                if (world.Soldiers[i].IsAlive)
                {
                    ammo += world.Soldiers[i].Ammo;
                }
            }

            string ammoText = unit.Stats.IsRanged && squad.Alive > 0 ? string.Create(CultureInfo.InvariantCulture, $" ammo={ammo / squad.Alive}") : string.Empty;
            if (unit.Spell is not null)
            {
                ammoText += string.Create(CultureInfo.InvariantCulture, $" spells={squad.SpellCasts} cd={squad.SpellCooldown}");
            }

            if (squad.WardTicks > 0)
            {
                ammoText += " warded";
            }
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  S{squad.Side} {unit.Id.Name,-18} {squad.Alive,3}/{squad.SoldierCount,-3} m={squad.Morale.FloorToInt(),3} {squad.State,-9} {squad.Order,-7} r={squad.Rallies} fl={squad.FlankHits} re={squad.RearHits} @({squad.Anchor.X.FloorToInt()},{squad.Anchor.Y.FloorToInt()}){ammoText}"));
        }

        if (!string.IsNullOrEmpty(soldierFilter))
        {
            foreach (Squad squad in world.Squads)
            {
                UnitType unit = world.UnitTypeOf(squad);
                if (!unit.Id.Name.Contains(soldierFilter, StringComparison.Ordinal))
                {
                    continue;
                }

                int end = squad.FirstSoldier + squad.SoldierCount;
                for (int i = squad.FirstSoldier; i < end; i++)
                {
                    Soldier s = world.Soldiers[i];
                    output.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"    #{s.Id} S{s.Side} slot={s.SlotIndex} hp={s.Hp} {s.State} tgt={s.TargetId} cd={s.Cooldown} mv={s.MovingTicks} @({s.Position.X.ToDouble():F2},{s.Position.Y.ToDouble():F2})"));
                }
            }
        }

        foreach (SiegeEngine engine in world.Engines)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  E{engine.Id} {engine.Kind,-6} {engine.State,-9} hp={engine.Hp} @({engine.Position.X.FloorToInt()},{engine.Position.Y.FloorToInt()})"));
        }

        foreach (General general in world.Generals)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  G{general.Side} hp={general.Hp,3} st={general.Stamina.FloorToInt(),3} kills={general.Kills} shouts={general.RallyShouts} casts={general.SkillCasts} {general.State} @({general.Position.X.FloorToInt()},{general.Position.Y.FloorToInt()})"));
        }
    }
}

public sealed record HeadlessResult(ulong Hash, int Ticks, int Winner, int EndTick, int AliveLeft, int AliveRight, int Soldiers, int Rallies, int Fled = 0, int FlankHits = 0, int RearHits = 0, int Duels = 0, int Encircled = 0, int DisorderedHits = 0, int Burned = 0, int GateHp = 0, int Engines = 0, int EnginesLost = 0)
{
    public int GateStartingHp { get; init; }
    public int GateBreachTick { get; init; } = -1;
    public int RamGateDamage { get; init; }
}
