using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignSaveFileTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ALoadedCampaignPlaysOnExactlyLikeTheOneThatWasSaved()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 31);
        var original = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header)));
        var answered = new HashSet<int>();
        Play(original, answered, days: 30);

        byte[] file = CampaignSaveFile.Write(header with { Tick = original.World.Tick }, new CampaignSaveExtras(new[] { "첫 줄", "둘째 줄" }, answered.Order().ToList()), original.World);
        (CampaignSaveHeader readHeader, CampaignSaveExtras extras, CampaignWorld world, _) = CampaignSaveFile.Restore(Content.Value, file);
        var restored = new Simulation<CampaignWorld>(world);
        var restoredAnswered = new HashSet<int>(extras.AnsweredBattles);

        Assert.Equal(original.World.Tick, readHeader.Tick);
        Assert.Equal("seoul", readHeader.Subtitle);
        Assert.Equal(new[] { "첫 줄", "둘째 줄" }, extras.Chronicle);
        Assert.Null(extras.ChronicleLocations);
        Assert.Equal(Hash(original.World), Hash(restored.World));

        // Both go on with fresh AIs, as a loaded game does: the AIs keep no memory between ticks, so the two must not drift.
        Play(original, answered, days: 30);
        Play(restored, restoredAnswered, days: 30);
        Assert.Equal(Hash(original.World), Hash(restored.World));
    }

    [Fact]
    public void CampaignDelegationSurvivesReloadWithoutChangingTheSimulation()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 31);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        var extras = new CampaignSaveExtras([], [], Delegation: CampaignDelegation.Court | CampaignDelegation.Routine,
            DelegatedRoutineMonth: world.MonthIndex(world.Day));

        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(24, loaded.Header.Version);
        Assert.Equal(extras.Delegation, loaded.Extras.Delegation);
        Assert.Equal(extras.DelegatedRoutineMonth, loaded.Extras.DelegatedRoutineMonth);
        Assert.Equal(Hash(world), Hash(loaded.World));
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));

        byte[] oldFile = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world);
        var old = CampaignSaveFile.Restore(Content.Value, oldFile);
        Assert.Equal(CampaignDelegation.None, old.Extras.Delegation);
        Assert.Equal(-1, old.Extras.DelegatedRoutineMonth);
        Assert.Equal(Hash(world), Hash(old.World));
    }

    [Fact]
    public void NamedDelegationRoundTripsWithoutChangingTheWorld()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 31);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        int steward = world.People[0].Id;
        int commander = world.People[1].Id;
        var extras = new CampaignSaveExtras([], [], Delegation: CampaignDelegation.Realm,
            Steward: steward, FieldAdvisor: commander);

        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(26, loaded.Header.Version);
        Assert.Equal(steward, loaded.Extras.Steward);
        Assert.Equal(commander, loaded.Extras.FieldAdvisor);
        Assert.Equal(CampaignDelegation.Realm, loaded.Extras.Delegation);
        Assert.Equal(Hash(world), Hash(loaded.World));
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
    }

    [Fact]
    public void ChronicleLocationsKeepTheirLinesWithoutChangingTheWorld()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 31);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        var extras = new CampaignSaveExtras(["Arrival", "A conversation with no location", "Departure"], [],
            ChronicleLocations: new Dictionary<int, int> { [2] = 0, [0] = 1 });

        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);

        Assert.Equal(11, loaded.Header.Version);
        Assert.Null(loaded.Extras.ChroniclePeople);
        Assert.Equal(extras.Chronicle, loaded.Extras.Chronicle);
        var locations = Assert.IsAssignableFrom<IReadOnlyDictionary<int, int>>(loaded.Extras.ChronicleLocations);
        Assert.Equal(1, locations[0]);
        Assert.False(locations.ContainsKey(1));
        Assert.Equal(0, locations[2]);
        Assert.Equal(Hash(world), Hash(loaded.World));
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NamedChroniclePeopleKeepTheirOrderAndOptionalLocation(bool withLocation)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 31);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        int[] named = world.People.Take(4).Reverse().Select(person => person.Id).ToArray();
        var extras = new CampaignSaveExtras(["A chronicle of the court", "Two houses recall their ancestors"], [],
            ChronicleLocations: withLocation ? new Dictionary<int, int> { [1] = 0 } : null,
            ChroniclePeople: new Dictionary<int, IReadOnlyList<int>> { [1] = named });

        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);

        Assert.Equal(12, loaded.Header.Version);
        var people = Assert.IsAssignableFrom<IReadOnlyDictionary<int, IReadOnlyList<int>>>(loaded.Extras.ChroniclePeople);
        Assert.False(people.ContainsKey(0));
        Assert.Equal(named, people[1]);
        Assert.Equal(withLocation, loaded.Extras.ChronicleLocations!.ContainsKey(1));
        Assert.Equal(Hash(world), Hash(loaded.World));
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
    }

    [Theory]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(73)]
    public void LoadedBattleReviewAppliesSevereWoundsOnce(ulong seed)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed);
        var sim = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header)));
        CampaignWorld world = sim.World;
        Army left = world.Armies.First(army => army.Faction == 0 && army.IsAlive && !army.Militia);
        Army right = world.Armies.First(army => army.Faction == 1 && army.IsAlive && !army.Militia);
        int region = world.LandRegions.First(region => world.WallsOf(region) < CampaignBattles.TownSiegeWalls
            && world.Armies.All(army => army.Node != region));
        left.Node = right.Node = region;
        sim.Step();
        PendingBattle battle = Assert.Single(world.PendingBattles, pending => pending.Region == region);
        Army wounded = world.ArmyById(battle.ArmyA)!;
        wounded.Morale = Fix64.FromInt(70);
        wounded.Fatigue = Fix64.FromInt(25);
        int[] returnedA = wounded.Squads.Select(squad => squad.Count).ToArray();
        int[] returnedB = world.ArmyById(battle.ArmyB)!.Squads.Select(squad => squad.Count).ToArray();
        var result = new SavedBattleResult(battle.Id, BattleOutcome.Draw, returnedA, returnedB, PlayerReview: true)
            { SevereWoundsA = returnedA };
        var extras = new CampaignSaveExtras([], [battle.Id], BattleResults: [result]);
        header = header with { Tick = world.Tick };
        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var saved = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(19, saved.Header.Version);
        Assert.Null(saved.Extras.RumourVisit);
        Assert.Equal(file, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        SavedBattleResult fromDisk = Assert.Single(saved.Extras.BattleResults!);
        Assert.Equal(returnedA, fromDisk.SevereWoundsA);
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Write(header,
            extras with { BattleResults = [result with { SevereWoundsA = returnedA.Select(count => count + 1).ToArray() }] }, world));

        var restored = new Simulation<CampaignWorld>(saved.World);
        sim.Submit(result.Command(world.Tick, -1, 0));
        restored.Submit(fromDisk.Command(saved.World.Tick, -1, 0));
        Assert.Equal(sim.Step(), restored.Step());
        Army recovered = saved.World.ArmyById(battle.ArmyA)!;
        Assert.Equal(returnedA.Sum(), recovered.Strength);
        Assert.Equal(64, recovered.Morale.FloorToInt());
        CampaignEvent burden = Assert.Single(saved.World.Events, entry => entry.Kind == CampaignEventKind.BattleWoundBurden);
        Assert.Equal((returnedA.Sum(), 6, 16), (burden.People, burden.Value, burden.Amount));
        LandBattleResolution resolution = Assert.Single(saved.World.Events, entry => entry.Kind == CampaignEventKind.BattleResolved).LandBattle!.Value;
        BattleWoundImpact impact = Assert.IsType<BattleWoundImpact>(resolution.WoundsA);
        Assert.Equal(new BattleWoundImpact(returnedA.Sum(), 6, 16, 25), impact);
        Assert.Null(resolution.WoundsB);
        restored.Submit(fromDisk.Command(saved.World.Tick, -1, 1));
        restored.Step();
        Assert.Equal(burden, Assert.Single(saved.World.Events, entry => entry.Kind == CampaignEventKind.BattleWoundBurden));
        Assert.Equal(-1, CampaignBattles.SpiritOf(recovered));

        var review = new SavedBattleReview(battle.Id, saved.World.Tick, region, recovered.Id, recovered.General,
            recovered.Strength, recovered.Strength, -1, -1, BattleReviewCommanderStatus.None, -1) { Wounds = impact };
        var reviewed = new CampaignSaveExtras([], [], BattleReviews: [review]);
        var newHeader = saved.Header with { Tick = saved.World.Tick };
        byte[] reviewFile = CampaignSaveFile.Write(newHeader, reviewed, saved.World);
        var reopened = CampaignSaveFile.Restore(Content.Value, reviewFile);
        Assert.Equal(31, reopened.Header.Version);
        Assert.Equal(impact, Assert.Single(reopened.Extras.BattleReviews!).Wounds);
        Assert.Equal(reviewFile, CampaignSaveFile.Write(reopened.Header, reopened.Extras, reopened.World));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Write(newHeader,
            reviewed with { BattleReviews = [review with { Wounds = impact with { Wounded = recovered.Strength + 1 } }] }, saved.World));

        byte[] oldReviewFile = CampaignSaveFile.Write(newHeader, reviewed with { BattleReviews = [review with { Wounds = null }] }, saved.World);
        var oldReview = CampaignSaveFile.Restore(Content.Value, oldReviewFile);
        Assert.Equal(7, oldReview.Header.Version);
        Assert.Null(Assert.Single(oldReview.Extras.BattleReviews!).Wounds);

        Army resting = reopened.World.ArmyById(recovered.Id)!;
        BattleRecoveryRest longRest = Assert.IsType<BattleRecoveryRest>(reopened.World.ForecastBattleRecovery(resting, impact));
        Assert.Equal(6, longRest.Hours);
        Assert.False(longRest.ReachesBaseline);
        Assert.Equal(Fix64.FromInt(29), longRest.Camp.FatigueAfter);
        resting.Fatigue = longRest.Camp.FatigueAfter;
        BattleRecoveryRest finishingRest = Assert.IsType<BattleRecoveryRest>(reopened.World.ForecastBattleRecovery(resting, impact));
        Assert.Equal(2, finishingRest.Hours);
        Assert.True(finishingRest.ReachesBaseline);
        Assert.Equal(Fix64.FromInt(25), finishingRest.Camp.FatigueAfter);
        resting.Fatigue = finishingRest.Camp.FatigueAfter;
        Assert.Null(reopened.World.ForecastBattleRecovery(resting, impact));
    }

    [Fact]
    public void PlayedBattleResultsSurviveASaveWhileAnotherBattleWaits()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 17);
        var original = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header)));
        CampaignWorld world = original.World;
        Army[] ours = world.Armies.Where(army => army.Faction == 0 && army.IsAlive && !army.Militia).Take(2).ToArray();
        Army[] enemies = world.Armies.Where(army => army.Faction == 1 && army.IsAlive && !army.Militia).Take(2).ToArray();
        int[] regions = world.LandRegions.Where(region => world.WallsOf(region) < CampaignBattles.TownSiegeWalls
            && world.Armies.All(army => army.Node != region)).Take(2).ToArray();
        for (int i = 0; i < 2; i++)
            ours[i].Node = enemies[i].Node = regions[i];

        original.Step();
        PendingBattle[] battles = regions.Select(region => Assert.Single(world.PendingBattles, battle => battle.Region == region)).ToArray();
        SavedBattleResult Result(PendingBattle battle, bool review) => new(battle.Id, Winner: 0,
            world.ArmyById(battle.ArmyA)!.Squads.Select(squad => System.Math.Max(0, squad.Count - 3)).ToArray(),
            world.ArmyById(battle.ArmyB)!.Squads.Select(squad => squad.Count / 2).ToArray(), PlayerReview: review);

        SavedBattleResult completed = Result(battles[1], review: true);
        SavedBattleResult later = Result(battles[0], review: false);
        var extras = new CampaignSaveExtras(["A battle is waiting"], [completed.BattleId], BattleResults: [completed]);
        header = header with { Tick = world.Tick };
        byte[] oldFile = CampaignSaveFile.Write(header, extras with { BattleResults = null }, world);
        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var saved = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(6, saved.Header.Version);
        Assert.Equal(Hash(world), Hash(saved.World));
        SavedBattleResult fromDisk = Assert.Single(saved.Extras.BattleResults!);
        Assert.Equal(completed.BattleId, fromDisk.BattleId);
        Assert.Equal(completed.Winner, fromDisk.Winner);
        Assert.True(fromDisk.PlayerReview);
        Assert.Equal(completed.SurvivorsA, fromDisk.SurvivorsA);
        Assert.Equal(completed.SurvivorsB, fromDisk.SurvivorsB);
        Assert.Equal(file, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Write(header, extras with { BattleResults = [completed, completed] }, world));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Write(header, extras with
        {
            BattleResults = [completed with { SurvivorsA = Array.Empty<int>() }],
        }, world));


        // Reports are read with and without a queued result. They carry presentation data only.
        var prior = new SavedBattleReview(completed.BattleId + 1000, world.Tick - 1, battles[1].Region,
            battles[1].ArmyA, world.ArmyById(battles[1].ArmyA)!.General, 152, 94, battles[1].ArmyA, -1,
            BattleReviewCommanderStatus.Captured, -1);
        byte[] withQueue = CampaignSaveFile.Write(header, extras with { BattleReviews = [prior] }, world);
        var recentAndPending = CampaignSaveFile.Restore(Content.Value, withQueue);
        Assert.Equal(7, recentAndPending.Header.Version);
        Assert.Equal(prior, Assert.Single(recentAndPending.Extras.BattleReviews!));
        Assert.Equal(completed.BattleId, Assert.Single(recentAndPending.Extras.BattleResults!).BattleId);
        Assert.Empty(Assert.Single(recentAndPending.Extras.BattleReviews!).TechniqueUses);

        var technique = new BattleTechniqueUse(0, "test-bind", new LocalizedText { Ko = "지휘", En = "Command" }, 3, 2, 1);
        var queuedWithTechniques = extras with
        {
            BattleResults = [completed with { TechniqueUses = [technique] }],
            BattleReviews = [prior with { TechniqueUses = [technique] }],
        };
        byte[] currentFile = CampaignSaveFile.Write(header, queuedWithTechniques, world);
        var restoredRecords = CampaignSaveFile.Restore(Content.Value, currentFile);
        Assert.Equal(28, restoredRecords.Header.Version);
        Assert.Equal(technique, Assert.Single(Assert.Single(restoredRecords.Extras.BattleReviews!).TechniqueUses));
        var restoredResult = Assert.Single(restoredRecords.Extras.BattleResults!);
        Assert.Equal(technique, Assert.Single(restoredResult.Command(world.Tick, -1, 0).TechniqueUses));
        Assert.Equal(currentFile, CampaignSaveFile.Write(restoredRecords.Header, restoredRecords.Extras, restoredRecords.World));

        var profile = new BattleTechniqueProfile(2, 9, 7, Fix64.FromFraction(21, 2), 41, 24, SkillFlourish.Ward);
        var profiled = technique with { Profile = profile };
        var withProfile = queuedWithTechniques with
        {
            BattleResults = [completed with { TechniqueUses = [profiled] }],
            BattleReviews = [prior with { TechniqueUses = [technique, profiled with { Skill = "test-ward" }] }],
        };
        byte[] profileFile = CampaignSaveFile.Write(header, withProfile, world);
        var restoredProfiles = CampaignSaveFile.Restore(Content.Value, profileFile);
        Assert.Equal(29, restoredProfiles.Header.Version);
        Assert.Equal(withProfile.BattleReviews![0].TechniqueUses, Assert.Single(restoredProfiles.Extras.BattleReviews!).TechniqueUses);
        Assert.Equal(profiled, Assert.Single(Assert.Single(restoredProfiles.Extras.BattleResults!).TechniqueUses));
        Assert.Equal(profileFile, CampaignSaveFile.Write(restoredProfiles.Header, restoredProfiles.Extras, restoredProfiles.World));
        Assert.Throws<ArgumentException>(() => CampaignSaveFile.Write(header, withProfile with
        {
            BattleReviews = [prior with { TechniqueUses = [profiled with { Profile = profile with { Rank = 255 } }] }],
        }, world));

        var detailed = profiled with { Effects = new BattleTechniqueEffects(2, 0, 0, 3, 2, 0, 0, 0) };
        var withDetails = queuedWithTechniques with
        {
            BattleResults = [completed with { TechniqueUses = [detailed] }],
            BattleReviews = [prior with { TechniqueUses = [technique, detailed with { Skill = "test-medic" }] }],
        };
        byte[] detailsFile = CampaignSaveFile.Write(header, withDetails, world);
        var restoredDetails = CampaignSaveFile.Restore(Content.Value, detailsFile);
        Assert.Equal(33, restoredDetails.Header.Version);
        Assert.Equal(withDetails.BattleReviews![0].TechniqueUses, Assert.Single(restoredDetails.Extras.BattleReviews!).TechniqueUses);
        var detailedResult = Assert.Single(restoredDetails.Extras.BattleResults!);
        Assert.Equal(detailed, Assert.Single(detailedResult.Command(world.Tick, -1, 0).TechniqueUses));
        Assert.Equal(detailsFile, CampaignSaveFile.Write(restoredDetails.Header, restoredDetails.Extras, restoredDetails.World));
        Assert.Throws<ArgumentException>(() => CampaignSaveFile.Write(header, withDetails with
        {
            BattleResults = [completed with { TechniqueUses = [detailed with { Effects = detailed.Effects with { SevereWoundsCleared = 4 } }] }],
        }, world));

        var counter = technique with
        {
            Skill = "test-counter",
            Effects = new BattleTechniqueEffects(1, 0, 0, 0, 0, 0, 0, 0, ChargeHitsWeakened: 3, ChargeDamagePrevented: 21),
        };
        var withCounter = withDetails with
        {
            BattleResults = [completed with { TechniqueUses = [counter] }],
            BattleReviews = [prior with { TechniqueUses = [detailed, counter] }],
        };
        byte[] counterFile = CampaignSaveFile.Write(header, withCounter, world);
        var restoredCounter = CampaignSaveFile.Restore(Content.Value, counterFile);
        Assert.Equal(35, restoredCounter.Header.Version);
        Assert.Equal(withCounter.BattleReviews![0].TechniqueUses, Assert.Single(restoredCounter.Extras.BattleReviews!).TechniqueUses);
        Assert.Equal(counter, Assert.Single(Assert.Single(restoredCounter.Extras.BattleResults!).TechniqueUses));
        Assert.Equal(counterFile, CampaignSaveFile.Write(restoredCounter.Header, restoredCounter.Extras, restoredCounter.World));

        var campaignWithTechniques = new Simulation<CampaignWorld>(restoredRecords.World);
        campaignWithTechniques.Submit(restoredResult.Command(world.Tick, -1, 0));
        campaignWithTechniques.Submit(later.Command(world.Tick, -1, 1));
        campaignWithTechniques.Step();
        Assert.Contains(campaignWithTechniques.World.Events, item =>
            item.LandBattle is { BattleId: var battleId } report && battleId == completed.BattleId
            && report.TechniqueUses.Contains(technique));

        var restored = new Simulation<CampaignWorld>(saved.World);
        original.Submit(completed.Command(world.Tick, -1, 40));
        original.Submit(later.Command(world.Tick, -1, 41));
        restored.Submit(fromDisk.Command(saved.World.Tick, -1, 0));
        restored.Submit(later.Command(saved.World.Tick, -1, 1));
        Assert.Equal(original.Step(), restored.Step());
        Assert.DoesNotContain(saved.World.PendingBattles, battle => battle.Id == completed.BattleId || battle.Id == later.BattleId);
        Assert.All(ours, army => Assert.Equal(1, saved.World.ArmyById(army.Id)!.Battles));

        var old = CampaignSaveFile.Restore(Content.Value, oldFile);
        Assert.Null(old.Extras.BattleResults);
        Assert.Contains(old.World.PendingBattles, battle => battle.Id == completed.BattleId);
        Assert.Equal(new[] { completed.BattleId }, old.Extras.AnsweredBattles);

        var finishedWorld = saved.World;
        var finishedReports = new CampaignSaveExtras([], [], BattleReviews:
        [
            prior,
            prior with { BattleId = prior.BattleId + 1, Region = -1 },
            prior with { Remaining = 1 }, // duplicate
        ]);
        byte[] afterBattle = CampaignSaveFile.Write(header, finishedReports, finishedWorld);
        var reopened = CampaignSaveFile.Restore(Content.Value, afterBattle);
        Assert.Equal(prior, Assert.Single(reopened.Extras.BattleReviews!));
        Assert.Empty(reopened.Extras.BattleResults!);
        Assert.Equal(Hash(finishedWorld), Hash(reopened.World));
    }

    [Fact]
    public void BattleReviewRemembersTheRetreatingOpponentWithoutChangingTheSnapshot()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 17);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army ours = world.Armies.First(army => army.Faction == header.PlayerFaction);
        Army enemy = world.Armies.First(army => world.Hostile(ours, army));
        int refuge = world.LinksOf(ours.Node).First();
        var oldReport = new SavedBattleReview(1, world.Tick, ours.Node, ours.Id, ours.General,
            ours.Strength, ours.Strength, ours.Id, -1, BattleReviewCommanderStatus.None, -1);
        var newReport = oldReport with { BattleId = 2, RetreatTo = refuge, PursuitArmy = enemy.Id };

        var legacy = CampaignSaveFile.Restore(Content.Value,
            CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], BattleReviews: [oldReport]), world));
        Assert.Equal(7, legacy.Header.Version);
        Assert.Equal(-1, Assert.Single(legacy.Extras.BattleReviews!).PursuitArmy);

        var extras = new CampaignSaveExtras([], [], BattleReviews:
            [oldReport, newReport, newReport with { BattleId = 3, PursuitArmy = ours.Id }]);
        var loaded = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Equal(21, loaded.Header.Version);
        Assert.Equal(new[] { oldReport, newReport }, loaded.Extras.BattleReviews);
        Assert.Equal(Hash(world), Hash(loaded.World));
    }

    [Fact]
    public void ACommandersTechniqueRecordsRemainReadableAfterTheOrdersHaveExpired()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 33);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army ours = world.Armies.First(army => army.Faction == header.PlayerFaction);
        var use = new BattleTechniqueUse(0, "test-echo", new LocalizedText { Ko = "메아리", En = "Echo" }, 0, 0, 0);
        var report = new SavedBattleReview(1, 0, ours.Node, ours.Id, ours.General,
            ours.Strength, ours.Strength, ours.Id, -1, BattleReviewCommanderStatus.None, -1)
        {
            TechniqueUses = [use],
        };

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 3 * CampaignWorld.TicksPerDay);
        var extras = new CampaignSaveExtras([], [], BattleReviews: [report, report with { BattleId = 2, TechniqueUses = [] }]);
        var loaded = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Equal(use, Assert.Single(Assert.Single(loaded.Extras.BattleReviews!).TechniqueUses));
        Assert.Equal(Hash(world), Hash(loaded.World));

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, SavedBattleReview.TechniqueLifetime + 1);
        loaded = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Empty(loaded.Extras.BattleReviews!);
        Assert.Throws<ArgumentException>(() => CampaignSaveFile.Write(header, extras with
        {
            BattleReviews = [report with { TechniqueUses = [use with { EffectiveCasts = 1 }] }],
        }, world));
    }

    [Fact]
    public void QueuedArmyManeuversKeepTheirOrderAfterSavingAtAPause()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 17);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army army = world.Armies.First(item => item.Faction == header.PlayerFaction && !item.Militia);
        Army enemy = world.Armies.First(item => item.Faction != header.PlayerFaction && !item.Militia);
        int from = army.Node;
        int via = world.LinksOf(from).First();
        int destination = world.LandRegions.First(region => region != from && region != via
            && world.MarchThrough(army, from, via, region) is { Path.Count: > 1 });
        SavedArmyManeuver[] queued =
        [
            new(SavedArmyManeuverKind.March, army.Id, via),
            new(SavedArmyManeuverKind.Halt, army.Id),
            new(SavedArmyManeuverKind.Pursue, army.Id, enemy.Id),
            new(SavedArmyManeuverKind.March, army.Id, destination, via),
        ];

        byte[] file = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], ArmyManeuvers: queued), world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(8, loaded.Header.Version);
        Assert.Equal(queued, loaded.Extras.ArmyManeuvers);
        Assert.Equal(Hash(world), Hash(loaded.World));
        var original = new Simulation<CampaignWorld>(world);
        var restored = new Simulation<CampaignWorld>(loaded.World);
        for (int i = 0; i < queued.Length; i++)
        {
            original.Submit(queued[i].Command(world, header.PlayerFaction, i));
            restored.Submit(loaded.Extras.ArmyManeuvers![i].Command(loaded.World, header.PlayerFaction, i));
        }

        Assert.Equal(original.Step(), restored.Step());
        Assert.Equal(destination, loaded.World.ArmyById(army.Id)!.Path.Last());
    }

    [Fact]
    public void SupplyStopAndQueuedResumeKeepTheExactRoadAfterSaving()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 17);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Army army = world.Armies.First(item => item.Faction == header.PlayerFaction && !item.Militia);
        int camp = army.Node;
        int waypoint = world.LinksOf(camp).First();
        int[] route = world.LandRegions.Where(region => region != camp && region != waypoint)
            .Select(region => world.MarchThrough(army, camp, waypoint, region)?.Path)
            .First(path => path is { Count: > 1 } && world.CanResumeMarch(army, path)
                && !path.SequenceEqual(world.FindPath(army, camp, path[^1]) ?? []))!.ToArray();
        var parked = new SavedSupplyMarch(army.Id, camp, route);

        var halt = new ArmyHaltCommand
        {
            Tick = world.Tick, PlayerId = header.PlayerFaction, Sequence = 0, ArmyId = army.Id, SupplyMarch = parked,
        };
        SavedArmyManeuver haltOrder = SavedArmyManeuver.FromCommand(world, halt)!.Value;
        byte[] pendingStop = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], ArmyManeuvers: [haltOrder]), world);
        var reloadedStop = CampaignSaveFile.Restore(Content.Value, pendingStop);
        Assert.Equal(9, reloadedStop.Header.Version);
        Assert.Empty(reloadedStop.Extras.SupplyMarches!);
        SavedArmyManeuver reloadedOrder = Assert.Single(reloadedStop.Extras.ArmyManeuvers!);
        var reconstructedHalt = Assert.IsType<ArmyHaltCommand>(reloadedOrder.Command(reloadedStop.World, header.PlayerFaction, 0));
        Assert.Equal(camp, reconstructedHalt.SupplyMarch!.Camp);
        Assert.Equal(route, reconstructedHalt.SupplyMarch.Path.ToArray());
        Assert.Equal(pendingStop, CampaignSaveFile.Write(reloadedStop.Header, reloadedStop.Extras, reloadedStop.World));

        byte[] stoppedFile = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], SupplyMarches: [parked]), world);
        var stopped = CampaignSaveFile.Restore(Content.Value, stoppedFile);
        Assert.Equal(9, stopped.Header.Version);
        Assert.Empty(stopped.Extras.ArmyManeuvers!);
        SavedSupplyMarch restoredPlan = Assert.Single(stopped.Extras.SupplyMarches!);
        Assert.Equal(army.Id, restoredPlan.Army);
        Assert.Equal(camp, restoredPlan.Camp);
        Assert.Equal(route, restoredPlan.Path.ToArray());
        Assert.Equal(stoppedFile, CampaignSaveFile.Write(stopped.Header, stopped.Extras, stopped.World));

        var pending = new SavedArmyManeuver(SavedArmyManeuverKind.March, army.Id, route[^1], FixedPath: restoredPlan.Path);
        byte[] resumedFile = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], ArmyManeuvers: [pending]), stopped.World);
        var resumed = CampaignSaveFile.Restore(Content.Value, resumedFile);
        Assert.Equal(9, resumed.Header.Version);
        Assert.Empty(resumed.Extras.SupplyMarches!);
        SavedArmyManeuver restoredOrder = Assert.Single(resumed.Extras.ArmyManeuvers!);
        Assert.Equal(route, restoredOrder.FixedPath!.ToArray());
        var simulation = new Simulation<CampaignWorld>(resumed.World);
        simulation.Submit(restoredOrder.Command(resumed.World, header.PlayerFaction, 0));
        simulation.Step();

        Army moving = resumed.World.ArmyById(army.Id)!;
        Assert.Equal(waypoint, moving.EdgeTo);
        Assert.Equal(route.Skip(1), moving.Path.Skip(moving.Path.Count == route.Length ? 1 : 0));
    }

    [Fact]
    public void AFiveContinentsSaveBringsBackTheMinorLords()
    {
        CampaignSaveHeader header = Header("core:scenario/five_continents", seed: 9);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header)));
        Play(simulation, new HashSet<int>(), days: 2);
        byte[] file = CampaignSaveFile.Write(header with { Tick = simulation.World.Tick }, new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>()), simulation.World);

        CampaignWorld world = CampaignSaveFile.Restore(Content.Value, file).World;
        Assert.Equal(Hash(simulation.World), Hash(world));
        Assert.Equal(simulation.World.Factions.Select(f => f.Seat), world.Factions.Select(f => f.Seat));
        Assert.Contains(world.Factions, f => f.Minor);
    }

    [Fact]
    public void AWorldWarSaveRebuildsTheWholeContinent()
    {
        CampaignSaveHeader header = Header("core:scenario/world_war", seed: 5);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header)));
        Play(simulation, new HashSet<int>(), days: 4);
        byte[] file = CampaignSaveFile.Write(header with { Tick = simulation.World.Tick }, new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>()), simulation.World);

        CampaignWorld world = CampaignSaveFile.Restore(Content.Value, file).World;
        Assert.Equal(Hash(simulation.World), Hash(world));
        Assert.Equal("core:scenario/world_war", CampaignSaveFile.ReadHeader(file).Scenario);
    }

    [Theory]
    [InlineData(null, 10, 11)]
    [InlineData("fog_of_war", 34, 34)]
    public void AChosenSchoolSurvivesSavingOnTheRoadAndAfterArrival(string? technique, int version, int chronicleVersion)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 107) with { PlayerFaction = -1 };
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Character hero = world.People.First(world.MayTravel);
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        });
        simulation.Step();

        header = header with { HeroId = hero.Id };
        int origin = hero.Region;
        int destination = world.TravelLinksOf(origin).First(region => world.DojosAt(region).Count > 1);
        int dojo = world.DojosAt(destination)[1];
        var visit = new SavedDojoVisit(hero.Id, destination, world.DojoDefs[dojo].Id, technique);
        world.ExplorerOf(hero.Id)!.Regions[destination] = RegionKnowledge.Known;
        var route = new CampaignRoadPlan(hero.Id, origin, [destination], null);

        byte[] beforeArrival = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: route, DojoVisit: visit), world);
        var planned = CampaignSaveFile.Restore(Content.Value, beforeArrival);
        Assert.Equal(version, planned.Header.Version);
        Assert.Equal(visit, planned.Extras.DojoVisit);
        Assert.Equal(beforeArrival, CampaignSaveFile.Write(planned.Header, planned.Extras, planned.World));

        byte[] withChronicle = CampaignSaveFile.Write(header, new CampaignSaveExtras(["School found"], [],
            RoadPlan: route, DojoVisit: visit, ChronicleLocations: new Dictionary<int, int> { [0] = destination }), world);
        var plannedWithChronicle = CampaignSaveFile.Restore(Content.Value, withChronicle);
        Assert.Equal(chronicleVersion, plannedWithChronicle.Header.Version);
        Assert.Equal(visit, plannedWithChronicle.Extras.DojoVisit);
        Assert.Equal(destination, plannedWithChronicle.Extras.ChronicleLocations![0]);

        byte[] unrelated = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], DojoVisit: visit), world);
        Assert.Null(CampaignSaveFile.Restore(Content.Value, unrelated).Extras.DojoVisit);

        hero.Region = destination;
        byte[] afterArrival = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], DojoVisit: visit), world);
        var arrived = CampaignSaveFile.Restore(Content.Value, afterArrival);
        Assert.Equal(visit, arrived.Extras.DojoVisit);
        Assert.Null(arrived.Extras.RoadPlan);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFamilyVisitSurvivesTheJourneyAndArrivalWithoutChangingTheWorld(bool teachingVisit)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 107) with { PlayerFaction = -1 };
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Character hero = world.People.First(world.MayTravel);
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        });
        simulation.Step();

        header = header with { HeroId = hero.Id };
        int origin = hero.Region;
        int destination = world.TravelLinksOf(origin).First(world.HasTown);
        Character relative = world.People.First(person => person.IsAlive && person.Id != hero.Id);
        if (teachingVisit)
            relative.Father = hero.Id;
        else
            hero.Spouse = relative.Id;
        world.ExplorerOf(hero.Id)!.Regions[destination] = RegionKnowledge.Known;
        var visit = new SavedFamilyVisit(hero.Id, destination, relative.Id);
        RoadLead? lesson = teachingVisit ? new RoadLead(RoadLeadKind.ChildhoodLesson, relative.Id, destination, null, -1, 7) : null;
        var route = new CampaignRoadPlan(hero.Id, origin, [destination], lesson);
        var extras = new CampaignSaveExtras([], [], RoadPlan: route, FamilyVisit: visit);

        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(13, restored.Header.Version);
        Assert.Equal(visit, restored.Extras.FamilyVisit);
        Assert.Equal(lesson, Assert.IsType<CampaignRoadPlan>(restored.Extras.RoadPlan).Lead);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(file, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Null(Restore(extras with { RoadPlan = null }));
        Assert.Null(Restore(extras with { FamilyVisit = visit with { Person = hero.Id } }));

        hero.Region = destination;
        Assert.Equal(visit, Restore(extras with { RoadPlan = null }));
        hero.TravelTo = origin;
        Assert.Null(Restore(extras with { RoadPlan = null }));

        SavedFamilyVisit? Restore(CampaignSaveExtras candidate) =>
            CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, candidate, world)).Extras.FamilyVisit;
    }

    [Theory]
    [InlineData(false, null, 14)]
    [InlineData(true, null, 14)]
    [InlineData(false, "rally", 34)]
    [InlineData(true, "rally", 34)]
    public void APlannedLessonSurvivesTheJourneyAndArrival(bool withFamily, string? technique, int version)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 107) with { PlayerFaction = -1 };
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Character hero = world.People.First(world.MayTravel);
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        });
        simulation.Step();

        header = header with { HeroId = hero.Id };
        int origin = hero.Region;
        int town = world.TravelLinksOf(origin).First(world.HasTown);
        world.ExplorerOf(hero.Id)!.Regions[town] = RegionKnowledge.Known;
        var lesson = new SavedTrainingVisit(hero.Id, town, ContentId.Parse("core:activity/drill_arms"), technique);
        var road = new CampaignRoadPlan(hero.Id, origin, [town], null);
        Character relative = world.People.First(person => person.IsAlive && person.Id != hero.Id);
        SavedFamilyVisit? family = withFamily ? new SavedFamilyVisit(hero.Id, town, relative.Id) : null;
        var extras = new CampaignSaveExtras([], [], RoadPlan: road, FamilyVisit: family, TrainingVisit: lesson);
        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, file);

        Assert.Equal(version, restored.Header.Version);
        Assert.Equal(family, restored.Extras.FamilyVisit);
        Assert.Equal(lesson, restored.Extras.TrainingVisit);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(file, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Null(Restore(extras with { RoadPlan = null }));
        Assert.Null(Restore(extras with { TrainingVisit = lesson with { Activity = ContentId.Parse("core:activity/removed") } }));

        hero.Region = town;
        Assert.Equal(lesson, Restore(extras with { RoadPlan = null }));
        hero.TravelTo = origin;
        Assert.Null(Restore(extras with { RoadPlan = null }));

        SavedTrainingVisit? Restore(CampaignSaveExtras candidate) =>
            CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, candidate, world)).Extras.TrainingVisit;
    }

    [Fact]
    public void APlannedSecondStopLivesInTheSlotWithoutChangingTheWorld()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 13) with { PlayerFaction = -1 };
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        Character hero = world.People.First(world.MayTravel);
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = 0, CharacterId = hero.Id, Needs = true });
        simulation.Step();
        header = header with { HeroId = hero.Id };
        int origin = hero.Region;
        int first = world.LinksOf(origin)[0];
        int unknown = Enumerable.Range(0, world.RegionCount).First(region => region != origin && region != first);
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[first] = RegionKnowledge.Known;
        explorer.Regions[unknown] = RegionKnowledge.Unknown;
        var lead = new RoadLead(RoadLeadKind.Mission, 10, first, 4, first, 7);
        var plan = new CampaignRoadPlan(header.HeroId, origin, new[] { first }, lead, NextDestination: origin);
        var plain = new CampaignSaveExtras(new[] { "journal entry" }, Array.Empty<int>());

        byte[] legacy = CampaignSaveFile.Write(header, plain, world);
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(1, old.Header.Version);
        Assert.Null(old.Extras.RoadPlan);
        Assert.Equal(legacy, CampaignSaveFile.Write(old.Header, old.Extras, old.World));

        byte[] file = CampaignSaveFile.Write(header, plain with { RoadPlan = plan }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(2, CampaignSaveFile.ReadHeader(file).Version);
        var saved = Assert.IsType<CampaignRoadPlan>(restored.Extras.RoadPlan);
        Assert.Equal(plan.Hero, saved.Hero);
        Assert.Equal(plan.Origin, saved.Origin);
        Assert.Equal(plan.Stops, saved.Stops);
        Assert.Equal(plan.Lead, saved.Lead);
        Assert.Equal(plan.NextDestination, saved.NextDestination);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(file, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(legacy, CampaignSaveFile.Write(restored.Header, restored.Extras with { RoadPlan = null }, restored.World));
        Assert.Null(old.Extras.AnnalsRunId);
        Assert.Null(restored.Extras.AnnalsRunId);

        Guid firstRun = Guid.Parse("123cafe0-bcad-11ef-8c01-0242ac120002");
        Guid anotherRun = Guid.Parse("456cafe0-bcad-11ef-8c01-0242ac120002");
        byte[] named = CampaignSaveFile.Write(header, plain with { AnnalsRunId = firstRun, RoadPlan = plan }, world);
        var withIdentity = CampaignSaveFile.Restore(Content.Value, named);
        Assert.Equal(3, withIdentity.Header.Version);
        Assert.Equal(firstRun, withIdentity.Extras.AnnalsRunId);
        Assert.Equal(plan.Stops, Assert.IsType<CampaignRoadPlan>(withIdentity.Extras.RoadPlan).Stops);
        Assert.Equal(named, CampaignSaveFile.Write(withIdentity.Header, withIdentity.Extras, withIdentity.World));

        byte[] other = CampaignSaveFile.Write(header, plain with { AnnalsRunId = anotherRun }, world);
        var withoutPlan = CampaignSaveFile.Restore(Content.Value, other);
        Assert.Equal(anotherRun, withoutPlan.Extras.AnnalsRunId);
        Assert.Null(withoutPlan.Extras.RoadPlan);
        Assert.Equal(Hash(withIdentity.World), Hash(withoutPlan.World));
        Assert.Throws<ArgumentException>(() => CampaignSaveFile.Write(header, plain with { AnnalsRunId = Guid.Empty }, world));

        Assert.Null(Reopen(plan with { Stops = new[] { first, first } }));
        Assert.Null(Reopen(plan with { Stops = new[] { unknown } }));
        Assert.Null(Reopen(plan with { Hero = -1 }));
        Assert.Null(Reopen(plan with { Stops = new[] { origin } }));
        int distant = Enumerable.Range(0, world.RegionCount).First(region => region != origin && !world.TravelLinksOf(origin).Contains(region));
        explorer.Regions[distant] = RegionKnowledge.Known;
        Assert.Null(Reopen(plan with { Stops = new[] { distant } }));
        explorer.Regions[unknown] = RegionKnowledge.Unknown;
        Assert.Equal(-1, Reopen(plan with { NextDestination = unknown })!.NextDestination);

        CampaignRoadPlan? Reopen(CampaignRoadPlan candidate) =>
            CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, plain with { RoadPlan = candidate }, world)).Extras.RoadPlan;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecentReliefPostingsRoundTripWithoutChangingTheWorld(bool namedCampaign)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 211);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        ContentId rice = ContentId.Parse("core:commodity/rice");
        SavedFrontierRelief[] postings =
        [
            new(world.Tick, 10, 0, 1, rice, 10),
            new(world.Tick, 11, 0, 2, rice, 0),
        ];
        Guid? run = namedCampaign ? Guid.Parse("123cafe0-bcad-11ef-8c01-0242ac120002") : null;
        var extras = new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>(), AnnalsRunId: run,
            FrontierRelief: postings);
        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, file);

        Assert.Equal(4, restored.Header.Version);
        Assert.Null(restored.Extras.Conversations);
        Assert.Equal(run, restored.Extras.AnnalsRunId);
        Assert.Equal(postings, restored.Extras.FrontierRelief);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(file, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        byte[] withoutPostings = CampaignSaveFile.Write(header, extras with { FrontierRelief = [] }, world);
        Assert.Equal(run.HasValue ? 3 : 1, CampaignSaveFile.ReadHeader(withoutPostings).Version);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConversationsKeepTheirSpeakerAndDayWithoutChangingTheWorld(bool withReceipts)
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 219);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        int[] people = world.People.Where(p => p.IsAlive).Take(3).Select(p => p.Id).ToArray();
        SavedConversationTurn[] conversations =
        [
            new(world.Tick, people[0], people[1], "청람", "길은 평안했소?", "바람이 잦아들었소."),
            new(world.Tick, people[2], people[1], "청람", "오늘은 어땠소?", "기다리던 벗을 만났소."),
        ];
        SavedFrontierRelief[]? relief = withReceipts
            ? [new(world.Tick, 10, 0, 1, ContentId.Parse("core:commodity/rice"), 5)]
            : null;
        Guid? run = withReceipts ? Guid.Parse("2b38314d-1f50-419d-a125-6e2872c09496") : null;
        var old = new CampaignSaveExtras(["오래된 일지"], [], AnnalsRunId: run, FrontierRelief: relief);
        var extras = old with { Conversations = conversations };
        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);

        Assert.Equal(5, restored.Header.Version);
        Assert.Equal(conversations, restored.Extras.Conversations);
        Assert.Equal(run, restored.Extras.AnnalsRunId);
        Assert.Equal(relief ?? Array.Empty<SavedFrontierRelief>(), restored.Extras.FrontierRelief);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(CampaignSaveFile.Write(header, old, world),
            CampaignSaveFile.Write(restored.Header, restored.Extras with { Conversations = [] }, restored.World));
    }

    [Fact]
    public void ADamagedOrForeignFileIsRefusedPlainly()
    {
        CampaignSaveHeader header = Header("core:scenario/border_war", seed: 2);
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header));
        byte[] file = CampaignSaveFile.Write(header, new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>()), world);

        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.ReadHeader(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.ReadHeader(file.AsMemory(0, 20)));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, file.AsMemory(0, file.Length / 2)));
    }

    private static CampaignSaveHeader Header(string scenario, ulong seed) => new(
        Scenario: scenario,
        Left: "core:culture/hanmoe",
        Right: "core:culture/cheonwon",
        Seed: seed,
        PlayerFaction: 0,
        HeroId: -1,
        ContentVersion: Content.Value.Version,
        Title: "test",
        Subtitle: "seoul",
        SavedAt: "now",
        Tick: 0);

    private static void Play(Simulation<CampaignWorld> simulation, HashSet<int> answered, int days)
    {
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        var bands = new BandsAi();
        int sequence = 0;
        for (int tick = 0; tick < days * CampaignWorld.TicksPerDay; tick++)
        {
            foreach (PendingBattle pending in world.PendingBattles)
            {
                if (answered.Add(pending.Id))
                {
                    simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
                }
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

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
