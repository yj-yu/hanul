using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignDispatchTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(CharacterPost.Courtier, false)]
    [InlineData(CharacterPost.Drifter, true)]
    public void DayOneLetterIsPersonalOptionalAndSaved(CharacterPost role, bool abandon)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.Post == role && p.Governs < 0 && p.Army < 0 && p.IsAlive
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        int faction = hero.Faction < 0 ? 0 : hero.Faction;
        hero.Region = world.LandRegions.First(r => world.Regions[r].Owner == faction
            && world.LinksOf(r).Any(n => world.HasTown(n) && world.Regions[n].Owner == faction));
        hero.Silver = 0;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        ulong start = Hash(world);
        Assert.Null(world.FirstLetter(hero));
        FirstLetterOffer offer = Assert.IsType<FirstLetterOffer>(world.FirstLetter(hero, initialClaim: true));
        Assert.Equal(faction, offer.Faction);
        Assert.Contains(offer.To, world.LinksOf(hero.Region));
        Assert.Equal(start, Hash(world));
        Assert.Empty(world.Missions);

        var accept = new AcceptLetterCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Offer = offer };
        world.Advance([
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true },
            accept with { PlayerId = faction, Sequence = 1 },
            accept with { Offer = offer with { To = hero.Region }, Sequence = 2 },
        ]);
        Assert.Empty(world.Missions);
        Assert.Equal(offer, world.FirstLetter(hero));
        Assert.NotNull(world.QuoteRoadDeparture(hero, offer.To));
        world.Advance([accept with { Tick = world.Tick }, accept with { Tick = world.Tick, Sequence = 4 }]);
        Mission mission = Assert.Single(world.Missions);
        Assert.Equal(hero.Id, mission.OfferedTo);
        Assert.Same(mission, world.MissionOf(hero.Id));
        Assert.Null(world.FirstLetter(hero));
        Assert.Null(world.LetterToHandIn(hero));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld saved = CampaignWorld.Create(setup);
        saved.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(saved));
        Character rider = saved.CharacterById(hero.Id)!;
        Assert.Equal(offer.To, saved.MissionRoadLead(rider, saved.MissionOf(rider.Id)!)?.Region);

        if (abandon)
        {
            saved.Advance([new AbandonMissionCommand
            {
                Tick = saved.Tick, PlayerId = player, Sequence = 5, CharacterId = rider.Id, MissionId = mission.Id,
            }]);
            Assert.Null(saved.MissionOf(rider.Id));
            Assert.Null(saved.FirstLetter(rider));
            return;
        }

        rider.Region = offer.To;
        Assert.Equal(mission.Id, saved.LetterToHandIn(rider)?.Id);
        var deliver = new HandInLetterCommand { Tick = saved.Tick, PlayerId = player, Sequence = 5, MissionId = mission.Id };
        saved.Advance([deliver with { PlayerId = faction }, deliver with { MissionId = -1, Sequence = 6 }]);
        Assert.NotNull(saved.MissionOf(rider.Id));
        saved.Advance([deliver with { Tick = saved.Tick, Sequence = 7 }, deliver with { Tick = saved.Tick, Sequence = 8 }]);
        Assert.Equal(MissionState.Done, saved.MissionById(mission.Id)!.State);
        Assert.Null(saved.LetterToHandIn(rider));
        Assert.Null(saved.FirstLetter(rider));
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
