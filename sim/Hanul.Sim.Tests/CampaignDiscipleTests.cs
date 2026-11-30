using System.Linq;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Disciples: taken from the company, taught a step a day, and in line after children and spouse.</summary>
public sealed class CampaignDiscipleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroTeachesTheDiscipleTheyTookFromTheirCompanyAStepADay()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 54, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post is CharacterPost.General or CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Army < 0);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int sequence = 0;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, Needs = true });
        simulation.Step();

        Character pupil = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        Assert.Equal("post", world.DiscipleObstacle(hero, pupil));
        pupil.Post = CharacterPost.Companion;
        pupil.Follows = hero.Id;
        pupil.Region = hero.Region;
        pupil.Loyalty = 50;
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            pupil.Set((Ability)a, hero.Get((Ability)a));
        }

        hero.Set(Ability.Wisdom, 70);
        pupil.Set(Ability.Wisdom, 40);
        Assert.Equal("pupils", world.TeachObstacle(hero));
        Assert.Null(world.DiscipleObstacle(hero, pupil));

        int regard = pupil.RelationWith(hero.Id);
        simulation.Submit(new TakeDiscipleCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = pupil.Id });
        simulation.Step();
        Assert.Equal(new[] { pupil.Id }, world.DisciplesOf(hero.Id));
        Assert.Equal(hero.Id, world.MasterOf(pupil.Id));
        Assert.Equal(regard + CampaignWorld.DiscipleRegard, pupil.RelationWith(hero.Id));
        Assert.Equal("disciple", world.DiscipleObstacle(hero, pupil));
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.TookDisciple && d.Subject == pupil.Id);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.DiscipleTaken && e.CharacterA == hero.Id && e.CharacterB == pupil.Id && e.Amount == 1);

        Assert.Null(world.TeachObstacle(hero));
        int wisdom = pupil.Get(Ability.Wisdom);
        int fatigue = world.DailyOf(hero.Id)!.Fatigue;
        simulation.Submit(new TeachCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(wisdom + 1, pupil.Get(Ability.Wisdom));
        Assert.Equal(fatigue + CampaignWorld.TeachFatigue, world.DailyOf(hero.Id)!.Fatigue);
        Assert.Equal("taught", world.TeachObstacle(hero));
        CampaignEvent taught = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.Taught && e.CharacterA == hero.Id);
        Assert.Equal((int)Ability.Wisdom, taught.Value);
        Assert.Equal(1, taught.Amount);

        // A second lesson the same day does nothing; the save keeps the school.
        simulation.Submit(new TeachCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++ });
        simulation.Step();
        Assert.Equal(wisdom + 1, pupil.Get(Ability.Wisdom));
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 54, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(new[] { pupil.Id }, copy.DisciplesOf(hero.Id));
        Assert.Equal(world.Day, copy.DailyOf(hero.Id)!.TaughtDay);
        var one = new StateHasher();
        world.WriteHash(one);
        var two = new StateHasher();
        copy.WriteHash(two);
        Assert.Equal(one.Finish(), two.Finish());
    }

    [Fact]
    public void TheFirstDiscipleInheritsAfterChildrenAndSpouseAndMayBeNamedSuccessor()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 55, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post is CharacterPost.General or CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Army < 0
            && p.Spouse < 0 && p.Sworn.Count == 0 && !world.People.Any(c => c.IsAlive && (c.Father == p.Id || c.Mother == p.Id)));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int sequence = 0;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        int custom = world.HeirOf(hero);

        Character first = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character second = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.Id != first.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        foreach (Character pupil in new[] { first, second })
        {
            pupil.Post = CharacterPost.Companion;
            pupil.Follows = hero.Id;
            pupil.Region = hero.Region;
            pupil.Loyalty = 50;
            simulation.Submit(new TakeDiscipleCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = pupil.Id });
            simulation.Step();
        }

        Assert.Equal(new[] { first.Id, second.Id }, world.DisciplesOf(hero.Id));
        Assert.NotEqual(custom, first.Id);
        Assert.Equal(first.Id, world.HeirOf(hero));

        // A disciple who has parted ways still stands in the school's line and may be named outright.
        first.Post = CharacterPost.Drifter;
        first.Follows = -1;
        Assert.Equal(first.Id, world.HeirOf(hero));
        Assert.Null(world.SuccessorObstacle(hero, second));
        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = second.Id });
        simulation.Step();
        Assert.Equal(second.Id, world.HeirOf(hero));
        Assert.Equal("post", world.DiscipleObstacle(hero, first));
        WorldInvariants.Check(world, world.Day);
    }
}
