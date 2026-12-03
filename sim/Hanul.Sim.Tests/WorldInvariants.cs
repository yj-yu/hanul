using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The facts every campaign world must satisfy whatever happened in it: posts, armies, houses, marriages, items
/// and chronicles that agree with each other. Long runs call it so a new system cannot contradict an old one.
/// </summary>
internal static class WorldInvariants
{
    /// <summary>Faith: every land region keeps a faith, every person a faith and no negative piety, heads keep their own faith, fervour in range, the cast-out are alive and rulers.</summary>
    private static void CheckFaith(CampaignWorld world)
    {
        if (world.FaithList.Count == 0)
        {
            return;
        }

        for (int r = 0; r < world.Regions.Count; r++)
        {
            int faith = world.FaithOfRegion(r);
            Assert.InRange(faith, world.IsSea(r) ? -1 : 0, world.FaithList.Count - 1);
            Assert.InRange(world.ConversionOf(r), 0, CampaignWorld.ConvertAt - 1);
        }

        for (int f = 0; f < world.FaithList.Count; f++)
        {
            Assert.InRange(world.FervorOf(f), 0, CampaignWorld.MaxFervor);
            if (world.HeadOfFaith(f) is int head and >= 0)
            {
                Character person = world.People[head];
                Assert.True(person.IsAlive, "a head of faith is alive");
                Assert.Equal(f, world.FaithOf(person));
            }
        }

        foreach (Character person in world.People)
        {
            Assert.InRange(world.FaithOf(person), 0, world.FaithList.Count - 1);
            Assert.True(world.PietyOf(person) >= 0, "piety is never below nothing");
        }
    }

    /// <summary>The court's state: a law of its own group in force everywhere, authority and approval in range, each minister in one seat at most, a reform only toward a neighbouring rung.</summary>
    private static void CheckState(CampaignWorld world)
    {
        for (int f = 0; f < world.Factions.Count; f++)
        {
            FactionState state = world.StateOf(f);
            Assert.InRange(state.Authority, 0, CampaignWorld.MaxAuthority);
            Assert.All(state.Approval, a => Assert.InRange(a, 0, 100));
            for (int g = 0; g < state.Laws.Length; g++)
            {
                Assert.True(state.Laws[g] >= 0 && world.GroupOfLaw(state.Laws[g]) == g, $"court {f} has no law of group {g} in force");
            }

            if (state.Reform >= 0)
            {
                int current = state.Laws[world.GroupOfLaw(state.Reform)];
                Assert.Equal(1, Math.Abs(world.LawList[current].Level - world.LawList[state.Reform].Level));
                Assert.True(state.ReformLeft > 0 && state.ReformLeft <= state.ReformDays, $"court {f} reforms with {state.ReformLeft} of {state.ReformDays} days left");
            }

            var seated = new HashSet<int>();
            for (int s = 0; s < state.Ministers.Length; s++)
            {
                Assert.InRange(state.Duties[s], 0, world.SeatList[s].Duties.Count - 1);
                if (world.MinisterOf(f, s) is { } minister)
                {
                    Assert.True(seated.Add(minister.Id), $"{minister.Name} sits in two seats of court {f}");
                    Assert.Equal(f, minister.Faction);
                    Assert.NotEqual(CharacterPost.Ruler, minister.Post);
                }
            }
        }
    }

