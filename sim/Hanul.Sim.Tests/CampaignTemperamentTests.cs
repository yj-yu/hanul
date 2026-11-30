using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Temperament: facets, quirks and voices drawn for everyone, drifting with what they live through, deciding who gets on.</summary>
public sealed class CampaignTemperamentTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryoneHasATemperamentThatFollowsTheirTraits()
    {
        CampaignWorld world = Border(11);
        Assert.Equal(8, Content.Value.Facets.Count());
        Assert.True(world.QuirkList.Count >= 60);
        Assert.True(world.VoiceList.Count >= 8);
        int braveCourage = 0;
        int brave = 0;
        int cautiousCourage = 0;
        int cautious = 0;
        foreach (Character person in world.People)
        {
            Soul soul = world.SoulOf(person.Id)!;
            Assert.True(soul.Tempered);
            Assert.InRange(soul.Quirks.Count, 2, Soul.MaxQuirks);
            Assert.Equal(soul.Quirks.Count, soul.Quirks.Distinct().Count());
            Assert.InRange(soul.Voice, 0, world.VoiceList.Count - 1);
            if (person.HasTrait(CharacterTrait.Brave))
            {
                braveCourage += soul.FacetOf(Facet.Courage);
                brave++;
            }
            else if (person.HasTrait(CharacterTrait.Cautious))
            {
                cautiousCourage += soul.FacetOf(Facet.Courage);
                cautious++;
            }

            foreach (int a in soul.Quirks)
            {
                foreach (int b in soul.Quirks)
                {
                    Assert.Empty(world.QuirkList[a].Likes.Intersect(world.QuirkList[b].Dislikes));
                }
            }
        }

        Assert.True(brave > 0 && cautious > 0);
        Assert.True(braveCourage / brave > cautiousCourage / cautious + 30, $"brave {braveCourage / brave}, cautious {cautiousCourage / cautious}");
        Assert.True(world.People.Select(p => world.SoulOf(p.Id)!.Voice).Distinct().Count() >= 5, "everyone talks alike");
    }

    [Fact]
    public void TemperamentIsTheSameForTheSameSeedAndSurvivesASave()
    {
        var simulation = new Simulation<CampaignWorld>(Border(12));
        CampaignWorld world = simulation.World;
        for (int i = 0; i < 3 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        CampaignWorld twin = Border(12);
        Soul first = Border(12).SoulOf(0)!;
        Assert.Equal(first.Facets, twin.SoulOf(0)!.Facets);
        Assert.Equal(first.Quirks, twin.SoulOf(0)!.Quirks);
        Assert.NotEqual(first.Facets, Border(13).SoulOf(0)!.Facets);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 12, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.SoulOf(5)!.Facets, restored.SoulOf(5)!.Facets);
        Assert.Equal(world.SoulOf(5)!.Quirks, restored.SoulOf(5)!.Quirks);
        restored.SoulOf(5)!.Facets[(int)Facet.Piety] ^= 1;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void WhatAPersonLivesThroughShiftsTheirTemperament()
    {
        var simulation = new Simulation<CampaignWorld>(Border(14));
        CampaignWorld world = simulation.World;
        Soul soul = world.SoulOf(0)!;
        soul.Facets[(int)Facet.Piety] = 0;
        soul.Facets[(int)Facet.Honor] = 0;
        soul.Remember(new Memory(world.Day, MemoryKind.SawWonder, -1, 0, 0));
        soul.Remember(new Memory(world.Day, MemoryKind.SwornKin, 1, 0, 0));
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.True(soul.FacetOf(Facet.Piety) >= 3, $"piety {soul.FacetOf(Facet.Piety)}");
        Assert.True(soul.FacetOf(Facet.Honor) >= 3, $"honour {soul.FacetOf(Facet.Honor)}");
        Assert.Equal(0, soul.Fresh);
    }

    [Fact]
    public void TwoWhoLoveTheSameThingsGetOnAndTwoWhoGrateDoNot()
    {
        CampaignWorld world = Border(15);
        Character a = world.People[0];
        Character b = world.People[1];
        Soul sa = world.SoulOf(a.Id)!;
        Soul sb = world.SoulOf(b.Id)!;
        Array.Clear(sa.Facets);
        Array.Clear(sb.Facets);
        int drinker = Quirk(world, "drinker");
        int ascetic = Quirk(world, "ascetic");
        int singer = Quirk(world, "singer");
        sa.Quirks.Clear();
        sb.Quirks.Clear();
        sa.Quirks.Add(drinker);
        sb.Quirks.Add(singer);
        int alike = world.TemperFit(a, b);
        Assert.Contains("wine", world.SharedLikes(a, b));
        sb.Quirks[0] = ascetic;
        int grating = world.TemperFit(a, b);
        Assert.True(alike > 0 && grating < 0, $"alike {alike}, grating {grating}");

        // Marked facets: two warm hearts get on; a warm heart and a cold one do not.
        sb.Quirks.Clear();
        sa.Quirks.Clear();
        sa.Facets[(int)Facet.Compassion] = 70;
        sb.Facets[(int)Facet.Compassion] = 70;
        Assert.True(world.TemperFit(a, b) > 0);
        sb.Facets[(int)Facet.Compassion] = -70;
        Assert.True(world.TemperFit(a, b) < 0);
    }

    private static int Quirk(CampaignWorld world, string name)
    {
        for (int i = 0; i < world.QuirkList.Count; i++)
        {
            if (world.QuirkList[i].Id.Name == name)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"no quirk {name}");
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
