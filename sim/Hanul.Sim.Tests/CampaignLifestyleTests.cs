using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Lifestyles: the paths people walk over a life and the perks they win on them.</summary>
public sealed class CampaignLifestyleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void PeopleTakeUpAPathByTheirNatureAndWinPerksOnIt()
    {
        var simulation = new Simulation<CampaignWorld>(Border(51));
        CampaignWorld world = simulation.World;
        Assert.Equal(6, world.LifestyleDefs.Count);
        Character ruler = world.RulerOf(0)!;
        for (int i = 0; i < 8 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        int path = world.LifestyleOf(ruler.Id);
        Assert.Equal(world.NaturalLifestyle(ruler), path);
        for (int i = 0; i < 130 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.True(world.PerksWon(ruler.Id, path) >= 1, $"perks {world.PerksWon(ruler.Id, path)}, xp {world.LifestyleXpOf(ruler.Id)}");
        Assert.True(world.HasPerk(ruler.Id, path, 0));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PerkWon && e.CharacterA == ruler.Id);
        Assert.Contains(world.People, p => p.Id != ruler.Id && world.LifestyleOf(p.Id) >= 0);
        Assert.All(world.People.Where(p => p.Post == CharacterPost.Child), p => Assert.Equal(-1, world.LifestyleOf(p.Id)));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(51);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.PerksWon(ruler.Id, path), restored.PerksWon(ruler.Id, path));
    }

    [Fact]
    public void ACourtCanTurnItsRulerToAnotherPathAndKeepsWhatWasWon()
    {
        var simulation = new Simulation<CampaignWorld>(Border(52));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        for (int i = 0; i < 8 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        int first = world.LifestyleOf(ruler.Id);
        world.WinPerkNow(ruler, first);
        int won = world.PerksWon(ruler.Id, first);
        Assert.Equal(1, won);
        int other = (first + 1) % world.LifestyleDefs.Count;

        // Another court cannot choose for this ruler.
        simulation.Submit(new ChooseLifestyleCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, CharacterId = ruler.Id, Lifestyle = other });
        simulation.Step();
        Assert.Equal(first, world.LifestyleOf(ruler.Id));

        simulation.Submit(new ChooseLifestyleCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = ruler.Id, Lifestyle = other });
        simulation.Step();
        Assert.Equal(other, world.LifestyleOf(ruler.Id));
        Assert.InRange(world.LifestyleXpOf(ruler.Id), 0, 8); // starts over; one day of walking may already count
        Assert.Equal(won, world.PerksWon(ruler.Id, first));
    }

    [Fact]
    public void TheRulersPerksReachTheRealmsNumbers()
    {
        CampaignWorld world = Border(53);
        Character ruler = world.RulerOf(0)!;
        int rule = world.LifestyleDefs.ToList().FindIndex(l => l.Id.Name == "stewardship");
        int before = world.LifestyleStat(0, RealmStat.Income);
        world.TakeUpLifestyle(ruler, rule);
        world.WinPerkNow(ruler, rule);
        Assert.True(world.HasPerk(ruler.Id, rule, 0));
        Assert.Equal(before + 5, world.LifestyleStat(0, RealmStat.Income));
    }

    [Fact]
    public void ASecondPromotionAfterReloadKeepsTheSameLifestyleHash()
    {
        static void Promote(CampaignWorld world)
        {
            Manor seat = world.ManorAt(world.CapitalOf(0))!;
            Commoner recruit = seat.People[0];
            recruit.Brawn = CampaignWorld.PromotionTalent;
            int count = world.People.Count;
            var sim = new Simulation<CampaignWorld>(world);
            sim.Submit(new PromoteCommonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Manor = seat.Id, Commoner = recruit.Id });
            sim.Step();
            Assert.Equal(count + 1, world.People.Count);
        }

        CampaignWorld world = Border(54);
        world.TakeUpLifestyle(world.RulerOf(0)!, 0);
        Promote(world);
        world.TakeUpLifestyle(world.People[^1], 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(54);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));

        // The next appointment can happen before the next daily lifestyle update.
        Promote(world);
        Promote(restored);
        Assert.Equal(Hash(world), Hash(restored));
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
