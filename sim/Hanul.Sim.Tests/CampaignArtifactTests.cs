using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Artifacts with a life of their own: renown lifts a piece through its fame stages, a rise writes history and may earn a
/// title, stages sharpen what a piece gives, commissions turn into crafted works by their artisans, tests of skill in
/// events follow ability and their own stream, and all of it survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignArtifactTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void RenownLiftsAPieceThroughItsStagesAndTheRiseIsWrittenDown()
    {
        Simulation<CampaignWorld> simulation = Border(201);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        ItemDef def = Content.Value.Items.First(d => d.Slot == ItemSlot.Weapon && d.Tier == 1 && !d.Crafted && d.Chart is null);
        Item blade = world.Forge(def, ruler);
        StepDays(simulation, 1);
        Assert.Equal(0, CampaignWorld.StageOf(blade));
        Assert.Contains(blade.Marks, m => m.Kind == ItemMarkKind.Made);

        world.GainRenown(blade, CampaignWorld.StageRenown[2], ItemMarkKind.Victory, world.LocationOf(ruler));
        blade.Legend = 3;
        StepDays(simulation, 1);
        Assert.Equal(2, CampaignWorld.StageOf(blade));
        Assert.Contains(blade.Marks, m => m.Kind == ItemMarkKind.Rose && m.Subject == 2);
        Assert.True(blade.Title >= 0, "a storied piece earns a title");
        Assert.Equal(RelicTitleWhen.Victory, world.RelicTitles[blade.Title].When);
        Assert.Contains(world.Events.Concat(RecentEvents(simulation)), e => e.Kind == CampaignEventKind.ArtifactRose || e.Kind == CampaignEventKind.ArtifactNamed);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStageSharpensTheAbilitiesAPieceAlreadyGives()
    {
        Simulation<CampaignWorld> simulation = Border(202);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        foreach (Item worn in world.Items.Where(i => i.Owner == ruler.Id))
        {
            worn.Equipped = false;
        }

        ItemDef seal = Content.Value.GetItem(ContentId.Parse("core:item/crafted_jade_seal"));
        Item item = world.Forge(seal, ruler);
        item.Equipped = true;
        item.Stage = 0;
        int plain = world.AbilityBonus(ruler, Ability.Governance);
        item.Stage = 3;
        Assert.Equal(plain + 3, world.AbilityBonus(ruler, Ability.Governance));
        Assert.Equal(world.AbilityBonus(ruler, Ability.Valour), world.AbilityBonus(ruler, Ability.Valour));
        Assert.Equal(6, CampaignWorld.StagePrestige(item));
    }

    [Fact]
    public void ARulersCommissionIsPaidFromTheTreasuryAndFinishedByTheArtisan()
    {
        Simulation<CampaignWorld> simulation = Border(203);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Character artisan = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Id != ruler.Id && p.IsAdultAt(world.Day, world.DaysPerYear)
            && p.Post is not (CharacterPost.Ruler or CharacterPost.Companion));
        world.Factions[0].Silver = 5000;
        int craft = 0;
        CraftDef def = world.CraftDefs[craft];
        Assert.Null(world.CommissionObstacle(ruler, craft, artisan.Id, 2));
        int cost = CampaignWorld.CommissionCost(def, 2, hiredMaster: false);

        simulation.Submit(new CommissionArtifactCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, Craft = craft, Artisan = artisan.Id, Funds = 2 });
        simulation.Step();
        Assert.True(world.Factions[0].Silver <= 5000 - cost);
        Commission commission = Assert.Single(world.Commissions, c => c.Patron == ruler.Id && c.Craft == def.Id);
        Assert.True(world.ArtisanBusy(artisan.Id));
        Assert.Equal("artisan", world.CommissionObstacle(ruler, craft, artisan.Id, 0));

        int before = world.Items.Count;
        StepDays(simulation, def.Days + 1);
        Assert.DoesNotContain(world.Commissions, c => c.Id == commission.Id);
        Item made = world.Items.Skip(before).First(i => i.Def == def.Item);
        Assert.Equal(ruler.Id, made.Owner);
        Assert.Equal(artisan.Id, made.Maker);
        Assert.Contains(made.Marks, m => m.Kind == ItemMarkKind.Crafted && m.Subject == artisan.Id);
        Assert.True(CampaignWorld.StageOf(made) >= 0);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroCommissionsATownMasterFromTheirPurse()
    {
        Simulation<CampaignWorld> simulation = Border(204);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 40;
        int craft = world.CraftDefs.Count - 1;
        Assert.Equal("silver", world.CommissionObstacle(hero, craft, -1, 0));
        hero.Silver = 2000;
        int cost = CampaignWorld.CommissionCost(world.CraftDefs[craft], 0, hiredMaster: true);
        simulation.Submit(new CommissionArtifactCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Craft = craft, Artisan = -1, Funds = 0 });
        simulation.Step();
        Assert.Equal(2000 - cost, hero.Silver);
        Assert.Single(world.Commissions, c => c.Patron == hero.Id && c.Artisan == -1);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheOddsOfATestFollowAbilityAndTraits()
    {
        Simulation<CampaignWorld> simulation = Border(205);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        CourtEventDef thief = Content.Value.GetCourtEvent(ContentId.Parse("core:event/artifact_night_thief"));
        CourtEventOption rush = thief.Options[0];
        Assert.NotNull(rush.Check);
        Assert.Equal(100, world.CheckOdds(new CourtEventOption { Names = rush.Names }, ruler));
        ruler.Set(Ability.Valour, 20);
        int low = world.CheckOdds(rush, ruler);
        ruler.Set(Ability.Valour, 90);
        int high = world.CheckOdds(rush, ruler);
        Assert.True(high > low, $"{high} <= {low}");
        Assert.InRange(low, 5, 95);
        Assert.InRange(high, 5, 95);
    }

    [Fact]
    public void AStolenPieceCanBeHuntedDownAndBroughtHome()
    {
        Simulation<CampaignWorld> simulation = Border(208);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        world.Factions[0].Silver = 5000;
        ItemDef def = Content.Value.Items.First(d => d.Slot == ItemSlot.Treasure && d.Tier >= 2 && !d.Crafted && d.Chart is null);
        Item piece = world.Forge(def, ruler);
        StepDays(simulation, 1);
        Assert.Null(world.LostPieceOf(ruler));

        // A thief takes it: the piece lies unclaimed in the land, and its history says whose it was.
        piece.Marks.Add(new ItemMark(world.Day, ItemMarkKind.Stolen, ruler.Id));
        CampaignWorld.Drop(piece, world.LocationOf(ruler));
        StepDays(simulation, 1);
        Assert.Same(piece, world.LostPieceOf(ruler));
        Assert.DoesNotContain(piece.Marks, m => m.Kind == ItemMarkKind.Lost);

        // Word of it at a pawnshop; a reward is posted, and the go-between comes with the price.
        Assert.True(world.FireEventForTools(ContentId.Parse("core:event/artifact_trail_pawnshop"), ruler, -1));
        PendingCourtEvent rumour = world.PendingCourtEvents.Last(p => p.Subject == ruler.Id);
        Assert.Same(piece, world.EventItemOf(rumour));
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, EventId = rumour.Id, Option = 1 });
        simulation.Step();
        Assert.Equal(-1, piece.Owner);

        PendingCourtEvent? broker = null;
        for (int d = 0; d < 12 && broker is null; d++)
        {
            StepDays(simulation, 1);
            broker = world.PendingCourtEvents.FirstOrDefault(p => p.Subject == ruler.Id && p.EventId == ContentId.Parse("core:event/artifact_trail_broker"));
        }

        Assert.NotNull(broker);
        Assert.Same(piece, world.EventItemOf(broker!));
        int treasury = world.Factions[0].Silver;
        world.ClearEvents();
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = 0, Sequence = 2, EventId = broker!.Id, Option = 0 });
        simulation.Step();
        Assert.Equal(ruler.Id, piece.Owner);
        Assert.True(world.Factions[0].Silver < treasury, "the go-between was paid");
        Assert.Equal(ItemMarkKind.Recovered, piece.Marks[^1].Kind);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ArtifactRecovered && e.Value == piece.Id && e.CharacterA == ruler.Id);
        Assert.Null(world.LostPieceOf(ruler));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ArtifactsKeepTheSameHistoryInTwinWorldsAndSurviveSaveAndLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 206, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            CampaignWorld world = simulation.World;
            world.Factions[0].Silver = 5000;
            simulation.Submit(new CommissionArtifactCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, Craft = 2, Artisan = -1, Funds = 1 });
            StepDays(simulation, 40);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Contains(one.World.Items, i => i.Marks.Count > 0);
        for (int i = 0; i < one.World.Items.Count; i++)
        {
            Assert.Equal(one.World.Items[i].Marks, restored.Items[i].Marks);
            Assert.Equal(one.World.Items[i].Renown, restored.Items[i].Renown);
            Assert.Equal(one.World.Items[i].Title, restored.Items[i].Title);
        }

        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Fact]
    public void AYearOfCourtLifeBringsArtifactEventsWithoutBreakingTheWorld()
    {
        Simulation<CampaignWorld> simulation = Border(207);
        CampaignWorld world = simulation.World;
        var seen = new List<CampaignEvent>();
        for (int d = 0; d < 200; d++)
        {
            StepDays(simulation, 1);
            seen.AddRange(world.Events);
        }

        var artifactEvents = new HashSet<int>(world.CourtEventDefs.Select((def, i) => (def, i)).Where(p => p.def.Artifact).Select(p => p.i));
        Assert.Contains(seen, e => e.Kind == CampaignEventKind.CourtEventFired && artifactEvents.Contains(e.Value));
        foreach (Item item in world.Items)
        {
            Assert.InRange(item.Stage, 0, CampaignWorld.MaxStage);
            Assert.InRange(item.Marks.Count, 1, CampaignWorld.MaxMarks);
        }

        WorldInvariants.Check(world, world.Day);
    }

    private static IEnumerable<CampaignEvent> RecentEvents(Simulation<CampaignWorld> simulation) => simulation.World.Events;

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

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
}
