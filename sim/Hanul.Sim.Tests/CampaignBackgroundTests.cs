using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Backgrounds of the road: every drifter starts with one that fits what they are best at, it shifts their fee, wage
/// and goodwill and decides what grows with their victories, it is kept once given, and it survives save, load and hashing.
/// </summary>
public sealed class CampaignBackgroundTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryAbilityHasABackgroundAndEveryDrifterStartsWithOneThatFits()
    {
        foreach (Ability ability in Enum.GetValues<Ability>())
        {
            Assert.Contains(Content.Value.Backgrounds, b => b.Growth == ability.ToString().ToLowerInvariant());
        }

        CampaignWorld world = Border(81);
        List<Character> drifters = world.People.Where(p => p.Post == CharacterPost.Drifter).ToList();
        Assert.NotEmpty(drifters);
        foreach (Character drifter in drifters)
        {
            BackgroundDef background = world.BackgroundOf(drifter)!;
            Assert.Equal(drifter.BestAbility(), world.GrowthOf(drifter));
            Assert.NotNull(background);
        }

        Assert.True(drifters.Select(d => d.Background).Distinct().Count() > 2, "every drifter came from the same place");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ABackgroundIsKeptOnceGivenEvenWhenTheBestAbilityChanges()
    {
        CampaignWorld world = Border(82);
        Character drifter = world.People.First(p => p.Post == CharacterPost.Drifter);
        ContentId first = drifter.Background!.Value;
        Ability other = drifter.BestAbility() == Ability.Charm ? Ability.Valour : Ability.Charm;
        drifter.Set(other, Character.MaxAbility);
        Assert.Equal(first, world.AssignBackground(drifter)!.Id);
        Assert.Equal(first, drifter.Background);
    }

    [Fact]
    public void TheBackgroundShiftsFeeWageAndGoodwill()
    {
        CampaignWorld world = Border(83);
        Character hero = world.People.First(p => p.Post == CharacterPost.Drifter);
        Character person = world.People.First(p => p.Post == CharacterPost.Drifter && p.Id != hero.Id);
        int baseFee = CampaignWorld.CompanionFee(hero, person);
        foreach (BackgroundDef def in Content.Value.Backgrounds)
        {
            person.Background = def.Id;
            Assert.Equal(Math.Max(1, baseFee * (100 + def.FeePercent) / 100), world.HireFee(hero, person));
            Assert.Equal(Math.Max(1, world.WageOf(hero) + def.Wage), world.WageOf(hero, person));
            Assert.Equal(CampaignWorld.CompanionStartingLoyalty + def.Loyalty, world.StartingLoyaltyOf(person));
        }

        person.Background = null;
        Assert.Equal(baseFee, world.HireFee(hero, person));
        Assert.Equal(world.WageOf(hero), world.WageOf(hero, person));
        Assert.Equal(Ability.Valour, world.GrowthOf(person));
    }

    [Fact]
    public void BackgroundsSurviveSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 84, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character courtier = world.People.First(p => p.Post == CharacterPost.Courtier);
        Assert.Null(courtier.Background);
        world.AssignBackground(courtier);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 2; i++)
        {
            simulation.Step();
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(courtier.Background, restored.CharacterById(courtier.Id)!.Background);

        restored.CharacterById(courtier.Id)!.Background = null;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