    /// <summary>Manors: one per region, buildings on the grid without overlap, jobs and homes at standing buildings, no negative stores.</summary>
    private static void CheckManors(CampaignWorld world)
    {
        var regions = new HashSet<int>();
        foreach (Manor manor in world.Manors)
        {
            Assert.True(regions.Add(manor.Region), $"two manors in region {manor.Region}");
            Assert.Same(manor, world.ManorAt(manor.Region));
            Assert.All(manor.Stores, n => Assert.True(n >= 0, "a store holds a negative count"));
            var seen = new HashSet<int>();
            foreach (ManorBuilding b in manor.Buildings)
            {
                EstateDef def = world.EstateList[b.Estate];
                Assert.True(b.X >= 0 && b.Y >= 0 && b.X + def.Width <= Manor.GridWidth && b.Y + def.Height <= Manor.GridHeight, $"{def.Id} off the grid");
                for (int y = b.Y; y < b.Y + def.Height; y++)
                {
                    for (int x = b.X; x < b.X + def.Width; x++)
                    {
                        Assert.True(seen.Add(y * Manor.GridWidth + x), $"buildings overlap at {x},{y} in manor {manor.Id}");
                    }
                }
            }

            Assert.Single(manor.Buildings, b => world.EstateList[b.Estate].Category == EstateCategory.Hall);
            var ids = new HashSet<int>();
            foreach (Commoner c in manor.People)
            {
                Assert.True(ids.Add(c.Id), "a commoner id repeats");
                Assert.True(c.Id < manor.NextCommoner);
                if (c.Job == CommonerJob.Worker)
                {
                    ManorBuilding? work = manor.BuildingById(c.Work);
                    Assert.True(work is not null && work.Standing && world.EstateList[work.Estate].Workers > 0, $"{c.GivenName} works nowhere");
                }
                else
                {
                    Assert.Equal(-1, c.Work);
                }

                if (c.Home >= 0)
                {
                    ManorBuilding? home = manor.BuildingById(c.Home);
                    Assert.True(home is not null && home.Standing && world.EstateList[home.Estate].Housing > 0, $"{c.GivenName} lives nowhere");
                }

                Assert.True(c.Job == CommonerJob.Soldier || (c.Arms < 0 && !c.Armour), "only soldiers carry arms");
            }

            foreach (ManorBuilding b in manor.Buildings)
            {
                Assert.True(world.WorkersAt(manor, b.Id) <= world.EstateList[b.Estate].Workers, "too many hands at a building");
            }

            if (manor.Lord >= 0)
            {
                Assert.True(world.CharacterById(manor.Lord)!.IsAlive || manor.Kind != ManorKind.Holding, "a dead lord holds a holding");
            }
        }
    }

