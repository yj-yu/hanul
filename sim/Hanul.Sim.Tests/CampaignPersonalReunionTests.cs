using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignPersonalReunionTests
{
    private static readonly ContentDatabase Content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
    private static readonly CampaignSetup WorldSetup = CampaignSetup.FromScenario(
        Content, ContentId.Parse("core:scenario/five_continents"), 59);

    [Fact]
    public void ARealArrivalLetsTheRecipientRepayTheirHelperOnceAndChooseTheSameMarketCrew()
    {
        CampaignWorld world = CampaignWorld.Create(WorldSetup);
        int region = Enumerable.Range(0, world.RegionCount).First(r => r % 12 == 0 && world.CityAt(r) is not null
            && world.LinksOf(r).Any(n => world.CityAt(n) is not null && world.Regions[n].Owner == world.Regions[r].Owner));
        int other = world.LinksOf(region).First(n => world.CityAt(n) is not null && world.Regions[n].Owner == world.Regions[region].Owner);
        City market = world.CityAt(region)!;
        market.Coffer = 20_000;
        market.Peril = market.Hard = 0;
        Character[] people = world.People.Where(world.MayTravel).Take(3).ToArray();
        var (stranger, debtor, helper) = (people[0], people[1], people[2]);
        foreach (Character person in world.People.Where(world.MayTravel))
        {
            person.Region = other;
        }

        debtor.Region = helper.Region = region;
        debtor.Silver = 12;
        helper.Silver = 60;
        debtor.ChangeRelation(helper.Id, 90);
        helper.ChangeRelation(debtor.Id, 90);
        world.TryPersonalSupport(region, [debtor.Id, helper.Id]);
        Assert.Equal(18, debtor.Silver);
        Assert.Equal(54, helper.Silver);
        Clock(world, 8, 0);
        debtor.Silver = 40;
        debtor.Region = other;
        stranger.Region = region;

        world.TryPersonalSupport(region, [stranger.Id, debtor.Id]);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.PersonalFavorRepaid);
        world.Advance([]);
        Assert.Equal(other, debtor.Region);
        Assert.Equal(40, debtor.Silver);

        // Resume a real in-progress trip prepared independently of player ownership.
        debtor.TravelTo = region;
        debtor.ArriveTick = world.Tick + world.TravelTicks(other, region);
        int arrival = debtor.ArriveTick;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, arrival);
        world.Advance([]);
        Assert.Equal(region, debtor.Region);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == debtor.Id && e.Region == region);
        Clock(world, 12, 0);
        var restored = Reload(world, WorldSetup);

        foreach (CampaignWorld run in new[] { world, restored })
        {
            var payer = run.CharacterById(debtor.Id)!;
            var recipient = run.CharacterById(helper.Id)!;
            run.TryPersonalSupport(region, [stranger.Id, payer.Id, recipient.Id]);
            Assert.Contains(new Memory(12, MemoryKind.PersonalFavorRepaid, recipient.Id, region, 6), run.SoulOf(payer.Id)!.Memories);
            Assert.Equal(34, payer.Silver);
            Assert.Equal(60, recipient.Silver);

            Clock(run, 12, 9, -1);
            run.Advance([]);
            Assert.Equal(recipient.Id, run.ActiveMarketPartnerOf(payer));
            Assert.Equal(payer.Id, run.ActiveMarketPartnerOf(recipient));
            Assert.False(run.IsWorkingMarketShift(run.CharacterById(stranger.Id)!));
            Assert.True(run.CityAt(region)!.Coffer < 20_000);

            Clock(run, 20, 0);
            run.TryPersonalSupport(region, [stranger.Id, payer.Id, recipient.Id]);
            Assert.Single(run.SoulOf(payer.Id)!.Memories, m => m.Kind == MemoryKind.PersonalFavorRepaid);
        }
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void AnIdleTravelerMakesAnActualJourneyToTheirFormerHelper()
    {
        CampaignWorld world = CampaignWorld.Create(WorldSetup);
        Character traveler = world.People.First(world.MayTravel);
        Character helper = world.People.First(p => p.Id != traveler.Id && p.Post == CharacterPost.Courtier);
        (int from, int to) = Enumerable.Range(0, world.RegionCount).SelectMany(r => world.LinksOf(r)
            .Where(n => world.CityAt(r) is not null && world.CityAt(n) is not null
                && world.Regions[r].Owner == world.Regions[n].Owner).Select(n => (r, n))).First();
        traveler.Region = from;
        helper.Region = to;
        traveler.ChangeRelation(helper.Id, 95);
        helper.ChangeRelation(traveler.Id, 95);
        world.CityAt(to)!.Peril = 0;
        world.CityAt(to)!.Coffer = 0;
        world.CityAt(from)!.Coffer = 0;
        Soul soul = world.SoulOf(traveler.Id)!;
        soul.ClearAim();
        soul.RestUntil = 0;
        soul.Remember(new Memory(0, MemoryKind.PersonalSupportReceived, helper.Id, from, 4));

        for (int day = 8; day < 16 && traveler.TravelTo < 0; day++)
        {
            Clock(world, day, 24, -1);
            world.Advance([]);
        }

        Assert.Equal(from, traveler.Region);
        Assert.Equal(to, traveler.TravelTo);
        Assert.True(traveler.ArriveTick > world.Tick);
        Assert.False(soul.HasAim);
        for (int i = world.Tick; i <= traveler.ArriveTick && traveler.TravelTo >= 0; i++)
        {
            world.Advance([]);
        }

        Assert.Equal(to, traveler.Region);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == traveler.Id);
    }

    [Fact]
    public void ReturningAKindnessLetsTwoCourtsConsiderAnAllianceAndAnswerSeparately()
    {
        CampaignSetup setup = PeacefulBorder();
        CampaignWorld world = CampaignWorld.Create(setup);
        Assert.True(world.Neighbours(0, 1));
        Assert.False(world.SharedEnemy(0, 1));
        int region = Enumerable.Range(0, world.RegionCount).First(r => r % 4 == 0 && world.CityAt(r) is not null);
        Character a = Official(world, 0, region);
        Character b = Official(world, 1, region);
        a.Silver = 12;
        b.Silver = 60;
        a.ChangeRelation(b.Id, 90);
        b.ChangeRelation(a.Id, 90);
        SetCourtOpinion(world, 0, 1, 40);
        SetCourtOpinion(world, 1, 0, 40);
        world.TryPersonalSupport(region, [a.Id, b.Id]);
        Assert.Equal(18, a.Silver);
        Assert.Equal(0, world.CourtReferralBonus(0, 1));
        Assert.False(world.WouldAccept(TestOffer()));

        Clock(world, 16, CampaignAi.CourtHour);
        Assert.DoesNotContain(new CampaignAi(0, 0).Think(world), c =>
            c is DiplomacyCommand { Action: DiplomaticAction.ProposeAlliance, Target: 1 });
        world.TryPersonalSupport(region, [a.Id, b.Id]);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtReferral && e.CharacterA == a.Id && e.CharacterB == b.Id);
        Assert.True(world.CourtReferralBonus(0, 1) > 0);
        Assert.True(world.WouldAccept(TestOffer()));

        CampaignWorld copy = Reload(world, setup);
        Assert.Equal(Hash(world), Hash(copy));
        Assert.True(copy.WouldAccept(TestOffer()));
        SetCourtOpinion(copy, 1, 0, 15);
        Assert.False(copy.WouldAccept(TestOffer()));
        SetCourtOpinion(copy, 1, 0, 40);
        DiplomacyCommand proposed = Assert.Single(new CampaignAi(0, 0).Think(copy).OfType<DiplomacyCommand>(),
            cmd => cmd is { Action: DiplomaticAction.ProposeAlliance, Target: 1 });
        copy.Advance([proposed]);
        DiplomaticOffer pending = Assert.Single(copy.Offers, offer => offer is { From: 0, To: 1, Action: DiplomaticAction.ProposeAlliance });
        Assert.False(copy.Allied(0, 1));
        Clock(copy, 17, CampaignAi.CourtHour);
        AnswerOfferCommand accepted = Assert.Single(new CampaignAi(1, 1).Think(copy).OfType<AnswerOfferCommand>(),
            cmd => cmd.OfferId == pending.Id);
        Assert.True(accepted.Accept);
        copy.Advance([accepted]);
        Assert.True(copy.Allied(0, 1));

        static DiplomaticOffer TestOffer() => new(-1, 0, 1, DiplomaticAction.ProposeAlliance, 0, -1, 0, 19);
    }

    [Fact]
    public void MutualHelpAcrossABorderRaisesGoodwillBetweenBothTownsCourts()
    {
        CampaignWorld world = CampaignWorld.Create(PeacefulBorder());
        var (origin, destination) = Enumerable.Range(0, world.RegionCount)
            .Where(r => world.Regions[r].Owner == 0 && world.CityAt(r) is not null)
            .SelectMany(r => world.LinksOf(r).Where(n => world.Regions[n].Owner == 1 && world.CityAt(n) is not null)
                .Select(n => (r, n))).First();
        SetCourtOpinion(world, 0, 1, 40);
        SetCourtOpinion(world, 1, 0, 40);
        Character[] travelers = world.People.Where(world.MayTravel).Take(2).ToArray();
        var (payer, helper) = (travelers[0], travelers[1]);
        foreach (Character traveler in travelers)
        {
            traveler.Region = origin;
            traveler.Relations.Clear();
        }
        payer.Silver = 12;
        helper.Silver = 60;
        payer.ChangeRelation(helper.Id, 90);
        helper.ChangeRelation(payer.Id, 90);

        int day = (4 - origin % 4) % 4;
        Clock(world, day, 0);
        world.TryPersonalSupport(origin, [payer.Id, helper.Id]);
        Assert.Contains(world.SoulOf(payer.Id)!.Memories, m => m.Kind == MemoryKind.PersonalSupportReceived && m.Region == origin);
        Assert.Equal(0, world.CourtReferralBonus(0, 1));
        Assert.Equal(40, world.OpinionOf(0, 1));

        foreach (Character traveler in travelers)
        {
            traveler.TravelTo = destination;
            traveler.ArriveTick = world.Tick + world.TravelTicks(origin, destination);
        }
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, payer.ArriveTick);
        world.Advance([]);
        Assert.All(travelers, p => Assert.Equal(destination, p.Region));
        int reunion = world.Day + 8;
        reunion += (4 - (reunion + destination) % 4) % 4;
        Clock(world, reunion, 0);
        world.TryPersonalSupport(destination, [payer.Id, helper.Id]);

        Assert.Equal(42, world.OpinionOf(0, 1));
        Assert.Equal(42, world.OpinionOf(1, 0));
        Assert.True(world.CourtReferralBonus(0, 1) > 0);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtReferral && e.Amount == 1 && e.Region == destination);
        Assert.False(world.Allied(0, 1));
    }

    [Fact]
    public void ARepaymentWithProvisionsClosesTheSameFavorForAutonomousReunions()
    {
        CampaignWorld world = CampaignWorld.Create(WorldSetup);
        int region = world.Cities.First(c => c.Region % 4 == 0).Region;
        Character[] friends = world.People.Where(world.MayTravel).Take(2).ToArray();
        var (payer, helper) = (friends[0], friends[1]);
        payer.Region = helper.Region = region;
        payer.Silver = helper.Silver = 60;
        payer.ChangeRelation(helper.Id, 90);
        helper.ChangeRelation(payer.Id, 90);
        Soul soul = world.SoulOf(payer.Id)!;
        soul.Remember(new Memory(0, MemoryKind.PersonalSupportReceived, helper.Id, region, 6));
        soul.Remember(new Memory(7, MemoryKind.ReturnedPersonalSupport, helper.Id, region, 2));
        Clock(world, 12, 0);
        world.TryPersonalSupport(region, [payer.Id, helper.Id]);

        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.PersonalFavorRepaid);
        Assert.Equal(60, payer.Silver);
        Assert.Equal(60, helper.Silver);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyAQuietBorderLetsReturningMarketPartnersTurnAPaidFavorIntoAnAlliance(bool camp)
    {
        CampaignSetup setup = PeacefulBorder();
        CampaignWorld world = CampaignWorld.Create(setup);
        var (market, neighbour) = Enumerable.Range(0, world.RegionCount)
            .Where(r => world.Regions[r].Owner == 0 && world.CityAt(r) is not null)
            .SelectMany(r => world.LinksOf(r).Where(n => world.Regions[n].Owner == 1
                && world.CityAt(n) is not null && world.WayBetween(r, n) >= 0).Select(n => (r, n))).First();
        Character[] riders = world.People.Where(world.MayTravel).ToArray();
        Character payer = riders[0];
        Character helper = riders[1];
        foreach (Character rider in riders)
        {
            rider.Region = neighbour;
        }

        payer.Region = helper.Region = market;
        payer.Silver = 12;
        helper.Silver = 60;
        payer.ChangeRelation(helper.Id, 90);
        helper.ChangeRelation(payer.Id, 90);
        SetCourtOpinion(world, 0, 1, 48);
        SetCourtOpinion(world, 1, 0, 48);

        int day = (4 - market % 4) % 4;
        Clock(world, day, 0);
        world.TryPersonalSupport(market, [payer.Id, helper.Id]);
        Assert.Equal(18, payer.Silver);
        payer.Silver = 35;
        Clock(world, day + 8, 0);
        world.TryPersonalSupport(market, [payer.Id, helper.Id]);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PersonalFavorRepaid);

        int workDay = world.Day + (3 - (world.Day + market) % 3) % 3;
        City city = world.CityAt(market)!;
        city.Coffer = 20_000;
        city.Peril = city.Hard = 0;
        world.CityAt(neighbour)!.Peril = world.CityAt(neighbour)!.Hard = 0;
        Clock(world, workDay, 9, -1);
        world.Advance([]);
        Assert.Equal(helper.Id, world.ActiveMarketPartnerOf(payer));
        Assert.Equal(0, world.CourtReferralBonus(0, 1));
        var example = new DiplomaticOffer(-1, 0, 1, DiplomaticAction.ProposeAlliance, 0, -1, 0, workDay + 16);
        Assert.False(world.WouldAccept(example));

        if (camp)
        {
            foreach (int town in world.LinksOf(market))
            {
                if (world.Regions[town].Owner == 1 && world.WayBetween(market, town) is int road and >= 0)
                {
                    world.Ways[road].Camp = 6;
                }
            }
        }

        Clock(world, workDay + 3, 9, -1);
        world.Advance([]);
        Assert.Equal(helper.Id, world.ActiveMarketPartnerOf(payer));
        Assert.Equal(18_000, city.Coffer);
        Assert.Equal(camp ? 48 : 50, world.OpinionOf(0, 1));
        if (camp)
        {
            Assert.Equal(0, world.CourtReferralBonus(0, 1));
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.CourtReferral);
            return;
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtReferral && e.Amount == 2
            && e.CharacterA == payer.Id && e.CharacterB == helper.Id);
        Assert.True(world.WouldAccept(example));
        CampaignWorld copy = Reload(world, setup);
        Assert.Equal(Hash(world), Hash(copy));
        int proposalDay = (world.Day / 16 + 1) * 16;
        Clock(copy, proposalDay, CampaignAi.CourtHour);
        DiplomacyCommand proposed = Assert.Single(new CampaignAi(0, 0).Think(copy).OfType<DiplomacyCommand>(),
            cmd => cmd is { Action: DiplomaticAction.ProposeAlliance, Target: 1 });
        copy.Advance([proposed]);
        DiplomaticOffer pending = Assert.Single(copy.Offers, offer => offer is { From: 0, To: 1, Action: DiplomaticAction.ProposeAlliance });
        Assert.False(copy.Allied(0, 1));
        Clock(copy, proposalDay + 1, CampaignAi.CourtHour);
        AnswerOfferCommand accepted = Assert.Single(new CampaignAi(1, 1).Think(copy).OfType<AnswerOfferCommand>(),
            cmd => cmd.OfferId == pending.Id);
        Assert.True(accepted.Accept);
        copy.Advance([accepted]);
        Assert.True(copy.Allied(0, 1));
    }

    private static Character Official(CampaignWorld world, int faction, int region)
    {
        Character official = world.People.First(p => p.Faction == faction && p.Post == CharacterPost.Courtier && p.Army < 0);
        official.Region = region;
        official.Merit = Character.RankMerit[1];
        official.Relations.Clear();
        return official;
    }

    private static CampaignSetup PeacefulBorder()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content, 59,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        return new CampaignSetup(Content, 59, setup.Factions, [], setup.Regions, calendar: setup.Calendar, drifters: 4)
        {
            Wars = "none",
        };
    }

    private static void SetCourtOpinion(CampaignWorld world, int from, int to, int value) =>
        typeof(CampaignWorld).GetMethod("ChangeOpinion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, [from, to, value - world.OpinionOf(from, to)]);

    private static void Clock(CampaignWorld world, int day, int hour, int offset = 0) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!
            .SetValue(world, day * CampaignWorld.TicksPerDay + hour * CampaignWorld.TicksPerHour + offset);

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        var restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
