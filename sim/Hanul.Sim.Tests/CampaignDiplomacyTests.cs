using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDiplomacyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TheContinentOpensWithNeighboursAtWarAndStrangersAtPeace()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7));
        int n = world.Factions.Count;
        bool anyWar = false;
        bool anyPeace = false;
        for (int a = 0; a < n; a++)
        {
            for (int b = 0; b < n; b++)
            {
                Assert.Equal(world.StanceOf(a, b), world.StanceOf(b, a));
                if (a == b)
                {
                    continue;
                }

                Assert.Equal(world.Neighbours(a, b), world.AtWar(a, b));
                anyWar |= world.AtWar(a, b);
                anyPeace |= !world.AtWar(a, b);
            }
        }

        Assert.True(anyWar && anyPeace, "the continent should open with some wars and some peace");

        CampaignWorld border = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        Assert.True(border.AtWar(0, 1));
        Assert.True(border.Hostile(0, 1));
    }

    [Fact]
    public void DeclaringWarMakesEnemiesAndDragsInTheAttackedSidesAllies()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7)));
        CampaignWorld world = simulation.World;
        (int a, int b) = PeacefulPair(world);
        int c = Enumerable.Range(0, world.Factions.Count).First(f => f != a && f != b);
        world.SetStance(a, c, Stance.Peace);
        world.SetStance(b, c, Stance.Alliance);
        int before = world.OpinionOf(b, a);

        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = a, Sequence = 0, Target = b, Action = DiplomaticAction.DeclareWar });
        simulation.Step();
        Assert.True(world.AtWar(a, b));
        Assert.True(world.Hostile(a, b));
        Assert.True(world.AtWar(a, c), "the ally of the attacked joins the war");
        Assert.True(world.Allied(b, c));
        Assert.Equal(before - 25, world.OpinionOf(b, a));
        Assert.Equal(2, world.Events.Count(e => e.Kind == CampaignEventKind.WarDeclared));
    }

    [Fact]
    public void AWearyCourtAcceptsPeaceAndTheTruceBlocksANewWar()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        world.SetWeariness(1, 90);
        world.Factions[0].Silver = 500;
        int sequence = 0;
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Target = 1, Action = DiplomaticAction.OfferPeace, Silver = 100 });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.True(world.WouldAccept(offer));

        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, OfferId = offer.Id, Accept = true });
        simulation.Step();
        Assert.Equal(Stance.Peace, world.StanceOf(0, 1));
        Assert.False(world.Hostile(0, 1));
        Assert.True(world.AtTruce(0, 1));
        Assert.Equal(400, world.Factions[0].Silver);
        Assert.Equal(45, world.WearinessOf(1));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PeaceMade && e.Amount == 100);

        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Target = 1, Action = DiplomaticAction.DeclareWar });
        simulation.Step();
        Assert.Equal(Stance.Peace, world.StanceOf(0, 1));
    }

    [Fact]
    public void AWinningCourtRefusesPeaceAndARefusedOfferIsGone()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Target = 1, Action = DiplomaticAction.OfferPeace });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.False(world.WouldAccept(offer), "a fresh war with no weariness is not ended for nothing");

        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = 1, OfferId = offer.Id, Accept = false });
        simulation.Step();
        Assert.Empty(world.Offers);
        Assert.True(world.AtWar(0, 1));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.OfferRefused && e.Faction == 1 && e.Value == 0);
    }

    [Fact]
    public void GiftsWarmOpinionAndAnAllianceFollowsAgainstASharedEnemy()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7)));
        CampaignWorld world = simulation.World;
        (int a, int b) = PeacefulPair(world);
        int enemy = Enumerable.Range(0, world.Factions.Count).First(f => f != a && f != b);
        world.SetStance(a, enemy, Stance.War);
        world.SetStance(b, enemy, Stance.War);
        world.Factions[a].Silver = 1000;
        int sequence = 0;
        int before = world.OpinionOf(b, a);

        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = a, Sequence = sequence++, Target = b, Action = DiplomaticAction.SendGift, Silver = 400 });
        simulation.Step();
        Assert.Equal(before + 30, world.OpinionOf(b, a));
        Assert.Equal(600, world.Factions[a].Silver);

        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = a, Sequence = sequence++, Target = b, Action = DiplomaticAction.ProposeAlliance });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.True(world.WouldAccept(offer));
        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = b, Sequence = sequence++, OfferId = offer.Id, Accept = true });
        simulation.Step();
        Assert.True(world.Allied(a, b));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AllianceFormed);
    }

    [Fact]
    public void ARansomBringsAPrisonerHomeForSilver()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Faction == 1 && p.Post == CharacterPost.General);
        general.Fame = 60;
        world.Capture(general, 0, world.CapitalOf(0));
        world.Factions[1].Silver = 2000;
        int price = world.RansomPrice(general);
        int sequence = 0;

        simulation.Submit(new PrisonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, CharacterId = general.Id, Fate = PrisonerFate.Ransom });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.Equal(DiplomaticAction.Ransom, offer.Action);
        Assert.Equal(price, offer.Silver);
        Assert.True(world.WouldAccept(offer));

        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, OfferId = offer.Id, Accept = true });
        simulation.Step();
        Assert.Equal(CharacterPost.Courtier, general.Post);
        Assert.Equal(1, general.Faction);
        Assert.Equal(-1, general.HeldBy);
        Assert.Equal(world.CapitalOf(1), general.Region);
        Assert.Equal(2000 - price, world.Factions[1].Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RansomPaid && e.CharacterA == general.Id && e.Amount == price);
        Assert.Contains(general.Deeds, d => d.Kind == DeedKind.Freed);
    }

    [Fact]
    public void AnExecutionSoursEveryCourtAgainstTheCaptor()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 7)));
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Faction == 1 && p.Post == CharacterPost.General);
        world.Capture(general, 0, world.CapitalOf(0));
        int home = world.OpinionOf(1, 0);
        int other = world.OpinionOf(2, 0);

        simulation.Submit(new PrisonerCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, CharacterId = general.Id, Fate = PrisonerFate.Execute });
        simulation.Step();
        Assert.False(general.IsAlive);
        Assert.Equal(home - 20, world.OpinionOf(1, 0));
        Assert.Equal(other - 5, world.OpinionOf(2, 0));
    }

    [Fact]
    public void TheCourtsMakeWarAndPeaceOnTheirOwnAndEverythingSurvivesSaveAndLoad()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.WorldWar(content, 13);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        var kinds = new HashSet<CampaignEventKind>();
        int sequence = 0;
        for (int ran = 0; ran < 3 * CampaignWorld.TicksPerDay; ran++)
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

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                kinds.Add(e.Kind);
            }

            world.ClearEvents();
        }

        Assert.Contains(CampaignEventKind.BattleResolved, kinds);
        WorldInvariants.Check(world, world.Day);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        for (int a = 0; a < world.Factions.Count; a++)
        {
            Assert.Equal(world.WearinessOf(a), restored.WearinessOf(a));
            for (int b = 0; b < world.Factions.Count; b++)
            {
                Assert.Equal(world.StanceOf(a, b), restored.StanceOf(a, b));
                Assert.Equal(world.OpinionOf(a, b), restored.OpinionOf(a, b));
            }
        }

        restored.SetWeariness(0, restored.WearinessOf(0) + 1);
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    private static (int A, int B) PeacefulPair(CampaignWorld world)
    {
        for (int a = 0; a < world.Factions.Count; a++)
        {
            for (int b = a + 1; b < world.Factions.Count; b++)
            {
                if (!world.AtWar(a, b))
                {
                    return (a, b);
                }
            }
        }

        throw new InvalidOperationException("every court is at war with every other");
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