    public static void Check(CampaignWorld world, int day)
    {
        CheckSea(world);
        CheckRealm(world);
        CheckState(world);
        CheckFaith(world);
        CheckManors(world);
        foreach (Rooster bird in world.Roosters)
        {
            Assert.True(bird.Power >= 1 && bird.Power <= bird.Cap, $"fighting cock {bird.Id} stands outside its strength");
            Assert.True(bird.Fowl >= 0 && bird.Fowl < world.FowlDefs.Count, $"fighting cock {bird.Id} is of no known line");
            Assert.True(world.RoostersOf(bird.Owner).Count <= CampaignWorld.MaxRoosters, $"hero {bird.Owner} keeps too many fighting cocks");
        }

        Assert.True(world.TournamentHost < 0 || (world.TournamentHost < world.Factions.Count && world.TournamentDay >= 0), "a tournament is announced by nobody or for no day");
        IReadOnlyList<Character> people = world.People;
        var governors = new Dictionary<int, int>();
        var fiefs = new Dictionary<int, int>();
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            Assert.Equal(i, person.Id);
            Assert.True(person.House >= 0 && person.House < world.Houses.Count, $"{person.Name} belongs to no house");
            Assert.True(person.Nemesis != person.Id && person.Nemesis < people.Count, $"{person.Name} has a nemesis outside the world or is their own");
            Assert.True(!person.Has(BattleMark.Hardened) || CampaignWorld.ScarCount(person.Scars) >= CampaignWorld.HardenedScars, $"{person.Name} is hardened with fewer than two scars");
            Assert.Equal(person.Culture, world.Houses[person.House].Culture);
            Assert.True(person.Silver >= 0, $"{person.Name} owes silver");
            Assert.True(person.Merit >= 0, $"{person.Name} has negative merit");
            Assert.InRange(person.Rank, 0, Character.MaxRank);
            AssertChronicle(person);
            if (!person.IsAlive)
            {
                Assert.True(person.Follows < 0, $"the late {person.Name} still rides with someone");
                Assert.True(person.Army < 0 && person.Governs < 0 && person.Spouse < 0, $"the late {person.Name} still holds a post or a spouse");
                Assert.True(person.Fief < 0, $"the late {person.Name} still holds a fief");
                Assert.Null(world.MissionOf(person.Id));
                continue;
            }

            if (person.Faction < 0)
            {
                Assert.True(person.Merit == 0 && person.Fief < 0, $"{person.Name} keeps merit or land from a court they do not serve");
            }

            if (person.Fief >= 0)
            {
                Assert.True(person.Fief < world.RegionCount, $"{person.Name} holds a fief that is not on the map");
                Assert.Equal(person.Faction, world.Regions[person.Fief].Owner);
                Assert.True(person.Post is not (CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Child or CharacterPost.Ruler), $"{person.Name} holds a fief as {person.Post}");
                Assert.False(fiefs.ContainsKey(person.Fief), $"two holders of region {person.Fief}");
                fiefs[person.Fief] = person.Id;
                Assert.Same(person, world.FiefHolderOf(person.Fief));
            }

            if (person.Spouse >= 0)
            {
                Character spouse = people[person.Spouse];
                Assert.True(spouse.IsAlive, $"{person.Name} is married to the late {spouse.Name}");
                Assert.Equal(person.Id, spouse.Spouse);
            }

            switch (person.Post)
            {
                case CharacterPost.Drifter:
                    Assert.True(person.Faction < 0 && person.Army < 0 && person.Governs < 0 && person.HeldBy < 0, $"drifter {person.Name} keeps ties");
                    Assert.True(person.Region >= 0, $"drifter {person.Name} is nowhere");
                    break;
                case CharacterPost.Child:
                    // The day's birthdays come with its daily step, at the day's last tick: a child may turn sixteen today and grow up tonight.
                    Assert.True(person.AgeAt(day - 1, world.DaysPerYear) < Character.AdultAge, $"{person.Name} is a grown child");
                    Assert.True(person.Army < 0 && person.Governs < 0, $"child {person.Name} holds a post");
                    break;
                case CharacterPost.Ruler:
                    Assert.True(person.Faction >= 0 && person.Faction < world.Factions.Count, $"ruler {person.Name} has no faction");
                    Assert.Equal(person.Id, world.Factions[person.Faction].Ruler);
                    Assert.True(person.Governs < 0, $"ruler {person.Name} also governs");
                    break;
                case CharacterPost.General:
                    Assert.True(person.Army >= 0, $"general {person.Name} leads no army");
                    Army led = world.ArmyById(person.Army)!;
                    Assert.True(led.IsAlive, $"general {person.Name} leads a dead army");
                    Assert.Equal(person.Id, led.General);
                    Assert.Equal(person.Faction, led.Faction);
                    break;
                case CharacterPost.Governor:
                    Assert.True(person.Governs >= 0 && person.Governs < world.RegionCount, $"governor {person.Name} governs nothing");
                    Assert.Equal(person.Faction, world.Regions[person.Governs].Owner);
                    Assert.False(governors.ContainsKey(person.Governs), $"two governors in region {person.Governs}");
                    governors[person.Governs] = person.Id;
                    break;
                case CharacterPost.Prisoner:
                    Assert.True(person.HeldBy >= 0 && person.HeldBy < world.Factions.Count, $"prisoner {person.Name} is held by nobody");
                    Assert.True(person.Army < 0 && person.Governs < 0, $"prisoner {person.Name} holds a post");
                    break;
                case CharacterPost.Captain:
                    Assert.True(person.Faction < 0 && person.HeldBy < 0 && person.Governs < 0, $"captain {person.Name} keeps ties to a court");
                    Assert.True(person.Army >= 0, $"captain {person.Name} leads no band");
                    Army band = world.ArmyById(person.Army)!;
                    Assert.True(band.IsAlive && band.Free && !band.Outlaw, $"captain {person.Name} leads something other than a free band");
                    Assert.Equal(person.Id, band.General);
                    break;
                case CharacterPost.Chief:
                    Assert.True(person.Faction < 0 && person.HeldBy < 0 && person.Governs < 0 && person.Fief < 0, $"chief {person.Name} keeps ties to a court");
                    Assert.True(person.IsAdultAt(day, world.DaysPerYear), $"chief {person.Name} is a child");
                    Assert.True(person.Army >= 0, $"chief {person.Name} leads no band");
                    Army gang = world.ArmyById(person.Army)!;
                    Assert.True(gang.IsAlive && gang.Outlaw, $"chief {person.Name} leads something other than outlaws");
                    Assert.Equal(person.Id, gang.General);
                    break;
                case CharacterPost.Companion:
                    Assert.True(person.Faction < 0 && person.HeldBy < 0 && person.Governs < 0 && person.Fief < 0 && person.Army < 0, $"companion {person.Name} keeps ties to a court or leads men");
                    Assert.True(person.IsAdultAt(day, world.DaysPerYear), $"companion {person.Name} is a child");
                    Assert.True(person.Follows >= 0 && person.Follows < people.Count, $"companion {person.Name} follows nobody");
                    Character leader = people[person.Follows];
                    Assert.True(leader.IsAlive && world.IsHero(leader.Id), $"companion {person.Name} follows {leader.Name}, who is dead or no hero");
                    Assert.True(leader.Post is not (CharacterPost.Child or CharacterPost.Prisoner or CharacterPost.Companion), $"companion {person.Name} follows a {leader.Post}");
                    Assert.Equal(world.LocationOf(leader), world.LocationOf(person));
                    Assert.True(world.CompanionCount(leader.Id) <= CampaignWorld.MaxCompanions, $"{leader.Name} rides with too many companions");
                    break;
                default:
                    Assert.True(person.Army < 0 && person.Governs < 0, $"courtier {person.Name} holds a post");
                    break;
            }

            if (person.Post != CharacterPost.Companion)
            {
                Assert.True(person.Follows < 0, $"{person.Name} follows someone without being a companion");
            }

            for (int s = 0; s < person.Sworn.Count; s++)
            {
                int other = person.Sworn[s];
                Assert.True(other >= 0 && other < people.Count && other != person.Id, $"{person.Name} is sworn to nobody the world knows");
                Assert.True(s == 0 || person.Sworn[s - 1] < other, $"{person.Name}'s sworn kin are out of order");
                Assert.Contains(person.Id, people[other].Sworn);
            }

            if (person.TravelTo >= 0)
            {
                Assert.True(world.MayTravel(person), $"{person.Name} ({person.Post}) is on the way somewhere although they cannot ride alone");
                Assert.True(person.TravelTo < world.RegionCount && person.TravelTo != person.Region, $"{person.Name} rides nowhere");
                Assert.Contains(person.TravelTo, world.TravelLinksOf(person.Region));
                Assert.True(person.ArriveTick >= world.Tick, $"{person.Name} should have arrived by now");
            }
            else
            {
                Assert.Equal(-1, person.ArriveTick);
            }

            if (person.Post is CharacterPost.Child)
            {
                // Children of the road have no court; the rest belong to one that exists.
                Assert.True(person.Faction < world.Factions.Count, $"child {person.Name} belongs to a court that does not exist");
            }
            else if (person.Post is not (CharacterPost.Prisoner or CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Companion))
            {
                Assert.True(person.Faction >= 0 && person.Faction < world.Factions.Count, $"{person.Name} serves no faction");
            }
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            int ruler = world.Factions[f].Ruler;
            if (ruler >= 0)
            {
                Character lord = people[ruler];
                Assert.True(lord.IsAlive, $"faction {f} is ruled by the dead");
                Assert.Equal(CharacterPost.Ruler, lord.Post);
                Assert.Equal(f, lord.Faction);
            }

            Assert.InRange(world.WearinessOf(f), 0, 100);
            Assert.True(world.Factions[f].Silver >= 0, $"faction {f} owes silver");
            for (int g = 0; g < world.Factions.Count; g++)
            {
                Assert.Equal(world.TruceUntil(f, g), world.TruceUntil(g, f));
                Assert.Equal(world.StanceOf(f, g), world.StanceOf(g, f));
                Assert.InRange(world.OpinionOf(f, g), -100, 100);
                if (f != g && world.AtWar(f, g))
                {
                    Assert.False(world.AtTruce(f, g), $"factions {f} and {g} are at war under a truce");
                }
            }
        }

