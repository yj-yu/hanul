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

    private static (CampaignWorld, Character, Character, int) OpenWorld()
    {
        CampaignWorld world = CampaignWorld.Create(Setup());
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

    private static CampaignSetup Setup() => CampaignSetup.BorderWar(Content.Value, 701,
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
