using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CommanderDraftTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static CampaignSetup Opening(ulong seed) => CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);

    [Fact]
    public void RollsAreReproducibleHaveARealSpecialtyAndSpendExactlyTheSameBudget()
    {
        foreach (ContentId id in new[] { Hanmoe, Cheonwon })
        {
            Culture culture = Content.Value.GetCulture(id);
            foreach (Ability focus in Enum.GetValues<Ability>())
            {
                var distinct = new HashSet<string>();
                for (ulong seed = 0; seed < 200; seed++)
                {
                    HeroSetup first = CommanderDraft.Roll(culture, focus, seed);
                    HeroSetup second = CommanderDraft.Roll(culture, focus, seed);
                    Assert.Null(first.Validate(Content.Value));
                    Assert.Equal(HeroSetup.PointBudget, first.Abilities.Sum());
                    Assert.Equal(focus, CommanderDraft.Focus(first.Abilities));
                    Assert.NotEqual(first.TraitA, first.TraitB);
                    Assert.Equal(first.GivenName, second.GivenName);
                    Assert.NotEqual(first.FamilyName[^1], first.GivenName[0]);
                    Assert.DoesNotMatch(@"(.)\1", first.GivenName);
                    Assert.Equal(first.Abilities.ToArray(), second.Abilities.ToArray());
                    Assert.Equal(first.Looks!.ToArray(), second.Looks!.ToArray());
                    distinct.Add(string.Join(',', first.Abilities));
                }

                Assert.True(distinct.Count > 185);
            }
        }
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void ACustomLeaderIsTheActualGeneralAndSurvivesAnOrdinarySave(int faction, bool ferry)
    {
        CampaignSetup setup = Opening(7);
        int army = Enumerable.Range(0, setup.Armies.Count).First(i =>
            setup.Armies[i].Faction == faction && Content.Value.GetRegion(setup.Armies[i].Region).Capital != ferry);
        HeroSetup pick = CommanderDraft.Roll(Content.Value.GetCulture(setup.Factions[faction].Culture), Ability.Command, 77)
            with { GivenName = "다울", FamilyName = "서", Age = 29, Sex = Sex.Female };
        CampaignSetup with = setup.WithCommander(army, pick).WithHero(null).WithLegacy(null);
        CampaignWorld world = CampaignWorld.Create(ferry ? with.AtMaenaru() : with);
        Assert.Equal(setup.Armies.Count, world.Armies.Count);
        Character leader = world.CharacterById(world.ArmyById(army)!.General)!;
        Assert.Equal("다울", leader.GivenName);
        Assert.Equal("서", leader.FamilyName);
        Assert.Equal(faction, leader.Faction);
        Assert.Equal(army, leader.Army);
        Assert.Equal(pick.Sex, leader.Sex);
        Assert.Equal(pick.Age, world.AgeOf(leader));
        Assert.Equal(pick.TraitA, leader.TraitA);
        Assert.Equal(pick.TraitB, leader.TraitB);
        Assert.Equal(pick.Looks!.ToArray(), Enum.GetValues<LookGene>().Select(leader.Looks.Shown).ToArray());
        Assert.Equal(CharacterPost.General, leader.Post);
        Assert.True(leader.Command > leader.Valour);
        Assert.False(world.IsHero(leader.Id));
        Assert.True(FaceSubjects.UsesGallery(leader.Looks));
        Assert.Single(world.People, p => FaceSubjects.UsesGallery(p.Looks));
        Assert.NotNull(world.HouseOf(leader));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(leader.Name, restored.CharacterById(leader.Id)!.Name);
        Assert.True(FaceSubjects.UsesGallery(restored.CharacterById(leader.Id)!.Looks));
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void TheCourtGetsDifferentFieldSpecialtiesAndDoesNotRerollWhenViewed()
    {
        int different = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            CampaignSetup setup = Opening(seed).WithOfficerTraining();
            CampaignWorld world = CampaignWorld.Create(setup);
            Assert.Equal(world.People.Count, world.People.Select(p => (p.Culture, p.Name)).Distinct().Count());
            foreach (int faction in new[] { 0, 1 })
            {
                Character[] leaders = world.Armies.Where(a => a.Faction == faction)
                    .Select(a => world.CharacterById(a.General)!).ToArray();
                Assert.Equal(2, leaders.Length);
                Assert.NotEqual(leaders[0].Name, leaders[1].Name);
                if (leaders[0].BestAbility() != leaders[1].BestAbility())
                {
                    different++;
                }
            }

            Assert.Equal(Hash(world), Hash(CampaignWorld.Create(setup)));
        }

        Assert.InRange(different, 36, 40); // inherited blood traits can still tip a close result
    }

    [Fact]
    public void RejectsForeignDraftsInvalidTraitsAndUnpaidPoints()
    {
        CampaignSetup setup = Opening(3);
        HeroSetup pick = CommanderDraft.Roll(Content.Value.GetCulture(setup.Factions[setup.Armies[0].Faction].Culture), Ability.Wisdom, 9);
        Assert.Throws<ArgumentException>(() => setup.WithCommander(0, pick with { Culture = pick.Culture == Cheonwon ? Hanmoe : Cheonwon }));
        Assert.Throws<ArgumentException>(() => setup.WithCommander(0, pick with { Abilities = [85, 85, 50, 50, 50] }));
        Assert.Throws<ArgumentException>(() => setup.WithCommander(0, pick with { Abilities = [10, 10, 10, 10, 10] }));
        Assert.Throws<ArgumentException>(() => setup.WithCommander(0, pick with { TraitA = (CharacterTrait)255 }));
        Assert.Throws<ArgumentException>(() => setup.WithCommander(0, pick with { FamilyName = "a\nb" }));
        Assert.Throws<ArgumentOutOfRangeException>(() => setup.WithCommander(-1, pick));
    }

    [Fact]
    public void ScoutingBothCourtsDoesNotChangeTheWorldAndAnAppointmentMatchesThePreview()
    {
        CampaignWorld world = CampaignWorld.Create(Opening(4).WithOfficerTraining());
        ulong before = Hash(world);
        Army army = world.Armies.First(a => a.Faction == 0);
        Character lord = world.CharacterById(army.General)!;
        var equipped = world.GeneralStatsFor(army);
        var incumbent = world.PreviewCommand(army, lord);
        Assert.Equal((equipped.Hp, equipped.Attack, equipped.Defense), (incumbent.Hp, incumbent.Attack, incumbent.Defense));

        Character candidate = world.People.First(p => p.Post == CharacterPost.Courtier
            && world.CanAppoint(0, p, CharacterPost.General, army.Id));
        var prediction = world.PreviewCommand(army, candidate);
        Assert.Equal(before, Hash(world));
        world.Advance([new AppointCommand
        {
            Tick = world.Tick, Sequence = 0, PlayerId = 0, CharacterId = candidate.Id,
            Post = CharacterPost.General, Target = army.Id,
        }]);
        var actual = world.GeneralStatsFor(army);
        Assert.Equal(candidate.Id, army.General);
        Assert.Equal(-1, lord.Army);
        Assert.Equal((prediction.Hp, prediction.Attack, prediction.Defense), (actual.Hp, actual.Attack, actual.Defense));
    }

    [Fact]
    public void TheMapAndItsPreviewAgreeOnGuardStrengthSiegeAndTheFirstGate()
    {
        CampaignWorld world = CampaignWorld.Create(Opening(6).WithOfficerTraining());
        ulong before = Hash(world);
        Army army = world.Armies.First(a => a.Faction == 0);
        int capital = world.CapitalOf(1);
        Assert.Null(world.PlanMarch(army, -1));
        Assert.Null(world.PlanMarch(army, world.RegionCount));
        Assert.Null(world.PlanMarch(army, army.Node));
        Assert.Null(world.PlanMarch(army, capital, world.RegionCount));
        var options = world.MarchOptions(army).ToArray();
        Assert.Equal(world.RegionCount - 1, options.Length);
        var invasion = Assert.Single(options, x => x.Region == capital);
        Assert.True(invasion.Hostile);
        Assert.True(invasion.CanOccupy);
        Assert.Equal(world.CaptureTicksRequired(capital), invasion.CaptureHours * CampaignWorld.TicksPerHour);
        Assert.Equal(world.Armies.Where(a => a.Node == capital && a.Faction == 1).Sum(a => a.Strength), invasion.Defenders);
        Assert.Equal(0, invasion.Levy);
        Assert.Equal(invasion.Path.First(r => world.Regions[r].Owner == 1), invasion.FirstEnemy);
        foreach (var route in options)
        {
            var plan = Assert.IsType<MarchBriefing>(world.PlanMarch(army, route.Region));
            Assert.Equal(route.Path, plan.Path);
            Assert.Equal(world.FindPath(army, army.Node, route.Region), plan.Path);
            var forecast = Assert.IsType<ArmyMarchForecast>(world.ForecastMarch(army, plan.Path, newOrder: true));
            Assert.Equal(forecast.ArrivalTick, plan.Arrival);
            Assert.Equal(forecast.ArrivalFatigue.FloorToInt(), plan.Fatigue);
            Assert.Equal(forecast.FirstShortfallTick, plan.Shortfall);
        }

        int waypoint = options.First(p => !p.Hostile && !invasion.Path.Contains(p.Region)).Region;
        var detour = Assert.IsType<MarchBriefing>(world.PlanMarch(army, capital, waypoint));
        Assert.Contains(waypoint, detour.Path);
        Assert.Equal(waypoint, detour.Via);
        Assert.Equal(before, Hash(world));
        world.Advance([new ArmyMoveCommand
        {
            Tick = world.Tick, Sequence = 0, PlayerId = 0, ArmyId = army.Id,
            Target = world.RegionData(capital).Id, Via = world.RegionData(waypoint).Id,
        }]);
        Assert.Equal(detour.Path[0], army.EdgeTo);
        Assert.Equal(detour.Arrival, world.ForecastMarch(army, army.Path)!.Value.ArrivalTick);
    }

    [Fact]
    public void TurningBackDoesNotShowTheAbandonedDestinationAsAStop()
    {
        CampaignWorld world = CampaignWorld.Create(Opening(7).WithOfficerTraining());
        Army army = world.Armies.First(a => a.Faction == 0);
        int origin = army.Node;
        var shortest = world.MarchOptions(army).MinBy(r => r.Arrival)!;
        world.Advance([new ArmyMoveCommand
        {
            Tick = world.Tick, Sequence = 0, PlayerId = 0, ArmyId = army.Id, Target = world.RegionData(shortest.Region).Id,
        }]);
        Assert.Equal(-1, army.Node);
        var route = Assert.IsType<MarchBriefing>(world.PlanMarch(army, origin));
        Assert.Equal(origin, Assert.Single(route.Path));
        Assert.Equal(-1, route.FirstEnemy);
        Assert.Equal(origin, world.MarchOptions(army).Single(r => r.Region == origin).Path.Single());
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
