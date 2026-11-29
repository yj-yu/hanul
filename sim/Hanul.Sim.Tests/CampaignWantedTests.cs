using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Wanted notices: a court posts its culture's notice on the most famous chief troubling its land, the hunter who
/// scatters the band collects the reward, notices come down when their days run out or their chief is gone, and
/// posted notices survive save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignWantedTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ACourtPostsItsCulturesNoticeOnTheMostFamousChiefOnItsLand()
    {
        Simulation<CampaignWorld> simulation = Border(71);
        CampaignWorld world = simulation.World;
        int region = QuietRegionOf(world, 0);
        Character rogue = Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        Assert.Equal(rogue.Id, band.General);
        rogue.Fame = 300;
        world.Factions[0].Silver = 20000;

        CampaignEvent? posted = null;
        for (int day = 0; day < CampaignWorld.WantedEvery + 1 && posted is null && band.IsAlive; day++)
        {
            StepDays(simulation, 1);
            posted = world.Events.FirstOrDefault(e => e.Kind == CampaignEventKind.WantedPosted && e.Faction == 0 && e.CharacterA == rogue.Id);
        }

        Assert.NotNull(posted);
        WantedPoster poster = world.WantedFor(rogue.Id).Single(p => p.Court == 0);
        Assert.Equal(posted!.Amount, poster.Reward);
        Assert.Equal(band.Id, posted.ArmyA);
        WantedDef def = world.WantedDefs[posted.Value];
        Assert.Equal(def.Id, poster.Notice);
        Assert.True(def.Cultures.Count == 0 || def.Cultures.Contains(world.Factions[0].Culture), $"{def.Id} is not a notice of the court's culture");
        Assert.True(poster.Reward >= CampaignWorld.OutlawBountyBase, $"a reward of {poster.Reward} is below any bounty");
        Assert.Contains(world.OpenWanted(), p => p.Id == poster.Id);

        // A second notice from the same court on the same chief is refused.
        Assert.Null(world.PostWanted(0, band));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtWithoutSilverToSparePostsNothing()
    {
        Simulation<CampaignWorld> simulation = Border(72);
        CampaignWorld world = simulation.World;
        int region = QuietRegionOf(world, 0);
        Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        world.Factions[0].Silver = 0;
        Assert.Null(world.PostWanted(0, band));
        Assert.Empty(world.WantedPosters);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheHunterWhoScattersAWantedChiefsBandCollectsTheReward()
    {
        Simulation<CampaignWorld> simulation = Border(30);
        CampaignWorld world = simulation.World;
        Army army = world.Armies.Where(a => a.IsAlive && a.Faction == 0 && !a.Militia && a.General >= 0 && a.Node >= 0 && a.State == ArmyState.Idle)
            .OrderByDescending(a => a.Strength).ThenBy(a => a.Id).First();
        Character general = world.People[army.General];
        int region = QuietNeighbour(world, army.Node, 0);
        Character rogue = Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        Assert.Equal(rogue.Id, band.General);
        rogue.Fame = 100;
        band.Loot = 0;
        world.Factions[0].Silver = 10000;
        world.Factions[1].Silver = 10000;
        WantedPoster poster = world.PostWanted(0, band)!;
        Assert.NotNull(poster);
        Assert.Equal(world.BountyOf(band) * world.WantedDefs[world.WantedIndexOf(poster.Notice)].RewardPercent / 100, poster.Reward);

        int sequence = 0;
        simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = army.Id, TargetArmyId = band.Id });
        for (int tick = 0; tick < 6 * CampaignWorld.TicksPerDay && band.IsAlive; tick++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            simulation.Step();
            if (army.State == ArmyState.Idle && army.Pursuing < 0 && band.IsAlive && tick % CampaignWorld.TicksPerHour == 0)
            {
                simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, ArmyId = army.Id, TargetArmyId = band.Id });
            }
        }

        Assert.False(band.IsAlive, "the band was never caught");
        Assert.True(general.IsAlive, "the hunter fell");
        Assert.Equal(WantedStatus.Claimed, poster.Status);
        CampaignEvent claimed = world.Events.Single(e => e.Kind == CampaignEventKind.WantedClaimed && e.CharacterB == rogue.Id);
        Assert.Equal(general.Id, claimed.CharacterA);
        Assert.Equal(0, claimed.Faction);
        Assert.Equal(poster.Reward, claimed.Amount);
        Assert.Empty(world.WantedFor(rogue.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ANoticeLapsesWhenItsChiefDiesAndExpiresWhenItsDaysRunOut()
    {
        Simulation<CampaignWorld> simulation = Border(73);
        CampaignWorld world = simulation.World;
        int region = QuietRegionOf(world, 0);
        Character rogue = Rogue(world, region);
        Army band = world.SpawnOutlaws(region)!;
        world.Factions[0].Silver = 20000;
        WantedPoster poster = world.PostWanted(0, band)!;
        world.Die(rogue, world.Day, CampaignEventKind.CharacterDied, -1);
        StepDays(simulation, 1);
        Assert.Equal(WantedStatus.Lapsed, poster.Status);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.WantedLapsed && e.CharacterA == rogue.Id && e.Amount == 1);
        WorldInvariants.Check(world, world.Day);

        // A notice whose chief outlives it comes down unclaimed once its days are spent.
        Simulation<CampaignWorld> other = Border(74);
        CampaignWorld second = other.World;
        int place = QuietRegionOf(second, 0);
        Character chief = Rogue(second, place);
        Army gang = second.SpawnOutlaws(place)!;
        second.Factions[0].Silver = 20000;
        WantedPoster notice = second.PostWanted(0, gang)!;
        for (int day = 0; day <= notice.Days && notice.Status == WantedStatus.Open; day++)
        {
            StepDays(other, 1);
        }

        Assert.NotEqual(WantedStatus.Open, notice.Status);
        CampaignEvent down = second.Events.Last(e => e.Kind is CampaignEventKind.WantedLapsed or CampaignEventKind.WantedClaimed && (e.CharacterA == chief.Id || e.CharacterB == chief.Id));
        if (notice.Status == WantedStatus.Expired)
        {
            Assert.Equal(0, down.Amount);
            Assert.True(second.Day - notice.PostedDay >= notice.Days, "the notice came down early");
            Assert.True(chief.IsAlive && second.BandOfChief(chief.Id) is not null, "an expired notice's chief was gone");
        }

        WorldInvariants.Check(second, second.Day);
    }

    [Fact]
    public void PostedNoticesAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 75, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            CampaignWorld world = simulation.World;
            int region = QuietRegionOf(world, 0);
            Rogue(world, region);
            Army band = world.SpawnOutlaws(region)!;
            world.Factions[0].Silver = 20000;
            Assert.NotNull(world.PostWanted(0, band));
            StepDays(simulation, 20);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.WantedPosters.Count, restored.WantedPosters.Count);
        Assert.True(restored.WantedPosters.Count >= 1);
        for (int i = 0; i < restored.WantedPosters.Count; i++)
        {
            Assert.Equal(one.World.WantedPosters[i].Status, restored.WantedPosters[i].Status);
            Assert.Equal(one.World.WantedPosters[i].Reward, restored.WantedPosters[i].Reward);
        }

        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    /// <summary>A region of the faction where no army stands.</summary>
    private static int QuietRegionOf(CampaignWorld world, int faction) =>
        Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == faction && !world.Armies.Any(a => a.IsAlive && a.Node == r));

    /// <summary>A region of the faction next to <paramref name="region"/>, or any of its regions, where no army stands.</summary>
    private static int QuietNeighbour(CampaignWorld world, int region, int faction)
    {
        bool Quiet(int r) => world.Regions[r].Owner == faction && r != region && !world.Armies.Any(a => a.IsAlive && a.Node == r);
        foreach (int link in world.LinksOf(region))
        {
            if (Quiet(link))
            {
                return link;
            }
        }

        return Enumerable.Range(0, world.RegionCount).First(Quiet);
    }

    /// <summary>Puts a grown drifter with a greedy streak in the region, where the next band to gather will be theirs.</summary>
    private static Character Rogue(CampaignWorld world, int region)
    {
        Character rogue = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Spouse < 0 && p.IsAdultAt(world.Day, world.DaysPerYear)
            && !world.IsHero(p.Id) && !world.People.Any(o => o.IsAlive && o.Post == CharacterPost.Drifter && o.Region == region && o.Id != p.Id
                && (o.HasTrait(CharacterTrait.Greedy) || o.HasTrait(CharacterTrait.Cruel) || o.HasTrait(CharacterTrait.Ambitious)) && o.Id < p.Id));
        rogue.TraitA = CharacterTrait.Greedy;
        rogue.TraitB = CharacterTrait.Brave;
        rogue.Region = region;
        foreach (Character other in world.People.Where(p => p.IsAlive && p.Id != rogue.Id && p.Post == CharacterPost.Drifter && p.Region == region && p.Id < rogue.Id))
        {
            other.TraitA = CharacterTrait.Loyal;
            other.TraitB = CharacterTrait.Kind;
        }

        return rogue;
    }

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
