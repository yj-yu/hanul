using System.Linq;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The hero's line: a played hero's death hands the story to the eldest grown child (else spouse, sibling, sworn kin)
/// with the purse, home and bag, and ends it when nobody can follow; the hand-over hashes alike in two worlds.
/// </summary>
public sealed class CampaignHeroLineTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroWithGrownKinIsSucceededByTheEldestChildWhoInheritsPurseAndHome()
    {
        ulong hash1 = Run(out _);
        ulong hash2 = Run(out _);
        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void AHeroWithNobodyToFollowEndsTheLine()
    {
        var setup = new HeroSetup
        {
            GivenName = "서리", FamilyName = "달내", Culture = Cheonwon, Sex = Sex.Female, Age = 19,
            Abilities = new[] { 70, 45, 55, 30, 50 }, TraitA = CharacterTrait.Brave, TraitB = CharacterTrait.Wanderer,
        };
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 51, Hanmoe, Cheonwon).WithHero(setup)));
        CampaignWorld world = simulation.World;
        Character hero = world.CharacterById(world.CreatedHero)!;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        Assert.Equal(-1, world.HeirOf(hero));

        world.Die(hero, world.Day, CampaignEventKind.CharacterDied, hero.Faction);
        Assert.False(world.IsHero(hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeroLineEnded && e.CharacterA == hero.Id);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.HeirSucceeded);
        simulation.Step();
        WorldInvariants.Check(world, world.Day);
    }

    private static ulong Run(out int heirId)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;

        // A grown person with a grown child, the eldest of whom is the heir.
        Character? parent = null;
        foreach (Character person in world.People)
        {
            if (person.IsAlive && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Ruler) && person.IsAdultAt(world.Day, world.DaysPerYear)
                && world.People.Any(c => c.IsAlive && (c.Father == person.Id || c.Mother == person.Id) && c.IsAdultAt(world.Day, world.DaysPerYear) && c.Post != CharacterPost.Child))
            {
                parent = person;
                break;
            }
        }

        Assert.NotNull(parent);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(parent!.Id), Sequence = 0, CharacterId = parent.Id, Needs = true });
        simulation.Step();
        parent.Silver = 77;
        world.DailyOf(parent.Id)!.Rations = 3;
        heirId = world.HeirOf(parent);
        Assert.True(heirId >= 0, "no heir found");
        Character heir = world.CharacterById(heirId)!;
        Assert.True(heir.Father == parent.Id || heir.Mother == parent.Id, "the heir is not a child of the hero");
        foreach (Character child in world.People)
        {
            if (child.IsAlive && (child.Father == parent.Id || child.Mother == parent.Id) && child.IsAdultAt(world.Day, world.DaysPerYear) && child.Post != CharacterPost.Child)
            {
                Assert.True(child.BirthDay >= heir.BirthDay, "a younger child was chosen over an elder");
            }
        }

        // A companion of the hero's goes over to the heir with the story.
        Character companion = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != parent.Id && p.Id != heir.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
        companion.Post = CharacterPost.Companion;
        companion.Follows = parent.Id;
        companion.Loyalty = 50;

        int heirSilver = heir.Silver;
        int home = world.DailyOf(parent.Id)!.Home;
        world.Die(parent, world.Day, CampaignEventKind.CharacterDied, parent.Faction);
        Assert.False(world.IsHero(parent.Id));
        Assert.True(world.IsHero(heir.Id));
        Assert.Equal(heirSilver + 77, heir.Silver);
        Assert.Equal(0, parent.Silver);
        DailyRecord days = world.DailyOf(heir.Id)!;
        Assert.Equal(home, days.Home);
        Assert.Equal(3, days.Rations);
        Assert.Equal(heir.Id, companion.Follows);
        Assert.Equal(CharacterPost.Companion, companion.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeirSucceeded && e.CharacterA == heir.Id && e.CharacterB == parent.Id && e.Amount == 1);

        // The heir lives the daily life from here and the world keeps its shape.
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3; i++)
        {
            simulation.Step();
        }

        Assert.True(days.Meals + days.Nights > 0, "the heir neither ate nor slept");
        WorldInvariants.Check(world, world.Day);
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
