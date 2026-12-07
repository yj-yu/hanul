using System.Globalization;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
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

    /// <summary>Fights each tick's battles on all cores (the default); false fights them one after another, for comparing timings.</summary>
    public static bool ParallelBattles { get; set; } = true;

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

        var bands = new BandsAi();
        int sequence = 0;
        int battles = 0;
        int captures = 0;
        int ticks = days * CampaignWorld.TicksPerDay;
        var battleClock = new System.Diagnostics.Stopwatch();
        var mapClock = new System.Diagnostics.Stopwatch();
        for (int ran = 0; ran < ticks; ran++)
        {
            IReadOnlyList<PendingBattle> pending = world.PendingBattles;
            battleClock.Start();
            // the day's battles are independent fields: fought on all cores, applied in their order
            foreach (BattleResultCommand result in CampaignBattles.FightAllHeadless(world, pending, BattleTickLimit, HostPlayerId, sequence, ParallelBattles))
            {
                simulation.Submit(result);
            }

            sequence += pending.Count;
            battles += pending.Count;

            battleClock.Stop();
            mapClock.Start();

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Advance();
            mapClock.Stop();
            foreach (CampaignEvent e in world.Events)
            {
                if (e.Kind == CampaignEventKind.RegionCaptured)
                {
                    captures++;
                }

                if (e.Kind is CampaignEventKind.CommonerArrived or CampaignEventKind.CommonerLeft or CampaignEventKind.CommonerDied or CampaignEventKind.EstateBuilt)
                {
                    // Manor life is counted in the summary; a line per household would drown the chronicle.
                    continue;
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

        int outlawBands = 0;
        int namedBands = 0;
        int freeBands = 0;
        foreach (Army army in world.Armies)
        {
            if (army.IsAlive && army.Outlaw)
            {
                outlawBands++;
                if (army.General >= 0)
                {
                    namedBands++;
                }
            }
            else if (army.IsAlive && army.Free)
            {
                freeBands++;
            }
        }

        int aims = 0;
        int fulfilled = 0;
        int abandoned = 0;
        int memories = 0;
        for (int i = 0; i < world.People.Count; i++)
        {
            if (world.SoulOf(i) is { } soul)
            {
                aims += soul.HasAim && world.People[i].IsAlive ? 1 : 0;
                fulfilled += soul.Fulfilled;
                abandoned += soul.Abandoned;
                memories += soul.Memories.Count;
            }
        }

        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  souls: {world.People.Count} people ever, {aims} pursuing an aim, {fulfilled} aims seen through, {abandoned} given up, {memories} memories, {world.Rumours.Count} rumours going round, {world.Talks.Count} talks logged"));
        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  the road: {freeBands} captains' bands, {outlawBands} outlaw bands ({namedBands} under a named chief)"));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            FactionRealm realm = world.RealmOfFaction(f);
            int buildings = 0;
            for (int r = 0; r < world.RegionCount; r++)
            {
                buildings += world.Regions[r].Owner == f ? world.RealmOf(r).Buildings.Count : 0;
            }

            log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  realm {world.Factions[f].Names.En}: {world.RegionsHeld(f)} regions, prosperity {world.ProsperityOf(f)}/{world.ProsperityTarget}, order {world.AverageOrder(f)}, {buildings} buildings, {realm.Doctrines.Count} doctrines, edicts {realm.Edicts.Count}, tax {realm.Tax}, income {realm.LastIncome} upkeep {realm.LastUpkeep} wages {realm.LastWages}, {world.Factions[f].Silver} silver"));
        }

        foreach (Manor manor in world.Manors)
        {
            ManorDefense defense = world.DefenseOf(manor);
            string lord = world.CharacterById(manor.Lord)?.Name ?? "nobody";
            log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  manor {world.RegionData(manor.Region).Names.En} ({manor.Kind}, {lord}): {manor.People.Count} people, mood {manor.Happiness}, {manor.Buildings.Count} buildings, food {world.FoodStoredOf(manor)} ({manor.LastEaten}/{manor.LastNeed} a day), soldiers {defense.Soldiers}, ring {(defense.Enclosed ? $"closed, {defense.Ring} pieces, {defense.Towers} towers, gate {defense.GateStrength}" : "open")}, mustered {manor.Mustered}, raised {manor.Promoted}"));
        }

        log.WriteLine(world.Victor >= 0
            ? string.Create(CultureInfo.InvariantCulture, $"final  victory: {world.Factions[world.Victor].Names.En} by {world.VictoryKind} on day {world.VictoryDay}")
            : "final  victory: none yet");
        int done = 0;
        int failed = 0;
        int running = 0;
        foreach (Mission mission in world.Missions)
        {
            if (mission.State == MissionState.Done)
            {
                done++;
            }
            else if (mission.State == MissionState.Failed)
            {
                failed++;
            }
            else if (!mission.Closed)
            {
                running++;
            }
        }

        int fiefs = 0;
        int ranked = 0;
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Fief >= 0)
            {
                fiefs++;
            }

            if (person.IsAlive && person.Rank > 0)
            {
                ranked++;
            }
        }

        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  service: {done} errands done, {failed} failed, {running} running; {ranked} people of rank, {fiefs} fiefs held"));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Character? ruler = world.RulerOf(f);
            int court = 0;
            int prisoners = 0;
            foreach (Character person in world.People)
            {
                if (person.IsAlive && person.Faction == f)
                {
                    court++;
                    if (person.Post == CharacterPost.Prisoner)
                    {
                        prisoners++;
                    }
                }
            }

            string head = ruler is null ? "an empty seat" : $"{ruler.Name} ({world.AgeOf(ruler)}, 무{ruler.Valour} 지{ruler.Wisdom} 통{ruler.Command} 정{ruler.Governance} 매{ruler.Charm})";
            log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"final  {world.Factions[f].Names.En}: ruled by {head}, {court} people ({prisoners} held abroad), {world.Factions[f].Silver} silver"));
        }

        int alive = 0;
        foreach (Army army in world.Armies)
        {
            if (army.IsAlive)
            {
                alive++;
            }
        }

        return new HeadlessCampaignResult(simulation.LastHash, world.Tick, battles, captures, owned, alive)
        {
            BattleMilliseconds = battleClock.ElapsedMilliseconds,
            MapMicrosecondsPerTick = ticks > 0 ? mapClock.Elapsed.Ticks / 10 / ticks : 0,
            World = world,
            LifeWorks = LifeWorkSummary(world),
        };
    }

    /// <summary>"held=40 fulfilled=3 merchant_prince:5/1 ...": who carries which life's work, and how many were fulfilled.</summary>
    private static string LifeWorkSummary(CampaignWorld world)
    {
        var held = new int[world.AspirationDefs.Count];
        var done = new int[world.AspirationDefs.Count];
        foreach (Character person in world.People)
        {
            if (person.IsAlive && world.AspirationOf(person.Id) is var a && a >= 0)
            {
                held[a]++;
            }
        }

        foreach (LifeWork work in world.LifeWorks)
        {
            done[work.Aspiration]++;
        }

        var parts = new List<string> { string.Create(CultureInfo.InvariantCulture, $"held={held.Sum()} fulfilled={world.LifeWorks.Count}") };
        for (int a = 0; a < held.Length; a++)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{world.AspirationDefs[a].Id.Name}:{held[a]}/{done[a]}"));
        }

        return string.Join(' ', parts);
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
            CampaignEventKind.FleetSailed => $"{ArmyName(world, e.ArmyA)} puts to sea from {where} on {e.Amount} ships, bound into {world.RegionData(e.Value).Names.En}",
            CampaignEventKind.FleetHeld => $"{ArmyName(world, e.ArmyA)} cannot sail from {where} into {world.RegionData(e.Value).Names.En} ({e.Amount} ships needed, {(e.Faction >= 0 ? world.Factions[e.Faction].Ships : 0)} in harbour)",
            CampaignEventKind.FleetLanded => $"{ArmyName(world, e.ArmyA)} comes ashore at {where}",
            CampaignEventKind.NavalBattle => $"sea fight off {where}: {ArmyName(world, e.ArmyA)} beats {ArmyName(world, e.ArmyB)} ({e.Value} lost against {e.Amount})",
            CampaignEventKind.Storm => $"a storm catches {ArmyName(world, e.ArmyA)} in {where}; {e.Amount} men drown",
            CampaignEventKind.SeaLaneOpened => $"the lanes of {where} open to ships",
            CampaignEventKind.SeaExplored => $"{FactionName(world, e.Faction)} sends navigators over {where}; {e.Amount} regions charted",
            CampaignEventKind.ContinentSighted => $"{FactionName(world, e.Faction)} sights {world.Content.GetContinent(world.ContinentList[e.Value]).Names.En} at {where}",
            CampaignEventKind.TradeOpened => $"{FactionName(world, e.Faction)} opens trade with {FactionName(world, e.Value)}",
            CampaignEventKind.FleetRaised => $"{FactionName(world, e.Faction)} raises a fleet, {ArmyName(world, e.ArmyA)}, on {where} ({e.Amount} ships)",
            CampaignEventKind.TradeCut => $"{FactionName(world, e.Faction)} loses its trade with {FactionName(world, e.Value)}",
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
            CampaignEventKind.CharacterRecruited => $"{FactionName(world, e.Faction)} takes {PersonName(world, e.CharacterA)} into service at {where}",
            CampaignEventKind.CharacterRefused => $"{PersonName(world, e.CharacterA)} turns {FactionName(world, e.Faction)} down at {where}",
            CampaignEventKind.CharacterLeft => $"{PersonName(world, e.CharacterA)} leaves the court of {FactionName(world, e.Faction)} at {where}",
            CampaignEventKind.CharacterAppointed => e.ArmyA >= 0
                ? $"{PersonName(world, e.CharacterA)} takes command of {ArmyName(world, e.ArmyA)} at {where}"
                : $"{PersonName(world, e.CharacterA)} is given a post at {where}",
            CampaignEventKind.Marriage => $"{PersonName(world, e.CharacterA)} and {PersonName(world, e.CharacterB)} marry at {where}",
            CampaignEventKind.MarriageRefused => $"{PersonName(world, e.CharacterB)} refuses {PersonName(world, e.CharacterA)}",
            CampaignEventKind.Birth => $"{PersonName(world, e.CharacterB)} gives birth to {PersonName(world, e.CharacterA)} at {where}",
            CampaignEventKind.ComingOfAge => $"{PersonName(world, e.CharacterA)} comes of age at {where}",
            CampaignEventKind.CharacterDied => $"{PersonName(world, e.CharacterA)} dies at {where}",
            CampaignEventKind.CharacterFell => $"{PersonName(world, e.CharacterA)} falls leading {ArmyName(world, e.ArmyA)} at {where}",
            CampaignEventKind.CharacterCaptured => $"{FactionName(world, e.Faction)} takes {PersonName(world, e.CharacterA)} prisoner at {where}",
            CampaignEventKind.CharacterEscaped => $"{PersonName(world, e.CharacterA)} escapes to {where}",
            CampaignEventKind.CharacterReleased => $"{FactionName(world, e.Faction)} frees {PersonName(world, e.CharacterA)}",
            CampaignEventKind.CharacterExecuted => $"{FactionName(world, e.Faction)} executes {PersonName(world, e.CharacterA)} at {where}",
            CampaignEventKind.RulerSucceeded => $"{PersonName(world, e.CharacterA)} takes the seat of {FactionName(world, e.Faction)}",
            CampaignEventKind.BandHired => $"{FactionName(world, e.Faction)} hires a {PeopleName(world, e.People)} band into {ArmyName(world, e.ArmyA)} at {where}",
            CampaignEventKind.BandDismissed => $"{FactionName(world, e.Faction)} sends a {PeopleName(world, e.People)} band away from {ArmyName(world, e.ArmyA)}",
            CampaignEventKind.BandFell => $"the {PeopleName(world, e.People)} band of {ArmyName(world, e.ArmyA)} dies to the last at {where}",
            CampaignEventKind.HeirNamed => $"{PersonName(world, e.CharacterB)} names {PersonName(world, e.CharacterA)} heir",
            CampaignEventKind.TruceSigned => $"{FactionName(world, e.Faction)} and {FactionName(world, e.Value)} swear two years of peace by marriage",
            CampaignEventKind.HouseRose => $"the house of {PersonName(world, e.CharacterA)} rises to {((Hanul.Sim.Campaign.People.HouseRank)e.Value).ToString().ToLowerInvariant()} rank",
            CampaignEventKind.ItemFound => $"{PersonName(world, e.CharacterA)} comes by {ItemName(world, e.Value)} at {where}",
            CampaignEventKind.ItemGiven => $"{PersonName(world, e.CharacterB)} gives {ItemName(world, e.Value)} to {PersonName(world, e.CharacterA)}",
            CampaignEventKind.ItemTaken => $"{PersonName(world, e.CharacterA)} takes {ItemName(world, e.Value)} from the beaten {PersonName(world, e.CharacterB)}",
            CampaignEventKind.ItemInherited => $"{PersonName(world, e.CharacterA)} inherits {ItemName(world, e.Value)} from the late {PersonName(world, e.CharacterB)}",
            CampaignEventKind.WarDeclared => $"{FactionName(world, e.Faction)} declares war on {FactionName(world, e.Value)}",
            CampaignEventKind.PeaceOffered => $"{FactionName(world, e.Faction)} offers {FactionName(world, e.Value)} peace for {e.Amount} silver",
            CampaignEventKind.TermsDemanded => e.CharacterA >= 0
                ? $"{FactionName(world, e.Faction)} demands that {FactionName(world, e.Value)} cede {world.RegionData(e.CharacterA).Names.En}"
                : $"{FactionName(world, e.Faction)} demands {e.Amount} silver in tribute from {FactionName(world, e.Value)}",
            CampaignEventKind.TributePaid => $"{FactionName(world, e.Faction)} pays {FactionName(world, e.Value)} {e.Amount} silver and the war ends",
            CampaignEventKind.RegionCeded => $"{FactionName(world, e.Value)} cedes {where} to {FactionName(world, e.Faction)} and the war ends",
            CampaignEventKind.PeaceMade => $"{FactionName(world, e.Faction)} and {FactionName(world, e.Value)} make peace ({e.Amount} silver paid)",
            CampaignEventKind.AllianceOffered => $"{FactionName(world, e.Faction)} proposes an alliance to {FactionName(world, e.Value)}",
            CampaignEventKind.AllianceFormed => $"{FactionName(world, e.Faction)} and {FactionName(world, e.Value)} swear a pact",
            CampaignEventKind.AllianceBroken => $"{FactionName(world, e.Faction)} breaks its pact with {FactionName(world, e.Value)}",
            CampaignEventKind.GiftSent => $"{FactionName(world, e.Faction)} sends {FactionName(world, e.Value)} a gift of {e.Amount} silver",
            CampaignEventKind.RansomOffered => $"{FactionName(world, e.Faction)} asks {FactionName(world, e.Value)} {e.Amount} silver for {PersonName(world, e.CharacterA)}",
            CampaignEventKind.RansomPaid => $"{FactionName(world, e.Faction)} pays {e.Amount} silver to bring {PersonName(world, e.CharacterA)} home",
            CampaignEventKind.OfferRefused => $"{FactionName(world, e.Faction)} refuses the {(DiplomaticAction)e.Amount} of {FactionName(world, e.Value)}",
            CampaignEventKind.OfferLapsed => $"the {(DiplomaticAction)e.Amount} of {FactionName(world, e.Value)} to {FactionName(world, e.Faction)} lapses unanswered",
            CampaignEventKind.OutlawsGathered => $"{e.Amount} outlaws gather in {world.RegionData(e.Region).Names.En}{(e.CharacterA >= 0 ? $" under {PersonName(world, e.CharacterA)}" : string.Empty)}",
            CampaignEventKind.OutlawsScattered => $"{ArmyName(world, e.ArmyB)} scatters the outlaws of {ArmyLabel(world, e.ArmyA)}{(e.CharacterB >= 0 ? $" ({PersonName(world, e.CharacterB)}'s gang)" : string.Empty)} in {world.RegionData(e.Region).Names.En}; {(e.CharacterA >= 0 ? PersonName(world, e.CharacterA) : FactionName(world, e.Faction))} takes {e.Amount} silver",
            CampaignEventKind.BandRaised => $"{PersonName(world, e.CharacterA)} raises a band of {e.Amount} in {world.RegionData(e.Region).Names.En}",
            CampaignEventKind.BandGrew => $"{PersonName(world, e.CharacterA)} takes {e.Amount} more men into their band in {world.RegionData(e.Region).Names.En}",
            CampaignEventKind.ContractSigned => $"{FactionName(world, e.Faction)} hires {PersonName(world, e.CharacterA)}'s band for {e.Value} days at {e.Amount} silver a day",
            CampaignEventKind.ContractEnded => $"{PersonName(world, e.CharacterA)}'s band leaves the service of {FactionName(world, e.Faction)} ({(ContractEnd)e.Value})",
            CampaignEventKind.Deserted => $"{e.Amount} unpaid men desert {PersonName(world, e.CharacterA)}'s band",
            CampaignEventKind.FieldRansom => $"{FactionName(world, e.Faction)} pays {PersonName(world, e.CharacterB)} {e.Amount} silver on the field for {PersonName(world, e.CharacterA)}",
            CampaignEventKind.EnteredService => $"{PersonName(world, e.CharacterA)} swears to {FactionName(world, e.Faction)} before {PersonName(world, e.CharacterB)}{(e.ArmyA >= 0 ? " with their band" : string.Empty)}",
            CampaignEventKind.MissionPosted => $"{FactionName(world, e.Faction)} posts an errand: {MissionText(world, e)} for {e.Amount} silver{(e.CharacterA >= 0 ? $", offered to {PersonName(world, e.CharacterA)}" : string.Empty)}",
            CampaignEventKind.MissionTaken => $"{PersonName(world, e.CharacterA)} takes {FactionName(world, e.Faction)}'s errand: {MissionText(world, e)}",
            CampaignEventKind.MissionDone => $"{PersonName(world, e.CharacterA)} carries out {FactionName(world, e.Faction)}'s errand ({MissionText(world, e)}) and is paid {e.Amount} silver",
            CampaignEventKind.MissionFailed => $"{PersonName(world, e.CharacterA)} {(e.Amount > 0 ? "gives up" : "fails")} {FactionName(world, e.Faction)}'s errand ({MissionText(world, e)})",
            CampaignEventKind.MissionWithdrawn => $"{FactionName(world, e.Faction)} withdraws an errand ({MissionText(world, e)}){(e.CharacterA >= 0 ? $" from {PersonName(world, e.CharacterA)}" : string.Empty)}",
            CampaignEventKind.Promoted => $"{PersonName(world, e.CharacterA)} rises to rank {e.Value} in {FactionName(world, e.Faction)}",
            CampaignEventKind.FiefGranted => $"{FactionName(world, e.Faction)} grants {world.RegionData(e.Region).Names.En} in fief to {PersonName(world, e.CharacterA)}",
            CampaignEventKind.FiefLost => $"{PersonName(world, e.CharacterA)} loses the fief of {world.RegionData(e.Region).Names.En} ({(FiefLoss)e.Value})",
            CampaignEventKind.FiefInherited => $"{PersonName(world, e.CharacterA)} inherits the fief of {world.RegionData(e.Region).Names.En} from the late {PersonName(world, e.CharacterB)}",
            CampaignEventKind.BuildingStarted => $"{FactionName(world, e.Faction)} begins {world.BuildingList[e.Value].Names.En} in {world.RegionData(e.Region).Names.En} ({e.Amount} silver)",
            CampaignEventKind.BuildingCompleted => $"{world.BuildingList[e.Value].Names.En} stands in {world.RegionData(e.Region).Names.En} ({FactionName(world, e.Faction)})",
            CampaignEventKind.BuildingHurried => $"{FactionName(world, e.Faction)} pays {e.Amount} silver to hurry {world.BuildingList[e.Value].Names.En} in {world.RegionData(e.Region).Names.En}",
            CampaignEventKind.FocusSet => $"{FactionName(world, e.Faction)} turns {world.RegionData(e.Region).Names.En} to {(e.Value >= 0 ? world.FocusList[e.Value].Names.En : "no focus")}",
            CampaignEventKind.RegionDeveloped => $"{world.RegionData(e.Region).Names.En} grows to development {e.Value}",
            CampaignEventKind.DoctrineLearned => $"{FactionName(world, e.Faction)} adopts the doctrine {world.DoctrineList[e.Value].Names.En}",
            CampaignEventKind.EdictEnacted => $"{FactionName(world, e.Faction)} proclaims {world.EdictList[e.Value].Names.En}",
            CampaignEventKind.EdictRevoked => $"{FactionName(world, e.Faction)} revokes {world.EdictList[e.Value].Names.En}",
            CampaignEventKind.EdictLapsed => $"{FactionName(world, e.Faction)} cannot pay for {world.EdictList[e.Value].Names.En}; it lapses",
            CampaignEventKind.TaxChanged => $"{FactionName(world, e.Faction)} sets taxes {(TaxLevel)e.Value}",
            CampaignEventKind.AffairRaised => $"before {FactionName(world, e.Faction)}: {world.AffairList[e.Value].Names.En} in {world.RegionData(e.Region).Names.En}",
            CampaignEventKind.AffairAnswered => $"{FactionName(world, e.Faction)} answers {world.AffairList[e.Value].Names.En}: {world.AffairList[e.Value].Options[e.Amount % 100].Names.En}{(e.Amount >= 100 ? " (it goes wrong)" : string.Empty)}",
            CampaignEventKind.RebelsRose => $"rebels rise in {world.RegionData(e.Region).Names.En} against {FactionName(world, e.Faction)} ({e.Amount} men)",
            CampaignEventKind.RegionDefected => $"{world.RegionData(e.Region).Names.En} throws off {FactionName(world, e.Value)} and goes over to {FactionName(world, e.Faction)}",
            CampaignEventKind.WondersHired => $"{FactionName(world, e.Faction)} brings {(e.Value == 1 ? "beasts" : "a sorcery circle")} to {ArmyName(world, e.ArmyA)} for {e.Amount} silver",
            CampaignEventKind.ArmyRaised => $"{FactionName(world, e.Faction)} raises {ArmyName(world, e.ArmyA)} in {world.RegionData(e.Region).Names.En}",
            CampaignEventKind.WagesUnpaid => $"{FactionName(world, e.Faction)} cannot pay its soldiers ({e.Amount} silver short)",
            CampaignEventKind.VictoryWon => $"*** {FactionName(world, e.Faction)} wins the campaign: {(VictoryKind)e.Value} ***",
            CampaignEventKind.TurnedOutlaw => $"{PersonName(world, e.CharacterA)} takes to the hills at {where} with {e.Amount} men",
            CampaignEventKind.Pardoned => $"{FactionName(world, e.Faction)} pardons the outlaw chief {PersonName(world, e.CharacterA)} for {e.Amount} silver before {PersonName(world, e.CharacterB)}; the band marches under its flag now",
            CampaignEventKind.Scarred => $"{PersonName(world, e.CharacterA)} is wounded for good at {where} ({(Hanul.Sim.Campaign.People.Scar)e.Value})",
            CampaignEventKind.MarkEarned => $"{PersonName(world, e.CharacterA)} earns the mark {(Hanul.Sim.Campaign.People.BattleMark)e.Value} at {where}",
            CampaignEventKind.TournamentAnnounced => string.Create(CultureInfo.InvariantCulture, $"{FactionName(world, e.Faction)} calls a tournament at {where} for day {e.Value + 1}, purse {e.Amount} silver"),
            CampaignEventKind.TournamentHeld => $"{PersonName(world, e.CharacterA)} wins {FactionName(world, e.Faction)}'s tournament at {where} over {PersonName(world, e.CharacterB)} ({e.Value} entrants, {e.Amount} silver)",
            CampaignEventKind.NemesisSworn => $"{PersonName(world, e.CharacterA)}, beaten twice by {PersonName(world, e.CharacterB)}, swears them a nemesis at {where}",
            CampaignEventKind.NemesisAvenged => $"{PersonName(world, e.CharacterA)} beats their nemesis {PersonName(world, e.CharacterB)} at last at {where}",
            CampaignEventKind.OathSworn => $"{PersonName(world, e.CharacterA)} swears {OathName(world, e.Value)}",
            CampaignEventKind.MonsterAppeared => $"{MonsterName(world, e.Value)} settles in {where} and preys on its granary",
            CampaignEventKind.MonsterSlain => e.CharacterA >= 0
                ? $"{PersonName(world, e.CharacterA)} kills {MonsterName(world, e.Value)} at {where} ({e.ArmyB} silver bounty)"
                : $"{FactionName(world, e.Faction)}'s army kills {MonsterName(world, e.Value)} at {where}",
            CampaignEventKind.MonsterHuntFailed => $"{PersonName(world, e.CharacterA)} hunts {MonsterName(world, e.Value)} at {where} and is driven off; the beast is wounded",
            CampaignEventKind.MonsterLeft => $"{MonsterName(world, e.Value)} leaves {where}",
            CampaignEventKind.FestivalKept => $"{FactionName(world, e.Faction)} keeps {FestivalName(world, e.Value)} at {where} ({e.Amount} silver)",
            CampaignEventKind.FestivalContestWon => $"{PersonName(world, e.CharacterA)} wins the contest of {FestivalName(world, e.Value)} at {where} over {PersonName(world, e.CharacterB)} ({e.Amount} silver)",
            CampaignEventKind.CardsWon => $"{PersonName(world, e.CharacterA)} beats {RivalName(world, e.Value)} at cards in {where} ({e.Amount} silver)",
            CampaignEventKind.CardsLost => $"{PersonName(world, e.CharacterA)} loses to {RivalName(world, e.Value)} at cards in {where} ({e.Amount} silver)",
            CampaignEventKind.CardsDrawn => $"{PersonName(world, e.CharacterA)} and {RivalName(world, e.Value)} split the rounds at cards in {where}",
            CampaignEventKind.WantedPosted => $"{FactionName(world, e.Faction)} posts {WantedName(world, e.Value)} on {PersonName(world, e.CharacterA)} ({e.Amount} silver)",
            CampaignEventKind.WantedClaimed => $"{PersonName(world, e.CharacterA)} brings down the wanted {PersonName(world, e.CharacterB)} and claims {FactionName(world, e.Faction)}'s reward ({e.Amount} silver)",
            CampaignEventKind.RoyalHuntHeld => $"{FactionName(world, e.Faction)} rides out from {where} after {QuarryName(world, e.Value)} with {e.Amount} riders",
            CampaignEventKind.HuntQuarryTaken => $"{PersonName(world, e.CharacterA)} brings down {QuarryName(world, e.Value)} at {PersonName(world, e.CharacterB)}'s hunt ({e.Amount} silver)",
            CampaignEventKind.HuntAccident => $"{PersonName(world, e.CharacterA)} comes off worst hunting {QuarryName(world, e.Value)} with {PersonName(world, e.CharacterB)}",
            CampaignEventKind.TrainingBegun => $"{PersonName(world, e.CharacterA)} enrols at {DojoName(world, e.Value)} in {where} for {e.Amount} days",
            CampaignEventKind.TrainingCompleted => $"{PersonName(world, e.CharacterA)} finishes a course at {DojoName(world, e.Value)} in {where} (+{e.Amount} {DojoAbilityName(world, e.Value)})",
            CampaignEventKind.TrainingAbandoned => $"{PersonName(world, e.CharacterA)} leaves {DojoName(world, e.Value)} in {where} before the course is done",
            CampaignEventKind.MapPieceFound => $"{PersonName(world, e.CharacterA)} {(e.ArmyA == 1 ? "buys" : "finds")} a piece of the map to {TreasureName(world, e.Value)} ({e.Amount} held)",
            CampaignEventKind.TreasureDug => $"{PersonName(world, e.CharacterA)} digs up {TreasureName(world, e.Value)} at {where} ({e.Amount} silver{(e.ArmyB >= 0 ? " and an item" : string.Empty)})",
            CampaignEventKind.HallChallengeWon => $"{PersonName(world, e.CharacterA)} beats the master of {DojoName(world, e.Value)} in {where} and takes the signboard ({e.ArmyA} to {e.ArmyB}, {e.Amount} silver)",
            CampaignEventKind.HallChallengeLost => $"{PersonName(world, e.CharacterA)} loses to the master of {DojoName(world, e.Value)} in {where} ({e.ArmyA} to {e.ArmyB})",
            CampaignEventKind.MapPieceWonAtCards => $"{PersonName(world, e.CharacterA)} wins a piece of the map to {TreasureName(world, e.Value)} from {RivalName(world, e.ArmyA)} at cards ({e.Amount} held)",
            CampaignEventKind.MapPieceLostAtCards => $"{PersonName(world, e.CharacterA)} loses a staked piece of the map to {TreasureName(world, e.Value)} to {RivalName(world, e.ArmyA)} ({e.Amount} left)",
            CampaignEventKind.RoosterBought => $"{PersonName(world, e.CharacterA)} buys a {FowlName(world, e.Value)} fighting cock at the cockpit in {where} ({e.Amount} silver)",
            CampaignEventKind.CockfightWon => $"{PersonName(world, e.CharacterA)}'s {FowlName(world, e.Value)} beats the champion of the cockpit in {where} (+{e.Amount} silver)",
            CampaignEventKind.CockfightLost => $"{PersonName(world, e.CharacterA)}'s {FowlName(world, e.Value)} loses at the cockpit in {where} (-{e.Amount} silver)",
            CampaignEventKind.RoosterDied => $"{PersonName(world, e.CharacterA)}'s {FowlName(world, e.Value)} dies of its wounds after {e.Amount} wins",
            CampaignEventKind.WrestlingWon => $"{PersonName(world, e.CharacterA)} throws {WrestlerName(world, e.Value)} {e.ArmyA} rounds to {3 - e.ArmyA} in the market ring and leads home an ox worth {e.Amount} silver{(e.ArmyB == 1 ? ", crowned grand champion" : "")}",
            CampaignEventKind.WrestlingLost => $"{PersonName(world, e.CharacterA)} is thrown by {WrestlerName(world, e.Value)} in the market ring",
            CampaignEventKind.RoosterHatched => $"{PersonName(world, e.CharacterA)}'s fighting cocks hatch a {FowlName(world, e.Value)} chick (cap {e.ArmyB}, generation {e.Amount} of winners)",
            CampaignEventKind.KindnessDone => $"{PersonName(world, e.CharacterA)} does a good turn ('{KindnessName(world, e.Value)}'), the town's gratitude now {e.ArmyB}",
            CampaignEventKind.VolunteersCame => $"{e.Amount} volunteers come out to {PersonName(world, e.CharacterA)}'s army from a grateful town (+{e.ArmyB} morale)",
            CampaignEventKind.SpoilsTaken => $"{PersonName(world, e.CharacterA)} takes {e.Amount} silver of spoils",
            CampaignEventKind.SpoilsShared => $"{PersonName(world, e.CharacterA)} shares the spoils by '{RevelName(world, e.Value)}' (keeps {e.ArmyB} silver, morale {e.Amount:+0;-0;0})",
            CampaignEventKind.FieldHaunted => $"{e.Amount} restless spirits now haunt the battlefield at {where}",
            CampaignEventKind.RiteHeld => $"{PersonName(world, e.CharacterA)} holds '{RiteName(world, e.Value)}' at {where}, laying {e.ArmyB} spirits to rest ({e.Amount} silver); flowers bloom on the field",
            CampaignEventKind.ProclamationRead => $"{PersonName(world, e.CharacterA)} reads the proclamation '{ProclamationName(world, e.Value)}' to the army (+{e.Amount} morale{(e.ArmyB > 0 ? $", {e.ArmyB} volunteers" : "")})",
            CampaignEventKind.CampGameHeld => $"{PersonName(world, e.CharacterA)} holds {CampGameName(world, e.Value)} in camp (+{e.Amount} morale, -{e.ArmyB} fatigue)",
            CampaignEventKind.PoemWon => $"{PersonName(world, e.CharacterA)} wins the poetry gathering of {FactionName(world, e.Faction)} with \"{PoemName(world, e.Value)}\" ({e.ArmyA} to {e.ArmyB}, {e.Amount} silver)",
            CampaignEventKind.PoemLost => $"{PersonName(world, e.CharacterA)} recites \"{PoemName(world, e.Value)}\" at the poetry gathering of {FactionName(world, e.Faction)} but the court poets do better ({e.ArmyA} to {e.ArmyB})",
            CampaignEventKind.RaceBetPlaced => $"{PersonName(world, e.CharacterA)} stakes {e.Amount} silver on runner {e.Value + 1} of {FactionName(world, e.Faction)}'s next race",
            CampaignEventKind.RaceBetWon => $"{PersonName(world, e.CharacterA)}'s runner {e.Value + 1} wins {FactionName(world, e.Faction)}'s race; the bet pays {e.Amount} silver",
            CampaignEventKind.RaceBetLost => $"{PersonName(world, e.CharacterA)}'s runner {e.Value + 1} loses {FactionName(world, e.Faction)}'s race, and {e.Amount} silver with it",
            CampaignEventKind.FortuneTold => $"a teller at {where} reads {PersonName(world, e.CharacterA)} {OmenName(world, e.Value)} ({e.Amount} days)",
            CampaignEventKind.HorseBought => $"{PersonName(world, e.CharacterA)} buys a horse of the {BreedName(world, e.Value)} line ({e.Amount} silver)",
            CampaignEventKind.FoalBorn => $"a foal of the {BreedName(world, e.Value)} line is born in {PersonName(world, e.CharacterA)}'s stable (worth {e.Amount})",
            CampaignEventKind.HorseRaceRun => e.Value == 1
                ? $"{PersonName(world, e.CharacterA)} wins {FactionName(world, e.Faction)}'s horse race at {where} ({e.Amount} silver)"
                : $"{PersonName(world, e.CharacterA)} comes in {e.Value} in {FactionName(world, e.Faction)}'s horse race at {where} ({e.Amount} silver)",
            CampaignEventKind.WantedLapsed => e.Amount > 0
                ? $"{FactionName(world, e.Faction)} takes down its notice on {PersonName(world, e.CharacterA)}: the chief is gone"
                : $"{FactionName(world, e.Faction)}'s notice on {PersonName(world, e.CharacterA)} runs out unclaimed",
            CampaignEventKind.StoryTold => $"{PersonName(world, e.CharacterA)} tells {PersonName(world, e.CharacterB)} of their past: {StoryName(world, e.Value)}",
            CampaignEventKind.StoryKept => $"{PersonName(world, e.CharacterB)} helps {PersonName(world, e.CharacterA)} see {StoryName(world, e.Value)} through ({e.Amount} silver)",
            CampaignEventKind.StoryFailed => $"{PersonName(world, e.CharacterB)} helps {PersonName(world, e.CharacterA)} with {StoryName(world, e.Value)} but falls short ({e.Amount} silver)",
            CampaignEventKind.StorySpurned => e.Amount > 0
                ? $"{PersonName(world, e.CharacterB)} turns away from {PersonName(world, e.CharacterA)}'s story, {StoryName(world, e.Value)}, and loses them"
                : $"{PersonName(world, e.CharacterB)} turns away from {PersonName(world, e.CharacterA)}'s story, {StoryName(world, e.Value)}",
            CampaignEventKind.FeastHeld => e.CharacterB >= 0
                ? $"{PersonName(world, e.CharacterA)} of {FactionName(world, e.Faction)} throws {FeastName(world, e.Value)} at {where} ({e.Amount} silver); {PersonName(world, e.CharacterB)} takes the seat of honour"
                : $"{PersonName(world, e.CharacterA)} of {FactionName(world, e.Faction)} throws {FeastName(world, e.Value)} at {where} ({e.Amount} silver)",
            CampaignEventKind.FeastSnubbed => $"{PersonName(world, e.CharacterA)} is passed over for the seat of honour in favour of {PersonName(world, e.CharacterB)} and sulks",
            CampaignEventKind.FeastToast => e.Amount > 0
                ? $"{PersonName(world, e.CharacterA)}'s toast moves the hall: \"{FeastToast(world, e.Value)}\""
                : $"{PersonName(world, e.CharacterA)}'s toast falls flat: \"{FeastToast(world, e.Value)}\"",
            CampaignEventKind.FeastIncident => $"At {PersonName(world, e.CharacterB)}'s feast: {IncidentName(world, e.Value)} for {PersonName(world, e.CharacterA)}" + (e.Amount != 0 ? $" ({e.Amount:+#;-#} silver)" : string.Empty),
            CampaignEventKind.OathKept => $"{PersonName(world, e.CharacterA)} keeps {OathName(world, e.Value)}",
            CampaignEventKind.OathBroken => $"{PersonName(world, e.CharacterA)} breaks {OathName(world, e.Value)}; the days ran out",
            CampaignEventKind.OathReleased => $"{PersonName(world, e.CharacterA)} is released from {OathName(world, e.Value)}: {PersonName(world, e.CharacterB)} died first",
            CampaignEventKind.LegendWon => e.Value >= 0
                ? $"{PersonName(world, e.CharacterA)} ends {FactionName(world, e.Faction)}'s legendary quest and is given {ItemName(world, e.Value)}"
                : $"{PersonName(world, e.CharacterA)} ends {FactionName(world, e.Faction)}'s legendary quest; the prize is already in other hands, so {e.Amount} silver instead",
            CampaignEventKind.NemesisGone => $"{PersonName(world, e.CharacterA)}'s nemesis {PersonName(world, e.CharacterB)} is dead; the feud is over",
            CampaignEventKind.CalmBroken => string.Create(CultureInfo.InvariantCulture, $"the long calm of {FactionName(world, e.Faction)} breaks: {e.Amount} outlaws rise in {where} (tension {e.Value})"),
            CampaignEventKind.TournamentCancelled => $"{FactionName(world, e.Faction)} calls off its tournament at {where}",
            CampaignEventKind.CompanionJoined => $"{PersonName(world, e.CharacterA)} rides with {PersonName(world, e.CharacterB)} from {where} for {e.Amount} silver",
            CampaignEventKind.CompanionRefused => $"{PersonName(world, e.CharacterA)} will not ride with {PersonName(world, e.CharacterB)}",
            CampaignEventKind.CompanionLeft => $"{PersonName(world, e.CharacterA)} leaves {PersonName(world, e.CharacterB)}'s company at {where} ({(CompanionParting)e.Value})",
            CampaignEventKind.SwornKinship => $"{PersonName(world, e.CharacterA)} swears kinship with {PersonName(world, e.CharacterB)} at {where}",
            CampaignEventKind.Arrived => $"{PersonName(world, e.CharacterA)} arrives at {where} on their own",
            CampaignEventKind.ManorFounded => $"a manor is laid out at {where}",
            CampaignEventKind.ManorMustered => $"the manor of {where} sends {e.Amount} men to war",
            CampaignEventKind.ManorSacked => $"the manor of {where} is sacked by {FactionName(world, e.Faction)}",
            CampaignEventKind.ManorInherited => $"the holding at {where} passes to {world.CharacterById(e.CharacterA)?.Name}",
            CampaignEventKind.CommonerPromoted => $"{world.CharacterById(e.CharacterA)?.Name}, a commoner of {where}, is raised into the court",
            CampaignEventKind.AimTaken => $"{PersonName(world, e.CharacterA)} sets out: {world.AimList[e.Value].Names.En}{(e.Amount >= 0 ? $" (toward {world.RegionData(e.Amount).Names.En})" : string.Empty)}",
            CampaignEventKind.AimFulfilled => $"{PersonName(world, e.CharacterA)} sees it through at {where}: {world.AimList[e.Value].Names.En}",
            CampaignEventKind.AimAbandoned => $"{PersonName(world, e.CharacterA)} gives up: {world.AimList[e.Value].Names.En}",
            CampaignEventKind.SoughtService => e.Value == 1
                ? $"{PersonName(world, e.CharacterA)} offers their sword at {where} and {FactionName(world, e.Faction)} takes them in"
                : $"{PersonName(world, e.CharacterA)} offers their sword at {where}; {FactionName(world, e.Faction)} turns them away",
            CampaignEventKind.SoulsMet => $"{PersonName(world, e.CharacterA)} and {PersonName(world, e.CharacterB)} talk at {where}{(e.Value >= 0 ? $" ({world.TalkList[e.Value].Tone}): \"{world.TalkList[e.Value].Lines[0].Text.En}\"" : string.Empty)}",
            CampaignEventKind.PersonalSupport => e.Amount > 0
                ? $"{PersonName(world, e.CharacterB)} gives {PersonName(world, e.CharacterA)} {e.Amount} silver at {where}"
                : $"{PersonName(world, e.CharacterB)} listens to {PersonName(world, e.CharacterA)} at {where}",
            CampaignEventKind.PersonalFavorRepaid => e.Amount > 0
                ? $"{PersonName(world, e.CharacterA)} returns a favor to {PersonName(world, e.CharacterB)} with {e.Amount} silver at {where}"
                : $"{PersonName(world, e.CharacterA)} returns a favor to {PersonName(world, e.CharacterB)} by spending time together at {where}",
            CampaignEventKind.CourtReferral when e.Amount == 2 =>
                $"{PersonName(world, e.CharacterA)} and {PersonName(world, e.CharacterB)} earn a border work referral for {FactionName(world, e.Faction)} and {FactionName(world, e.Value)} at {where}",
            CampaignEventKind.CourtReferral => e.Amount == 1
                ? $"{PersonName(world, e.CharacterA)} and {PersonName(world, e.CharacterB)} tell both courts of their cross-border help at {where}"
                : $"{PersonName(world, e.CharacterA)} and {PersonName(world, e.CharacterB)} vouch for each other at {where}",
            CampaignEventKind.Duelled => $"{PersonName(world, e.CharacterA)} beats {PersonName(world, e.CharacterB)} in a duel at {where}{(e.Value == 1 ? ", leaving a scar" : string.Empty)}",
            CampaignEventKind.WandererAppeared => $"a newcomer, {PersonName(world, e.CharacterA)}, comes down onto the roads at {where}",
            CampaignEventKind.OfficerJoined => $"{PersonName(world, e.CharacterA)} {(e.Value == 1 ? "is called to" : "volunteers to")} ride beside {PersonName(world, e.CharacterB)} as an officer at {where}",
            CampaignEventKind.OfficerLeft => $"{PersonName(world, e.CharacterA)} stops riding with {PersonName(world, e.CharacterB)} ({(OfficerParting)e.Value})",
            CampaignEventKind.RumourPlanted => $"{PersonName(world, e.CharacterA)} plants a rumour at {where}: {WileName(world, e.Value)}{WileTarget(world, e)}",
            CampaignEventKind.StratagemStarted => $"{PersonName(world, e.CharacterA)} begins a plot: {WileName(world, e.Value)}{WileTarget(world, e)}",
            CampaignEventKind.StratagemSucceeded => $"{PersonName(world, e.CharacterA)}'s plot works at {where}: {WileName(world, e.Value)}{WileTarget(world, e)}",
            CampaignEventKind.StratagemFailed => $"{PersonName(world, e.CharacterA)}'s plot comes to nothing: {WileName(world, e.Value)}{WileTarget(world, e)}",
            CampaignEventKind.StratagemExposed => $"{PersonName(world, e.CharacterA)} is found out behind a stratagem: {WileName(world, e.Value)}{WileTarget(world, e)}",
            CampaignEventKind.RumourDebunked => $"at {where} folk see through a planted rumour ({WileName(world, e.Value)}) about {PersonName(world, e.CharacterB)}",
            CampaignEventKind.AmbushSprung => $"{PersonName(world, e.CharacterB)}'s army walks into the ambush of {PersonName(world, e.CharacterA)} at {where}",
            CampaignEventKind.Defected => $"{PersonName(world, e.CharacterA)} goes over from {FactionName(world, e.Amount)} to {FactionName(world, e.Faction)}, won by {PersonName(world, e.CharacterB)}",
            _ => e.Kind.ToString(),
        };
        return when + "  " + what;
    }

    private static string PersonName(CampaignWorld world, int characterId) => world.CharacterById(characterId)?.Name ?? "someone";

    private static string WileName(CampaignWorld world, int kind) => world.StratagemOf((WileKind)kind)?.Names.En.ToLowerInvariant() ?? "a stratagem";

    private static string WileTarget(CampaignWorld world, CampaignEvent e)
    {
        if (e.CharacterB >= 0)
        {
            return (WileKind)e.Value == WileKind.Praise ? $" for {PersonName(world, e.CharacterB)}" : $" against {PersonName(world, e.CharacterB)}";
        }

        if (e.ArmyB >= 0 && world.ArmyById(e.ArmyB) is { } army)
        {
            return $" against the army of {PersonName(world, army.General)}";
        }

        return e.Amount >= 0 && (WileKind)e.Value is WileKind.Provoke or WileKind.Unrest ? $" ({FactionName(world, e.Amount)})" : string.Empty;
    }

    private static string MissionText(CampaignWorld world, CampaignEvent e) => (MissionKind)e.Value switch
    {
        MissionKind.HuntOutlaws => $"scatter {ArmyLabel(world, e.ArmyA)} near {world.RegionData(e.Region).Names.En}",
        MissionKind.DriveOut => $"drive the invaders out of {world.RegionData(e.Region).Names.En}",
        MissionKind.Courier => $"carry word to {world.RegionData(e.Region).Names.En}",
        MissionKind.Escort => $"escort a party to {world.RegionData(e.Region).Names.En}",
        MissionKind.Introduce => $"bring {PersonName(world, e.CharacterB)} to court",
        _ => $"take {world.RegionData(e.Region).Names.En}",
    };

    private static string ItemName(CampaignWorld world, int itemId) => world.ItemById(itemId) is { } item ? world.ItemDefOf(item).Names.En : "an item";

    private static string MonsterName(CampaignWorld world, int index) =>
        index >= 0 && index < world.MonsterDefs.Count ? $"the {world.MonsterDefs[index].Names.En}" : "a beast";

    private static string RivalName(CampaignWorld world, int index) =>
        index >= 0 && index < world.CardRivalDefs.Count ? $"the {world.CardRivalDefs[index].Names.En.Replace("The ", string.Empty, StringComparison.Ordinal)}" : "a card player";

    private static string TreasureName(CampaignWorld world, int index) =>
        index >= 0 && index < world.TreasureDefs.Count ? world.TreasureDefs[index].Names.En : "a treasure";

    private static string DojoName(CampaignWorld world, int index) =>
        index >= 0 && index < world.DojoDefs.Count ? world.DojoDefs[index].Names.En : "a training hall";

    private static string PoemName(CampaignWorld world, int index) =>
        index >= 0 && index < world.PoemDefs.Count ? world.PoemDefs[index].Names.En : "a poem";

    private static string CampGameName(CampaignWorld world, int index) =>
        index >= 0 && index < world.CampGameDefs.Count ? $"a {world.CampGameDefs[index].Names.En.ToLowerInvariant()}" : "a camp game";

    private static string KindnessName(CampaignWorld world, int index) =>
        index >= 0 && index < world.KindnessDefs.Count ? world.KindnessDefs[index].Names.En : "a good turn";

    private static string RiteName(CampaignWorld world, int index) =>
        index >= 0 && index < world.RiteDefs.Count ? world.RiteDefs[index].Names.En : "a memorial rite";

    private static string RevelName(CampaignWorld world, int index) =>
        index >= 0 && index < world.RevelDefs.Count ? world.RevelDefs[index].Names.En : "a victory feast";

    private static string ProclamationName(CampaignWorld world, int index) =>
        index >= 0 && index < world.ProclamationDefs.Count ? world.ProclamationDefs[index].Names.En : "a proclamation";

    private static string WrestlerName(CampaignWorld world, int index) =>
        index >= 0 && index < world.WrestlerDefs.Count ? world.WrestlerDefs[index].Names.En : "the champion";

    private static string FowlName(CampaignWorld world, int index) =>
        index >= 0 && index < world.FowlDefs.Count ? world.FowlDefs[index].Names.En : "market";

    private static string DojoAbilityName(CampaignWorld world, int index) =>
        index >= 0 && index < world.DojoDefs.Count ? world.DojoDefs[index].Ability : "ability";

    private static string QuarryName(CampaignWorld world, int index) =>
        index >= 0 && index < world.QuarryDefs.Count ? $"the {world.QuarryDefs[index].Names.En.ToLowerInvariant()}" : "the quarry";

    private static string OmenName(CampaignWorld world, int index) =>
        index >= 0 && index < world.OmenDefs.Count ? $"\"{world.OmenDefs[index].Names.En}\"" : "a fortune";

    private static string BreedName(CampaignWorld world, int index) =>
        index >= 0 && index < world.BreedDefs.Count ? world.BreedDefs[index].Names.En : "unknown";

    private static string WantedName(CampaignWorld world, int index) =>
        index >= 0 && index < world.WantedDefs.Count ? $"\"{world.WantedDefs[index].Names.En}\"" : "a wanted notice";

    private static string StoryName(CampaignWorld world, int index) =>
        index >= 0 && index < world.StoryDefs.Count ? $"\"{world.StoryDefs[index].Names.En}\"" : "an old story";

    private static string FeastName(CampaignWorld world, int index) =>
        index >= 0 && index < world.FeastDefs.Count ? $"a {world.FeastDefs[index].Names.En}" : "a feast";

    private static string FeastToast(CampaignWorld world, int index) =>
        index >= 0 && index < world.FeastDefs.Count ? world.FeastDefs[index].Toast.En : "To us!";

    private static string IncidentName(CampaignWorld world, int index) =>
        index >= 0 && index < world.FeastIncidentDefs.Count ? world.FeastIncidentDefs[index].Names.En.ToLowerInvariant() : "a stir";

    private static string FestivalName(CampaignWorld world, int index) =>
        index >= 0 && index < world.FestivalDefs.Count ? $"the {world.FestivalDefs[index].Names.En}" : "a festival";

    private static string OathName(CampaignWorld world, int index) =>
        index >= 0 && world.Content.Oaths.ElementAtOrDefault(index) is { } oath ? $"the {oath.Names.En}" : "an oath";

    private static string FactionName(CampaignWorld world, int faction) =>
        faction >= 0 && faction < world.Factions.Count ? world.Factions[faction].Names.En : "nobody";

    private static string PeopleName(CampaignWorld world, int people) =>
        people >= 0 && people < world.PeopleCount ? world.FolkOf(people).Names.En : "unknown";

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
            : string.Create(CultureInfo.InvariantCulture, $"{Flag(world, army)} {Kind(army)} {armyId}");
    }

    /// <summary>Whose an army is: its court's, an outlaw band's or its captain's.</summary>
    private static string Flag(CampaignWorld world, Army army)
    {
        if (army.Outlaw)
        {
            return army.General >= 0 ? $"{PersonName(world, army.General)}'s outlaw" : "outlaw";
        }

        if (army.Free)
        {
            string captain = PersonName(world, army.General);
            return army.Employer >= 0 ? $"{captain}'s (hired by {FactionName(world, army.Employer)})" : $"{captain}'s";
        }

        return FactionName(world, army.Faction);
    }

    private static string Kind(Army army) => army.Militia ? "militia" : army.Free ? "band" : "army";

    private static string ArmyName(CampaignWorld world, int armyId)
    {
        Army? army = world.ArmyById(armyId);
        if (army is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"army {armyId}");
        }

        string men = army.Strength == 1 ? "1 man" : string.Create(CultureInfo.InvariantCulture, $"{army.Strength} men");
        return string.Create(CultureInfo.InvariantCulture, $"{Flag(world, army)} {Kind(army)} {armyId} ({men})");
    }
}

/// <summary>What a headless campaign ended with: the hash, how long it ran and what each faction holds.</summary>
public sealed record HeadlessCampaignResult(ulong Hash, int Ticks, int Battles, int Captures, IReadOnlyList<int> RegionsOwned, int ArmiesAlive)
{
    /// <summary>Wall-clock time spent fighting the battles headless.</summary>
    public long BattleMilliseconds { get; init; }

    /// <summary>Average wall-clock cost of one map tick (the AI thinking plus the campaign step), in microseconds.</summary>
    public long MapMicrosecondsPerTick { get; init; }

    /// <summary>The world as the run left it.</summary>
    public CampaignWorld? World { get; init; }
    /// <summary>The life's works carried and fulfilled when the run ended.</summary>
    public string LifeWorks { get; init; } = string.Empty;
}
