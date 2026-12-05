using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRegencyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Mahadipa = ContentId.Parse("core:culture/mahadipa");
    private static readonly ContentId Tarapura = ContentId.Parse("core:region/tarapura");
    private static readonly ContentId Hearing = ContentId.Parse("core:saga/wr1_queen_mother");
    private static readonly ContentId Decree = ContentId.Parse("core:saga/zzz_zzz_zz_wheel_02_first_decree");

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void AnEnactedRegencyHoldsTheSealUntilTheReservedHeirComesOfAge(int answer, bool replaceRegent)
    {
        var (setup, world, ruler, heir, parent) = FindMinorHeir();
        int hall = world.RegionIndexOf(Tarapura);
        int temple = world.People.First(person => person.IsAlive && person.Faction == 0
            && person.Post == CharacterPost.Courtier && person.Id != parent.Id).Id;
        Character counsellor = world.CharacterById(temple)!;
        world.AddPiety(counsellor, 1000);
        counsellor.Raise(Ability.Wisdom, 100);
        counsellor.Raise(Ability.Governance, 100);
        int hearing = Entry(world, Hearing);
        Assert.True(hearing >= 0);
        Choose(world, hearing, answer);
        House dynasty = world.HouseOf(ruler)!;
        world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
        Regency active = Assert.IsType<Regency>(world.RegencyOf(0));
        Assert.Equal(heir.Id, active.Heir);
        Assert.Equal(ruler.Id, active.Predecessor);
        Assert.Equal(answer == 0 ? RegencyRule.Family : RegencyRule.Temple, active.Rule);
        Assert.Equal(answer == 0 ? parent.Id : temple, active.Regent);
        Assert.Equal(active.Regent, world.Factions[0].Ruler);
        Assert.Equal(CharacterPost.Child, heir.Post);
        Assert.True(world.IsRulingHouse(dynasty));
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.RegencyStarted
            && item.CharacterA == active.Regent && item.CharacterB == heir.Id);
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.RulerSucceeded);

        ContentId accounting = ContentId.Parse(answer == 0 ? "core:saga/zzz_zzz_zz_wheel_01_family" : "core:saga/wr2_envoys");
        Through(world, world.Day);
        int petition = Entry(world, accounting);
        Assert.True(petition >= 0);
        world.Factions[0].Silver = 100;
        world.RealmOf(hall).Order = 50;
        Choose(world, petition, 0);
        Assert.Equal(answer == 0 ? 75 : 70, world.Factions[0].Silver);
        Assert.Equal(answer == 0 ? 54 : 55, world.RealmOf(hall).Order);
        AgeRecord age = WorldLegacy.Record(world, "wheel", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(accounting, Assert.Single(age.Decisions, decision => decision.Beat == Hearing).EchoBeat);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(active, restored.RegencyOf(0));
        var before = new Hanul.Sim.Hashing.StateHasher();
        var after = new Hanul.Sim.Hashing.StateHasher();
        world.WriteHash(before);
        restored.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        world = restored;

        if (replaceRegent)
        {
            Character regent = world.CharacterById(active.Regent)!;
            world.Die(regent, world.Day, CampaignEventKind.CharacterDied, 0);
            Regency successor = Assert.IsType<Regency>(world.RegencyOf(0));
            Assert.Equal(active.Heir, successor.Heir);
            Assert.True(successor.Regent >= 0);
            Assert.NotEqual(active.Regent, successor.Regent);
            active = successor;
        }

        int birthday = heir.BirthDay + Character.AdultAge * world.DaysPerYear;
        Through(world, birthday - 1);
        Assert.Equal(active.Heir, world.RegencyOf(0)?.Heir);
        Through(world, birthday);
        Assert.Null(world.RegencyOf(0));
        Assert.Equal(heir.Id, world.Factions[0].Ruler);
        Assert.Equal(CharacterPost.Ruler, world.CharacterById(heir.Id)!.Post);
        Assert.NotEqual(CharacterPost.Ruler, world.CharacterById(active.Regent)!.Post);
        Assert.Contains(world.CharacterById(heir.Id)!.Deeds, deed =>
            deed.Kind == DeedKind.CrownedAfterRegency && deed.Subject == 0 && deed.Day == birthday);

        writer = new SimWriter();
        world.Save(writer);
        restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        world = restored;
        Through(world, birthday + 2);
        Assert.Equal(-1, Entry(world, Decree));
        Through(world, birthday + 3);
        int instruction = Entry(world, Decree);
        Assert.True(instruction >= 0);
        Assert.Contains(answer == 0 ? "아라니" : "이샨", world.SagaNarration(instruction).Ko);
        Assert.Contains(answer == 0 ? "family's regency" : "temple-backed regency", world.SagaNarration(instruction).En);

        world.Factions[0].Silver = 60;
        Choose(world, instruction, answer);
        Assert.Equal(answer == 0 ? 24 : 60, world.Factions[0].Silver);
        int due = world.SagaLog[instruction].Day + 14;
        ContentId reply = ContentId.Parse(answer == 0 ? "core:saga/zzz_zzz_zz_wheel_03_two_copies" : "core:saga/zzz_zzz_zz_wheel_03_one_place");
        Through(world, due - 1);
        Assert.Equal(-1, Entry(world, reply));
        Through(world, due);
        Assert.True(Entry(world, reply) >= 0);
        AgeRecord decreeRecord = WorldLegacy.Record(world, "wheel-decree", CampaignSetup.DefaultScenario.Value, -1,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(reply, Assert.Single(decreeRecord.Decisions, decision => decision.Beat == Decree).EchoBeat);
    }

    [Fact]
    public void AnUnansweredHearingDoesNotAlreadyEstablishARegency()
    {
        var (_, world, ruler, heir, _) = FindMinorHeir();
        world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
        Assert.Null(world.RegencyOf(0));
        Assert.NotEqual(heir.Id, world.Factions[0].Ruler);
        Through(world, world.Day + 30);
        Assert.Equal(-1, Entry(world, Decree));
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Ruler, Character Heir, Character Parent) FindMinorHeir()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 1);
        FactionSetup faction = board.Factions.Single(setup => setup.Culture == Mahadipa && !setup.Minor);
        Region[] towns = board.Regions.Where(region => region.Id == Tarapura || region.Id == ContentId.Parse("core:region/chandrapura")).ToArray();
        for (ulong seed = 1; seed <= 120; seed++)
        {
            var setup = new CampaignSetup(content, seed, [faction], [], towns, calendar: board.Calendar, drifters: 0);
            CampaignWorld world = CampaignWorld.Create(setup);
            Character ruler = world.RulerOf(0)!;
            Character? heir = world.People.Where(person => person.Father == ruler.Id || person.Mother == ruler.Id)
                .OrderBy(person => person.BirthDay).FirstOrDefault();
            if (heir is not { Post: CharacterPost.Child } || (heir.BirthDay + Character.AdultAge * world.DaysPerYear) is < 56 or > 168)
            {
                continue;
            }

            Through(world, 40);
            Character? parent = world.CharacterById(heir.Father == ruler.Id ? heir.Mother : heir.Father);
            if (ruler.IsAlive && heir.IsAlive && parent is { IsAlive: true, Post: CharacterPost.Courtier })
            {
                return (setup, world, ruler, heir, parent);
            }
        }

        throw new InvalidOperationException("No court seed produced a minor heir close to adulthood and a surviving parent.");
    }

    private static int Entry(CampaignWorld world, ContentId name)
    {
        int beat = world.BeatIndex(name);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Court == 0 && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int entry, int option)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Entry = entry, Option = option }]);
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
