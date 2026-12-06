using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRumourInquiryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void OnlySomeonePresentAtTheSourceCanCheckAnAccount()
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld();
        Rumour rumour = world.StartRumour(RumourKind.Slander, hero.Id, -1, source, 0, 3, planter.Id)!;
        int neighbour = world.LinksOf(source)[0];
        Assert.True(rumour.Tell(neighbour));
        hero.Region = neighbour;
        Assert.Equal("rumour_origin", world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate));
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Assert.Null(world.RumourReportOf(hero.Id, rumour.Id));

        hero.Region = source;
        hero.TravelTo = neighbour;
        hero.ArriveTick = world.Tick + 100;
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Assert.Null(world.RumourReportOf(hero.Id, rumour.Id));
        Assert.Equal(100, hero.Silver);

        hero.TravelTo = -1;
        hero.ArriveTick = -1;
        world.Advance(new SimCommand[] {
            Command(world, hero, rumour, RumourInquiryAction.Investigate, sequence: 1),
            Command(world, hero, rumour, RumourInquiryAction.Investigate, sequence: 2),
        });
        Assert.Equal(100 - CampaignWorld.RumourInquiryFee, hero.Silver);
        Assert.Single(world.SoulOf(hero.Id)!.Memories, m => CampaignWorld.IsRumourReport(m.Kind) && m.Value == rumour.Id);
        Assert.True(world.IsBusy(hero));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APassingArmyCannotInvestigateEvenAtTheSourceNode(bool marching)
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld();
        var unit = world.RecruitsOf(source).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * 10 + 60);
        world.Regions[source].Recruits = Math.Max(world.Regions[source].Recruits, 10);
        world.Advance(new SimCommand[] { new RaiseBandCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1,
            CharacterId = hero.Id, Unit = unit.Id, Count = 10,
        } });
        Army army = Assert.IsType<Army>(world.ArmyById(hero.Army));
        Assert.Equal(source, army.Node);
        Assert.Equal(ArmyState.Idle, army.State);

        Rumour rumour = world.StartRumour(RumourKind.Slander, hero.Id, -1, source, 0, 3, planter.Id)!;
        if (marching)
        {
            army.Path.Add(world.LinksOf(source)[0]);
            army.State = ArmyState.Marching;
        }

        int silver = hero.Silver;
        Assert.Equal(marching ? "march" : null, world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate));
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Assert.Equal(silver - (marching ? 0 : CampaignWorld.RumourInquiryFee), hero.Silver);
        Assert.Equal(!marching, world.RumourReportOf(hero.Id, rumour.Id).HasValue);
        Assert.Equal(!marching, world.IsBusy(hero));
    }

    [Fact]
    public void ACorroboratedStoryCannotBeSuppressedByAnInvestigator()
    {
        (CampaignWorld world, Character hero, _, int source) = OpenWorld();
        Rumour rumour = world.StartRumour(RumourKind.Victory, hero.Id, -1, source, 0, 3)!;
        Assert.Null(world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate));
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Assert.Equal(MemoryKind.RumourCorroborated, world.RumourReportOf(hero.Id, rumour.Id)?.Kind);
        PassInquiryTime(world);
        Assert.Equal("rumour_proof", world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.CorrectQuietly));
        Apply(world, hero, rumour, RumourInquiryAction.CorrectQuietly);
        Assert.False(rumour.Debunked);
        Assert.Contains(rumour, world.RumoursHeardAt(source));
    }

    [Fact]
    public void ProofOfFabricationMayLeaveThePlantersNamePrivate()
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld();
        planter.Set(Ability.Wisdom, 65);
        planter.Set(Ability.Charm, 65);
        hero.Set(Ability.Wisdom, 40);
        hero.Set(Ability.Charm, 40);
        while (world.CunningOf(hero) + 14 < world.CunningOf(planter) && hero.Wisdom < Character.MaxAbility)
        {
            hero.Raise(Ability.Wisdom, 1);
            hero.Raise(Ability.Charm, 1);
        }

        Rumour rumour = world.StartRumour(RumourKind.Slander, hero.Id, -1, source, 0, 3, planter.Id)!;
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Memory report = Assert.IsType<Memory>(world.RumourReportOf(hero.Id, rumour.Id));
        Assert.Equal(MemoryKind.RumourFabricated, report.Kind);
        Assert.Equal(-1, report.Other);
        PassInquiryTime(world);
        Assert.Equal("rumour_identity", world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.NamePlanter));
        Apply(world, hero, rumour, RumourInquiryAction.NamePlanter);
        Assert.False(rumour.Debunked);
        Assert.Null(world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.CorrectQuietly));
    }

    [Fact]
    public void TheSameProofCanQuietlyCorrectOrPubliclyNameWithDifferentConsequences()
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld();
        Character target = world.RulerOf(0)!;
        planter.Fame = 40;
        Rumour rumour = world.StartRumour(RumourKind.Slander, target.Id, -1, source, target.Faction, 3, planter.Id)!;
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Memory report = Assert.IsType<Memory>(world.RumourReportOf(hero.Id, rumour.Id));
        Assert.Equal(MemoryKind.RumourFabricated, report.Kind);
        Assert.Equal(planter.Id, report.Other);
        PassInquiryTime(world);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld other = CampaignWorld.Create(Setup());
        other.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(other));
        Assert.Equal(report, other.RumourReportOf(hero.Id, rumour.Id));

        int opinion = world.OpinionOf(0, planter.Faction);
        int regard = planter.RelationWith(hero.Id);
        Apply(world, hero, rumour, RumourInquiryAction.CorrectQuietly);
        Assert.True(rumour.Debunked);
        Assert.DoesNotContain(rumour, world.RumoursHeardAt(source));
        Assert.Equal(40, planter.Fame);
        Assert.Equal(opinion, world.OpinionOf(0, planter.Faction));
        Assert.Equal(regard, planter.RelationWith(hero.Id));
        Assert.Equal(MemoryKind.RumourCorrected, world.RumourReportOf(hero.Id, rumour.Id)?.Kind);
        Apply(world, hero, rumour, RumourInquiryAction.NamePlanter);
        Assert.Equal(40, planter.Fame);

        Character otherHero = other.CharacterById(hero.Id)!;
        Character otherPlanter = other.CharacterById(planter.Id)!;
        Rumour otherRumour = other.Rumours.Single(r => r.Id == rumour.Id);
        Apply(other, otherHero, otherRumour, RumourInquiryAction.NamePlanter);
        Assert.True(otherRumour.Debunked);
        Assert.Equal(37, otherPlanter.Fame);
        Assert.Equal(regard - 14, otherPlanter.RelationWith(hero.Id));
        Assert.True(other.OpinionOf(0, planter.Faction) < opinion);
        Assert.Equal(MemoryKind.RumourNamed, other.RumourReportOf(hero.Id, rumour.Id)?.Kind);
        Assert.Contains(other.Events, e => e.Kind == CampaignEventKind.RumourCorrectedByHero && e.CharacterB == planter.Id);
    }

    [Theory]
    [InlineData(701, false, RumourAftermathChoice.KeepPrivate, 7, 0, true)]
    [InlineData(702, false, RumourAftermathChoice.AskForGoodWord, 2, 7, true)]
    [InlineData(703, true, RumourAftermathChoice.OfferTruce, 9, 0, true)]
    [InlineData(704, true, RumourAftermathChoice.OfferTruce, 0, 0, false)]
    public void ACorrectedRumourChangesAReunionInAnotherTown(ulong seed, bool publiclyNamed, RumourAftermathChoice choice,
        int regardGain, int reputeGain, bool accepted)
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld((int)seed);
        Character target = world.RulerOf(0)!;
        var rumour = world.StartRumour(RumourKind.Slander, target.Id, -1, source, target.Faction, 3, planter.Id)!;
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        PassInquiryTime(world);
        Apply(world, hero, rumour, publiclyNamed ? RumourInquiryAction.NamePlanter : RumourInquiryAction.CorrectQuietly);
        Assert.True(rumour.Debunked);

        int town = world.LandRegions.First(region => region != source && world.HasTown(region));
        Character other = publiclyNamed ? planter : target;
        hero.Region = town;
        Assert.Null(world.QuoteRumourAftermath(hero, other, choice));
        other.Region = town;
        other.ChangeRelation(hero.Id, accepted ? 100 : -200);
        if (accepted)
        {
            Soul soul = world.SoulOf(other.Id)!;
            soul.Facets[(int)Facet.Honor] = 100;
            soul.Facets[(int)Facet.Compassion] = 100;
            other.ChangeRelation(hero.Id, -40);
        }

        if (!publiclyNamed)
        {
            planter.Region = town;
            Assert.Null(world.QuoteRumourAftermath(hero, planter, RumourAftermathChoice.OfferTruce));
        }

        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        var context = new ActionContext { World = world, Actor = hero, Person = other };
        ActionOption[] options = advisor.Options(context).Where(option => option.RumourAftermath.HasValue).ToArray();
        Assert.Equal(publiclyNamed ? 1 : 2, options.Length);
        RumourAftermath offer = Assert.Single(options, option => option.RumourAftermath!.Value.Choice == choice).RumourAftermath!.Value;
        Assert.Equal((town, rumour.Id, accepted, regardGain, reputeGain), (offer.Region, offer.Rumour, offer.Accepted, offer.Regard, offer.Repute));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(Setup(seed));
        loaded.Load(new SimReader(writer.WrittenMemory));
        Character loadedHero = loaded.CharacterById(hero.Id)!;
        Character loadedOther = loaded.CharacterById(other.Id)!;
        Assert.Equal(offer, loaded.QuoteRumourAftermath(loadedHero, loadedOther, choice));
        int regardBefore = other.RelationWith(hero.Id);
        int reputeBefore = world.ReputeIn(hero.Id, town);
        var command = new DiscussRumourAftermathCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Offer = offer,
        };
        world.Advance([command, command with { Sequence = 2 }]);
        loaded.Advance([command]);

        Assert.Equal(regardBefore + regardGain, other.RelationWith(hero.Id));
        Assert.Equal(reputeBefore + reputeGain, world.ReputeIn(hero.Id, town));
        Assert.Equal(Hash(world), Hash(loaded));
        Assert.Equal(offer, Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RumourAftermathDiscussed).RumourAftermath);
        Assert.Null(world.QuoteRumourAftermath(hero, other, choice));
        Assert.Null(world.QuoteRumourAftermath(hero, other, RumourAftermathChoice.KeepPrivate));
    }

    [Theory]
    [InlineData(701, -60, MemoryKind.RumourUnclear, false)]
    [InlineData(702, 0, MemoryKind.RumourFabricated, false)]
    [InlineData(703, 80, MemoryKind.RumourFabricated, true)]
    public void ASecondTownsTrustCanBreakTheCaseOrLeaveItUnsolved(int seed, int repute, MemoryKind expected, bool named)
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld(seed);
        hero.Set(Ability.Wisdom, 30);
        hero.Set(Ability.Charm, 30);
        int concealment = world.CunningOf(hero) + 30;
        while (world.CunningOf(planter) < concealment)
        {
            planter.Raise(Ability.Wisdom, 1);
            planter.Raise(Ability.Charm, 1);
        }
        Assert.Equal(concealment, world.CunningOf(planter));
        int[] towns = Enumerable.Range(0, world.RegionCount).Where(town => town != source && world.HasTown(town)).Take(2).ToArray();
        int witness = towns[0], other = towns[1];
        Rumour rumour = world.StartRumour(RumourKind.Slander, hero.Id, -1, source, 0, 3, planter.Id)!;
        Assert.True(rumour.Tell(witness));
        Assert.False(world.CanCheckRumourWitness(hero, rumour, witness));
        Apply(world, hero, rumour, RumourInquiryAction.Investigate);
        Assert.Equal(MemoryKind.RumourUnclear, world.RumourReportOf(hero.Id, rumour.Id)?.Kind);
        PassInquiryTime(world);
        Assert.True(world.CanFollowRumourLead(hero, rumour, witness));
        Assert.False(world.CanFollowRumourLead(hero, rumour, other));
        Assert.True(rumour.Tell(other));

        var visit = new SavedRumourVisit(hero.Id, witness, rumour.Id);
        Assert.True(visit.Fits(world, hero.Id));
        hero.Region = witness;
        world.AddRepute(hero, witness, repute);
        int silver = hero.Silver;
        Assert.Null(world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.CheckWitness));
        world.Advance(new SimCommand[] { Command(world, hero, rumour, RumourInquiryAction.CheckWitness, sequence: 1) with { WitnessRegion = other } });
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(source, world.RumourReportOf(hero.Id, rumour.Id)?.Region);
        world.Advance(new SimCommand[] { Command(world, hero, rumour, RumourInquiryAction.CheckWitness, sequence: 1) with { WitnessRegion = witness } });
        Assert.Equal(silver - CampaignWorld.RumourInquiryFee, hero.Silver);
        Memory report = Assert.IsType<Memory>(world.RumourReportOf(hero.Id, rumour.Id));
        Assert.Equal(witness, report.Region);
        Assert.Equal(expected, report.Kind);
        Assert.Equal(named ? planter.Id : -1, report.Other);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var restored = CampaignSaveFile.Restore(Content.Value,
            CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RumourVisit: visit), world));
        Assert.Equal(report, restored.World.RumourReportOf(hero.Id, rumour.Id));
        Assert.Equal(expected == MemoryKind.RumourFabricated ? visit : null, restored.Extras.RumourVisit);
        PassInquiryTime(world);
        Assert.False(world.CanCheckRumourWitness(hero, rumour, other));
        Assert.Equal("rumour_witness", world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.CheckWitness));
        Assert.Equal(named ? null : expected == MemoryKind.RumourFabricated ? "rumour_identity" : "rumour_proof",
            world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.NamePlanter));

        Apply(world, hero, rumour, named ? RumourInquiryAction.NamePlanter : RumourInquiryAction.CorrectQuietly);
        Assert.Equal(expected == MemoryKind.RumourFabricated, rumour.Debunked);
        if (rumour.Debunked)
        {
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RumourCorrectedByHero
                && e.Region == witness && e.CharacterB == (named ? planter.Id : -1));
        }
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void LocalWitnessesSpendTimeOnAConnectionAndRiskTheirNameOnlyWithProof(bool connected, bool bold, bool knowsIdentity)
    {
        (CampaignWorld world, Character hero, Character planter, int source) = OpenWorld();
        Character witness = world.People.First(person => person.Faction == 0 && person.Post == CharacterPost.Courtier
            && world.LocationOf(person) == source && person.IsAlive && person.IsAdultAt(world.Day, world.DaysPerYear));
        Soul nature = world.SoulOf(witness.Id)!;
        nature.Facets[(int)Facet.Courage] = bold ? (sbyte)95 : (sbyte)-95;
        nature.Facets[(int)Facet.Honor] = bold ? (sbyte)90 : (sbyte)30;
        nature.Facets[(int)Facet.Compassion] = 65;
        witness.TraitA = CharacterTrait.Kind;
        witness.TraitB = bold ? CharacterTrait.Brave : CharacterTrait.Cautious;
        witness.Set(Ability.Wisdom, Character.MaxAbility);
        witness.Set(Ability.Charm, Character.MaxAbility);
        witness.Silver = 100;
        witness.ChangeRelation(hero.Id, connected ? 100 : -100);
        witness.ChangeRelation(planter.Id, -100);
        if (!knowsIdentity)
        {
            planter.Set(Ability.Wisdom, 65);
            planter.Set(Ability.Charm, 65);
            witness.Set(Ability.Wisdom, 45);
            witness.Set(Ability.Charm, 45);
            while (world.CunningOf(witness) + 14 < world.CunningOf(planter) && witness.Wisdom < Character.MaxAbility)
            {
                witness.Raise(Ability.Wisdom, 1);
                witness.Raise(Ability.Charm, 1);
            }
        }

        planter.Fame = 40;
        Rumour rumour = world.StartRumour(RumourKind.Slander, hero.Id, -1, source, 0, 0, planter.Id)!;
        int regard = hero.RelationWith(witness.Id);

        AdvanceToDay(world, 2);
        Assert.Null(world.RumourReportOf(witness.Id, rumour.Id));
        AdvanceToDay(world, 3);
        Assert.False(rumour.Debunked);
        Memory? evidence = world.RumourReportOf(witness.Id, rumour.Id);
        Assert.Equal(connected ? MemoryKind.RumourFabricated : null, evidence?.Kind);
        if (connected)
        {
            Assert.Equal(knowsIdentity ? planter.Id : -1, evidence!.Value.Other);
        }

        AdvanceToDay(world, 4);

        Assert.Equal(connected, rumour.Debunked);
        if (!connected)
        {
            Assert.Equal(40, planter.Fame);
            return;
        }

        bool named = bold && knowsIdentity;
        Assert.Equal(named ? MemoryKind.RumourNamed : MemoryKind.RumourCorrected, world.RumourReportOf(witness.Id, rumour.Id)?.Kind);
        Assert.Equal(named ? 37 : 40, planter.Fame);
        Assert.True(hero.RelationWith(witness.Id) >= regard + (named ? 10 : 6));
        Assert.Contains(world.SoulOf(hero.Id)!.Memories, m => m.Kind == MemoryKind.ReputationDefended && m.Other == witness.Id);
        ReplyDef line = Assert.Single(Content.Value.Replies, r => r.Id.Value == "core:reply/m_defended_reputation");
        Assert.True(Replies.Fits(world, line, "chat", true, witness, hero));
        Assert.False(Replies.Fits(world, line, "chat", true, witness, planter));
        Assert.Contains(Enumerable.Range(0, 64), salt =>
            Replies.PickWithMemory(world, "chat", true, witness, hero, salt)?.Reply.Id == line.Id);
    }

    private static void AdvanceToDay(CampaignWorld world, int until)
    {
        while (world.Day < until)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static (CampaignWorld, Character, Character, int) OpenWorld(int seed = 701)
    {
        CampaignWorld world = CampaignWorld.Create(Setup((ulong)seed));
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id } });
        int source = world.CapitalOf(0);
        hero.Region = source;
        hero.Silver = 100;
        hero.Set(Ability.Wisdom, Character.MaxAbility);
        hero.Set(Ability.Charm, Character.MaxAbility);
        Character planter = world.RulerOf(1)!;
        planter.Set(Ability.Wisdom, Character.MinAbility);
        planter.Set(Ability.Charm, Character.MinAbility);
        return (world, hero, planter, source);
    }

    private static CampaignSetup Setup(ulong seed = 701) => CampaignSetup.BorderWar(Content.Value, seed,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static RumourInquiryCommand Command(CampaignWorld world, Character hero, Rumour rumour, RumourInquiryAction action, int sequence) =>
        new() { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, RumourId = rumour.Id, Action = action };

    private static void Apply(CampaignWorld world, Character hero, Rumour rumour, RumourInquiryAction action) =>
        world.Advance(new SimCommand[] { Command(world, hero, rumour, action, sequence: 1) });

    private static void PassInquiryTime(CampaignWorld world)
    {
        for (int i = 0; i < CampaignWorld.RumourInquiryHours * CampaignWorld.TicksPerHour; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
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