        foreach (DiplomaticOffer offer in world.Offers)
        {
            Assert.True(offer.From >= 0 && offer.From < world.Factions.Count && offer.To >= 0 && offer.To < world.Factions.Count && offer.From != offer.To, "an offer between no courts");
            Assert.True(offer.ExpiresDay >= day, "a lapsed offer still waits");
            Assert.True(offer.Silver >= 0, "an offer of negative silver");
        }

        for (int r = 0; r < world.RegionCount; r++)
        {
            Assert.True(world.Regions[r].Recruits >= 0 && world.Regions[r].Food >= 0, $"region {r} has negative stores");
        }

        for (int h = 1; h < world.Heroes.Count; h++)
        {
            Assert.True(world.Heroes[h - 1] < world.Heroes[h], "heroes out of order");
        }

        var assigned = new HashSet<int>();
        var reliefBoards = new HashSet<int>();
        IReadOnlyList<Mission> missions = world.Missions;
        for (int m = 0; m < missions.Count; m++)
        {
            Mission mission = missions[m];
            Assert.True(m == 0 || missions[m - 1].Id < mission.Id, "missions out of order");
            Assert.True(mission.Faction >= 0 && mission.Faction < world.Factions.Count, $"mission {mission.Id} was posted by no court");
            Assert.True(mission.Region >= 0 && mission.Region < world.RegionCount, $"mission {mission.Id} concerns no region");
            Assert.True(mission.RewardSilver >= 0 && mission.RewardFame >= 0 && mission.Merit >= 0, $"mission {mission.Id} offers a negative reward");
            if (mission.Closed)
            {
                Assert.True(mission.ClosedDay >= mission.IssuedDay && day - mission.ClosedDay <= CampaignWorld.ClosedMissionDays + 1, $"closed mission {mission.Id} lingers");
                continue;
            }

            Assert.Equal(-1, mission.ClosedDay);
            Assert.True(mission.DueDay >= day - 1, $"mission {mission.Id} is past due and still open");
            if (mission.Kind == MissionKind.HuntOutlaws)
            {
                Army? target = world.ArmyById(mission.TargetArmy);
                Assert.True(target is { IsAlive: true, Outlaw: true }, $"hunt {mission.Id} is after no outlaws");
            }
            else
            {
                Assert.Equal(-1, mission.TargetArmy);
            }

            bool quest = mission.Kind is MissionKind.Courier or MissionKind.Escort or MissionKind.Introduce;
            Assert.True(quest == (mission.Quest is not null), $"mission {mission.Id} ({mission.Kind}) {(quest ? "comes from no quest" : "claims to be a quest")}");
            bool relief = mission.Kind == MissionKind.DeliverRelief;
            Assert.True((quest || relief) == mission.Public, $"mission {mission.Id} ({mission.Kind}) is {(mission.Public ? "" : "not ")}open to the road");
            if (relief)
            {
                Assert.True(reliefBoards.Add(mission.Faction), $"court {mission.Faction} has more than one active relief delivery");
                Assert.Equal(-1, mission.OfferedTo);
            }
            Assert.True(mission.OfferedTo == -1 || (mission.Public && mission.OfferedTo >= 0 && mission.OfferedTo < people.Count), $"mission {mission.Id} is offered to nobody the world knows");
            Assert.True(mission.Needs >= 0 && (mission.Needs == 0 || mission.Kind == MissionKind.Escort), $"mission {mission.Id} ({mission.Kind}) asks for {mission.Needs} men");
            if (mission.Kind == MissionKind.Introduce)
            {
                Assert.True(mission.TargetCharacter >= 0 && mission.TargetCharacter < people.Count, $"introduction {mission.Id} is after nobody");
                Character sought = people[mission.TargetCharacter];
                if (world.Tick % CampaignWorld.TicksPerDay == 0)
                {
                    // Judged once a day: between judgements the person may have died or been taken in.
                    Assert.True(sought.IsAlive && sought.Post is CharacterPost.Drifter or CharacterPost.Companion && !world.IsHero(sought.Id),
                        $"introduction {mission.Id} is after {sought.Name}, who is {(sought.IsAlive ? sought.Post.ToString() : "dead")}");
                }
            }
            else
            {
                Assert.Equal(-1, mission.TargetCharacter);
            }

            if (mission.State == MissionState.Open)
            {
                Assert.Equal(-1, mission.Assignee);
                if (mission.OfferedTo >= 0 && world.Tick % CampaignWorld.TicksPerDay == 0)
                {
                    Assert.True(people[mission.OfferedTo].IsAlive, $"quest {mission.Id} is offered to the late {people[mission.OfferedTo].Name}");
                }

                continue;
            }

            Assert.Equal(MissionState.Taken, mission.State);
            Assert.True(mission.Assignee >= 0 && mission.Assignee < people.Count, $"mission {mission.Id} is held by nobody");
            Character who = people[mission.Assignee];
            Assert.True(who.IsAlive, $"mission {mission.Id} is held by the late {who.Name}");
            if (mission.Public)
            {
                Assert.True(who.Post is not (CharacterPost.Child or CharacterPost.Companion), $"quest {mission.Id} is held by a {who.Post}");
                Assert.NotEqual(mission.TargetCharacter, who.Id);
                if (mission.OfferedTo >= 0)
                {
                    Assert.Equal(mission.OfferedTo, who.Id);
                }
            }
            else
            {
                Assert.Equal(mission.Faction, world.ServiceOf(who));
            }
            Assert.True(assigned.Add(who.Id), $"{who.Name} holds two errands");
            Assert.Same(mission, world.MissionOf(who.Id));
        }

