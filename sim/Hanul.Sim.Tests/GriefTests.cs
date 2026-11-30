using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Grief: the living bound to the dead remember the death, and it colours what they say.</summary>
public sealed class GriefTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void FriendsMournAndFoesOutliveTheDeadWhileStrangersForget()
    {
        CampaignWorld world = Border(71);
        var grown = world.People.Where(p => p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null && p.Post != CharacterPost.Ruler).ToList();
        Character late = grown[0];
        bool Unbound(Character p) => p.Id != late.Id && p.Spouse != late.Id && !p.IsSwornTo(late.Id)
            && p.RelationWith(late.Id) is > -40 and < 50 && late.Nemesis != p.Id && p.Nemesis != late.Id
            && p.Father != late.Id && p.Mother != late.Id && late.Father != p.Id && late.Mother != p.Id
            && (p.Father < 0 || p.Father != late.Father) && (p.Mother < 0 || p.Mother != late.Mother);
        var unbound = grown.Where(Unbound).ToList();
        Character friend = unbound[0];
        Character foe = unbound[1];
        Character stranger = unbound[2];
        friend.ChangeRelation(late.Id, 70);
        foe.Nemesis = late.Id;

        world.Die(late, world.Day, CampaignEventKind.CharacterDied, late.Faction);

        Memory mourned = Assert.Single(world.SoulOf(friend.Id)!.Memories, m => m.Kind == MemoryKind.Mourned);
        Assert.Equal(late.Id, mourned.Other);
        Assert.Equal((int)BondKind.Friend, mourned.Value);
        Assert.Contains(world.SoulOf(foe.Id)!.Memories, m => m.Kind == MemoryKind.OutlivedFoe && m.Other == late.Id);
        Assert.DoesNotContain(world.SoulOf(stranger.Id)!.Memories, m => m.Other == late.Id && m.Kind is MemoryKind.Mourned or MemoryKind.OutlivedFoe);
        Assert.Equal(mourned, world.FreshGrief(friend));
        Assert.Null(world.FreshGrief(stranger));
    }

    [Fact]
    public void TheGrievingSpeakOfWhomTheyLost()
    {
        CampaignWorld world = Border(72);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        Character late = world.People.First(p => p.Id != hero.Id && p.Id != speaker.Id);
        ReplyDef grief = world.Content.Replies.First(r => r.Recalls.Any(c => c.Kind == MemoryKind.Mourned) && r.On.Contains("share_drink"));
        Assert.False(Replies.Fits(world, grief, "share_drink", true, speaker, hero));

        world.SoulOf(speaker.Id)!.Remember(new Memory(world.Day, MemoryKind.Mourned, late.Id, 0, (int)BondKind.Kin));
        Assert.True(Replies.Fits(world, grief, "share_drink", true, speaker, hero));
        bool spoke = false;
        for (int salt = 0; salt < 60 && !spoke; salt++)
        {
            spoke = Replies.PickWithMemory(world, "share_drink", true, speaker, hero, salt) is { Memory: { Kind: MemoryKind.Mourned } m } && m.Other == late.Id;
        }

        Assert.True(spoke);
        Assert.Contains(world.TalkList, t => t.Recalls.Any(c => c.Kind == MemoryKind.Mourned));
        Assert.Contains(world.Content.Reactions, r => r.Memory == MemoryKind.OutlivedFoe);
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
