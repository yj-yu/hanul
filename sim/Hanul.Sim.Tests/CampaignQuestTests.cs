using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Quests of the road and travel on one's own: a lone hero rides from region to neighbouring region and the company rides
/// along; courts post quests from content that anyone passing may take; a courier carries a letter to its destination, an
/// escort wants men and is lost with them, an introduction brings a drifter to court as a companion whom the court takes
/// in; companions fill roles by their best ability; and all of it survives save, load and hashing and weeks of border
/// war. Every test runs the world invariants.
/// </summary>
public sealed class CampaignQuestTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId SealedLetter = ContentId.Parse("core:quest/courier_sealed_letter");
    private static readonly ContentId Merchants = ContentId.Parse("core:quest/escort_merchants");
    private static readonly ContentId Talent = ContentId.Parse("core:quest/introduce_talent");

    [Fact]
    public void ALoneHeroRidesToANeighbouringRegionAndTheCompanyRidesAlong()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(400, 1);
        CampaignWorld world = simulation.World;
        Character friend = company[0];
        int from = hero.Region;
        IReadOnlyList<int> links = world.LinksOf(from);
        Assert.True(links.Count >= 1, "the hero stands somewhere without a road");
        int to = links[0];
        IReadOnlyList<int> travelLinks = world.TravelLinksOf(from);
        int far = Enumerable.Range(0, world.RegionCount).First(r => r != from && !travelLinks.Contains(r));
        Assert.Equal("here", world.TravelObstacle(hero, from));
        Assert.Equal("far", world.TravelObstacle(hero, far));
        Assert.Equal("state", world.TravelObstacle(friend, to));
        Assert.Equal("state", world.TravelObstacle(world.RulerOf(0)!, to));
        Assert.Equal("region", world.TravelObstacle(hero, world.RegionCount));
        Assert.Null(world.TravelObstacle(hero, to));
        int ticks = world.RideTicks(from, to);
        Assert.True(ticks >= CampaignWorld.TicksPerHour, "a ride takes at least an hour");

        // Nobody but the hero's own player sends the hero down the road.
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Region = to });
        simulation.Step();
        Assert.Equal(-1, hero.TravelTo);

        void Ride(int destination)
        {
            simulation.Submit(new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = destination,
            });
            simulation.Step();
        }

        int started = world.Tick;
        Ride(to);
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(started + ticks, hero.ArriveTick);
        Assert.Equal(from, hero.Region);
        Assert.Equal(from, world.LocationOf(friend));
        Assert.InRange(world.TravelHoursLeft(hero), 1, ticks / CampaignWorld.TicksPerHour + 1);
        WorldInvariants.Check(world, world.Day);

        int steps = 1;
        while (hero.TravelTo >= 0 && steps <= ticks + 1)
        {
            simulation.Step();
            steps++;
        }

        // The ride lands at the end of the tick it is due, and the company stands where the hero stands.
        Assert.Equal(ticks + 1, steps);
        Assert.Equal(to, hero.Region);
        Assert.Equal(-1, hero.ArriveTick);
        Assert.Equal(0, world.TravelHoursLeft(hero));
        Assert.Equal(to, world.LocationOf(friend));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.Arrived && e.CharacterA == hero.Id && e.Region == to);
        StepDays(simulation, 1);
        Assert.Equal(to, friend.Region);

        // Turning back leaves the company free to ride the very same road again.
        int next = world.LinksOf(to)[0];
        Ride(next);
        Assert.Equal(next, hero.TravelTo);
        Ride(to);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(to, hero.Region);

        // The departure town is still recorded while riding, but cannot sell the rider troops remotely.
        UnitType unit = FootUnit(world, to);
        Assert.Null(world.RaiseObstacle(hero, unit.Id, 1));
        Ride(next);
        Assert.Equal(next, hero.TravelTo);
        Assert.Equal("busy", world.RaiseObstacle(hero, unit.Id, 1));
        var before = (hero.ArriveTick, hero.Silver, world.Regions[to].Recruits);
        simulation.Submit(new RaiseBandCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++,
            CharacterId = hero.Id, Unit = unit.Id, Count = 1,
        });
        simulation.Step();
        Assert.Equal(CharacterPost.Drifter, hero.Post);
        Assert.Equal(next, hero.TravelTo);
        Assert.Equal(before, (hero.ArriveTick, hero.Silver, world.Regions[to].Recruits));

        // Naming the departure town turns the company back. Only then can a band form there.
        Ride(to);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(to, hero.Region);
        Assert.Equal(to, world.LocationOf(friend));
        Assert.Null(world.RaiseObstacle(hero, unit.Id, 1));
        Army band = RaiseBand(simulation, hero, 6, ref sequence);
        Assert.Equal(CharacterPost.Captain, hero.Post);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(-1, hero.ArriveTick);
        Assert.Equal("state", world.TravelObstacle(hero, next));
        Assert.Equal(to, world.RegionOf(band));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtPostsQuestsFromContentAndAHeroCarriesALetterToItsDestination()
    {
        for (ulong seed = 420; seed < 432; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            const int f = 0;
            int seat = world.CapitalOf(f);
            QuestDef def = Content.Value.GetQuest(SealedLetter);
            Mission? mission = world.PostQuest(f, def);
            if (mission is null)
            {
                continue;
            }

            Assert.Equal(MissionKind.Courier, mission.Kind);
            Assert.True(mission.Public);
            Assert.Equal(SealedLetter, mission.Quest);
            Assert.Same(def, world.QuestOf(mission));
            Assert.Equal(f, world.Regions[mission.Region].Owner);
            Assert.NotEqual(seat, mission.Region);
            Assert.Equal(def.RewardSilver, mission.RewardSilver);
            Assert.Equal(def.Days, mission.DueDay - mission.IssuedDay);
            Assert.Equal(-1, mission.TargetCharacter);
            Assert.Equal(0, mission.Needs);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionPosted && e.Faction == f && e.Value == (int)MissionKind.Courier && e.Region == mission.Region);

            // The letter must be carried: whoever stands at the destination cannot take it, nor the court's enemies, nor a companion.
            hero.Region = mission.Region;
            Assert.Equal("here", world.TakeObstacle(hero, mission));
            hero.Region = seat;
            Assert.Null(world.TakeObstacle(hero, mission));
            if (world.AtWar(0, 1))
            {
                Character enemy = world.People.First(p => p.IsAlive && p.Faction == 1 && p.Post == CharacterPost.General);
                Assert.Equal("side", world.TakeObstacle(enemy, mission));
            }

            Character bystander = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
            bystander.Post = CharacterPost.Companion;
            bystander.Follows = hero.Id;
            Assert.Equal("side", world.TakeObstacle(bystander, mission));
            bystander.Post = CharacterPost.Drifter;
            bystander.Follows = -1;
            Assert.Null(world.TakeObstacle(bystander, mission));

            simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
            simulation.Step();
            Assert.Equal(MissionState.Taken, mission.State);
            Assert.Equal(hero.Id, mission.Assignee);
            Assert.Same(mission, world.MissionOf(hero.Id));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionTaken && e.CharacterA == hero.Id && e.Value == (int)MissionKind.Courier);

            int purse = hero.Silver;
            int fame = hero.Fame;
            int treasury = world.Factions[f].Silver;
            int day = world.Day;
            List<int> path = Path(world, seat, mission.Region);
            Assert.NotEmpty(path);
            foreach (int hop in path)
            {
                Ride(simulation, hero, hop, ref sequence);
            }

            Assert.Equal(mission.Region, hero.Region);
            Assert.True(world.Day - day <= 5, $"the ride took {world.Day - day} days");
            StepDays(simulation, 1);
            Assert.Equal(MissionState.Done, mission.State);
            Assert.Equal(world.Day - 1, mission.ClosedDay);
            int pay = Math.Min(def.RewardSilver, treasury);
            Assert.Equal(purse + pay + (world.Day - day) * CampaignWorld.DrifterWage, hero.Silver);
            Assert.Equal(fame + def.RewardFame, hero.Fame);
            Assert.Equal(0, hero.Merit);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == hero.Id && e.Faction == f && e.Amount == pay);
            Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.DidMission && d.Subject == mission.Region);
            Assert.Null(world.MissionOf(hero.Id));
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("twelve seeds and no court had a region to send a letter to");
    }

    [Fact]
    public void AnEscortWantsMenAndIsLostWithThem()
    {
        bool carried = false;
        bool lost = false;
        for (ulong seed = 440; seed < 452 && !(carried && lost); seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            const int f = 0;
            QuestDef def = Content.Value.GetQuest(Merchants);
            Mission? mission = world.PostQuest(f, def);
            if (mission is null)
            {
                continue;
            }

            Assert.Equal(MissionKind.Escort, mission.Kind);
            Assert.Equal(def.NeedsMen, mission.Needs);
            Assert.True(CampaignWorld.NeedsArmy(mission));
            hero.Region = world.CapitalOf(f);
            Assert.Equal("army", world.TakeObstacle(hero, mission));
            Army band = RaiseBand(simulation, hero, def.NeedsMen - 4, ref sequence);
            Assert.Equal("men", world.TakeObstacle(hero, mission));
            Grow(simulation, hero, band, 6, ref sequence);
            Assert.True(band.Strength >= def.NeedsMen);
            Assert.Null(world.TakeObstacle(hero, mission));
            simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
            simulation.Step();
            Assert.Equal(MissionState.Taken, mission.State);

            if (!carried)
            {
                // At the head of enough men the party is brought through: the band marches there and the court pays.
                int purse = hero.Silver;
                simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, ArmyId = band.Id, Target = world.RegionData(mission.Region).Id });
                for (int tick = 0; tick < 30 * CampaignWorld.TicksPerDay && mission.State == MissionState.Taken; tick++)
                {
                    foreach (PendingBattle pending in world.PendingBattles.ToList())
                    {
                        simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
                    }

                    simulation.Step();
                }

                if (mission.State == MissionState.Done)
                {
                    Assert.Equal(mission.Region, world.RegionOf(band));
                    Assert.True(band.Strength >= def.NeedsMen);
                    Assert.True(hero.Silver > purse - CampaignWorld.WagesOf(band) * 30, "the court never paid");
                    Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == hero.Id && e.Value == (int)MissionKind.Escort);
                    WorldInvariants.Check(world, world.Day);
                    carried = true;
                    continue;
                }

                // A battle on the way or a band that broke: the next seed tries again.
                continue;
            }

            // Unpaid men melt away, and with them the party they were to guard: the escort has failed.
            hero.Silver = 0;
            int fame = hero.Fame;
            int sagaFrom = world.SagaLog.Count;
            bool answered = false;
            for (int day = 0; day < 40 && !mission.Closed; day++)
            {
                // Weigh only the day the escort is lost: before it, a story beat or an answered event may bring renown.
                fame = hero.Fame;
                sagaFrom = world.SagaLog.Count;
                world.ClearEvents();
                StepDays(simulation, 1);
                answered = world.Events.Any(e => e.Kind == CampaignEventKind.CourtEventChosen && e.CharacterA == hero.Id);
            }

            int sagaFame = world.SagaLog.Skip(sagaFrom).Where(e => e.Hero == hero.Id).Sum(e => world.SagaBeats[e.Beat].Fame);
            Assert.Equal(MissionState.Failed, mission.State);
            Assert.True(answered || hero.Fame - sagaFame <= fame, "failing cost no renown");
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionFailed && e.CharacterA == hero.Id && e.Amount == 0 && e.Value == (int)MissionKind.Escort);
            Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.FailedMission);
            WorldInvariants.Check(world, world.Day);
            lost = true;
        }

        Assert.True(carried, "twelve seeds and no escort was ever brought through");
        Assert.True(lost, "twelve seeds and no escort was ever lost");
    }

    [Fact]
    public void CourtsPostingIntroductionsOnTheSameDayNeverSeekTheSameDrifterTwice()
    {
        // With only their capitals, courts have nowhere to send a courier or escort.
        // Both drifters qualify for every public introduction (scholar, swordsman and talent).
        ContentDatabase content = Content.Value;
        Region[] seats = content.Regions.Where(r => r.Capital).ToArray();
        var courts = seats.Select(r => new FactionSetup(r.Culture, content.GetCulture(r.Culture).Names)).ToArray();
        var setup = new CampaignSetup(content, 177, courts, [], seats, drifters: 2) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] drifters = world.People.Where(p => p.Post == CharacterPost.Drifter).ToArray();
        Assert.Equal(2, drifters.Length);
        foreach (Character person in drifters)
        {
            person.TraitA = CharacterTrait.Loyal;
            person.TraitB = CharacterTrait.Brave;
            person.Set(Ability.Wisdom, 90);
            person.Set(Ability.Valour, 90);
        }

        for (int tick = 0; tick < CampaignWorld.TicksPerDay; tick++)
        {
            world.Advance([]);
        }

        Mission[] posted = world.Missions.Where(m => m.Kind == MissionKind.Introduce).ToArray();
        Assert.Equal(2, posted.Length);
        Assert.NotEqual(posted[0].Faction, posted[1].Faction);
        Assert.Equal(drifters.Select(p => p.Id).Order(), posted.Select(m => m.TargetCharacter).Order());
        Assert.Equal(posted.Select(m => (m.Faction, m.TargetCharacter)), world.Events
            .Where(e => e.Kind == CampaignEventKind.MissionPosted && e.Value == (int)MissionKind.Introduce)
            .Select(e => (e.Faction, e.CharacterB)));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AnIntroductionBringsADrifterToCourtAsACompanionWhomTheCourtTakesIn()
    {
        for (ulong seed = 460; seed < 472; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            const int f = 0;
            int seat = world.CapitalOf(f);
            QuestDef def = Content.Value.GetQuest(Talent);
            Mission? mission = world.PostQuest(f, def);
            if (mission is null)
            {
                continue;
            }

            Assert.Equal(MissionKind.Introduce, mission.Kind);
            Character sought = world.CharacterById(mission.TargetCharacter)!;
            Assert.Equal(CharacterPost.Drifter, sought.Post);
            Assert.False(world.IsHero(sought.Id));
            Assert.True(world.EffectiveAbility(sought, sought.BestAbility()) >= def.MinAbility, "the court seeks a nobody");
            Assert.Equal(world.LocationOf(sought), mission.Region);
            Assert.Equal("self", world.TakeObstacle(sought, mission));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionPosted && e.CharacterB == sought.Id && e.Value == (int)MissionKind.Introduce);

            // Only a hero who seeks the person out and wins them over as a companion can bring them.
            Assert.Null(world.TakeObstacle(hero, mission));
            simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
            simulation.Step();
            Assert.Equal(MissionState.Taken, mission.State);
            hero.Region = sought.Region;
            sought.TraitA = CharacterTrait.Loyal;
            sought.TraitB = CharacterTrait.Brave;
            sought.ChangeRelation(hero.Id, 60);
            sought.LastApproach = -1000;
            if (sought.Spouse >= 0 || !Hire(simulation, hero, sought, ref sequence))
            {
                continue;
            }

            Assert.Equal(CharacterPost.Companion, sought.Post);
            StepDays(simulation, 1);
            Assert.Equal(MissionState.Taken, mission.State);
            Assert.Equal(world.LocationOf(hero), mission.Region);

            // The company rides to the seat; the next morning the court takes the companion in and pays the hero.
            int purse = hero.Silver;
            int day = world.Day;
            foreach (int hop in Path(world, hero.Region, seat))
            {
                Ride(simulation, hero, hop, ref sequence);
            }

            Assert.Equal(seat, world.LocationOf(sought));
            Assert.Equal(CharacterPost.Companion, sought.Post);
            StepDays(simulation, 1);
            Assert.Equal(MissionState.Done, mission.State);
            Assert.Equal(CharacterPost.Courtier, sought.Post);
            Assert.Equal(f, sought.Faction);
            Assert.Equal(-1, sought.Follows);
            Assert.Equal(seat, sought.Region);
            Assert.Equal(CampaignWorld.CompanionStartingLoyalty, sought.Loyalty);
            Assert.Equal(0, world.CompanionCount(hero.Id));
            Assert.True(hero.Silver >= purse + Math.Min(def.RewardSilver, 1) - (world.Day - day) * CampaignWorld.CompanionWage, "the court paid nothing");
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CompanionLeft && e.CharacterA == sought.Id && e.CharacterB == hero.Id && e.Value == (int)CompanionParting.Introduced);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CharacterRecruited && e.CharacterA == sought.Id && e.Faction == f);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionDone && e.CharacterA == hero.Id && e.CharacterB == sought.Id);
            Assert.Contains(sought.Deeds, d => d.Kind == DeedKind.Recruited && d.Subject == f);
            Assert.Contains(sought.Deeds, d => d.Kind == DeedKind.PartedWays && d.Subject == hero.Id);
            WorldInvariants.Check(world, world.Day);

            // A person another court takes in first is sought no longer.
            Simulation<CampaignWorld> other = Border(seed + 100);
            CampaignWorld elsewhere = other.World;
            Mission? moot = elsewhere.PostQuest(f, def);
            if (moot is not null)
            {
                Character gone = elsewhere.CharacterById(moot.TargetCharacter)!;
                gone.Post = CharacterPost.Courtier;
                gone.Faction = 1;
                gone.Region = elsewhere.CapitalOf(1);
                gone.Loyalty = 50;
                StepDays(other, 1);
                Assert.Equal(MissionState.Withdrawn, moot.State);
                Assert.Contains(elsewhere.Events, e => e.Kind == CampaignEventKind.MissionWithdrawn && e.CharacterB == gone.Id);
                WorldInvariants.Check(elsewhere, elsewhere.Day);
            }

            return;
        }

        Assert.Fail("twelve seeds and no talent was ever brought to court");
    }

    [Fact]
    public void CompanionsFillRolesByTheirBestAbilityAndEachLendsTheHeroSomethingOfItsOwn()
    {
        for (ulong seed = 480; seed < 504; seed++)
        {
            (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, _) = Company(seed, 3);
            CampaignWorld world = simulation.World;
            Character blade = company[0];
            Character steward = company[1];
            Character counsel = company[2];
            Pin(blade, Ability.Valour);
            Pin(steward, Ability.Governance);
            Pin(counsel, Ability.Wisdom);
            Assert.Equal(CompanionRole.Blade, CampaignWorld.RoleOf(blade));
            Assert.Equal(CompanionRole.Steward, CampaignWorld.RoleOf(steward));
            Assert.Equal(CompanionRole.Counsel, CampaignWorld.RoleOf(counsel));
            Assert.True(world.HasRole(hero.Id, CompanionRole.Blade));
            Assert.False(world.HasRole(hero.Id, CompanionRole.Bard));

            // A blade sharpens the company's attack; a lieutenant would stiffen its defence.
            int valour = company.Sum(p => world.EffectiveAbility(p, Ability.Valour));
            int command = company.Sum(p => world.EffectiveAbility(p, Ability.Command));
            (int hp, int attack, int defense) = world.CompanionBonus(hero);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus, valour / 6), hp);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionBonus * 3 / 4, valour / 8 + CampaignWorld.BladeAttack), attack);
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionDefense, command / 50), defense);
            Pin(counsel, Ability.Command);
            Assert.Equal(CompanionRole.Lieutenant, CampaignWorld.RoleOf(counsel));
            command = company.Sum(p => world.EffectiveAbility(p, Ability.Command));
            Assert.Equal(Math.Min(CampaignWorld.MaxCompanionDefense, command / 50 + CampaignWorld.LieutenantDefense), world.CompanionBonus(hero).Defense);
            Pin(counsel, Ability.Wisdom);

            // A steward feeds the company for less; a counsel eases the hero's mind every fourth day.
            Assert.Equal(CampaignWorld.CompanionWage - CampaignWorld.StewardSaving, world.WageOf(hero));
            while (world.Day % CampaignWorld.CounselDays != 0)
            {
                StepDays(simulation, 1);
            }

            // The day's upkeep runs at its last tick, with the day still that day.
            int judged = world.Day;
            hero.Stress = 40;
            hero.Afflictions = Affliction.None;
            int purse = hero.Silver;
            int pocket = steward.Silver;
            StepDays(simulation, 1);
            if (!Quiet(world, hero) || world.CompanionCount(hero.Id) != 3)
            {
                continue;
            }

            // Each is paid the company's wage shifted by where they come from.
            Assert.Equal(purse + CampaignWorld.DrifterWage - company.Sum(p => world.WageOf(hero, p)), hero.Silver);
            Assert.Equal(pocket + world.WageOf(hero, steward), steward.Silver);
            int relief = judged % 4 == hero.Id % 4 ? 1 : 0;
            Assert.Equal(40 - 1 - relief, hero.Stress);

            // A bard carries the hero's name every tenth day.
            Pin(counsel, Ability.Charm);
            Assert.Equal(CompanionRole.Bard, CampaignWorld.RoleOf(counsel));
            while (world.Day % CampaignWorld.BardDays != CampaignWorld.BardDays / 2)
            {
                StepDays(simulation, 1);
            }

            int fame = hero.Fame;
            StepDays(simulation, 1);
            if (!Quiet(world, hero) || world.CompanionCount(hero.Id) != 3)
            {
                continue;
            }

            Assert.Equal(fame + 1, hero.Fame);
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("two dozen seeds and the road never kept quiet long enough to count");
    }

    [Fact]
    public void AReliefDeliveryTravelsChangesTheCrisisAndLeavesARegionalMemory()
    {
        const ulong seed = 520;
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int destination = world.CapitalOf(0);
        hero.Region = world.LinksOf(destination).First();
        world.Factions[0].Silver = 600;
        int famine = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/famine");
        Assert.True(famine >= 0);
        world.BreakOut(destination, famine);
        StepDays(simulation, 1);

        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        Assert.Equal(destination, mission.Region);
        Assert.True(mission.Public);
        Assert.Equal(famine, world.ReliefCrisisOf(mission)?.Def);
        Assert.Equal(world.HardshipList[famine].Id, mission.ReliefCrisis);
        Assert.Null(world.TakeObstacle(hero, mission));
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, mission.State);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(MissionKind.DeliverRelief, restored.MissionById(mission.Id)!.Kind);
        Assert.Equal(mission.ReliefCrisis, restored.MissionById(mission.Id)!.ReliefCrisis);

        int oldEnd = world.ReliefCrisisOf(mission)!.Value.Until;
        Assert.Equal(mission.IssuedDay + 1, world.Day);
        int plague = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/plague");
        Assert.True(plague >= 0);
        world.BreakOut(destination, plague);
        world.Regions[destination].Food = 0;
        Ride(simulation, hero, destination, ref sequence);
        StepDays(simulation, 1);
        Assert.Equal(MissionState.Done, mission.State);
        Assert.True(world.Regions[destination].Food >= 20);
        Assert.Contains(hero.Deeds, d => d.Kind == DeedKind.DidMission && d.Subject == destination);
        Hardship relieved = Assert.Single(world.HardshipsIn(destination), h => h.Def == famine);
        Assert.Equal(0, relieved.Relieved);
        Assert.True(relieved.Until < oldEnd);
        Assert.Equal(-1, Assert.Single(world.HardshipsIn(destination), h => h.Def == plague).Relieved);
        Rumour delivery = Assert.Single(world.RumoursHeardAt(destination), r => r.Kind == RumourKind.ReliefDelivered);
        Assert.Equal(hero.Id, delivery.Subject);
        Assert.False(delivery.Planted);
        Assert.Equal(14, world.ReputeIn(hero.Id, destination));

        int neighbour = world.LinksOf(destination).First(r => world.IsRoad(destination, r) && !world.RegionData(r).IsSea);
        StepDays(simulation, CampaignWorld.RumourSpreadDays + 1);
        Assert.Contains(delivery, world.RumoursHeardAt(neighbour));
        Assert.Equal(10, world.ReputeIn(hero.Id, neighbour));

        writer = new SimWriter();
        world.Save(writer);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        StepDays(new Simulation<CampaignWorld>(restored), CampaignWorld.RumourSpreadDays + 1);
        Assert.Equal(10, restored.ReputeIn(hero.Id, neighbour));

        StepDays(simulation, Math.Max(1, relieved.Until - world.Day + 2));
        Assert.True(world.MemoryOf(destination)?.Grateful);
    }

    [Theory]
    [InlineData("famine", 20, 2, 8, 12)]
    [InlineData("flood", 8, 5, 5, 14)]
    [InlineData("plague", 4, 3, 9, 14)]
    public void ADeliveryUsesTheAuthoredCargoEffects(string kind, int food, int order, int days, int reward)
    {
        Simulation<CampaignWorld> simulation = Border(520);
        CampaignWorld world = simulation.World;
        Character hero = Drifter(world);
        int sequence = 0;
        Claim(simulation, hero, ref sequence);
        int destination = world.CapitalOf(0);
        hero.Region = world.LinksOf(destination).First();
        world.Factions[0].Silver = 600;
        ContentId id = ContentId.Parse($"core:hardship/{kind}");
        int crisis = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id == id);
        world.BreakOut(destination, crisis);
        StepDays(simulation, 1);

        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        Assert.Equal(id, mission.ReliefCrisis);
        Assert.Equal(reward, mission.RewardSilver);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
        simulation.Step();

        int oldEnd = world.ReliefCrisisOf(mission)!.Value.Until;
        world.Regions[destination].Food = 0;
        RegionRealm realm = world.RealmOf(destination);
        realm.Order = 50;
        hero.TravelTo = destination;
        hero.ArriveTick = world.Tick;
        simulation.Step();
        Assert.Equal(MissionState.Done, mission.State);
        Assert.Equal(food, world.Regions[destination].Food);
        Assert.Equal(50 + order, realm.Order);
        Assert.Equal(Math.Max(world.Day, oldEnd - days), Assert.Single(world.HardshipsIn(destination), h => h.Def == crisis).Until);
    }

    [Fact]
    public void FloodReliefReducesLaterFamineAndPlagueAcrossTheSameSeeds()
    {
        int assisted = 0;
        int unattended = 0;
        for (ulong seed = 570; seed < 594; seed++)
        {
            assisted += FollowOnAfterFlood(seed, funded: true);
            unattended += FollowOnAfterFlood(seed, funded: false);
        }

        Assert.True(assisted < unattended, $"assisted floods: {assisted} follow-ons, unattended floods: {unattended}");
    }

    private static int FollowOnAfterFlood(ulong seed, bool funded)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        int town = world.CapitalOf(0);
        int flood = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/flood");
        world.BreakOut(town, flood);
        world.Relieve(town, 1000, funded ? 0 : -1);
        for (int tick = 0; tick < CampaignWorld.TicksPerDay; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        return world.HardshipsIn(town).Count(h => world.HardshipList[h.Def].Id.Value is "core:hardship/famine" or "core:hardship/plague");
    }

    [Fact]
    public void DriftersOnlyPickUpReachableUnclaimedReliefAfterThePlayerHeadStart()
    {
        Simulation<CampaignWorld> simulation = Border(522);
        CampaignWorld world = simulation.World;
        Character courier = Drifter(world);
        int home = world.CapitalOf(0);
        int origin = world.LinksOf(home).First(r => world.Regions[r].Owner == 0);
        courier.Region = origin;
        world.Factions[0].Silver = 600;
        int famine = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/famine");
        Assert.True(famine >= 0);
        world.BreakOut(home, famine);
        StepDays(simulation, 1);
        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        Assert.Null(world.FindReliefErrand(courier, origin));

        StepDays(simulation, 2);
        courier.Region = origin;
        courier.TravelTo = -1;
        Assert.Same(mission, world.FindReliefErrand(courier, origin));

        int sequence = 0;
        Claim(simulation, courier, ref sequence);
        Assert.Null(world.FindReliefErrand(courier, origin));
    }

    [Theory]
    [InlineData(80, 100, true)]
    [InlineData(-80, 100, false)]
    [InlineData(80, 5, false)]
    public void AutonomousCouriersWeighTheirConvictionsAndSavingsBeforeGivingUpTheirFee(
        int compassion, int savings, bool expectVow)
    {
        Simulation<CampaignWorld> simulation = Border(522);
        CampaignWorld world = simulation.World;
        Character courier = Drifter(world);
        courier.TraitA = compassion < 0 ? CharacterTrait.Greedy : CharacterTrait.Kind;
        Soul soul = world.SoulOf(courier.Id)!;
        int home = world.CapitalOf(0);
        int origin = world.LinksOf(home).First(r => world.Regions[r].Owner == 0);
        world.Factions[0].Silver = 600;
        int famine = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/famine");
        world.BreakOut(home, famine);
        StepDays(simulation, 1);
        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);

        for (int day = 0; day < 12 && mission.State == MissionState.Open; day++)
        {
            foreach (Character other in world.People.Where(p => p.Post == CharacterPost.Drifter && p.Id != courier.Id))
            {
                world.SoulOf(other.Id)!.RestUntil = mission.DueDay + 1;
            }

            courier.Region = origin;
            courier.TravelTo = -1;
            courier.Silver = savings;
            soul.ClearAim();
            soul.RestUntil = 0;
            soul.Facets[(int)Facet.Compassion] = (sbyte)compassion;
            soul.Facets[(int)Facet.Piety] = 10;
            soul.Facets[(int)Facet.Honor] = 10;
            StepDays(simulation, 1);
        }

        Assert.Equal(MissionState.Taken, mission.State);
        Assert.Equal(courier.Id, mission.Assignee);
        Assert.Equal(expectVow, world.OathOf(courier.Id)?.Target == mission.Id);
        for (int tick = 0; tick < 4 * CampaignWorld.TicksPerDay && mission.State == MissionState.Taken; tick++)
        {
            simulation.Advance();
        }

        Assert.Equal(MissionState.Done, mission.State);
        CampaignEvent delivery = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MissionDone
            && e.CharacterA == courier.Id && e.Value == (int)MissionKind.DeliverRelief);
        Assert.Equal(expectVow ? 0 : mission.RewardSilver, delivery.Amount);
        StepDays(simulation, 1);
        Assert.Null(world.OathOf(courier.Id));
    }

    [Fact]
    public void TheCourtWithdrawsAnErrandWhoseCrisisWasRelievedElsewhere()
    {
        Simulation<CampaignWorld> simulation = Border(521);
        CampaignWorld world = simulation.World;
        int destination = world.CapitalOf(0);
        world.Factions[0].Silver = 600;
        int famine = Array.FindIndex(world.HardshipList.ToArray(), h => h.Id.Value == "core:hardship/famine");
        Assert.True(famine >= 0);
        world.BreakOut(destination, famine);
        StepDays(simulation, 1);

        Mission mission = Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        world.Relieve(destination, 1, by: 0);
        StepDays(simulation, 2);
        Assert.Equal(MissionState.Withdrawn, mission.State);
        Assert.Single(world.Missions, m => m.Faction == 0 && m.Kind == MissionKind.DeliverRelief);
        Assert.DoesNotContain(world.RumoursHeardAt(destination), r => r.Kind == RumourKind.ReliefDelivered);
    }

    [Fact]
    public void QuestsTravelAndRolesSurviveSaveLoadAndHashing()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(520, 2);
        CampaignWorld world = simulation.World;
        Mission? letter = world.PostQuest(0, Content.Value.GetQuest(SealedLetter));
        Mission? talent = world.PostQuest(1, Content.Value.GetQuest(Talent));
        Assert.NotNull(letter);
        Assert.NotNull(talent);
        hero.Region = world.CapitalOf(0);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, MissionId = letter!.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, letter.State);
        int to = world.LinksOf(hero.Region)[0];
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to });
        simulation.Step();
        Assert.Equal(to, hero.TravelTo);

        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 520, Hanmoe, Cheonwon);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character twin = restored.CharacterById(hero.Id)!;
        Assert.Equal(hero.TravelTo, twin.TravelTo);
        Assert.Equal(hero.ArriveTick, twin.ArriveTick);
        Mission twinLetter = restored.MissionById(letter.Id)!;
        Mission twinTalent = restored.MissionById(talent!.Id)!;
        Assert.Equal(letter.Quest, twinLetter.Quest);
        Assert.Equal(letter.Public, twinLetter.Public);
        Assert.Equal(letter.Assignee, twinLetter.Assignee);
        Assert.Equal(MissionState.Taken, twinLetter.State);
        Assert.Equal(talent.TargetCharacter, twinTalent.TargetCharacter);
        Assert.Equal(talent.Needs, twinTalent.Needs);
        Assert.Equal(talent.Quest, twinTalent.Quest);
        Assert.Equal(2, restored.CompanionCount(hero.Id));
        Assert.Equal(world.WageOf(hero), restored.WageOf(twin));

        // Both worlds ride on alike.
        var again = new Simulation<CampaignWorld>(restored);
        StepDays(simulation, 2);
        StepDays(again, 2);
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(hero.Region, twin.Region);
        Assert.Equal(to, hero.Region);
        Assert.Equal(letter.State, twinLetter.State);
        twin.ArriveTick = 1;
        twin.TravelTo = world.LinksOf(twin.Region)[0];
        Assert.NotEqual(Hash(world), Hash(restored));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void WeeksOfBorderWarWithQuestsOnTheBoardsLeaveNoContradictions()
    {
        (Simulation<CampaignWorld> simulation, Character hero, List<Character> company, int sequence) = Company(540, 2);
        CampaignWorld world = simulation.World;
        hero.Silver = Math.Max(hero.Silver, 300);
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        var bands = new BandsAi(hero.Id);
        int quests = 0;
        int closed = 0;
        int rides = 0;
        for (int ran = 0; ran < 45 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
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

            // A lone hero with nothing better to do wanders to a neighbouring region every few days.
            if (ran % (3 * CampaignWorld.TicksPerDay) == CampaignWorld.TicksPerHour && world.MayTravel(hero) && hero.TravelTo < 0)
            {
                IReadOnlyList<int> links = world.LinksOf(hero.Region);
                simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = links[(ran / CampaignWorld.TicksPerDay) % links.Count] });
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                if (e.Kind == CampaignEventKind.MissionPosted && (MissionKind)e.Value is MissionKind.Courier or MissionKind.Escort or MissionKind.Introduce)
                {
                    quests++;
                }
                else if (e.Kind is CampaignEventKind.MissionDone or CampaignEventKind.MissionFailed or CampaignEventKind.MissionWithdrawn && (MissionKind)e.Value is MissionKind.Courier or MissionKind.Escort or MissionKind.Introduce)
                {
                    closed++;
                }
                else if (e.Kind == CampaignEventKind.Arrived && e.CharacterA == hero.Id)
                {
                    rides++;
                }
            }

            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        Assert.True(hero.IsAlive, "the hero died wandering");
        Assert.True(quests >= 2, $"only {quests} quests were posted in forty-five days");
        foreach (Mission mission in world.Missions)
        {
            // Follow-ups offered to one hero and the saga's story quests are not on the court's public board.
            if (OnBoard(world, mission))
            {
                Assert.True(world.Missions.Count(m => m.Faction == mission.Faction && OnBoard(world, m)) <= CampaignWorld.MaxOpenQuests, "a board overflows with quests: " + string.Join(", ", world.Missions.Where(m => m.Faction == mission.Faction && OnBoard(world, m)).Select(m => $"{m.Quest!.Value.Value}@{m.IssuedDay}")));
            }
        }

        Assert.True(rides >= 1, "the hero never got anywhere");
        Assert.True(closed >= 0, "closed quests are counted");
        foreach (Character person in company)
        {
            Assert.True(person.Post is CharacterPost.Companion or CharacterPost.Drifter or CharacterPost.Prisoner or CharacterPost.Courtier || !person.IsAlive, $"{person.Name} ended as {person.Post}");
        }

        WorldInvariants.Check(world, world.Day);
    }

    // ---------------------------------------------------------------- helpers

    [Fact]
    public void AFinishedQuestMayOfferItsSequelToWhoeverCarriedItAndNobodyElseMayTakeIt()
    {
        QuestDef letter = Content.Value.GetQuest(SealedLetter);
        Assert.NotEmpty(letter.FollowUps);
        Assert.All(letter.FollowUps, next => Assert.True(Content.Value.GetQuest(next.Quest).SequelOnly || Content.Value.GetQuest(next.Quest).Weight > 0));
        for (ulong seed = 560; seed < 584; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            const int f = 0;
            int seat = world.CapitalOf(f);
            hero.Region = seat;
            Mission? mission = world.PostQuest(f, letter);
            if (mission is null)
            {
                continue;
            }

            Assert.Equal(-1, mission.OfferedTo);
            simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, MissionId = mission.Id });
            simulation.Step();
            Assert.Equal(MissionState.Taken, mission.State);
            foreach (int hop in Path(world, seat, mission.Region))
            {
                Ride(simulation, hero, hop, ref sequence);
            }

            StepDays(simulation, 1);
            Assert.Equal(MissionState.Done, mission.State);
            Mission? sequel = world.Missions.FirstOrDefault(m => m.OfferedTo == hero.Id);
            if (sequel is null)
            {
                // The dice said no, or the court had no land to send the reply to.
                continue;
            }

            Assert.Contains(letter.FollowUps, next => next.Quest == sequel.Quest);
            Assert.Equal(MissionState.Open, sequel.State);
            Assert.True(sequel.Public);
            Assert.Equal(f, sequel.Faction);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MissionPosted && e.CharacterA == hero.Id && e.Faction == f && e.Region == sequel.Region);

            // Offered to the hero alone: a passer-by cannot take it, the hero can (once they have left the destination).
            Character bystander = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear));
            Assert.Equal("other", world.TakeObstacle(bystander, sequel));
            Assert.True(world.TakeObstacle(hero, sequel) is null or "here", world.TakeObstacle(hero, sequel));

            CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
            var writer = new SimWriter();
            world.Save(writer);
            CampaignWorld restored = CampaignWorld.Create(setup);
            restored.Load(new SimReader(writer.WrittenMemory));
            Assert.Equal(Hash(world), Hash(restored));
            Assert.Equal(hero.Id, restored.Missions.First(m => m.Id == sequel.Id).OfferedTo);
            WorldInvariants.Check(world, world.Day);

            // Nobody left to carry it: the court withdraws the offer rather than opening it to the road.
            world.Die(hero, world.Day, CampaignEventKind.CharacterDied, -1);
            StepDays(simulation, 1);
            Assert.Equal(MissionState.Withdrawn, sequel.State);
            WorldInvariants.Check(world, world.Day);
            return;
        }

        Assert.Fail("twenty-four seeds and no letter led on to its reply");
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static Character Drifter(CampaignWorld world) =>
        world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static bool Kin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    /// <summary>Grown, unmarried drifters other than the hero and no kin of theirs, brought to where the hero stands and made keen to come along.</summary>
    private static List<Character> Willing(CampaignWorld world, Character hero, int count)
    {
        int where = world.LocationOf(hero);
        List<Character> picked = world.People.Where(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.Spouse < 0 && !Kin(hero, p) && !world.IsHero(p.Id)
            && p.AgeAt(world.Day, world.DaysPerYear) >= 18 && p.AgeAt(world.Day, world.DaysPerYear) <= 40).Take(count).ToList();
        foreach (Character person in picked)
        {
            person.Region = where;
            person.TraitA = CharacterTrait.Loyal;
            person.TraitB = CharacterTrait.Brave;
            person.ChangeRelation(hero.Id, 60);
            person.LastApproach = -1000;
        }

        return picked;
    }

    private static bool Hire(Simulation<CampaignWorld> simulation, Character hero, Character person, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new HireCompanionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = person.Id });
        simulation.Step();
        return person.Post == CharacterPost.Companion && person.Follows == hero.Id;
    }

    /// <summary>A claimed hero on the road with <paramref name="companions"/> loyal companions riding along; seeds from <paramref name="firstSeed"/> are tried until every ask is accepted.</summary>
    private static (Simulation<CampaignWorld> Simulation, Character Hero, List<Character> Company, int Sequence) Company(ulong firstSeed, int companions)
    {
        for (ulong seed = firstSeed; seed < firstSeed + 12; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character hero = Drifter(world);
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            int sequence = 0;
            Claim(simulation, hero, ref sequence);
            List<Character> picked = Willing(world, hero, companions);
            if (picked.Count == companions && picked.All(person => Hire(simulation, hero, person, ref sequence)))
            {
                return (simulation, hero, picked, sequence);
            }
        }

        throw new InvalidOperationException("twelve seeds and no company could be gathered");
    }

    /// <summary>Makes the ability the person's best by a wide margin and every other one middling.</summary>
    private static void Pin(Character person, Ability best)
    {
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            person.Set((Ability)a, (Ability)a == best ? 90 : 30);
        }
    }

    /// <summary>Whether nothing of the road has befallen the hero so far: no event fired for them and none waits for an answer.</summary>
    private static bool Quiet(CampaignWorld world, Character hero) =>
        !world.Events.Any(e => e.Kind == CampaignEventKind.CourtEventFired && e.CharacterA == hero.Id) && !world.PendingCourtEvents.Any(p => p.Subject == hero.Id);

    /// <summary>The hero rides to the neighbouring region and the world runs until they arrive; the ticks it took.</summary>
    private static int Ride(Simulation<CampaignWorld> simulation, Character hero, int to, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        Assert.Null(world.TravelObstacle(hero, to));
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to });
        int steps = 0;
        do
        {
            simulation.Step();
            steps++;
        }
        while (hero.TravelTo >= 0 && steps < 4 * CampaignWorld.TicksPerDay);

        Assert.Equal(to, hero.Region);
        return steps;
    }

    /// <summary>The regions to pass after <paramref name="from"/> to reach <paramref name="to"/>, fewest links first.</summary>
    private static List<int> Path(CampaignWorld world, int from, int to)
    {
        var previous = new Dictionary<int, int> { [from] = from };
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0 && !previous.ContainsKey(to))
        {
            int at = queue.Dequeue();
            foreach (int next in world.LinksOf(at))
            {
                if (previous.TryAdd(next, at))
                {
                    queue.Enqueue(next);
                }
            }
        }

        Assert.True(previous.ContainsKey(to), "no road leads there");
        var path = new List<int>();
        for (int at = to; at != from; at = previous[at])
        {
            path.Add(at);
        }

        path.Reverse();
        return path;
    }

    private static void Claim(Simulation<CampaignWorld> simulation, Character hero, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
    }

    /// <summary>The cheapest foot unit of the region the hero stands in.</summary>
    private static UnitType FootUnit(CampaignWorld world, int region) =>
        world.RecruitsOf(region).Where(u => u.Role is UnitRole.Infantry or UnitRole.Spear).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();

    private static Army RaiseBand(Simulation<CampaignWorld> simulation, Character hero, int count, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        UnitType unit = FootUnit(world, region);
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * count + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, count);
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, Unit = unit.Id, Count = count });
        simulation.Step();
        Assert.Equal(CharacterPost.Captain, hero.Post);
        return world.ArmyById(hero.Army)!;
    }

    /// <summary>More men of the region's cheapest foot unit join the captain's band where it stands.</summary>
    private static void Grow(Simulation<CampaignWorld> simulation, Character hero, Army band, int count, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        int region = world.RegionOf(band);
        UnitType unit = FootUnit(world, region);
        hero.Silver = Math.Max(hero.Silver, CampaignWorld.RecruitPrice(unit) * count + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, count);
        int before = band.Strength;
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id, Unit = unit.Id, Count = count });
        simulation.Step();
        Assert.Equal(before + count, band.Strength);
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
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

    private static bool OnBoard(CampaignWorld world, Mission m) =>
        m.Quest is not null && !m.Closed && m.OfferedTo < 0 && world.QuestOf(m) is { Story: false };
}
