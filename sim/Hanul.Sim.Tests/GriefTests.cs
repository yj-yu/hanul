using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Grief: the living bound to the dead remember the death, and it colours what they say.</summary>
public sealed class GriefTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void FriendsMournAndFoesOutliveTheDeadWhileStrangersForget()
    {
        CampaignWorld world = Border(71);
        var grown = world.People.Where(p => p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null && p.Post != CharacterPost.Ruler).ToList();
        Character late = grown[0];
        bool Unbound(Character p) => p.Id != late.Id && p.Spouse != late.Id && !p.IsSwornTo(late.Id)
            && p.RelationWith(late.Id) is > -40 and < 50 && late.Nemesis != p.Id && p.Nemesis != late.Id
            && p.Father != late.Id && p.Mother != late.Id && late.Father != p.Id && late.Mother != p.Id
            && (p.Father < 0 || p.Father != late.Father) && (p.Mother < 0 || p.Mother != late.Mother);
        var unbound = grown.Where(Unbound).ToList();
        Character friend = unbound[0];
        Character foe = unbound[1];
        Character stranger = unbound[2];
        friend.ChangeRelation(late.Id, 70);
        foe.Nemesis = late.Id;

        world.Die(late, world.Day, CampaignEventKind.CharacterDied, late.Faction);

        Memory mourned = Assert.Single(world.SoulOf(friend.Id)!.Memories, m => m.Kind == MemoryKind.Mourned);
        Assert.Equal(late.Id, mourned.Other);
        Assert.Equal((int)BondKind.Friend, mourned.Value);
        Assert.Contains(world.SoulOf(foe.Id)!.Memories, m => m.Kind == MemoryKind.OutlivedFoe && m.Other == late.Id);
        Assert.DoesNotContain(world.SoulOf(stranger.Id)!.Memories, m => m.Other == late.Id && m.Kind is MemoryKind.Mourned or MemoryKind.OutlivedFoe);
        Assert.Equal(mourned, world.FreshGrief(friend));
        Assert.Null(world.FreshGrief(stranger));
    }

    [Fact]
    public void TheGrievingSpeakOfWhomTheyLost()
    {
        CampaignWorld world = Border(72);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        Character late = world.People.First(p => p.Id != hero.Id && p.Id != speaker.Id);
        ReplyDef grief = world.Content.Replies.First(r => r.Recalls.Any(c => c.Kind == MemoryKind.Mourned) && r.On.Contains("share_drink"));
        Assert.False(Replies.Fits(world, grief, "share_drink", true, speaker, hero));

        world.SoulOf(speaker.Id)!.Remember(new Memory(world.Day, MemoryKind.Mourned, late.Id, 0, (int)BondKind.Kin));
        Assert.True(Replies.Fits(world, grief, "share_drink", true, speaker, hero));
        bool spoke = false;
        for (int salt = 0; salt < 60 && !spoke; salt++)
        {
            spoke = Replies.PickWithMemory(world, "share_drink", true, speaker, hero, salt) is { Memory: { Kind: MemoryKind.Mourned } m } && m.Other == late.Id;
        }

        Assert.True(spoke);
        Assert.Contains(world.TalkList, t => t.Recalls.Any(c => c.Kind == MemoryKind.Mourned));
        Assert.Contains(world.Content.Reactions, r => r.Memory == MemoryKind.OutlivedFoe);
    }

    [Theory]
    [InlineData(0, true, "baramjae")]
    [InlineData(1, true, "dolgol")]
    [InlineData(0, false, "baramjae")]
    public void OnlyLocalBattleGriefOpensTheRollAndTheChosenTestimonyOutlivesTheAge(int option, bool battle, string place)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 71, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        ContentId regionId = ContentId.Parse("core:region/" + place);
        int region = world.RegionIndexOf(regionId);
        int nearby = world.LinksOf(region).First(link => !world.IsSea(link));
        Character hero = ClaimTraveler(world, nearby);
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        Character late = world.People.First(p => p.Id != heroId && p.IsAlive && p.Post != CharacterPost.Ruler
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        late.Region = region;
        hero.ChangeRelation(late.Id, 100);
        int lateId = late.Id;
        world.Die(late, world.Day, battle ? CampaignEventKind.CharacterFell : CampaignEventKind.CharacterDied, late.Faction);

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(heroId)!;
        Memory grief = Assert.IsType<Memory>(world.FreshGrief(hero));
        Assert.Equal(lateId, grief.Other);
        Assert.Equal(region, grief.Region);
        Assert.Equal(battle ? MemoryKind.MournedBattleDead : MemoryKind.Mourned, grief.Kind);
        Assert.True(new MemoryCue { Kind = MemoryKind.Mourned }.Matches(grief, world.Day, lateId));

        ContentId roll = Story("01_roll");
        WaitThrough(world, world.Day + 2);
        Assert.DoesNotContain(world.SagaLog, e => e.Hero == heroId && world.SagaBeats[e.Beat].Id == roll);
        Assert.Contains(world.Remarks, remark => remark.Person == heroId && remark.Other == lateId);

        CampaignTestTravel.RideTo(world, hero, region);
        WaitThrough(world, world.Day + 2);
        if (!battle)
        {
            Assert.DoesNotContain(world.SagaLog, e => e.Hero == heroId && world.SagaBeats[e.Beat].Id == roll);
            return;
        }

        int question = Assert.Single(Enumerable.Range(0, world.SagaLog.Count), i =>
            world.SagaLog[i].Hero == heroId && world.SagaBeats[world.SagaLog[i].Beat].Id == roll);
        SagaEntry entry = world.SagaLog[question];
        Assert.Equal(lateId, entry.Subject);
        Assert.Equal(region, entry.Region);
        hero.Silver = 13;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, world.SagaBeats[entry.Beat].Options[0]));
        hero.Silver = 20;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option,
        } });
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 6 : 20, hero.Silver);

        var appointment = new SagaVisit(question, region, entry.Day + (option == 0 ? 12 : 9));
        Assert.Contains(appointment, world.PromisedSagaVisits(heroId));
        ContentId outcome = Story(option == 0 ? "02_accounts" : "02_coat");
        ContentId other = Story(option == 0 ? "02_coat" : "02_accounts");
        CampaignTestTravel.RideTo(world, hero, nearby);
        WaitThrough(world, Math.Max(world.Day, appointment.EarliestDay + 1));
        Assert.DoesNotContain(world.SagaLog, e => e.Hero == heroId && world.SagaBeats[e.Beat].Id == outcome);
        CampaignTestTravel.RideTo(world, hero, region);
        WaitThrough(world, world.Day + 2);
        SagaEntry testimony = Assert.Single(world.SagaLog, e => e.Hero == heroId && world.SagaBeats[e.Beat].Id == outcome);
        Assert.Equal(lateId, testimony.Subject);
        Assert.DoesNotContain(world.SagaLog, e => e.Hero == heroId && world.SagaBeats[e.Beat].Id == other);

        AgeRecord age = WorldLegacy.Record(world, "after-banners", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(age.Decisions, item => item.Beat == roll);
        Assert.Equal(outcome, decision.EchoBeat);
        Assert.Equal(regionId, decision.Region);
        var history = WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes());
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(history));
        var stone = Assert.Single(successor.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == outcome);
        Assert.Equal(region, successor.Sites[stone.Site].Region);
        Assert.DoesNotContain(successor.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == other);
        Character reader = ClaimTraveler(successor, region);
        WaitThrough(successor, successor.Day + 1);
        Assert.DoesNotContain(successor.SagaLog, e =>
            e.Hero == reader.Id && successor.SagaBeats[e.Beat].Id == Story("03_reader"));
        successor.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = successor.Tick, PlayerId = CampaignWorld.HeroPlayerId(reader.Id), Sequence = 0, Site = stone.Site, Press = true,
        } });
        WaitThrough(successor, successor.Day + 2);
        Assert.Equal(SiteKnowledge.Visited, successor.ExplorerOf(reader.Id)!.Sites[stone.Site]);
        SagaEntry reading = Assert.Single(successor.SagaLog, e =>
            e.Hero == reader.Id && successor.SagaBeats[e.Beat].Id == Story("03_reader"));
        CampaignSetup inherited = setup.WithLegacy(history);
        VerifyMemorialCare(successor, inherited, reader.Id, stone.Site, reading.Day, tendFirst: option == 0);
        VerifyMemorialJudgment(successor, inherited, reader, reading, option == 0);
    }

    private static void VerifyMemorialCare(CampaignWorld source, CampaignSetup setup, int hero, int site, int readDay, bool tendFirst)
    {
        CampaignWorld world = Reload(source);
        Character reader = world.CharacterById(hero)!;
        if (!tendFirst)
        {
            world.ForceFaith(reader, world.FaithIndexOf(ContentId.Parse("core:faith/black_moon")));
            Honor(prayer: true);
            world = Reload(world);
            reader = world.CharacterById(hero)!;
            Assert.True(world.MemorialPrayerOf(reader, site));
            Assert.False(world.MemorialTendedBy(reader, site));
        }

        WaitThrough(world, readDay + 4);
        Assert.DoesNotContain(world.SagaLog, e => e.Hero == hero && world.SagaBeats[e.Beat].Id == Story("03_tended"));
        reader.Silver = CampaignWorld.MemorialCareSilver - 1;
        Assert.Equal("personalSilver", world.MemorialRiteObstacle(reader, site, tend: true));
        Honor(tend: true);
        Assert.False(world.MemorialTendedBy(reader, site));

        int oldPiety = world.PietyOf(reader);
        int oldRepute = world.ReputeHere(reader);
        reader.Silver = 20;
        Honor(prayer: true, tend: true);
        Assert.False(world.MemorialTendedBy(reader, site));
        Honor(tend: true);
        Assert.True(world.MemorialTendedBy(reader, site));
        Assert.Equal(20 - CampaignWorld.MemorialCareSilver, reader.Silver);
        Assert.Equal(oldPiety, world.PietyOf(reader));
        Assert.Equal(oldRepute + CampaignWorld.MemorialCareRepute, world.ReputeHere(reader));
        Assert.Equal("honored", world.MemorialRiteObstacle(reader, site, tend: true));
        Assert.Equal(tendFirst ? (bool?)null : true, world.MemorialPrayerOf(reader, site));

        world = Reload(world);
        reader = world.CharacterById(hero)!;
        Assert.True(world.MemorialTendedBy(reader, site));
        int silverAfter = reader.Silver;
        Honor(tend: true);
        Assert.Equal(silverAfter, reader.Silver);
        if (tendFirst)
        {
            Honor();
            Assert.False(world.MemorialPrayerOf(reader, site));
        }
        else
        {
            Assert.True(world.MemorialPrayerOf(reader, site));
        }

        Assert.Single(world.ExplorerOf(hero)!.Journal, e => e.Kind == JournalKind.MemorialHonored && e.Value == 2 && e.Site == site);
        WaitThrough(world, world.Day + 2);
        Assert.Single(world.SagaLog, e => e.Hero == hero && world.SagaBeats[e.Beat].Id == Story("03_tended"));

        CampaignWorld Reload(CampaignWorld current)
        {
            var writer = new SimWriter();
            current.Save(writer);
            CampaignWorld loaded = CampaignWorld.Create(setup);
            loaded.Load(new SimReader(writer.WrittenMemory));
            return loaded;
        }

        void Honor(bool prayer = false, bool tend = false) => world.Advance(new SimCommand[]
        {
            new HonorMemorialCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, Site = site, Prayer = prayer, Tend = tend,
            },
        });
    }

    private static void VerifyMemorialJudgment(
        CampaignWorld world, CampaignSetup setup, Character reader, SagaEntry reading, bool recordedHire)
    {
        int region = reading.Region;
        int hero = reader.Id;
        int owner = world.Regions[region].Owner;
        if (owner < 0)
        {
            world.ForceCapture(region, 0);
            owner = 0;
        }

        string hearing = recordedHire ? "04_second_sheet" : "04_bowl_for_waiting";
        string other = recordedHire ? "04_bowl_for_waiting" : "04_second_sheet";
        WaitThrough(world, reading.Day + 5);
        Assert.Equal(-1, Entry(world, hearing));
        WaitThrough(world, reading.Day + 7);
        int question = Entry(world, hearing);
        Assert.True(question >= 0);
        Assert.Equal(-1, Entry(world, other));
        SagaEntry entry = world.SagaLog[question];
        Assert.Equal(region, entry.Region);
        Assert.Equal(owner, entry.Court);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld newOwner = CampaignWorld.Create(setup);
        newOwner.Load(new SimReader(writer.WrittenMemory));
        newOwner.ForceCapture(region, 1 - owner);
        Assert.Equal("held", newOwner.SagaChoiceObstacle(entry, newOwner.SagaBeats[entry.Beat].Options[0]));

        for (int option = 0; option < 2; option++)
        {
            CampaignWorld replay = CampaignWorld.Create(setup);
            replay.Load(new SimReader(writer.WrittenMemory));
            SagaOption grant = replay.SagaBeats[entry.Beat].Options[0];
            replay.Factions[owner].Silver = 33;
            replay.Regions[region].Food = 47;
            Assert.Equal(recordedHire ? "silver" : "judgmentGrain", replay.SagaChoiceObstacle(entry, grant));
            replay.Factions[owner].Silver = 34;
            replay.Regions[region].Food = 48;
            replay.RealmOf(region).Order = 60;
            Assert.Null(replay.SagaChoiceObstacle(entry, grant));

            replay.Advance(new SimCommand[] { new ChooseSagaCommand
            {
                Tick = replay.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, Entry = question, Option = option,
            } });
            Assert.Equal(option, replay.SagaChosen(question));
            Assert.Equal(recordedHire && option == 0 ? 0 : 34, replay.Factions[owner].Silver);
            Assert.Equal(!recordedHire && option == 0 ? 30 : 48, replay.Regions[region].Food);
            int paidOrder = recordedHire ? 64 : 63;
            Assert.Equal(option == 0 ? paidOrder : 60, replay.RealmOf(region).Order);
            string[] results = recordedHire ? ["05_hire_paid", "05_hire_heard"] : ["05_grain_drawn", "05_bowl_shared"];
            int next = entry.Day + (recordedHire ? 12 : 15);
            Assert.Contains(new SagaVisit(question, region, next), replay.PromisedSagaVisits(hero));
            WaitThrough(replay, next - 1);
            Assert.Equal(-1, Entry(replay, results[option]));
            WaitThrough(replay, next + 1);
            Assert.True(Entry(replay, results[option]) >= 0);
            Assert.Equal(-1, Entry(replay, results[1 - option]));

            AgeRecord age = WorldLegacy.Record(replay, "the-next-claim", "core:scenario/border_war", hero,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(Story(results[option]), Assert.Single(age.Decisions, item => item.Beat == Story(hearing)).EchoBeat);
        }

        int Entry(CampaignWorld current, string stage)
        {
            int beat = current.BeatIndex(Story(stage));
            return Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(index =>
                current.SagaLog[index].Hero == hero && current.SagaLog[index].Beat == beat, -1);
        }
    }

    private static Character ClaimTraveler(CampaignWorld world, int region)
    {
        Character hero = world.People.First(p => world.MayTravel(p) && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = false,
        } });
        return hero;
    }

    private static void WaitThrough(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static ContentId Story(string stage) => ContentId.Parse("core:saga/zz_after_banners_" + stage);

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
