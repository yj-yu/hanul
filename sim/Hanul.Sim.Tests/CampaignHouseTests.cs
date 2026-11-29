using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignHouseTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryoneBelongsToAHouseOfTheirCultureAndRulersHeadTheirs()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        Assert.NotEmpty(world.Houses);
        foreach (Character person in world.People)
        {
            House? house = world.HouseOf(person);
            Assert.NotNull(house);
            Assert.Equal(person.Culture, house!.Culture);
            Assert.Equal(person.FamilyName, house.Name);
            if (person.Father >= 0)
            {
                Assert.Equal(world.CharacterById(person.Father)!.House, person.House);
            }
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            Character ruler = world.RulerOf(f)!;
            House house = world.HouseOf(ruler)!;
            Assert.Equal(ruler.Id, house.Head);
            Assert.True(house.Rank >= HouseRank.Notable);
            Assert.True(world.IsRulingHouse(house));
            Assert.Equal(world.CapitalOf(f), house.Seat);
        }

        // Courts share houses: brothers and cousins serve the same lord.
        Assert.Contains(world.Houses, h => world.LivingMembers(h) >= 2 && !world.IsRulingHouse(h));
        Assert.Equal(SuccessionLaw.Chosen, CampaignWorld.ParseSuccession("chosen"));
        Assert.Contains(Enumerable.Range(0, world.Factions.Count), f => world.SuccessionLawOf(f) != SuccessionLaw.Eldest);
    }

    [Fact]
    public void TheLawOfDesignationSeatsTheNamedHeir()
    {
        // 천원 names its heirs: the seat goes to whoever the ruler chose, not the eldest child.
        ContentDatabase content = Content.Value;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, seed, Cheonwon, Hanmoe));
            Assert.Equal(SuccessionLaw.Chosen, world.SuccessionLawOf(0));
            Character ruler = world.RulerOf(0)!;
            Character? pick = world.People.FirstOrDefault(p => p.IsAlive && p.Faction == 0 && p.Id != ruler.Id && p.House == ruler.House
                && (p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor) && p.Father != ruler.Id && p.Mother != ruler.Id);
            if (pick is null)
            {
                continue;
            }

            var simulation = new Simulation<CampaignWorld>(world);
            simulation.Submit(new NameHeirCommand { Tick = 0, PlayerId = 0, Sequence = 0, CharacterId = pick.Id });
            simulation.Step();
            Assert.Equal(pick.Id, world.HouseOf(ruler)!.Heir);
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HeirNamed && e.CharacterA == pick.Id && e.CharacterB == ruler.Id);

            world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
            Assert.Equal(pick.Id, world.Factions[0].Ruler);
            Assert.Equal(CharacterPost.Ruler, pick.Post);
            Assert.Equal(pick.Id, world.HouseOf(pick)!.Head);
            Assert.Equal(-1, world.HouseOf(pick)!.Heir);
            return;
        }

        Assert.Fail("no seed gave the 천원 ruler grown kin to name");
    }

    [Fact]
    public void PrimogenitureSeatsTheEldestGrownChildAndTheSiblingResentsIt()
    {
        ContentDatabase content = Content.Value;
        for (ulong seed = 1; seed <= 60; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon));
            Assert.Equal(SuccessionLaw.Eldest, world.SuccessionLawOf(0));
            Character ruler = world.RulerOf(0)!;
            List<Character> grown = world.People
                .Where(p => p.IsAlive && p.Faction == 0 && (p.Father == ruler.Id || p.Mother == ruler.Id) && p.Post != CharacterPost.Child)
                .OrderBy(p => p.BirthDay)
                .ToList();
            if (grown.Count < 2)
            {
                continue;
            }

            int generations = world.HouseOf(ruler)!.Generations;
            world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
            Assert.Equal(grown[0].Id, world.Factions[0].Ruler);
            Assert.True(grown[1].RelationWith(grown[0].Id) < 0, "the passed-over child should resent the heir");
            Assert.Equal(generations + 1, world.HouseOf(grown[0])!.Generations);
            return;
        }

        Assert.Fail("no seed gave the 한뫼 ruler two grown children");
    }

    [Fact]
    public void AMarriageBetweenCourtsBuysATruce()
    {
        ContentDatabase content = Content.Value;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon));
            Character? groom = world.People.FirstOrDefault(p => p.IsAlive && p.Faction == 0 && p.Post == CharacterPost.Courtier && p.Spouse < 0
                && p.Sex == Sex.Male && p.IsAdultAt(world.Day, world.DaysPerYear));
            Character? bride = world.People.FirstOrDefault(p => p.IsAlive && p.Faction == 1 && p.Post == CharacterPost.Courtier && p.Spouse < 0
                && p.Sex == Sex.Female && p.IsAdultAt(world.Day, world.DaysPerYear) && !p.HasTrait(CharacterTrait.Loyal));
            if (groom is null || bride is null)
            {
                continue;
            }

            Assert.True(world.Hostile(0, 1));
            groom.ChangeRelation(bride.Id, 100);
            bride.ChangeRelation(groom.Id, 100);
            var simulation = new Simulation<CampaignWorld>(world);
            simulation.Submit(new ProposeMarriageCommand { Tick = 0, PlayerId = 0, Sequence = 0, CharacterId = groom.Id, SpouseId = bride.Id });
            simulation.Step();
            if (world.Events.Any(e => e.Kind == CampaignEventKind.MarriageRefused))
            {
                continue;
            }

            Assert.Equal(groom.Id, bride.Spouse);
            Assert.Equal(0, bride.Faction);
            Assert.Equal(CharacterPost.Courtier, bride.Post);
            Assert.False(world.Hostile(0, 1));
            Assert.True(world.AtTruce(1, 0));
            Assert.Equal(world.Day + CampaignWorld.MarriageTruceDays, world.TruceUntil(0, 1));
            Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TruceSigned && e.Faction == 0 && e.Value == 1);
            return;
        }

        Assert.Fail("no seed produced an accepted match between the courts");
    }

    [Fact]
    public void ChildrenInheritTheirParentsTraitsMoreOftenThanChance()
    {
        ContentDatabase content = Content.Value;
        int inherited = 0;
        int children = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, seed));
            foreach (Character child in world.People.Where(p => p.Father >= 0 && p.Mother >= 0))
            {
                Character father = world.CharacterById(child.Father)!;
                Character mother = world.CharacterById(child.Mother)!;
                children++;
                if (father.HasTrait(child.TraitA) || mother.HasTrait(child.TraitA) || father.HasTrait(child.TraitB) || mother.HasTrait(child.TraitB))
                {
                    inherited++;
                }
            }
        }

        Assert.True(children > 50, $"only {children} children were born");
        // Two random traits of twelve match one of four parent traits about half the time; blood should beat that clearly.
        Assert.True(inherited * 100 / children >= 65, $"only {inherited} of {children} children carry a parent's trait");
    }

    [Fact]
    public void HousesAndTrucesSurviveSaveAndLoadAndPrestigeMovesWithTheYears()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, 11, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        world.SignTruce(0, 1, 500);
        House dynasty = world.HouseOf(world.RulerOf(0)!)!;
        int before = dynasty.Prestige;
        for (int day = 1; day <= 2 * world.DaysPerYear; day++)
        {
            world.PeopleDaily(day);
        }

        Assert.NotEqual(before, dynasty.Prestige);
        Assert.True(dynasty.Prestige > 0);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(HashOf(world), HashOf(restored));
        Assert.Equal(world.Houses.Count, restored.Houses.Count);
        Assert.Equal(500, restored.TruceUntil(1, 0));
        for (int h = 0; h < world.Houses.Count; h++)
        {
            Assert.Equal(world.Houses[h].Prestige, restored.Houses[h].Prestige);
            Assert.Equal(world.Houses[h].Head, restored.Houses[h].Head);
            Assert.Equal(world.Houses[h].Name, restored.Houses[h].Name);
        }

        Assert.All(restored.People, p => Assert.Equal(world.CharacterById(p.Id)!.House, p.House));
    }

    private static ulong HashOf(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
