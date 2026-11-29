using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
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
        Assert.Equal(Hash(original.World), Hash(restored.World));

        // Both go on with fresh AIs, as a loaded game does: the AIs keep no memory between ticks, so the two must not drift.
        Play(original, answered, days: 30);
        Play(restored, restoredAnswered, days: 30);
        Assert.Equal(Hash(original.World), Hash(restored.World));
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
