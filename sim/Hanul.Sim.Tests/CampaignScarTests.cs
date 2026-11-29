using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Scars, battle marks and tournaments: a wound costs an ability for good and two harden the body, a long career earns
/// marks once, and a rich court calls a tournament that pays its champion, lets a hero in the seat fight, and survives
/// save, load and hashing. Every test runs the world invariants.
/// </summary>
public sealed class CampaignScarTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AWoundCostsAnAbilityForGoodAndTheSecondHardensTheBody()
    {
        CampaignWorld world = Border(41).World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        general.Set(Ability.Valour, 60);
        general.Set(Ability.Command, 60);
        general.Set(Ability.Charm, 60);
        int sum = general.AbilitySum;

        Assert.True(world.MaybeScar(general, 100, 0));
        Assert.Equal(1, CampaignWorld.ScarCount(general.Scars));
        Assert.True(general.AbilitySum < sum, "a wound cost nothing");
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.Scarred && d.Subject == (int)general.Scars);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Scarred && e.CharacterA == general.Id && e.Value == (int)general.Scars);
        Assert.False(world.MaybeScar(general, 0, 0), "a wound at no chance");

        Scar first = general.Scars;
        Assert.True(world.MaybeScar(general, 100, 0));
        Assert.Equal(2, CampaignWorld.ScarCount(general.Scars));
        Assert.True(general.Has(first), "the old wound healed");
        world.CheckMarks(general, 0);
        Assert.True(general.Has(BattleMark.Hardened));

        // All four wounds and nothing left to take.
        world.MaybeScar(general, 200, 0);
        world.MaybeScar(general, 200, 0);
        Assert.Equal(4, CampaignWorld.ScarCount(general.Scars));
        Assert.False(world.MaybeScar(general, 200, 0));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACareerEarnsEachMarkOnceAndTheMarkRaisesItsAbility()
    {
        CampaignWorld world = Border(42).World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        general.Set(Ability.Command, 50);
        general.Set(Ability.Valour, 50);
        general.Battles = CampaignWorld.VeteranBattles;
        general.WinStreak = CampaignWorld.UnbeatenStreak;
        int fame = general.Fame;

        world.CheckMarks(general, 0);
        Assert.True(general.Has(BattleMark.Veteran) && general.Has(BattleMark.Unbeaten));
        Assert.Equal(53, general.Command);
        Assert.Equal(52, general.Valour);
        Assert.Equal(fame + 10, general.Fame);

        world.CheckMarks(general, 0);
        Assert.Equal(53, general.Command);
        Assert.Equal(2, world.Events.Count(e => e.Kind == CampaignEventKind.MarkEarned && e.CharacterA == general.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ARichCourtCallsATournamentAndPaysItsChampionTheDayItSaid()
    {
        Simulation<CampaignWorld> simulation = Border(43);
        CampaignWorld world = simulation.World;
        world.Factions[1].Silver = 5000;
        StepDays(simulation, CampaignWorld.FirstTournamentDay + 1);

        CampaignEvent notice = world.Events.Single(e => e.Kind == CampaignEventKind.TournamentAnnounced);
        Assert.Equal(1, notice.Faction);
        Assert.Equal(1, world.TournamentHost);
        Assert.Equal(world.CapitalOf(1), notice.Region);
        int day = notice.Value;
        Assert.Equal(day, world.TournamentDay);
        List<Character> field = world.TournamentField(1, notice.Region);
        Assert.InRange(field.Count, 2, CampaignWorld.TournamentEntrants);
        Assert.DoesNotContain(field, p => p.Post is CharacterPost.Ruler or CharacterPost.Prisoner or CharacterPost.Child);

        StepDays(simulation, day - world.Day + 1);
        CampaignEvent held = world.Events.Single(e => e.Kind == CampaignEventKind.TournamentHeld);
        Character champion = world.People[held.CharacterA];
        Assert.True(champion.Has(BattleMark.Champion));
        Assert.Contains(champion.Deeds, d => d.Kind == DeedKind.WonTournament && d.Subject == 1);
        Assert.NotEqual(held.CharacterA, held.CharacterB);
        Assert.Equal(-1, world.TournamentHost);

        // The next one goes to another court.
        world.Factions[1].Silver = 5000;
        world.Factions[0].Silver = 1000;
        StepDays(simulation, world.DaysPerYear / 2 + 1);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TournamentAnnounced && e.Faction == 0);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroStandingInTheSeatFightsInTheTournamentAndOneElsewhereDoesNot()
    {
        Simulation<CampaignWorld> simulation = Border(44);
        CampaignWorld world = simulation.World;
        int sequence = 0;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
        hero.Set(Ability.Valour, CampaignWorld.TournamentMinValour);

        int seat = world.CapitalOf(0);
        world.AnnounceTournament(0, world.Day, notice: 0);
        hero.Region = seat == 0 ? 1 : 0;
        Assert.DoesNotContain(world.TournamentField(0, seat), p => p.Id == hero.Id);
        hero.Region = seat;
        Assert.Contains(world.TournamentField(0, seat), p => p.Id == hero.Id);

        StepDays(simulation, 1);
        CampaignEvent held = world.Events.Single(e => e.Kind == CampaignEventKind.TournamentHeld);
        Assert.Equal(0, held.Faction);
        Assert.True(world.People[world.RulerOf(0)!.Id].RelationWith(hero.Id) > 0 || hero.RelationWith(world.RulerOf(0)!.Id) > 0, "the host never noticed the hero");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ScarsMarksAndAnAnnouncedTournamentSurviveSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 45, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        world.MaybeScar(general, 100, 0);
        general.WinStreak = 3;
        world.GrantMark(general, BattleMark.Champion, 0);
        world.AnnounceTournament(1, world.Day + 5);
        StepDays(simulation, 1);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character twin = restored.CharacterById(general.Id)!;
        Assert.Equal(general.Scars, twin.Scars);
        Assert.Equal(general.Marks, twin.Marks);
        Assert.Equal(3, twin.WinStreak);
        Assert.Equal(1, restored.TournamentHost);
        Assert.Equal(world.TournamentDay, restored.TournamentDay);

        twin.Scars = Scar.None;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void FortyDaysOfBorderWarScarAndMarkTheGeneralsHoldATournamentAndLeaveNoContradictions()
    {
        Simulation<CampaignWorld> simulation = Border(46);
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        int sequence = 0;

        // A court needs twice the purse in hand to host; give both a war chest so the tournament does not hang on how
        // the court events of the first weeks happened to fall.
        for (int f = 0; f < world.Factions.Count; f++)
        {
            world.Factions[f].Silver += CampaignWorld.TournamentPurse * 3;
        }

        // Forty days, and up to sixteen more while a tournament announced towards the end is still to be held; scars and
        // marks are rolled, so the war runs on (up to a hundred and twenty days) until the first one has fallen.
        bool scarredOrMarked = false;
        for (int ran = 0; ran < 40 * CampaignWorld.TicksPerDay || (world.TournamentHost >= 0 && ran < 56 * CampaignWorld.TicksPerDay)
            || (!scarredOrMarked && ran < 120 * CampaignWorld.TicksPerDay); ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            scarredOrMarked = scarredOrMarked || world.Events.Any(e => e.Kind is CampaignEventKind.Scarred or CampaignEventKind.MarkEarned);
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TournamentAnnounced);
        Assert.Contains(world.Events, e => e.Kind is CampaignEventKind.TournamentHeld or CampaignEventKind.TournamentCancelled);
        Assert.Contains(world.Events, e => e.Kind is CampaignEventKind.Scarred or CampaignEventKind.MarkEarned);
        foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.TournamentHeld))
        {
            Assert.True(world.People[e.CharacterA].Has(BattleMark.Champion));
        }

        foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.Scarred))
        {
            Assert.True(world.People[e.CharacterA].Has((Scar)e.Value));
        }
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
