using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The world's books: read at the houses that lend them, bought where sold, carried out of wild sites; each teaches its
/// lore and may bring a hidden place to light, and a gathered set answers its riddle with a capped ability gift and a
/// skill come into flower. All of it hashed, saved and loaded.
/// </summary>
public sealed class CampaignBookTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TheShelvesHoldManyBooksAndEverySetHasARiddleAndAGift()
    {
        ContentDatabase content = Content.Value;
        Assert.True(content.Books.Count() >= 30);
        Assert.True(content.BookSets.Count() >= 6);
        foreach (BookSetDef set in content.BookSets)
        {
            Assert.True(set.Skill is not null || set.Abilities.Count > 0, $"{set.Id} gives nothing");
            Assert.All(set.Books, b => Assert.Contains(content.Books, d => d.Id == b));
        }

        // Every kind of finding is used: lent, sold and found in the wild.
        Assert.Contains(content.Books, b => b.ReadAt.Count > 0);
        Assert.Contains(content.Books, b => b.SoldAt.Count > 0);
        Assert.Contains(content.Books, b => b.FoundIn.Count > 0);
        Assert.Contains(content.Books, b => b.Reveals.Count > 0);
    }

    [Fact]
    public void ReadingABookTeachesItsLoreAndBringsItsHiddenPlaceToLight()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(31);
        CampaignWorld world = simulation.World;
        int book = Enumerable.Range(0, world.BookList.Count).First(b => world.BookList[b].Teaches.Count > 0 && world.BookList[b].Reveals.Count > 0
            && world.BookList[b].Reveals.All(k => world.Sites.Any(s => world.KindOf(s).Id == k))
            && world.BookList[b].Teaches.All(l => !world.KnowsLore(world.LoreIndex(l), -1, hero.Id)));
        BookDef def = world.BookList[book];
        int found = world.Sites.Count(s => world.ExplorerOf(hero.Id)!.Sites[s.Id] >= SiteKnowledge.Found);

        world.GainBook(hero, book, BookWay.Read, world.LocationOf(hero));

        Assert.True(world.HasRead(hero.Id, book));
        Assert.All(def.Teaches, l => Assert.True(world.KnowsLore(world.LoreIndex(l), -1, hero.Id), $"{l} not learned"));
        Assert.True(world.Sites.Count(s => world.ExplorerOf(hero.Id)!.Sites[s.Id] >= SiteKnowledge.Found) > found, $"the hint of {def.Id} found nothing; kinds here: {string.Join(",", world.Sites.Select(s => world.KindOf(s).Id.Value).Distinct())}");
        Assert.Equal(new[] { book }, world.BooksOf(hero.Id));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(99)]
    [InlineData(711)]
    public void TheTwoArchivesRevealDifferentAccountsOfTheBlackMoonsFirstAppearance(int seed)
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero((ulong)seed);
        CampaignWorld world = simulation.World;
        var eventId = ContentId.Parse("core:lore/era_18_black_moon_rises");
        int history = world.LoreIndex(eventId);
        int oath = world.LoreIndex(ContentId.Parse("core:lore/black_moon_widows_oath"));
        int courtRoll = world.LoreIndex(ContentId.Parse("core:lore/black_moon_night_roll"));
        Assert.Equal(eventId, world.LoreDefs[oath].AccountOf);
        Assert.Equal(eventId, world.LoreDefs[courtRoll].AccountOf);
        Assert.False(world.KnowsLore(history, -1, hero.Id));
        Assert.False(world.KnowsLore(oath, -1, hero.Id));
        Assert.False(world.KnowsLore(courtRoll, -1, hero.Id));

        int leaflet = world.BookIndex(ContentId.Parse("core:book/oath_by_the_threshold"));
        ContentId temple = ContentId.Parse("core:structure/temple");
        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        At(world, hero, baramjae);
        Assert.Equal((leaflet, false), world.BookOnShelf(hero, temple));
        int silver = hero.Silver;
        Submit(simulation, new BrowseBooksCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Structure = temple,
        });
        Assert.Equal(silver, hero.Silver);
        Assert.True(world.KnowsLore(history, -1, hero.Id));
        Assert.True(world.KnowsLore(oath, -1, hero.Id));
        Assert.False(world.KnowsLore(courtRoll, -1, hero.Id));
        Assert.NotEqual(leaflet, world.BookOnShelf(hero, temple).Book);

        int firstDay = world.Day;
        while (world.Day == firstDay)
        {
            simulation.Step();
        }

        foreach (string stop in new[] { "dolgol", "baeksugwan", "cheonghahyeon", "taegyeong" })
        {
            int destination = world.RegionIndexOf(ContentId.Parse("core:region/" + stop));
            Assert.Null(world.TravelObstacle(hero, destination));
            Submit(simulation, new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = destination,
            });
            int deadline = world.Day + 12;
            while (hero.TravelTo >= 0 && world.Day < deadline)
            {
                simulation.Step();
            }
            Assert.Equal(destination, world.LocationOf(hero));
        }

        int ledger = world.BookIndex(ContentId.Parse("core:book/night_sluice_roll"));
        ContentId palace = ContentId.Parse("core:structure/palace");
        Assert.Equal((ledger, false), world.BookOnShelf(hero, palace));
        Submit(simulation, new BrowseBooksCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Structure = palace,
        });
        Assert.True(world.KnowsLore(courtRoll, -1, hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BookRead && e.Value == ledger && e.Region == hero.Region);
    }

    [Fact]
    public void GatheringASetAnswersItsRiddleWakesTheSkillAndTheGiftsStayCapped()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(32);
        CampaignWorld world = simulation.World;
        int valour = world.EffectiveAbility(hero, Ability.Valour);
        int wisdom = world.AbilityBonus(hero, Ability.Wisdom);
        for (int s = 0; s < world.BookSetList.Count; s++)
        {
            BookSetDef set = world.BookSetList[s];
            int skill = set.Skill is { } id ? world.SkillIndex(id) : -1;
            int level = skill >= 0 ? world.SkillLevel(hero.Id, skill) : 0;
            foreach (ContentId b in set.Books.Take(set.Books.Count - 1))
            {
                world.GainBook(hero, world.BookIndex(b), BookWay.Read, -1);
            }

            Assert.False(world.SetAnswered(hero.Id, s));
            world.GainBook(hero, world.BookIndex(set.Books[^1]), BookWay.Found, -1);
            Assert.True(world.SetAnswered(hero.Id, s));
            if (skill >= 0)
            {
                Assert.Equal(Math.Min(LifeRecord.MaxLevel, level + set.Levels), world.SkillLevel(hero.Id, skill));
            }
        }

        // Every set answered: each ability's gift together never passes the cap.
        foreach (Ability ability in Enum.GetValues<Ability>())
        {
            Assert.InRange(world.AbilityBonus(hero, ability), 0, CampaignWorld.MaxBookAbility + 20);
        }

        Assert.True(world.AbilityBonus(hero, Ability.Wisdom) - wisdom is > 0 and <= CampaignWorld.MaxBookAbility);
        Assert.True(world.EffectiveAbility(hero, Ability.Valour) >= valour);
    }

    [Fact]
    public void AHeroReadsAtTheTempleOnceADayAndBuysWhatTheMarketSells()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(33);
        CampaignWorld world = simulation.World;
        ContentId library = ContentId.Parse("core:structure/temple");
        ContentId market = ContentId.Parse("core:structure/market");
        int town = Enumerable.Range(0, world.RegionCount).First(r => !world.IsSea(r) && world.BookOnShelf(At(world, hero, r), library).Book >= 0);
        (int book, bool buy) = world.BookOnShelf(hero, library);
        Assert.False(buy);
        int silver = hero.Silver;

        Submit(simulation, new BrowseBooksCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Structure = library });

        Assert.True(world.HasRead(hero.Id, book));
        Assert.Equal(silver, hero.Silver);
        Assert.Equal("browsed", world.BrowseObstacle(hero, library));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BookRead && e.Value == book && e.CharacterA == hero.Id);
        Assert.True(town >= 0);

        // Next day, the market: what it sells costs silver.
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        (int sold, bool buys) = world.BookOnShelf(hero, market);
        Assert.True(sold >= 0 && buys, "the market sells nothing unread");
        Assert.Null(world.BrowseObstacle(hero, market));
        silver = hero.Silver;
        Submit(simulation, new BrowseBooksCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Structure = market });
        Assert.True(world.HasRead(hero.Id, sold));
        Assert.Equal(silver - world.BookList[sold].Price, hero.Silver);
    }

    [Fact]
    public void BooksSurviveSaveLoadAndHashTheSame()
    {
        (Simulation<CampaignWorld> simulation, Character hero, _) = Hero(34);
        CampaignWorld world = simulation.World;
        BookSetDef set = world.BookSetList[0];
        foreach (ContentId b in set.Books)
        {
            world.GainBook(hero, world.BookIndex(b), BookWay.Bought, -1);
        }

        world.GainBook(hero, world.BookList.Count - 1, BookWay.Read, -1);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 34, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(world.BooksOf(hero.Id), copy.BooksOf(hero.Id));
        Assert.True(copy.SetAnswered(hero.Id, 0));
        Assert.Equal(world.AbilityBonus(hero, Ability.Wisdom), copy.AbilityBonus(copy.CharacterById(hero.Id)!, Ability.Wisdom));
    }

    // ---------------------------------------------------------------- helpers

    private static Character At(CampaignWorld world, Character hero, int region)
    {
        hero.Region = region;
        hero.TravelTo = -1;
        return hero;
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Silver = 300;
        int sequence = 0;
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        return (simulation, hero, sequence);
    }

    private static void Submit(Simulation<CampaignWorld> simulation, SimCommand command)
    {
        simulation.Submit(command);
        simulation.Step();
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}

