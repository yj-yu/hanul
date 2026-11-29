using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Achievements: the ledger counts only the player's own events, unlocks once at the count, survives being written
/// down and read back, caps the starting silver it grants, and follows a real campaign's chronicle.
/// </summary>
public sealed class AchievementLedgerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryAchievementNamesARealEventAndBothLanguages()
    {
        var ledger = new AchievementLedger(Content.Value);
        Assert.True(ledger.All.Count >= 20);
        foreach (AchievementDef def in ledger.All)
        {
            Assert.True(Enum.TryParse(def.Event, out CampaignEventKind _), def.Id.ToString());
            Assert.False(string.IsNullOrWhiteSpace(def.Names.Ko));
            Assert.False(string.IsNullOrWhiteSpace(def.Names.En));
        }
    }

    [Fact]
    public void OnlyThePlayersOwnEventsCountAndAnAchievementUnlocksOnce()
    {
        var ledger = new AchievementLedger(Content.Value);
        int keeper = Index(ledger, "core:achievement/oath_keeper");
        int first = Index(ledger, "core:achievement/first_oath");
        CampaignEvent Kept(int person) => new(0, CampaignEventKind.OathKept, 0, -1, -1, 0, person);

        Assert.Empty(ledger.Observe(new[] { Kept(9) }, hero: 3, court: -1));
        Assert.Equal(0, ledger.Progress(first));

        List<AchievementDef> now = ledger.Observe(new[] { Kept(3) }, hero: 3, court: -1);
        Assert.Contains(now, d => d.Id.ToString() == "core:achievement/first_oath");
        Assert.True(ledger.IsUnlocked(first));
        Assert.False(ledger.IsUnlocked(keeper));

        for (int i = 1; i < ledger.All[keeper].Count; i++)
        {
            Assert.DoesNotContain(ledger.Observe(new[] { Kept(3) }, 3, -1), d => d.Id.ToString() == "core:achievement/first_oath");
        }

        Assert.True(ledger.IsUnlocked(keeper));
        Assert.Empty(ledger.Observe(new[] { Kept(3) }, 3, -1));
        Assert.Equal(ledger.All[keeper].Count, ledger.Progress(keeper));
    }

    [Fact]
    public void CourtAchievementsCountTheCourtsEventsAndSecondPersonAchievementsTheHerosSecondPart()
    {
        var ledger = new AchievementLedger(Content.Value);
        int ally = Index(ledger, "core:achievement/ally");
        int companion = Index(ledger, "core:achievement/first_companion");

        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.AllianceFormed, 0, -1, -1, 2) }, hero: -1, court: 1);
        Assert.False(ledger.IsUnlocked(ally));
        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.AllianceFormed, 0, -1, -1, 1) }, hero: -1, court: 1);
        Assert.True(ledger.IsUnlocked(ally));

        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.CompanionJoined, 0, -1, -1, 0, 5, 7) }, hero: 5, court: -1);
        Assert.False(ledger.IsUnlocked(companion));
        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.CompanionJoined, 0, -1, -1, 0, 6, 5) }, hero: 5, court: -1);
        Assert.True(ledger.IsUnlocked(companion));
    }

    [Fact]
    public void TheTallyRoundTripsAndTheSilverBonusIsCapped()
    {
        var ledger = new AchievementLedger(Content.Value);
        int keeper = Index(ledger, "core:achievement/oath_keeper");
        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.OathKept, 0, -1, -1, 0, 1) }, 1, -1);
        ledger.Observe(new[] { new CampaignEvent(0, CampaignEventKind.OathKept, 0, -1, -1, 0, 1) }, 1, -1);

        var copy = new AchievementLedger(Content.Value);
        foreach ((string id, int count, bool unlocked) in ledger.Export())
        {
            copy.Restore(id, count, unlocked);
        }

        copy.Restore("core:achievement/no_such_thing", 4, true);
        Assert.Equal(ledger.Export(), copy.Export());
        Assert.Equal(2, copy.Progress(keeper));
        Assert.Equal(ledger.SilverBonus, copy.SilverBonus);

        for (int i = 0; i < copy.All.Count; i++)
        {
            copy.Restore(copy.All[i].Id.ToString(), copy.All[i].Count, true);
        }

        Assert.Equal(copy.All.Count, copy.UnlockedCount);
        Assert.Equal(AchievementLedger.MaxSilverBonus, copy.SilverBonus);
    }

    [Fact]
    public void ALedgerFollowsAPlayedCampaignsChronicle()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 121, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General);
        OathDef deeds = Content.Value.Oaths.First(o => o.Kind == OathKind.Victories);
        world.Swear(hero, deeds);
        hero.Victories += deeds.Goal;
        var ledger = new AchievementLedger(Content.Value);
        var unlocked = new List<AchievementDef>();
        for (int i = 0; i < 2 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
            unlocked.AddRange(ledger.Observe(world.Events, hero.Id, hero.Faction));
            world.ClearEvents();
        }

        Assert.Contains(unlocked, d => d.Id.ToString() == "core:achievement/first_oath");
        WorldInvariants.Check(world, world.Day);
    }

    private static int Index(AchievementLedger ledger, string id)
    {
        for (int i = 0; i < ledger.All.Count; i++)
        {
            if (ledger.All[i].Id.ToString() == id)
            {
                return i;
            }
        }

        throw new InvalidOperationException(id);
    }
}
