using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignPilgrimPatronageTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Letter = ContentId.Parse("core:quest/pilgrim_letter");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARealPilgrimRemembersFundingAndDecidesWhetherToVouchForTheSponsor(bool trust)
    {
        (CampaignSetup setup, CampaignWorld world, Character hero, Character pilgrim, int shrine) = Start();
        int heroId = hero.Id;
        int pilgrimId = pilgrim.Id;
        int who = CampaignWorld.HeroPlayerId(heroId);
        pilgrim.ChangeRelation(hero.Id, 55);
        int silver = hero.Silver;
        int travellerSilver = pilgrim.Silver;
        Assert.Null(world.SupportPilgrimObstacle(hero, pilgrim));
        Assert.Contains(world.RoadLeads(hero, RoadIntent.HelpPeople), lead => lead.Kind == RoadLeadKind.Pilgrim && lead.Id == pilgrimId);
        world.Advance(new SimCommand[]
        {
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = who, Sequence = 0, Pilgrim = pilgrimId },
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = who, Sequence = 1, Pilgrim = pilgrimId },
        });
        Assert.Equal(silver - CampaignWorld.PilgrimSupportSilver, hero.Silver);
        Assert.Equal(travellerSilver + CampaignWorld.PilgrimSupportSilver, pilgrim.Silver);
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.HelpPeople), lead => lead.Kind == RoadLeadKind.Pilgrim && lead.Id == pilgrimId);
        Assert.Contains(world.SoulOf(pilgrimId)!.Memories, m => m.Kind == MemoryKind.PilgrimHelpReceived && m.Other == heroId);
        Assert.DoesNotContain(world.Missions, m => m.Quest == Letter);
        if (!trust)
        {
            pilgrim.ChangeRelation(heroId, -150);
        }

        // Even when the conversation log has forgotten an old entry, the live pilgrimage retains its sponsor.
        for (int i = 0; i < Soul.MaxMemories; i++)
        {
            world.SoulOf(pilgrimId)!.Remember(new Memory(world.Day, MemoryKind.Met, -1, pilgrim.Region, 0));
        }

        AdvanceUntil(world, () => pilgrim.TravelTo >= 0, world.Day + 2);
        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(heroId)!;
        pilgrim = world.CharacterById(pilgrimId)!;
        Assert.Equal(heroId, world.SoulOf(pilgrimId)!.TargetPerson);

        MemoryKind outcome = trust ? MemoryKind.PilgrimLetterReceived : MemoryKind.PilgrimThanksReceived;
        AdvanceUntil(world, () => world.SoulOf(heroId)!.Memories.Any(m => m.Kind == outcome && m.Other == pilgrimId), world.Day + 22);
        Assert.Equal(shrine, world.LocationOf(pilgrim));
        Assert.Equal(-1, world.SoulOf(pilgrimId)!.TargetPerson);
        string expectedReply = trust ? "m_pilgrim_letter_sent" : "m_pilgrim_thanked_cold";
        Character outsider = world.People.First(p => p.IsAlive && p.Id != heroId && p.Id != pilgrimId);
        ReplyDef reply = world.Content.Replies.First(r => r.Id.Name == expectedReply);
        Assert.True(Replies.Fits(world, reply, "chat", true, pilgrim, hero));
        Assert.False(Replies.Fits(world, reply, "chat", true, pilgrim, outsider));
        if (!trust)
        {
            Assert.DoesNotContain(world.Missions, m => m.Quest == Letter);
            return;
        }

        Mission letter = Assert.Single(world.Missions, m => m.Quest == Letter);
        Assert.Equal(pilgrimId, letter.TargetCharacter);
        Assert.Equal(heroId, letter.OfferedTo);
        Assert.Equal(world.CapitalOf(world.Regions[shrine].Owner), letter.Region);
        Assert.Equal("other", world.TakeObstacle(pilgrim, letter));
        Character ruler = world.RulerOf(letter.Faction)!;
        int priorOpinion = ruler.RelationWith(heroId);
        world.Advance(new SimCommand[]
        {
            new TakeMissionCommand { Tick = world.Tick, PlayerId = who, Sequence = 0, CharacterId = heroId, MissionId = letter.Id },
        });
        Assert.Equal(MissionState.Taken, letter.State);

        while (hero.Region != letter.Region)
        {
            int next = world.LinksOf(hero.Region).First(r => world.Hops(r, letter.Region) < world.Hops(hero.Region, letter.Region));
            world.Advance(new SimCommand[]
            {
                new TravelCommand { Tick = world.Tick, PlayerId = who, Sequence = 0, Region = next },
            });
            AdvanceUntil(world, () => hero.TravelTo < 0, world.Day + 3);
            Assert.Equal(next, hero.Region);
        }

        AdvanceUntil(world, () => letter.State == MissionState.Done, world.Day + 2);
        Assert.True(ruler.RelationWith(heroId) >= priorOpinion + 6);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == heroId
            && e.CharacterB == pilgrimId && e.Amount == letter.RewardSilver);
        Assert.Single(world.Missions, m => m.Quest == Letter);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AtTheShrineTheReturnedPilgrimTellsTheirSponsorOnce(bool alreadyKnows)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 211);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.CharacterById(718)!;
        Character pilgrim = world.CharacterById(798)!;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id } });
        int faith = world.FaithOf(pilgrim);
        int shrine = world.HolySitesOf(faith).First();
        int lore = world.CreationMythOf(faith);
        if (alreadyKnows)
        {
            world.TeachLore(-1, hero.Id, lore, shrine);
        }

        Assert.Equal(alreadyKnows, world.KnowsLore(lore, -1, hero.Id));
        Soul patron = world.SoulOf(hero.Id)!;
        Soul traveler = world.SoulOf(pilgrim.Id)!;
        patron.Remember(new Memory(world.Day, MemoryKind.PilgrimThanksReceived, pilgrim.Id, shrine, -1));
        traveler.Remember(new Memory(world.Day, MemoryKind.PilgrimThanked, hero.Id, shrine, -1));
        hero.Region = shrine;
        pilgrim.Region = world.LinksOf(shrine).First();
        Assert.Null(world.PilgrimAccountOf(hero));

        pilgrim.Region = shrine;
        var offer = Assert.IsType<PilgrimAccountOffer>(world.PilgrimAccountOf(hero));
        world.ClearEvents();
        world.Advance(new SimCommand[]
        {
            new HearPilgrimAccountCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Offer = offer },
            new HearPilgrimAccountCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer },
        });

        Assert.Equal(CampaignWorld.PilgrimAccountPractice, world.LifeOf(hero.Id)!.Practice[world.SkillIndex(ContentId.Parse("core:skill/faith"))]);
        Assert.Single(patron.Memories, m => m.Kind == MemoryKind.PilgrimAccountHeard && m.Other == pilgrim.Id);
        Assert.True(world.KnowsLore(lore, -1, hero.Id));
        Assert.Equal(!alreadyKnows, world.Events.Any(e => e.Kind == CampaignEventKind.LoreFound && e.CharacterA == hero.Id && e.Value == lore));
    }

    [Fact]
    public void GenericSightseeingAndRemoteTravellersCannotTakePrivateSponsorship()
    {
        (_, CampaignWorld world, Character hero, Character pilgrim, int shrine) = Start();
        Soul soul = world.SoulOf(pilgrim.Id)!;
        soul.Target = Enumerable.Range(0, world.RegionCount).First(r => !world.IsSea(r) && !world.HolySitesOf(world.FaithOf(pilgrim)).Contains(r));
        Assert.Equal(-1, world.PilgrimDestination(pilgrim));
        Assert.Equal("state", world.SupportPilgrimObstacle(hero, pilgrim));

        soul.Target = shrine;
        hero.Region = shrine;
        Assert.Equal("there", world.SupportPilgrimObstacle(hero, pilgrim));
    }

    [Fact]
    public void AConfinedPilgrimCannotReceiveRoadFundingUntilReleased()
    {
        (_, CampaignWorld world, Character hero, Character pilgrim, _) = Start();
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        pilgrim.ChangeRelation(hero.Id, 55);
        Assert.Null(world.SupportPilgrimObstacle(hero, pilgrim));
        int heroSilver = hero.Silver;
        int pilgrimSilver = pilgrim.Silver;
        LifeRecord custody = world.LifeOrNew(pilgrim);
        custody.JailedUntil = world.Tick + CampaignWorld.TicksPerDay;

        Assert.Equal("there", world.SupportPilgrimObstacle(hero, pilgrim));
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.HelpPeople),
            lead => lead.Kind == RoadLeadKind.Pilgrim && lead.Id == pilgrim.Id);
        world.Advance(new SimCommand[]
        {
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Pilgrim = pilgrim.Id },
        });
        Assert.Equal(heroSilver, hero.Silver);
        Assert.Equal(pilgrimSilver, pilgrim.Silver);
        Assert.Equal(-1, world.SoulOf(pilgrim.Id)!.TargetPerson);
        Assert.DoesNotContain(world.SoulOf(pilgrim.Id)!.Memories,
            m => m.Kind == MemoryKind.PilgrimHelpReceived && m.Other == hero.Id);

        custody.JailedUntil = world.Tick;
        Assert.Null(world.SupportPilgrimObstacle(hero, pilgrim));
        world.Advance(new SimCommand[]
        {
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Pilgrim = pilgrim.Id },
        });
        Assert.Equal(heroSilver - CampaignWorld.PilgrimSupportSilver, hero.Silver);
        Assert.Equal(pilgrimSilver + CampaignWorld.PilgrimSupportSilver, pilgrim.Silver);
        Assert.Equal(hero.Id, world.SoulOf(pilgrim.Id)!.TargetPerson);
    }

    [Fact]
    public void AReferralDoesNotPayWhenItsCourtWasLostBeforeTheAudience()
    {
        (_, CampaignWorld world, Character hero, Character pilgrim, int shrine) = Start();
        int court = world.Regions[shrine].Owner;
        int seat = world.CapitalOf(court);
        var letter = new Mission(800, MissionKind.Courier, court, seat, -1, world.Day, world.Day + 24, 4, 2, 5,
            Letter, pilgrim.Id, isPublic: true, offeredTo: hero.Id);
        Assert.IsType<List<Mission>>(world.Missions).Add(letter);

        hero.Region = seat;
        Assert.Null(world.TakeObstacle(hero, letter));
        world.Advance(new SimCommand[]
        {
            new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
                Sequence = 0, CharacterId = hero.Id, MissionId = letter.Id },
        });
        Assert.Equal(MissionState.Taken, letter.State);
        int captor = Enumerable.Range(0, world.Factions.Count).First(f => f != court);
        world.Regions[seat].Owner = captor;
        foreach (Army army in world.Armies.Where(a => a.Node == seat && a.Faction == court))
        {
            army.Node = shrine == seat ? world.LinksOf(seat).First(r => !world.IsSea(r)) : shrine;
        }
        AdvanceUntil(world, () => letter.Closed, world.Day + 2);
        Assert.Equal(MissionState.Withdrawn, letter.State);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == hero.Id);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Pilgrim, int Shrine) Start()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] drifters = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Culture == Hanmoe && p.IsAdultAt(world.Day, world.DaysPerYear)).Take(2).ToArray();
        Character hero = drifters[0];
        Character pilgrim = drifters[1];
        int who = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = who, Sequence = 0, CharacterId = hero.Id },
        });

        int shrine = world.HolySitesOf(world.FaithOf(pilgrim)).First(r => world.Regions[r].Owner >= 0);
        int seat = world.CapitalOf(world.Regions[shrine].Owner);
        int home = Enumerable.Range(0, world.RegionCount).First(r => !world.IsSea(r) && world.Hops(r, shrine) == 2 && r != seat);
        hero.Region = home;
        pilgrim.Region = home;
        hero.Silver = 100;
        Soul soul = world.SoulOf(pilgrim.Id)!;
        soul.Aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].PreferHolySites);
        soul.Target = shrine;
        soul.TargetPerson = -1;
        soul.Since = world.Day;
        return (setup, world, hero, pilgrim, shrine);
    }

    private static void AdvanceUntil(CampaignWorld world, Func<bool> done, int latestDay)
    {
        while (!done() && world.Day < latestDay)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(done(), $"Condition was not reached by day {world.Day}");
    }
}
