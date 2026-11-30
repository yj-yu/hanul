using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Replies: what people say back to the hero, by voice, temperament, feeling and the moment.</summary>
public sealed class RepliesTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryInteractionThatLeavesSomeoneToSpeakHasReplies()
    {
        var replies = Content.Value.Replies.ToList();
        Assert.True(replies.Sum(r => r.Lines.Count) >= 300);
        foreach (InteractionDef interaction in Content.Value.Interactions)
        {
            Assert.Contains(replies, r => r.On.Contains(interaction.Id.Name));
        }
    }

    [Fact]
    public void AVoicedReplyIsSaidOnlyInThatVoiceAndThePickIsStable()
    {
        CampaignWorld world = Border(61);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        Soul soul = world.SoulOf(speaker.Id)!;
        ReplyDef voiced = world.Content.Replies.First(r => r.Voices.Contains("rough_banmal") && r.On.Contains("chat") && r.Outcome == ReplyOutcome.Success);
        int rough = world.VoiceList.ToList().FindIndex(v => v.Id.Name == "rough_banmal");
        int polite = world.VoiceList.ToList().FindIndex(v => v.Id.Name == "polite_haeyo");

        soul.Voice = rough;
        Assert.True(Replies.Fits(world, voiced, "chat", true, speaker, hero));
        Assert.False(Replies.Fits(world, voiced, "chat", false, speaker, hero));
        Assert.False(Replies.Fits(world, voiced, "insult", true, speaker, hero));
        soul.Voice = polite;
        Assert.False(Replies.Fits(world, voiced, "chat", true, speaker, hero));

        LocalizedText? first = Replies.Pick(world, "chat", true, speaker, hero, 7);
        Assert.NotNull(first);
        Assert.Equal(first, Replies.Pick(world, "chat", true, speaker, hero, 7));
        var seen = new HashSet<string>();
        for (int salt = 0; salt < 40; salt++)
        {
            seen.Add(Replies.Pick(world, "chat", true, speaker, hero, salt)!.Ko);
        }

        Assert.True(seen.Count >= 5, $"only {seen.Count} different chat replies");
    }

    [Fact]
    public void CircumstancesReadTheWorld()
    {
        CampaignWorld world = Border(62);
        Character hero = world.RulerOf(0)!;
        Character other = world.RulerOf(1)!;
        Assert.True(Replies.Holds(world, ReplyWhen.Ruler, other, hero));
        hero.Silver = 1000;
        Assert.True(Replies.Holds(world, ReplyWhen.HeroRich, other, hero));
        Assert.False(Replies.Holds(world, ReplyWhen.HeroPoor, other, hero));
        Assert.Equal(other.Culture != hero.Culture, Replies.Holds(world, ReplyWhen.Foreign, other, hero));
        Assert.NotEqual(Replies.Holds(world, ReplyWhen.AtWar, other, hero), Replies.Holds(world, ReplyWhen.AtPeace, other, hero));
    }

    [Fact]
    public void AFreshMemoryOfTheHeroCallsUpItsOwnReply()
    {
        CampaignWorld world = Border(63);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        Soul soul = world.SoulOf(speaker.Id)!;
        ReplyDef recalled = world.Content.Replies.First(r => r.Recalls.Any(c => c.Kind == MemoryKind.FoughtBeside && c.With));
        Assert.False(Replies.Fits(world, recalled, "chat", true, speaker, hero));

        soul.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, hero.Id, 0, 1));
        Assert.True(Replies.Fits(world, recalled, "chat", true, speaker, hero));
        bool sawMemory = false;
        for (int salt = 0; salt < 60 && !sawMemory; salt++)
        {
            sawMemory = Replies.PickWithMemory(world, "chat", true, speaker, hero, salt) is { Memory: { Kind: MemoryKind.FoughtBeside } };
        }

        Assert.True(sawMemory);
        Assert.Contains(world.TalkList, t => t.Recalls.Count > 0);
    }

    [Fact]
    public void EveryCultureHasItsOwnWords()
    {
        CampaignWorld world = Border(64);
        foreach (Culture culture in world.Content.Cultures.Where(c => c.Id.Name != "untamed"))
        {
            Assert.Contains(world.Content.Replies, r => r.Cultures.Contains(culture.Id));
            Assert.Contains(world.TalkList, t => t.Cultures.Contains(culture.Id));
        }

        Character hero = world.RulerOf(0)!;
        Character speaker = world.RulerOf(1)!;
        ReplyDef own = world.Content.Replies.First(r => r.Cultures.Contains(speaker.Culture) && r.On.Contains("share_drink"));
        ReplyDef foreign = world.Content.Replies.First(r => r.Cultures.Count > 0 && !r.Cultures.Contains(speaker.Culture) && r.On.Contains("share_drink"));
        Assert.True(Replies.Fits(world, own, "share_drink", true, speaker, hero));
        Assert.False(Replies.Fits(world, foreign, "share_drink", true, speaker, hero));
    }

    [Fact]
    public void AWayOfLifeAndAFaithColourWhatIsSaid()
    {
        CampaignWorld world = Border(65);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        int scholar = world.LifestyleDefs.ToList().FindIndex(l => l.Id.Name == "learning");
        int soldier = world.LifestyleDefs.ToList().FindIndex(l => l.Id.Name == "martial");
        ReplyDef learned = world.Content.Replies.First(r => r.Lifestyles.Contains("learning") && r.On.Contains("chat"));

        world.TakeUpLifestyle(speaker, scholar);
        Assert.True(Replies.Fits(world, learned, "chat", true, speaker, hero));
        world.TakeUpLifestyle(speaker, soldier);
        Assert.False(Replies.Fits(world, learned, "chat", true, speaker, hero));
        Assert.Contains(world.TalkList, t => t.Lifestyles.Contains("martial"));

        bool same = world.FaithOf(speaker) == world.FaithOf(hero);
        Assert.Equal(same, Replies.Holds(world, ReplyWhen.SameFaith, speaker, hero));
        Assert.Equal(!same, Replies.Holds(world, ReplyWhen.OtherFaith, speaker, hero));
        Assert.False(Replies.Holds(world, ReplyWhen.HostileFaith, hero, hero));
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
