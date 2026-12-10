using Hanul.Shared.Actions;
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
    private static readonly ContentId Audience = ContentId.Parse("core:saga/zz_pilgrim_audience_01_letter");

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
        Assert.DoesNotContain(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == pilgrimId);
        Explorer explorer = world.ExplorerOf(heroId)!;
        explorer.Regions[shrine] = RegionKnowledge.Unknown;
        Assert.Contains(world.RoadLeads(hero, RoadIntent.HelpPeople), lead => lead.Kind == RoadLeadKind.Pilgrim && lead.Id == pilgrimId);
        world.Advance(new SimCommand[]
        {
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = who, Sequence = 0, Pilgrim = pilgrimId },
            new SupportPilgrimCommand { Tick = world.Tick, PlayerId = who, Sequence = 1, Pilgrim = pilgrimId },
        });
        Assert.Equal(silver - CampaignWorld.PilgrimSupportSilver, hero.Silver);
        Assert.Equal(travellerSilver + CampaignWorld.PilgrimSupportSilver, pilgrim.Silver);
        Assert.Equal(RegionKnowledge.Known, explorer.Regions[shrine]);
        var funded = Assert.Single(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == pilgrimId);
        Assert.Equal(new PilgrimPatronageLead(pilgrimId, shrine, world.Day, Arrived: false), funded);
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
        Assert.Equal(funded, Assert.Single(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == pilgrimId));

        MemoryKind outcome = trust ? MemoryKind.PilgrimLetterReceived : MemoryKind.PilgrimThanksReceived;
        AdvanceUntil(world, () => world.SoulOf(heroId)!.Memories.Any(m => m.Kind == outcome && m.Other == pilgrimId), world.Day + 22);
        Assert.Equal(shrine, world.LocationOf(pilgrim));
        Assert.Equal(-1, world.SoulOf(pilgrimId)!.TargetPerson);
        var receipt = Assert.Single(world.SoulOf(heroId)!.Memories, memory => memory.Kind == outcome && memory.Other == pilgrimId);
        Assert.Equal(new PilgrimPatronageLead(pilgrimId, shrine, receipt.Day, Arrived: true, Referral: trust),
            Assert.Single(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == pilgrimId));
        Assert.Null(world.PilgrimAccountOf(hero, pilgrimId));
        string expectedReply = trust ? "m_pilgrim_letter_sent" : "m_pilgrim_thanked_cold";
        Character outsider = world.People.First(p => p.IsAlive && p.Id != heroId && p.Id != pilgrimId);
        ReplyDef reply = world.Content.Replies.First(r => r.Id.Name == expectedReply);
        Assert.True(Replies.Fits(world, reply, "chat", true, pilgrim, hero));
        Assert.False(Replies.Fits(world, reply, "chat", true, pilgrim, outsider));
        if (!trust)
        {
            Assert.Empty(world.PilgrimReferralsOf(hero));
            Assert.DoesNotContain(world.Missions, m => m.Quest == Letter);
            return;
        }

        // Move the player to the shrine in a copy of this world. The traveler reached it and wrote the letter normally.
        CampaignWorld reunion = Reload(world, setup);
        Character listener = reunion.CharacterById(heroId)!;
        listener.Region = shrine;
        var account = Assert.IsType<PilgrimAccountOffer>(reunion.PilgrimAccountOf(listener));
        reunion.Advance(new SimCommand[]
        {
            new HearPilgrimAccountCommand { Tick = reunion.Tick, PlayerId = who, Sequence = 0, Offer = account }
        });
        SagaEntry story = Assert.Single(reunion.SagaLog, item => item.Beat == reunion.BeatIndex(Words("01_referral")));
        Assert.Equal(pilgrimId, story.Subject);

        Mission letter = Assert.Single(world.Missions, m => m.Quest == Letter);
        Assert.Equal(pilgrimId, letter.TargetCharacter);
        Assert.Equal(heroId, letter.OfferedTo);
        Assert.Equal(world.CapitalOf(world.Regions[shrine].Owner), letter.Region);
        Assert.Equal("other", world.TakeObstacle(pilgrim, letter));
        Assert.Same(letter, Assert.Single(world.PilgrimReferralsOf(hero)));
        Assert.Empty(world.PilgrimReferralsOf(pilgrim));
        Assert.NotEqual(RegionKnowledge.Unknown, world.ExplorerOf(heroId)!.Regions[letter.Region]);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Beat == world.BeatIndex(Audience));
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
        Assert.Equal(MissionState.Done, Assert.Single(world.PilgrimReferralsOf(hero)).State);
        AdvanceUntil(world, () => world.SagaLog.Any(entry => entry.Beat == world.BeatIndex(Audience)), world.Day + 2);
        int audience = Enumerable.Range(0, world.SagaLog.Count).Single(index => world.SagaLog[index].Beat == world.BeatIndex(Audience));
        Assert.Equal(letter.Region, world.SagaLog[audience].Region);
        Assert.Equal(heroId, world.SagaLog[audience].Hero);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Beat == world.BeatIndex(Words("01_referral")));

        for (int choice = 0; choice < 3; choice++)
            CheckAudienceOutcome(world, setup, heroId, letter.Region, audience, choice);
    }

    private static void CheckAudienceOutcome(CampaignWorld source, CampaignSetup setup, int heroId, int seat, int audience, int choice)
    {
        CampaignWorld branch = Reload(source, setup);
        Character hero = branch.CharacterById(heroId)!;
        int player = CampaignWorld.HeroPlayerId(heroId);
        SagaEntry entry = branch.SagaLog[audience];
        hero.Silver = 5;
        Assert.Equal("personalSilver", branch.SagaChoiceObstacle(entry, branch.SagaBeats[entry.Beat].Options[1]));
        int fame = hero.Fame;
        int piety = branch.PietyOf(hero);
        hero.Silver = 30;
        branch.Advance([new ChooseSagaCommand { Tick = branch.Tick, PlayerId = player, Sequence = 0, Entry = audience, Option = choice }]);
        Assert.Equal(choice, branch.SagaChosen(audience));
        Assert.Equal(fame + (choice == 0 ? 3 : 0), hero.Fame);
        Assert.Equal(piety + (choice == 1 ? 2 : 0), branch.PietyOf(hero));
        Assert.Equal(choice == 1 ? 24 : 30, hero.Silver);

        if (choice == 2)
        {
            Assert.DoesNotContain(branch.PromisedSagaVisits(heroId), visit => visit.SourceEntry == audience);
            return;
        }

        var appointment = new SagaVisit(audience, seat, entry.Day + (choice == 0 ? 5 : 7));
        Assert.Contains(appointment, branch.PromisedSagaVisits(heroId));
        hero.Region = branch.LinksOf(seat).First(region => !branch.IsSea(region));
        AdvanceUntil(branch, () => branch.Day > appointment.EarliestDay, appointment.EarliestDay + 2);
        branch = Reload(branch, setup);
        Assert.Contains(appointment, branch.PromisedSagaVisits(heroId));
        int outcome = branch.BeatIndex(ContentId.Parse(choice == 0
            ? "core:saga/zz_pilgrim_audience_02_named" : "core:saga/zz_pilgrim_audience_02_evening"));
        int alternate = branch.BeatIndex(ContentId.Parse(choice == 0
            ? "core:saga/zz_pilgrim_audience_02_evening" : "core:saga/zz_pilgrim_audience_02_named"));
        Assert.DoesNotContain(branch.SagaLog, beat => beat.Beat == outcome || beat.Beat == alternate);

        hero = branch.CharacterById(heroId)!;
        hero.Region = seat;
        AdvanceUntil(branch, () => branch.SagaLog.Any(beat => beat.Beat == outcome), branch.Day + 2);
        int result = Enumerable.Range(0, branch.SagaLog.Count).Single(index => branch.SagaLog[index].Beat == outcome);
        Assert.DoesNotContain(branch.SagaLog, beat => beat.Beat == alternate);
        Assert.Equal(seat, branch.SagaLog[result].Region);
        int silver = hero.Silver;
        int repute = branch.ReputeIn(heroId, seat);
        branch.Advance([new ChooseSagaCommand { Tick = branch.Tick, PlayerId = player, Sequence = 1, Entry = result, Option = 0 }]);
        Assert.Equal(silver + (choice == 0 ? 5 : 0), hero.Silver);
        Assert.Equal(repute + (choice == 1 ? 6 : 0), branch.ReputeIn(heroId, seat));
    }

    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(false, 0, true)]
    [InlineData(true, 1, true)]
    public void TheReturnedPilgrimTellsTheirSponsorOnceAndLeavesTheFollowUpAtTheShrine(bool referral, int choice, bool meetElsewhere)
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
        bool alreadyKnows = referral;
        if (alreadyKnows)
        {
            world.TeachLore(-1, hero.Id, lore, shrine);
        }

        Assert.Equal(alreadyKnows, world.KnowsLore(lore, -1, hero.Id));
        Soul patron = world.SoulOf(hero.Id)!;
        Soul traveler = world.SoulOf(pilgrim.Id)!;
        patron.Remember(new Memory(world.Day, referral ? MemoryKind.PilgrimLetterReceived : MemoryKind.PilgrimThanksReceived, pilgrim.Id, shrine, -1));
        traveler.Remember(new Memory(world.Day, referral ? MemoryKind.PilgrimLetterSent : MemoryKind.PilgrimThanked, hero.Id, shrine, -1));
        hero.Region = shrine;
        pilgrim.Region = world.LinksOf(shrine).First();
        Assert.Null(world.PilgrimAccountOf(hero));

        int meeting = meetElsewhere ? world.LinksOf(shrine).First(world.HasTown) : shrine;
        hero.Region = pilgrim.Region = meeting;
        int relation = pilgrim.RelationWith(hero.Id);
        var offer = Assert.IsType<PilgrimAccountOffer>(world.PilgrimAccountOf(hero));
        Assert.Equal(shrine, offer.Shrine);
        Assert.Equal(meeting, offer.Meeting);
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        ActionContext context = new() { World = world, Actor = hero, Person = pilgrim };
        ActionOption option = Assert.Single(advisor.Options(context), item => item.Entry.Builtin?.Verb == "hear_pilgrim_account");
        Assert.True(option.Open);
        Assert.Equal(offer, option.PilgrimAccount);
        List<ActionOption> offered = advisor.Options(context).Where(item => item.Open).ToList();
        // A real reunion belongs in the first conversation slots, before ordinary small talk.
        Assert.Contains(option, ActionAdvisor.ConversationStarters(context, offered));
        ActionOption chat = Assert.Single(advisor.Options(context), item => item.Entry.Key == "core:interaction/chat");
        Assert.Equal(option, Assert.Single(ActionAdvisor.ConversationStarters(context, new[] { chat, option }, 1)));
        Assert.DoesNotContain(ActionAdvisor.ConversationStarters(context, new[] { option with { Obstacle = "state" } }), item => item.PilgrimAccount.HasValue);
        Assert.Empty(ActionAdvisor.ConversationStarters(context with { Person = null }, offered));
        Assert.Empty(ActionAdvisor.ConversationStarters(context, offered, 0));
        ContentId hearing = Words(referral ? "01_referral" : "01_thanks");
        Assert.DoesNotContain(world.SagaLog, item => item.Beat == world.BeatIndex(hearing));
        world.ClearEvents();
        world.Advance(new SimCommand[]
        {
            new HearPilgrimAccountCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Offer = offer with { Meeting = -1 } }
        });
        Assert.DoesNotContain(world.SagaLog, item => item.Beat == world.BeatIndex(hearing));
        world.Advance(new SimCommand[]
        {
            new HearPilgrimAccountCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Offer = offer },
            new HearPilgrimAccountCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer },
        });

        Assert.Equal(CampaignWorld.PilgrimAccountPractice, world.LifeOf(hero.Id)!.Practice[world.SkillIndex(ContentId.Parse("core:skill/faith"))]);
        Assert.Equal(meeting, Assert.Single(patron.Memories, m => m.Kind == MemoryKind.PilgrimAccountHeard && m.Other == pilgrim.Id).Region);
        var shared = Assert.Single(traveler.Memories, m => m.Kind == MemoryKind.PilgrimAccountShared && m.Other == hero.Id);
        Assert.Equal((meeting, shrine), (shared.Region, shared.Value));
        Assert.Equal(relation + 2, pilgrim.RelationWith(hero.Id));
        Assert.DoesNotContain(advisor.Options(context), item => item.Entry.Builtin?.Verb == "hear_pilgrim_account");
        Assert.DoesNotContain(ActionAdvisor.ConversationStarters(context, advisor.Options(context)), item => item.PilgrimAccount.HasValue);
        Assert.DoesNotContain(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == pilgrim.Id);
        Assert.True(world.KnowsLore(lore, -1, hero.Id));
        Assert.Equal(!alreadyKnows, world.Events.Any(e => e.Kind == CampaignEventKind.LoreFound && e.CharacterA == hero.Id && e.Value == lore));

        int entry = Enumerable.Range(0, world.SagaLog.Count).Single(i => world.SagaLog[i].Beat == world.BeatIndex(hearing));
        Assert.Equal(pilgrim.Id, world.SagaLog[entry].Subject);
        Assert.Equal(shrine, world.SagaLog[entry].Region);
        Assert.DoesNotContain(world.SagaLog, item => item.Beat == world.BeatIndex(Words(referral ? "01_thanks" : "01_referral")));
        int heroId = hero.Id;
        int witness = pilgrim.Id;
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        pilgrim = world.CharacterById(witness)!;
        SagaEntry opened = world.SagaLog[entry];
        Assert.Equal(witness, opened.Subject);
        Assert.Contains(world.SoulOf(witness)!.Memories, m => m.Kind == MemoryKind.PilgrimAccountShared && m.Other == heroId
            && m.Region == meeting && m.Value == shrine);
        ReplyDef warm = world.Content.Replies.First(reply => reply.Id.Name == "m_pilgrim_account_shared");
        ReplyDef cold = world.Content.Replies.First(reply => reply.Id.Name == "m_pilgrim_account_shared_cold");
        Character outsider = world.People.First(person => person.IsAlive && person.Id != heroId && person.Id != witness);
        Assert.False(Replies.Fits(world, warm, "chat", true, pilgrim, outsider));
        Assert.False(Replies.Fits(world, cold, "chat", true, pilgrim, outsider));
        Assert.NotEqual(Replies.Fits(world, warm, "chat", true, pilgrim, hero), Replies.Fits(world, cold, "chat", true, pilgrim, hero));
        Assert.DoesNotContain(world.PilgrimPatronageLeads(hero), lead => lead.Pilgrim == witness);
        hero.Silver = 7;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(opened, world.SagaBeats[opened.Beat].Options[0]));
        hero.Silver = 40;
        int prior = pilgrim.RelationWith(heroId);
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = choice } });
        Assert.Equal(choice, world.SagaChosen(entry));
        Assert.Equal(choice == 0 ? 32 : 40, hero.Silver);
        Assert.Equal(prior + (choice == 0 ? 2 : 6), pilgrim.RelationWith(heroId));

        var appointment = new SagaVisit(entry, shrine, opened.Day + (choice == 0 ? 12 : 10));
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(appointment, world.PromisedSagaVisits(heroId));
        ContentId ending = Words($"02_{(referral ? "referral" : "thanks")}_{(choice == 0 ? "public" : "private")}");
        int endingBeat = world.BeatIndex(ending);
        Assert.DoesNotContain(world.SagaLog, item => item.Beat == endingBeat);
        int neighbour = world.LinksOf(shrine).First(region => !world.IsSea(region));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, appointment.EarliestDay * CampaignWorld.TicksPerDay);
        hero.Region = neighbour;
        RunSagaDay(world);
        Assert.DoesNotContain(world.SagaLog, item => item.Beat == endingBeat);
        Assert.Contains(appointment, world.PromisedSagaVisits(heroId));

        CampaignTestTravel.RideTo(world, hero, shrine);
        RunSagaDay(world);
        SagaEntry returned = Assert.Single(world.SagaLog, item => item.Beat == endingBeat);
        Assert.Equal(witness, returned.Subject);
        Assert.Equal(shrine, returned.Region);
        Assert.NotNull(world.SagaBeats[returned.Beat].SubjectGreeting);
        int written = world.LoreIndex(ContentId.Parse("core:lore/zz_pilgrim_words_two_voices"));
        Assert.Equal(choice == 0, world.KnowsLore(written, -1, heroId));
        Assert.DoesNotContain(appointment, world.PromisedSagaVisits(heroId));
        AgeRecord age = WorldLegacy.Record(world, "pilgrim-words", "core:scenario/five_continents", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ending, Assert.Single(age.Decisions, item => item.Beat == hearing).EchoBeat);
    }

    private static ContentId Words(string suffix) => ContentId.Parse("core:saga/zz_pilgrim_words_" + suffix);

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        return copy;
    }

    private static void RunSagaDay(CampaignWorld world)
        => typeof(CampaignWorld).GetMethod("SagaDaily",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(world, null);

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

    [Fact]
    public void APatronCanChooseWhichWaitingPilgrimToHear()
    {
        (_, CampaignWorld world, Character hero, Character pilgrim, int shrine) = Start();
        int faith = world.FaithOf(pilgrim);
        Character other = world.People.First(person => person.Id != hero.Id && person.Id != pilgrim.Id
            && world.MayTravel(person) && world.FaithOf(person) == faith);
        hero.Region = shrine;
        Soul patron = world.SoulOf(hero.Id)!;
        foreach (Character witness in new[] { pilgrim, other })
        {
            witness.Region = shrine;
            witness.ChangeRelation(hero.Id, 100);
            patron.Remember(new Memory(world.Day, MemoryKind.PilgrimThanksReceived, witness.Id, shrine, -1));
            world.SoulOf(witness.Id)!.Remember(new Memory(world.Day, MemoryKind.PilgrimThanked, hero.Id, shrine, -1));
        }

        Assert.Equal(2, world.PilgrimPatronageLeads(hero).Count());
        Assert.Equal(other.Id, world.PilgrimAccountOf(hero)?.Witness);
        var first = Assert.IsType<PilgrimAccountOffer>(world.PilgrimAccountOf(hero, pilgrim.Id));
        Assert.Null(world.PilgrimAccountOf(hero, hero.Id));

        world.Advance([new HearPilgrimAccountCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Offer = first,
        }]);
        Assert.Contains(patron.Memories, memory => memory.Kind == MemoryKind.PilgrimAccountHeard && memory.Other == pilgrim.Id);
        Assert.Equal(other.Id, Assert.Single(world.PilgrimPatronageLeads(hero)).Pilgrim);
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