        foreach (int hero in world.Heroes)
        {
            Assert.True(hero >= 0 && hero < people.Count, "a hero the world does not know");
        }

        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            Assert.True(army.Loot >= 0 && (army.Outlaw || army.Loot == 0), $"army {army.Id} carries loot it should not");
            Assert.True(army.Employer < world.Factions.Count, $"army {army.Id} serves a court that does not exist");
            if (army.Outlaw)
            {
                Assert.True(army.Faction < 0 && army.Employer < 0, $"outlaw band {army.Id} marches under a flag");
                Assert.True(army.General < 0 || people[army.General].Post == CharacterPost.Chief, $"outlaw band {army.Id} is led by a {people[Math.Max(0, army.General)].Post}");
            }

            if (army.Employer >= 0)
            {
                Assert.True(army.Free && !army.Outlaw, $"army {army.Id} of a court is under contract");
                Assert.True(army.ContractUntil >= day - 1, $"band {army.Id} is bound by a contract that ran out");
            }

            if (army.IsAlive && army.Free && !army.Outlaw)
            {
                Assert.True(army.General >= 0 || army.State == ArmyState.InBattle, $"free band {army.Id} has no captain");
            }

            if (army.General < 0)
            {
                continue;
            }

            Character general = people[army.General];
            Assert.True(army.IsAlive, $"the dead army {army.Id} keeps a general");
            Assert.True(general.IsAlive, $"army {army.Id} is led by the late {general.Name}");
            Assert.Equal(army.Id, general.Army);
            Assert.Equal(army.Faction, general.Faction);
        }

        IReadOnlyList<House> houses = world.Houses;
        for (int h = 0; h < houses.Count; h++)
        {
            House house = houses[h];
            Assert.Equal(h, house.Id);
            if (house.Head >= 0)
            {
                Character head = people[house.Head];
                Assert.True(head.IsAlive, $"house {house.Name} is headed by the late {head.Name}");
                Assert.Equal(house.Id, head.House);
            }

            if (house.Heir >= 0)
            {
                Assert.True(people[house.Heir].IsAlive, $"house {house.Name} names a dead heir");
            }

            Assert.True(house.Prestige >= 0, $"house {house.Name} has negative prestige");
        }

        var worn = new HashSet<(int Owner, ItemSlot Slot)>();
        var uniques = new HashSet<ContentId>();
        IReadOnlyList<Item> items = world.Items;
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            ItemDef def = world.ItemDefOf(item);
            Assert.Equal(i, item.Id);
            Assert.True(item.Heirloom < houses.Count, $"item {def.Id} is bound to no house");
            Assert.True(item.Legend >= 0, $"item {def.Id} has negative legend");
            if (def.Unique)
            {
                Assert.True(uniques.Add(def.Id), $"two of the unique {def.Id}");
            }

            if (item.Owner < 0)
            {
                Assert.False(item.Equipped, $"nobody wears the ownerless {def.Id}");
                Assert.True(item.Region >= 0 && item.Region < world.RegionCount, $"the ownerless {def.Id} lies nowhere");
                continue;
            }

            Character owner = people[item.Owner];
            Assert.True(owner.IsAlive, $"the late {owner.Name} still holds {def.Id}");
            Assert.Equal(-1, item.Region);
            if (item.Equipped)
            {
                Assert.NotEqual(ItemSlot.Treasure, def.Slot);
                Assert.True(worn.Add((item.Owner, def.Slot)), $"{owner.Name} wears two {def.Slot} items");
            }
        }

        CheckIntrigue(world);
        CheckBlood(world);
    }

    /// <summary>Aptitudes stay 1..10 and genes are one or two copies of known traits, in ascending order.</summary>
    private static void CheckBlood(CampaignWorld world)
    {
        foreach (Character person in world.People)
        {
            foreach (int aptitude in person.Aptitudes)
            {
                Assert.InRange(aptitude, CampaignWorld.MinAptitude, CampaignWorld.MaxAptitude);
            }

            for (int g = 0; g < person.Genes.Count; g++)
            {
                Assert.InRange(person.Genes[g].Copies, 1, 2);
                Assert.InRange(person.Genes[g].Trait, 0, world.BloodTraitDefs.Count - 1);
                Assert.True(g == 0 || person.Genes[g - 1].Trait < person.Genes[g].Trait, $"{person.Name}'s genes are out of order");
            }
        }
    }

    /// <summary>Plots, secrets, hooks, claims and factions only ever concern the living and agree with each other.</summary>
    private static void CheckIntrigue(CampaignWorld world)
    {
        IReadOnlyList<Character> people = world.People;
        foreach (Character person in people)
        {
            Assert.InRange(person.Stress, 0, CampaignWorld.MaxStress);
        }

        foreach (House house in world.Houses)
        {
            Assert.True(house.Renown >= 0, $"house {house.Name} has negative renown");
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                Assert.InRange(house.Legacy((LegacyTrack)t), 0, House.MaxLegacy);
            }
        }

        var plotters = new Dictionary<int, int>();
        foreach (Scheme scheme in world.Schemes)
        {
            Character owner = people[scheme.Owner];
            Assert.True(owner.IsAlive, $"the late {owner.Name} still plots");
            plotters[owner.Id] = plotters.GetValueOrDefault(owner.Id) + 1;
            Assert.True(plotters[owner.Id] <= CampaignWorld.MaxSchemesPerPerson, $"{owner.Name} runs too many plots");
            Assert.InRange(scheme.Progress, 0, CampaignWorld.SchemeDone);
            if (scheme.Kind is not (SchemeKind.Network or SchemeKind.Fabricate))
            {
                Assert.True(people[scheme.Target].IsAlive, $"{owner.Name} plots against the dead");
                Assert.NotEqual(owner.Id, scheme.Target);
            }
        }

        foreach (Secret secret in world.Secrets)
        {
            Assert.True(people[secret.Owner].IsAlive, $"a secret of the late {people[secret.Owner].Name} is still kept");
            Assert.True(secret.Knows(secret.Owner) || secret.Kind == SecretKind.Treason || secret.Kind == SecretKind.Plot, "a secret its owner does not know");
            for (int k = 0; k < secret.KnownBy.Count; k++)
            {
                Assert.True(people[secret.KnownBy[k]].IsAlive, "the dead know a secret");
                Assert.True(k == 0 || secret.KnownBy[k - 1] < secret.KnownBy[k], "knowers out of order");
            }
        }

        var hooks = new HashSet<(int, int)>();
        foreach (Hook hook in world.Hooks)
        {
            Assert.True(people[hook.Holder].IsAlive && people[hook.Target].IsAlive, "a hook held by or on the dead");
            Assert.NotEqual(hook.Holder, hook.Target);
            Assert.True(hooks.Add((hook.Holder, hook.Target)), "two hooks on the same person");
        }

        foreach (Claim claim in world.Claims)
        {
            if (claim.Kind is ClaimKind.Ancestral or ClaimKind.Holy)
            {
                Assert.True(claim.Holder < 0 && claim.Court >= 0 && claim.Region >= 0, "an ancestral or holy claim must belong to a court");
                continue;
            }

            Assert.True(people[claim.Holder].IsAlive, $"the late {people[claim.Holder].Name} holds a claim");
            Assert.True(claim.Kind == ClaimKind.Throne ? claim.Region < 0 && claim.Court >= 0 : claim.Region >= 0, "a claim on nothing");
        }

        var members = new HashSet<int>();
        foreach (CourtFaction faction in world.CourtFactions)
        {
            Assert.True(faction.Members.Count >= 2, "a faction of one");
            Assert.True(faction.Has(faction.Leader), "a faction led from outside");
            Assert.True(faction.Claimant < 0 || faction.Has(faction.Claimant), "a claimant outside their own faction");
            Assert.InRange(faction.Discontent, 0, 100);
            for (int m = 0; m < faction.Members.Count; m++)
            {
                Character member = people[faction.Members[m]];
                Assert.True(member.IsAlive, $"the late {member.Name} sits in a faction");
                Assert.NotEqual(world.Factions[faction.Court].Ruler, member.Id);
                Assert.True(members.Add(member.Id), $"{member.Name} sits in two factions");
                Assert.True(m == 0 || faction.Members[m - 1] < faction.Members[m], "faction members out of order");
            }
        }

        foreach (PendingCourtEvent pending in world.PendingCourtEvents)
        {
            Assert.True(people[pending.Subject].IsAlive, "a court event waits on the dead");
            Assert.True(world.Content.TryGetCourtEvent(pending.EventId, out _));
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            Character? spymaster = world.SpymasterOf(f);
            Assert.True(spymaster is null || spymaster.Faction == f && spymaster.IsAlive);
        }
    }

    private static void AssertChronicle(Character person)
    {
        Assert.True(person.Deeds.Count <= Character.MaxDeeds, $"{person.Name} keeps too long a chronicle");
        for (int d = 1; d < person.Deeds.Count; d++)
        {
            Assert.True(person.Deeds[d - 1].Day <= person.Deeds[d].Day, $"{person.Name}'s chronicle runs backwards");
        }
    }

    /// <summary>Nobody holds the sea, ships are only afloat with the armies at sea, and no court owes ships.</summary>
    private static void CheckSea(CampaignWorld world)
    {
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.IsSea(r))
            {
                Assert.True(world.Regions[r].Owner < 0, $"someone holds the sea at {world.RegionData(r).Id}");
            }
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.True(world.Factions[f].Ships >= 0, $"{world.Factions[f].Names.En} owes ships");
        }

        foreach (Army army in world.Armies)
        {
            if (!army.IsAlive)
            {
                continue;
            }

            bool afloat = army.Node >= 0 ? world.IsSea(army.Node) : world.IsSea(army.EdgeFrom) || world.IsSea(army.EdgeTo);
            if (afloat)
            {
                Assert.True(army.Ships > 0, $"army {army.Id} is at sea with no ships");
            }
            else
            {
                Assert.True(army.Ships == 0, $"army {army.Id} carries {army.Ships} ships ashore");
            }
        }
    }

    /// <summary>Realm management agrees with the map: levels in range, works only in held land, doctrines learned in order, affairs before the court that holds their region.</summary>
    private static void CheckRealm(CampaignWorld world)
    {
        for (int r = 0; r < world.RegionCount; r++)
        {
            RegionRealm realm = world.RealmOf(r);
            Assert.InRange(realm.Development, 1, CampaignWorld.MaxDevelopment);
            Assert.InRange(realm.Order, 0, CampaignWorld.MaxOrder);
            Assert.True(realm.Growth >= 0, $"{world.RegionData(r).Id} has negative growth");
            Assert.InRange(realm.Focus, -1, world.FocusList.Count - 1);
            Assert.True(realm.Focus < 0 || world.Regions[r].Owner >= 0, $"unheld {world.RegionData(r).Id} keeps a focus");
            Assert.Equal(realm.Buildings.Count, realm.Buildings.Distinct().Count());
            int wonders = 0;
            foreach (int b in realm.Buildings)
            {
                wonders += world.BuildingList[b].Wonder ? 1 : 0;
                if (world.BuildingList[b].Upgrades is { } from)
                {
                    Assert.DoesNotContain(world.BuildingIndexOf(from), realm.Buildings);
                }
            }

            Assert.True(wonders <= 1, $"{world.RegionData(r).Id} holds two great works");
            if (realm.Project >= 0)
            {
                Assert.True(world.Regions[r].Owner >= 0, $"work goes on in unheld {world.RegionData(r).Id}");
                Assert.True(realm.ProjectDays > 0);
            }
        }

        for (int b = 0; b < world.BuildingList.Count; b++)
        {
            if (world.BuildingList[b].Wonder)
            {
                int standing = 0;
                for (int r = 0; r < world.RegionCount; r++)
                {
                    standing += world.RealmOf(r).Buildings.Contains(b) || world.RealmOf(r).Project == b ? 1 : 0;
                }

                Assert.True(standing <= 1, $"great work {world.BuildingList[b].Id} stands twice");
            }
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            FactionRealm realm = world.RealmOfFaction(f);
            Assert.True(realm.Learning >= 0);
            Assert.True(world.Factions[f].Silver >= 0, $"{world.Factions[f].Names.En} owes silver");
            var seen = new HashSet<ContentId>();
            foreach (int d in realm.Doctrines)
            {
                DoctrineDef def = world.DoctrineList[d];
                Assert.True(realm.Known[d]);
                Assert.True(def.Culture is null || def.Culture == world.Factions[f].Culture, $"{world.Factions[f].Names.En} learned a foreign doctrine");
                foreach (ContentId need in def.Requires)
                {
                    Assert.Contains(need, seen);
                }

                seen.Add(def.Id);
            }

            Assert.Equal(realm.Doctrines.Count, realm.Known.Count(k => k));
            Assert.True(realm.Edicts.Count <= world.EdictSlotsOf(f), $"{world.Factions[f].Names.En} keeps more edicts than it has slots");
            Assert.Equal(realm.Edicts.Count, realm.Edicts.Distinct().Count());
        }

        foreach (PendingAffair affair in world.PendingAffairs)
        {
            Assert.Equal(affair.Faction, world.Regions[affair.Region].Owner);
            Assert.True(affair.DueDay >= world.Day);
        }

        Assert.Equal(world.Victor < 0, world.VictoryKind == VictoryKind.None);
    }
}
