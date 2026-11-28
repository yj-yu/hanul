using System.Globalization;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Server.Headless;

/// <summary>
/// Runs the border war on the campaign map with no network and no renderer: the campaign AI commands every faction and
/// each encounter is fought headless by the battle AI. Prints a chronicle of what happened and the final state hash,
/// so CI can prove two runs agree and designers can read how a war unfolds.
/// </summary>
public static class HeadlessCampaign
{
    /// <summary>Player id the host uses for battle results and other system commands.</summary>
    public const int HostPlayerId = -1;

    public const int BattleTickLimit = 12000;

    /// <summary>The border war between two cultures.</summary>
    public static HeadlessCampaignResult Run(ContentDatabase content, ulong seed, int days, ContentId left, ContentId right, TextWriter? chronicle = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Run(CampaignSetup.BorderWar(content, seed, left, right), days, chronicle);
    }

    /// <summary>Any campaign setup, every faction commanded by the campaign AI.</summary>
    public static HeadlessCampaignResult Run(CampaignSetup setup, int days, TextWriter? chronicle = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (days <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(days), "Run at least one day.");
        }

        TextWriter log = chronicle ?? Console.Out;
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        var commanders = new CampaignAi[world.Factions.Count];
        for (int f = 0; f < commanders.Length; f++)
        {
            commanders[f] = new CampaignAi(f, playerId: f);
        }

        int sequence = 0;
        int battles = 0;
        int captures = 0;
        int ticks = days * CampaignWorld.TicksPerDay;
        for (int ran = 0; ran < ticks; ran++)
        {
            IReadOnlyList<PendingBattle> pending = world.PendingBattles;
            for (int i = 0; i < pending.Count; i++)
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending[i], BattleTickLimit, HostPlayerId, sequence++));
                battles++;
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                if (e.Kind == CampaignEventKind.RegionCaptured)
                {
                    captures++;
                }

                log.WriteLine(Describe(world, e));
            }

            world.ClearEvents();
        }

        var owned = new int[world.Factions.Count];
        for (int r = 0; r < world.RegionCount; r++)
        {
            int owner = world.Regions[r].Owner;
            if (owner >= 0)
            {
                owned[owner]++;
            }

            string holder = owner >= 0 ? world.Factions[owner].Names.En : "nobody";
            log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  {world.RegionData(r).Id.Name}: {holder} (food {world.Regions[r].Food})"));
        }

        foreach (Army army in world.Armies)
        {
            string where = army.Node >= 0 ? world.RegionData(army.Node).Id.Name : $"{world.RegionData(army.EdgeFrom).Id.Name}->{world.RegionData(army.EdgeTo).Id.Name}";
            log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  {ArmyName(world, army.Id)}: {army.State} at {where}, food {army.Food.FloorToInt()}d, morale {army.Morale.FloorToInt()}, battles {army.Victories}/{army.Battles}"));
        }

        int alive = 0;
        foreach (Army army in world.Armies)
        {
            if (army.IsAlive)
            {
                alive++;
            }
        }

        return new HeadlessCampaignResult(simulation.LastHash, world.Tick, battles, captures, owned, alive);
    }

    /// <summary>One chronicle line: when, where, who.</summary>
    public static string Describe(CampaignWorld world, CampaignEvent e)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(e);
        (Season? season, int dayOfSeason) = world.SeasonAt(e.Tick);
        string calendar = season is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({season.Names.En.ToLowerInvariant()} {dayOfSeason + 1})");
        string when = string.Create(CultureInfo.InvariantCulture, $"day {e.Tick / CampaignWorld.TicksPerDay + 1}{calendar} {e.Tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour:00}h");
        string where = e.Region >= 0 ? world.RegionData(e.Region).Names.En : "the field";
        string what = e.Kind switch
        {
            CampaignEventKind.BattleOpened => $"battle at {where}: {ArmyName(world, e.ArmyA)} ({Where(world, e.ArmyA)}) meets {ArmyName(world, e.ArmyB)} ({Where(world, e.ArmyB)})",
            CampaignEventKind.BattleResolved => e.Faction >= 0
                ? $"battle at {where} won by {world.Factions[e.Faction].Names.En}: {ArmyName(world, e.ArmyA)} vs {ArmyName(world, e.ArmyB)}"
                : $"battle at {where} drawn: {ArmyName(world, e.ArmyA)} vs {ArmyName(world, e.ArmyB)}",
            CampaignEventKind.RegionCaptured => $"{world.Factions[e.Faction].Names.En} takes {where}",
            CampaignEventKind.ArmyDestroyed => $"{ArmyName(world, e.ArmyA)} is destroyed at {where}",
            CampaignEventKind.ArmyStarving => $"{ArmyName(world, e.ArmyA)} is starving at {where}",
            CampaignEventKind.ArmyDisbanded => $"{ArmyName(world, e.ArmyA)} disbands into {where}",
            CampaignEventKind.MilitiaRaised => $"{where} raises its militia: {ArmyName(world, e.ArmyA)}",
            CampaignEventKind.RaidBegun => $"{ArmyName(world, e.ArmyA)} raids {where}",
            CampaignEventKind.RegionPlundered => $"{where} is stripped bare by {ArmyName(world, e.ArmyA)}",
            CampaignEventKind.ArmyMerged => $"{ArmyLabel(world, e.ArmyA)} joins {ArmyName(world, e.ArmyB)} at {where}",
            _ => e.Kind.ToString(),
        };
        return when + "  " + what;
    }

    private static string Where(CampaignWorld world, int armyId)
    {
        Army? army = world.ArmyById(armyId);
        if (army is null)
        {
            return "?";
        }

        return army.Node >= 0
            ? "in " + world.RegionData(army.Node).Names.En
            : $"on the road {world.RegionData(army.EdgeFrom).Names.En} -> {world.RegionData(army.EdgeTo).Names.En}";
    }

    /// <summary>An army's name without its strength, for an army that no longer has one.</summary>
    private static string ArmyLabel(CampaignWorld world, int armyId)
    {
        Army? army = world.ArmyById(armyId);
        return army is null
            ? string.Create(CultureInfo.InvariantCulture, $"army {armyId}")
            : string.Create(CultureInfo.InvariantCulture, $"{world.Factions[army.Faction].Names.En} {(army.Militia ? "militia" : "army")} {armyId}");
    }

    private static string ArmyName(CampaignWorld world, int armyId)
    {
        Army? army = world.ArmyById(armyId);
        if (army is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"army {armyId}");
        }

        string men = army.Strength == 1 ? "1 man" : string.Create(CultureInfo.InvariantCulture, $"{army.Strength} men");
        string kind = army.Militia ? "militia" : "army";
        return string.Create(CultureInfo.InvariantCulture, $"{world.Factions[army.Faction].Names.En} {kind} {armyId} ({men})");
    }
}

/// <summary>What a headless campaign ended with: the hash, how long it ran and what each faction holds.</summary>
public sealed record HeadlessCampaignResult(ulong Hash, int Ticks, int Battles, int Captures, IReadOnlyList<int> RegionsOwned, int ArmiesAlive);
