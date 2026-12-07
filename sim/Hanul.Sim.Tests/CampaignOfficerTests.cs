using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Officers: court members bound to a general ride to war beside them, strengthen them, and share the fight.</summary>
public sealed class CampaignOfficerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AFriendOfTheGeneralAtWarRidesOutBesideThemAndFollowsTheArmy()
    {
        Simulation<CampaignWorld> simulation = Border(71);
        CampaignWorld world = simulation.World;
        (Army army, Character general, Character friend) = Pair(world);
        friend.ChangeRelation(general.Id, 100);
        var events = new List<CampaignEvent>();
        for (int day = 0; day < 20 && !world.IsOfficer(friend); day++)
        {
            friend.Region = world.RegionOf(army);
            StepDays(simulation, 1, events);
        }

        Assert.True(world.IsOfficer(friend), "a friend of the general never rode out");
        Assert.Same(army, world.OfficerArmyOf(friend));
        Assert.Contains(world.OfficersOf(army), o => o.Id == friend.Id);
        Assert.Contains(events, e => e.Kind == CampaignEventKind.OfficerJoined && e.CharacterA == friend.Id && e.CharacterB == general.Id && e.ArmyA == army.Id);
        Assert.Contains(world.SoulOf(friend.Id)!.Memories, m => m.Kind == MemoryKind.RodeWith && m.Other == general.Id);

        // Wherever the army goes, the officer is there.
        for (int day = 0; day < 10 && army.IsAlive && world.IsOfficer(friend); day++)
        {
            StepDays(simulation, 1, events);
            if (world.IsOfficer(friend))
            {
                Assert.Equal(world.RegionOf(army), world.LocationOf(friend));
            }
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACalledOfficerStrengthensTheGeneralAndCanBeSentHome()
    {
        Simulation<CampaignWorld> simulation = Border(72);
        CampaignWorld world = simulation.World;
        (Army army, Character general, Character person) = Pair(world);
        person.Set(Ability.Valour, 90);
        person.Set(Ability.Command, 90);
        person.Region = world.RegionOf(army);
        GeneralStats before = world.GeneralStatsFor(army);
        int sequence = 0;
        simulation.Submit(new CallOfficerCommand { Tick = world.Tick, PlayerId = army.Faction, Sequence = sequence++, ArmyId = army.Id, CharacterId = person.Id });
        simulation.Step();
        Assert.True(world.IsOfficer(person), world.OfficerObstacle(army, person) ?? "not taken on");
        GeneralStats after = world.GeneralStatsFor(army);
        Assert.True(after.Attack > before.Attack, $"attack {before.Attack} -> {after.Attack}");
        Assert.True(after.Hp > before.Hp, $"hp {before.Hp} -> {after.Hp}");
        Assert.Equal("already", world.OfficerObstacle(army, person));

        // Another court cannot call them.
        simulation.Submit(new CallOfficerCommand { Tick = world.Tick, PlayerId = 1 - army.Faction, Sequence = sequence++, ArmyId = army.Id, CharacterId = person.Id, Dismiss = true });
        simulation.Step();
        Assert.True(world.IsOfficer(person));

        simulation.Submit(new CallOfficerCommand { Tick = world.Tick, PlayerId = army.Faction, Sequence = sequence++, ArmyId = army.Id, CharacterId = person.Id, Dismiss = true });
        simulation.Step();
        Assert.False(world.IsOfficer(person));
        Assert.Equal(before.Attack, world.GeneralStatsFor(army).Attack);
    }

    [Fact]
    public void OfficersSurviveASaveAndLoadAndChangeTheHash()
    {
        Simulation<CampaignWorld> simulation = Border(73);
        CampaignWorld world = simulation.World;
        (Army army, _, Character person) = Pair(world);
        person.Region = world.RegionOf(army);
        simulation.Submit(new CallOfficerCommand { Tick = world.Tick, PlayerId = army.Faction, Sequence = 0, ArmyId = army.Id, CharacterId = person.Id });
        simulation.Step();
        Assert.True(world.IsOfficer(person));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 73, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.True(restored.IsOfficer(restored.CharacterById(person.Id)!));
        restored.SoulOf(person.Id)!.Officer = -1;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void OfficersWhoFightBesideTheirGeneralRememberItAndGrowCloser()
    {
        for (ulong seed = 80; seed < 86; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
            int sequence = 0;
            int calls = 1 << 24; // the courts' own AI numbers its orders from zero
            var officers = new HashSet<(int Officer, int General)>();
            for (int ran = 0; ran < 60 * CampaignWorld.TicksPerDay; ran++)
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

                // Every general of either court takes on whoever stands with them.
                if (ran % CampaignWorld.TicksPerDay == 0)
                {
                    foreach (Army army in world.Armies.Where(a => a.IsAlive && a.General >= 0 && !a.Militia && !a.Free && a.State != ArmyState.InBattle).ToList())
                    {
                        foreach (Character person in world.People.Where(p => world.OfficerObstacle(army, p) is null).Take(2).ToList())
                        {
                            simulation.Submit(new CallOfficerCommand { Tick = world.Tick, PlayerId = army.Faction, Sequence = calls++, ArmyId = army.Id, CharacterId = person.Id });
                        }
                    }
                }

                simulation.Step();
                foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.OfficerJoined))
                {
                    officers.Add((e.CharacterA, e.CharacterB));
                }

                if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
                {
                    WorldInvariants.Check(world, world.Day);
                }

                foreach ((int officerId, int generalId) in officers)
                {
                    Soul soul = world.SoulOf(officerId)!;
                    if (soul.Memories.Any(m => m.Kind == MemoryKind.FoughtBeside && m.Other == generalId))
                    {
                        Character officer = world.CharacterById(officerId)!;
                        Character general = world.CharacterById(generalId)!;
                        Assert.Contains(world.OpinionParts(officer, general), p => p.Reason == OpinionReason.Comrades && p.Value > 0);
                        Assert.True(officer.Battles >= 1);
                        Assert.Contains(world.SoulOf(generalId)!.Memories, m => m.Kind == MemoryKind.FoughtBeside && m.Other == officerId);
                        return;
                    }
                }
            }
        }

        Assert.Fail("six border wars and no officer ever fought beside their general");
    }

    [Fact]
    public void AFieldVacancyCanGoToARespectedVeteranOfThatFront()
    {
        Simulation<CampaignWorld> simulation = Border(90);
        CampaignWorld world = simulation.World;
        (Army army, Character general, _) = Pair(world);
        int faction = army.Faction;
        int seat = world.CapitalOf(faction);
        army.Node = seat;
        foreach (int region in Enumerable.Range(0, world.RegionCount))
        {
            if (region != seat && world.Regions[region].Owner == faction)
            {
                world.Regions[region].Owner = -1;
            }
        }

        Character[] court = world.People.Where(person => person.Faction == faction && person.Post == CharacterPost.Courtier
            && world.CanAppoint(faction, person, CharacterPost.General, army.Id)).ToArray();
        Assert.True(court.Length >= 2);
        Character novice = court[0];
        Character veteran = court[1];
        foreach (Character person in court)
        {
            person.Set(Ability.Valour, 0);
            person.Set(Ability.Command, 0);
            person.Loyalty = 50;
            person.Relations.Clear();
        }
        novice.Set(Ability.Valour, 52);
        novice.Set(Ability.Command, 52);
        veteran.Set(Ability.Valour, 47);
        veteran.Set(Ability.Command, 47);
        veteran.Region = seat;
        general.Region = seat;
        general.Army = -1;
        army.General = -1;

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!
            .SetValue(world, CampaignAi.CourtHour * CampaignWorld.TicksPerHour);
        Assert.Equal(novice.Id, Nominate().CharacterId);

        veteran.Battles = 4;
        veteran.Victories = 1;
        veteran.ChangeRelation(world.RulerOf(faction)!.Id, 40);
        world.SoulOf(veteran.Id)!.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, general.Id, seat, 1));
        FieldCommandAssessment assessment = world.AssessFieldCommand(army, veteran);
        Assert.Equal(8, assessment.LocalExperience);
        Assert.Equal(2, assessment.Trust);
        Assert.True(assessment.Total > world.AssessFieldCommand(army, novice).Total);

        AppointCommand selection = Nominate();
        Assert.Equal(veteran.Id, selection.CharacterId);
        world.Advance([selection]);
        Assert.Equal(veteran.Id, army.General);
        Assert.Equal(army.Id, veteran.Army);
        Assert.Contains(world.Events, entry => entry.Kind == CampaignEventKind.CharacterAppointed
            && entry.ArmyA == army.Id && entry.CharacterA == veteran.Id);

        AppointCommand Nominate() => Assert.Single(new CampaignAi(faction, faction).Think(world).OfType<AppointCommand>(),
            command => command.Post == CharacterPost.General && command.Target == army.Id);
    }

    /// <summary>A faction army with a living general, and a free court member of the same court to stand beside it.</summary>
    private static (Army Army, Character General, Character Person) Pair(CampaignWorld world)
    {
        foreach (Army army in world.Armies)
        {
            if (!army.IsAlive || army.Militia || army.Free || army.Faction < 0 || world.CharacterById(army.General) is not { IsAlive: true } general)
            {
                continue;
            }

            Character? person = world.People.FirstOrDefault(p => p.IsAlive && p.Faction == army.Faction && p.Id != general.Id
                && p.Post == CharacterPost.Courtier && p.Army < 0 && p.Governs < 0 && p.HeldBy < 0 && p.Follows < 0
                && p.IsAdultAt(world.Day, world.DaysPerYear) && !world.IsHero(p.Id));
            if (person is not null)
            {
                Assert.True(world.AtWarWithAnyone(army.Faction), "the border courts are not at war");
                return (army, general, person);
            }
        }

        throw new InvalidOperationException("no army with a general and a free courtier");
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days, List<CampaignEvent>? events)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
            events?.AddRange(simulation.World.Events);
            simulation.World.ClearEvents();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
