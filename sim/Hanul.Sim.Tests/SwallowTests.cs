using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class SwallowTests
{
    // The actual pre-swallow save at the cradle, immediately after the father's arrival.
    private static byte[] AtDawn()
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Taegyeong-584210-home.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static SendSwallowCommand Send(Session run, SwallowOffer offer, bool tower) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 1,
        Offer = offer, Tower = tower,
    };

    [Fact]
    public void AnOldReunionConnectsTwoFamiliesWithoutChangingTheSave()
    {
        var bytes = AtDawn();
        var (header, extras, w, _) = CampaignSaveFile.Restore(ContentDatabase.LoadDirectory(RepoPaths.ContentRoot), bytes);
        Assert.Equal(EmberStage.Together, w.EmberFor(header.HeroId)!.Value.Stage);
        Assert.Null(w.SwallowSentBy(header.HeroId));
        var q = Assert.IsType<SwallowOffer>(w.SwallowFor(header.HeroId));
        Assert.Equal(new SwallowOffer(2, 1, 9, 3, 48, 92, 25, 22, 27, 51, 19, 162), q);
        var child = w.CharacterById(q.Child)!;
        var little = w.CharacterById(q.Little)!;
        var father = w.CharacterById(q.Parent)!;
        var carer = w.CharacterById(q.Carer)!;
        var spouse = w.CharacterById(q.Spouse)!;
        Assert.Equal((q.Parent, q.Lost), (child.Father, child.Mother));
        Assert.False(w.CharacterById(q.Lost)!.IsAlive);
        Assert.True(carer.IsSwornTo(q.Lost));
        Assert.True(father.IsSwornTo(q.Governor) && father.IsSwornTo(q.Spouse));
        Assert.Equal(q.Governor, w.GovernorOf(q.To)!.Id);
        Assert.Equal((q.Carer, q.Spouse), (little.Father, little.Mother));
        Assert.Equal((q.Carer, q.Spouse), (spouse.Spouse, carer.Spouse));
        Assert.True(w.OpinionOf(carer, spouse) > 0 && w.OpinionOf(spouse, carer) > 0);
        Assert.Equal(bytes, CampaignSaveFile.Write(header, extras, w));
    }

    [Theory]
    [InlineData(true, 48, 22)]
    [InlineData(false, 22, 48)]
    public void OnlyOneAdultCanRideAndTheOtherStaysAtTheCradle(bool tower, int rider, int staying)
    {
        var run = PassCommandTests.Load(AtDawn());
        var replay = run.Reload();
        var w = run.World;
        var q = Assert.IsType<SwallowOffer>(w.SwallowFor(run.Hero));
        var first = Send(run, q, tower);
        var other = first with { Tower = !tower, Sequence = 2 };
        int receiver = tower ? q.Governor : q.Spouse;
        int lastVisit = w.SoulOf(receiver)!.LastWith(rider, MemoryKind.Met);
        int lastWatch = w.SoulOf(q.Child)!.LastWith(q.Carer, MemoryKind.Met);
        w.Advance([first, other]);
        Assert.True(w.CityOrderApplied(first));
        Assert.False(w.CityOrderApplied(other));
        replay.World.Advance([first]);
        Assert.Equal(replay.Hash(), run.Hash());

        var resumed = run.Reload().World;
        var flight = Assert.IsType<SwallowFlight>(resumed.SwallowSentBy(run.Hero));
        Assert.Equal((q, tower, rider, SwallowStage.Riding), (flight.Offer, flight.Tower, flight.Rider, flight.Stage));
        Assert.Equal((staying, receiver), (flight.AtCot, flight.Receiver));
        // The person at the window has only heard the news. The child saw the handover.
        Assert.Equal(lastVisit, resumed.SoulOf(receiver)!.LastWith(rider, MemoryKind.Met));
        Assert.Equal(tower ? q.Day : lastWatch, resumed.SoulOf(q.Child)!.LastWith(q.Carer, MemoryKind.Met));
        var traveller = resumed.CharacterById(rider)!;
        Assert.True(resumed.MayTravel(traveller));
        Assert.Equal((q.From, q.To, flight.Due - 1), (traveller.Region, traveller.TravelTo, traveller.ArriveTick));
        Assert.True(flight.Due > resumed.Tick);
        foreach (int id in new[] { staying, q.Child, q.Little, q.Spouse, q.Governor })
        {
            var person = resumed.CharacterById(id)!;
            Assert.Equal(id == staying || id == q.Child ? q.From : q.To, resumed.LocationOf(person));
            Assert.Equal(-1, person.TravelTo);
        }
        Assert.Null(resumed.SwallowFor(q.Hero));
        var duplicate = other with { Tick = resumed.Tick };
        resumed.Advance([duplicate]);
        Assert.False(resumed.CityOrderApplied(duplicate));
        Assert.Equal(flight, resumed.SwallowSentBy(q.Hero));
        Assert.Equal(-1, resumed.CharacterById(staying)!.TravelTo);
    }

    [Fact]
    public void AnImpostorOrSubstitutedHouseholdCannotSendAnyoneAway()
    {
        var run = PassCommandTests.Load(AtDawn());
        var control = run.Reload();
        var w = run.World;
        var q = Assert.IsType<SwallowOffer>(w.SwallowFor(run.Hero));
        var cmd = Send(run, q, true);
        SendSwallowCommand[] forged =
        [
            cmd with { PlayerId = CampaignWorld.HeroPlayerId(q.Parent) },
            cmd with { Sequence = 2, Offer = q with { Carer = 21 } },
            cmd with { Sequence = 3, Offer = q with { Governor = q.Spouse } },
            cmd with { Sequence = 4, Tower = false, Offer = q with { Little = q.Child } },
            cmd with { Sequence = 5, Tower = false, Offer = q with { To = 0 } },
        ];
        w.Advance(forged);
        control.World.Advance([]);
        Assert.All(forged, command => Assert.False(w.CityOrderApplied(command)));
        Assert.Null(w.SwallowSentBy(run.Hero));
        Assert.Equal(control.Hash(), run.Hash());
    }

    [Theory]
    [InlineData("oath", true)]
    [InlineData("spouse", false)]
    [InlineData("child", false)]
    [InlineData("trust", false)]
    public void TheTieMustStillHoldWhenTheBirdLands(string change, bool tower)
    {
        var run = PassCommandTests.Load(AtDawn());
        var w = run.World;
        var q = Assert.IsType<SwallowOffer>(w.SwallowFor(run.Hero));
        var stale = Send(run, q, tower);
        var carer = w.CharacterById(q.Carer)!;
        switch (change)
        {
            case "oath": carer.Sworn.Remove(q.Lost); break;
            case "spouse": carer.Spouse = -1; break;
            case "child": w.CharacterById(q.Little)!.Region = q.From; break;
            case "trust": carer.ChangeRelation(q.Spouse, -200); break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
        w.Advance([stale]);
        Assert.False(w.CityOrderApplied(stale));
        Assert.Null(w.SwallowSentBy(run.Hero));
        Assert.Equal((-1, -1), (carer.TravelTo, w.CharacterById(q.Parent)!.TravelTo));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInterruptedRideCannotBecomeAVisitOnReload(bool tower)
    {
        var run = PassCommandTests.Load(AtDawn());
        var q = Assert.IsType<SwallowOffer>(run.World.SwallowFor(run.Hero));
        run.World.Advance([Send(run, q, tower)]);
        var resumed = run.Reload();
        var w = resumed.World;
        var rider = w.CharacterById(tower ? q.Parent : q.Carer)!;
        Assert.Equal(q.To, rider.TravelTo);
        rider.TravelTo = rider.ArriveTick = -1;
        w.Advance([]);
        Assert.Equal(q.From, rider.Region);
        var after = resumed.Reload().World;
        Assert.Equal(SwallowStage.Missed, after.SwallowSentBy(q.Hero)!.Value.Stage);
        Assert.Null(after.SwallowFor(q.Hero));
    }
}
